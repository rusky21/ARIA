namespace Aria.Additive.Contracts;

// A target is a service candidate, not an authenticated physical printer instance.
public sealed record EquipmentPassportRequest(Guid ScopeId, Guid TargetId);
public sealed record EquipmentReviewRequest(Guid ScopeId, Guid TargetId, long ExpectedGeneration);
public sealed record EquipmentInspectRequest(Guid ScopeId, Guid TargetId, long ExpectedGeneration, Guid InspectionId);
public sealed record EquipmentInspectCancelRequest(Guid InspectionId);
public sealed record EquipmentInspectReport(Guid ScopeId, Guid TargetId, Guid InspectionId, string Status,
    DateTimeOffset StartedAt, DateTimeOffset CompletedAt, EquipmentPassport? Passport, bool PhysicalIdentityConfirmed, bool CanStartPrint);
public sealed record EquipmentFactValue(string? Text, double? Number);
public sealed record EquipmentFactEvidence(string SourceId, string Kind, EquipmentFactValue Value,
    DateTimeOffset ObservedAt, DateTimeOffset ExpiresAt, bool IsCurrent);
public sealed record EquipmentFact(string Key, string State, EquipmentFactValue? Value, EquipmentFactEvidence[] Evidence);
public sealed record EquipmentPassport(int SchemaVersion, Guid TargetId, long Generation, DateTimeOffset EvaluatedAt,
    EquipmentFact[] Facts, bool PhysicalIdentityConfirmed, bool CanStartPrint);
