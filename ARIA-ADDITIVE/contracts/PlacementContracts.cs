namespace Aria.Additive.Contracts;

// Planning only: normalized source AABB [0,size] to normalized bed coordinates, never firmware coordinates.
public sealed record AxisPlacementCandidate(string OrientationId, int[] RotationRowMajor, double[] DimensionsMm,
    double[] TranslationMm);
public sealed record AxisPlacementReport(int SchemaVersion, string Scope, Guid ModelId, string ModelSha256,
    Guid InstanceId, int ConfigurationRevision, long ObservationGeneration, string? ConfigurationFingerprint,
    DateTimeOffset EvaluatedAt, double ClearanceMm, string Decision, string[] Reasons,
    int ExaminedOrientations, AxisPlacementCandidate[] Candidates, bool CanStartPrint);

// Educational catalog bounds only; no physical device identity or print approval is inferred.
public sealed record ModelPlacementRequest(Guid ModelId, int Revision, string PrinterId, bool UnitsConfirmed, double ClearanceMm);
public sealed record ModelPlacementApplyRequest(Guid AnalysisId, string OrientationId, int Revision);
public sealed record ModelPlacementAnalysis(Guid AnalysisId, Guid ModelId, string ModelSha256, int Revision,
    string PrinterId, string CatalogVersion, bool Simulated, string Scope, double[] BuildVolumeMm,
    double ClearanceMm, string Decision, int ExaminedOrientations, AxisPlacementCandidate[] Candidates, bool CanStartPrint);
