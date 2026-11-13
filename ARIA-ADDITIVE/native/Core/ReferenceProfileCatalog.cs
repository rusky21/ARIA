using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class ReferenceProfileCatalog : IProfileCatalog
{
    public const string Source = "Фиксированный reference FFF · только учебная втулка · не для физической печати";

    public CatalogSnapshot GetSnapshot() => new(1, "aria-reference", "1.0.0", true,
        [new("reference-fff", "Reference FFF · без подключения к станку", [220, 220, 250], ["reference-pla"], true)],
        [new("reference-pla", "PLA · reference 210/60°C", 210, 210, 60, 60, true)],
        [new("reference-fff", "1.0.0", ReferenceSliceEngine.ProfileSha256, "reference-fff", "reference-pla", true, Source)]);

    public Task<ProfileResolution> ResolveAsync(RunRequest request, GeometryReport geometry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!request.UnitsConfirmed) throw new PolicyException("UNITS_UNCONFIRMED", "Подтвердите миллиметры.");
        if (request.PrinterId != "reference-fff" || request.MaterialId != "reference-pla")
            throw new PolicyException("PROFILE_REJECTED", "Настоящий CLI использует только reference FFF/PLA.");
        if (geometry.ModelId != request.ModelId || geometry.Sha256 != ReferenceSliceEngine.ModelSha256 ||
            !geometry.Topology.ClosedEdgeManifold || geometry.Topology.InconsistentWindingEdgeCount != 0 ||
            geometry.DimensionsMm.Length != 3 || geometry.DimensionsMm.Where((value, index) => !double.IsFinite(value) || value <= 0 || value > new[] { 220d, 220, 250 }[index]).Any())
            throw new PolicyException("REFERENCE_MODEL_ONLY", "Откройте встроенную демо-деталь. Другие STL в CLI не допускаются.");
        return Task.FromResult(new ProfileResolution(request.ModelId, geometry.Sha256, "reference-fff", "1.0.0",
            ReferenceSliceEngine.ProfileSha256, "1.0.0", request.PrinterId, request.MaterialId, true, Source, true,
            [220, 220, 250], .2, 30, 210, 60, ["Профиль учебный; не подтверждает пригодность реального оборудования или 5D."]));
    }
}
