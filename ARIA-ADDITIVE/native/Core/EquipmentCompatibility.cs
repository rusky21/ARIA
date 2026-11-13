using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

// Preflight for the current orientation/configuration. Never grants engine/queue/physical-start authority.
public sealed class EquipmentCompatibility(TimeProvider? timeProvider = null) : IEquipmentCompatibility
{
    public static readonly TimeSpan MaximumObservationAge = TimeSpan.FromMinutes(2);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private static readonly HashSet<string> Technologies = new(StringComparer.Ordinal) {
        "fff", "vat-photopolymerization", "polymer-powder-bed", "metal-powder-bed", "binder-jetting",
        "directed-energy-deposition", "material-jetting", "other", "unknown"
    };

    public EquipmentCompatibilityReport Evaluate(EquipmentPrintIntent intent, PrinterObservation observation,
        PreparationRoute? route)
    {
        Validate(intent, observation, route);
        var now = clock.GetUtcNow();
        var reasons = new List<CompatibilityReason>();
        void Add(string code, string classification, string message) => reasons.Add(new(code, classification, message));
        var fresh = observation.ObservedAt <= now && now - observation.ObservedAt <= MaximumObservationAge;
        var confirmed = observation.IdentityState == "confirmed" && observation.ModelKey is not null &&
            observation.FirmwareVersion is not null && observation.ConfigurationFingerprint is not null && fresh;
        var mismatch = confirmed ? "incompatible" : "insufficient-data";
        if (!intent.UnitsConfirmed) Add("UNITS_UNCONFIRMED", "insufficient-data", "Не подтверждены единицы STL.");
        if (observation.IdentityState != "confirmed" || observation.ModelKey is null)
            Add("IDENTITY_UNCONFIRMED", "insufficient-data", "Не подтверждена точная модель оборудования.");
        if (!fresh)
            Add("OBSERVATION_STALE", "insufficient-data", "Нужен свежий снимок конфигурации и состояния устройства.");
        if (observation.FirmwareVersion is null || observation.ConfigurationFingerprint is null)
            Add("CONFIGURATION_UNKNOWN", "insufficient-data", "Не подтверждены firmware или конфигурация оборудования.");
        if (intent.Technology == "unknown" || observation.Technology == "unknown")
            Add("TECHNOLOGY_UNKNOWN", "insufficient-data", "Технология задания или оборудования неизвестна.");
        else if (intent.Technology != observation.Technology)
            Add("TECHNOLOGY_MISMATCH", mismatch, "В снимке оборудования указана другая технология; требуется актуальная подтверждённая конфигурация.");
        // This initial evaluator implements common checks plus FFF, not resin/powder process qualification.
        if (intent.Technology != "fff" || observation.Technology != "fff")
            Add("TECHNOLOGY_EVALUATOR_UNAVAILABLE", "unsupported", "Технологический evaluator для этой комбинации пока не реализован.");
        if (observation.Envelope is null)
            Add("BUILD_ENVELOPE_UNKNOWN", "insufficient-data", "Неизвестна рабочая область оборудования.");
        else if (observation.Envelope.Shape != "rectangular")
            Add("BUILD_ENVELOPE_UNSUPPORTED", "unsupported", "Проверка этой формы рабочей области пока не реализована.");
        else
        {
            if (!observation.Envelope.ExclusionsChecked)
                Add("BUILD_EXCLUSIONS_UNKNOWN", "insufficient-data", "Не проверены исключённые зоны и ограничения размещения.");
            if (intent.UnitsConfirmed && intent.DimensionsMm.Where((value, axis) => value > observation.Envelope.SizeMm[axis]).Any())
                Add("BUILD_VOLUME_CURRENT_ORIENTATION", mismatch, "В указанной рабочей области деталь не помещается в исходной ориентации; автоповорот не выполнялся.");
        }
        if (observation.AllowedMaterialIds is null)
            Add("MATERIAL_SUPPORT_UNKNOWN", "insufficient-data", "Нет проверенного списка допустимых материалов.");
        else if (!observation.AllowedMaterialIds.Contains(intent.MaterialId, StringComparer.Ordinal))
            Add("MATERIAL_UNSUPPORTED", mismatch, "Материал отсутствует в указанном списке для этой конфигурации.");
        if (observation.LoadedMaterialId is null)
            Add("LOADED_MATERIAL_UNKNOWN", "insufficient-data", "Фактически загруженный материал не подтверждён.");
        else if (observation.LoadedMaterialId != intent.MaterialId)
            Add("LOADED_MATERIAL_MISMATCH", mismatch, "В снимке указан другой загруженный материал; проверьте состояние перед подготовкой.");
        if (intent.Technology == "fff")
        {
            if (observation.NozzleDiameterMm is null || intent.RequiredNozzleDiameterMm is null)
                Add("NOZZLE_UNKNOWN", "insufficient-data", "Не подтверждено установленное или требуемое сопло.");
            else if (observation.NozzleDiameterMm != intent.RequiredNozzleDiameterMm)
                Add("NOZZLE_MISMATCH", mismatch, "Указанное сопло не соответствует выбранному варианту подготовки.");
        }
        if (observation.Ready is null)
            Add("DEVICE_STATE_UNKNOWN", "insufficient-data", "Готовность оборудования неизвестна.");
        else if (!observation.Ready.Value)
            Add("DEVICE_NOT_READY", "insufficient-data", "Устройство сейчас не готово; это не доказывает невозможность изготовления детали.");
        if (route is null)
            Add("PREPARATION_ROUTE_UNAVAILABLE", "unsupported", "Нет проверенного маршрута подготовки задания.");
        else
        {
            if (route.Qualification != "bench-tested")
                Add("PROFILE_UNQUALIFIED", "unsupported", "Профиль описан в каталоге, но не принят для подготовки на стенде.");
            if (route.PrinterModelKey != observation.ModelKey || route.Technology != intent.Technology ||
                route.MaterialId != intent.MaterialId || route.ConfigurationFingerprint != observation.ConfigurationFingerprint)
                Add("PROFILE_BINDING_MISMATCH", "unsupported", "Маршрут не связан с точной моделью, конфигурацией, технологией и материалом.");
        }
        var decision = new[] { "incompatible", "insufficient-data", "unsupported" }
            .FirstOrDefault(classification => reasons.Any(reason => reason.Classification == classification)) ?? "compatible";
        if (reasons.Count == 0) Add("KNOWN_CHECKS_PASSED", "information", "Пройдены ограниченные проверки текущей конфигурации; технологический допуск и физический старт проверяются отдельно.");
        return new(1, "preflight-current-orientation", decision, intent.ModelId, intent.ModelSha256,
            observation.InstanceId, observation.ConfigurationRevision, observation.ConfigurationFingerprint,
            route?.RouteId, route?.ProfileSha256, route?.EngineId, route?.EngineVersion, now, false, [.. reasons]);
    }

