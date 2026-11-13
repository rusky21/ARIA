namespace Aria.Additive.Contracts;

// These are preflight facts supplied by the host. They are not device commands or print authorization.
public sealed record EquipmentPrintIntent(Guid ModelId, string ModelSha256, bool UnitsConfirmed,
    double[] DimensionsMm, string MaterialId, string Technology, double? RequiredNozzleDiameterMm);
public sealed record EquipmentEnvelope(string Shape, double[] SizeMm, bool ExclusionsChecked);
public sealed record PrinterObservation(Guid InstanceId, int ConfigurationRevision, string? ModelKey,
    string Technology, string IdentityState, DateTimeOffset ObservedAt, string? FirmwareVersion,
    string? ConfigurationFingerprint, EquipmentEnvelope? Envelope, string[]? AllowedMaterialIds,
    string? LoadedMaterialId, double? NozzleDiameterMm, bool? Ready);
public sealed record PreparationRoute(string RouteId, string PrinterModelKey, string Technology,
    string ConfigurationFingerprint, string MaterialId, string Qualification,
    string ProfileSha256, string EngineId, string EngineVersion);
public sealed record CompatibilityReason(string Code, string Classification, string Message);
public sealed record EquipmentCompatibilityReport(int SchemaVersion, string Scope, string Decision,
    Guid ModelId, string ModelSha256, Guid InstanceId, int ConfigurationRevision,
    string? ConfigurationFingerprint, string? RouteId, string? ProfileSha256,
    string? EngineId, string? EngineVersion, DateTimeOffset EvaluatedAt,
    bool CanStartPrint, CompatibilityReason[] Reasons);

// Discovery emits observations only; endpoint resolution and credentials stay in each host adapter.
public interface IPrinterDiscovery
{
    IAsyncEnumerable<PrinterObservation> DiscoverAsync(CancellationToken cancellationToken);
}
public interface IPrinterDriver
{
    Task<PrinterObservation> ObserveAsync(Guid instanceId, CancellationToken cancellationToken);
}
public interface IEquipmentCompatibility
{
    EquipmentCompatibilityReport Evaluate(EquipmentPrintIntent intent, PrinterObservation observation,
        PreparationRoute? route);
}