    private static bool Text(string? value, int maximum = 160) => value is { Length: > 0 } &&
        value.Length <= maximum && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl) && ValidUnicode(value);
    private static bool ValidUnicode(string value)
    {
        var remaining = value.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (System.Text.Rune.DecodeFromUtf16(remaining, out _, out var consumed) != System.Buffers.OperationStatus.Done) return false;
            remaining = remaining[consumed..];
        }
        return true;
    }
    private static bool Id(string? value, int maximum = 160) => value is { Length: > 0 } && value.Length <= maximum &&
        char.IsAsciiLetterOrDigit(value[0]) && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
    private static bool Hash(string? value) => value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Dimensions(double[]? values) => values is { Length: 3 } && values.All(value => double.IsFinite(value) && value > 0 && value <= 100_000);
    private static bool Diameter(double? value) => value is null || double.IsFinite(value.Value) && value > 0 && value <= 10;
    internal static void ValidateObservation(PrinterObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (observation.InstanceId == Guid.Empty || observation.ConfigurationRevision < 1 ||
            observation.ModelKey is not null && !Id(observation.ModelKey) || !Technologies.Contains(observation.Technology) ||
            observation.IdentityState is not ("unverified" or "reported" or "confirmed") || observation.ObservedAt == default ||
            observation.FirmwareVersion is not null && !Text(observation.FirmwareVersion, 100) ||
            observation.ConfigurationFingerprint is not null && !Hash(observation.ConfigurationFingerprint) ||
            observation.Envelope is { } envelope && (!Dimensions(envelope.SizeMm) || envelope.Shape is not ("rectangular" or "cylindrical" or "other")) ||
            observation.AllowedMaterialIds is { } materials && (materials.Length > 256 || materials.Any(item => !Id(item)) || materials.Distinct(StringComparer.Ordinal).Count() != materials.Length) ||
            observation.LoadedMaterialId is not null && !Id(observation.LoadedMaterialId) || !Diameter(observation.NozzleDiameterMm))
            throw new PolicyException("EQUIPMENT_INPUT_REJECTED", "Неверный или превышающий лимиты паспорт оборудования.");
    }
    private static void Validate(EquipmentPrintIntent intent, PrinterObservation observation, PreparationRoute? route)
    {
        ArgumentNullException.ThrowIfNull(intent); ArgumentNullException.ThrowIfNull(observation);
        ValidateObservation(observation);
        if (intent.ModelId == Guid.Empty || !Hash(intent.ModelSha256) || !Dimensions(intent.DimensionsMm) ||
            !Id(intent.MaterialId) || !Technologies.Contains(intent.Technology) || !Diameter(intent.RequiredNozzleDiameterMm) ||
            route is not null && (!Id(route.RouteId) || !Id(route.PrinterModelKey) || !Id(route.MaterialId) ||
                !Technologies.Contains(route.Technology) || !Hash(route.ConfigurationFingerprint) || !Hash(route.ProfileSha256) ||
                !Id(route.EngineId, 100) || !Text(route.EngineVersion, 100) || route.Qualification is not ("metadata-only" or "reviewed" or "bench-tested")))
            throw new PolicyException("EQUIPMENT_INPUT_REJECTED", "Неверный или превышающий лимиты паспорт оборудования/задания.");
    }
}
