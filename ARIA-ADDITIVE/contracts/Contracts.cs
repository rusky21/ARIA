using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aria.Additive.Contracts;

public sealed record RunRequest(Guid RunId, Guid ModelId, int Revision, string Requirements, string MaterialId, string PrinterId,
    bool UnitsConfirmed = false);
public sealed record RunResult(Guid ArtifactId, Guid ModelId, int Revision, string MaterialId, string PrinterId,
    bool Simulated, double LayerHeightMm, double InfillPercent, int NozzleTemperatureC,
    int BedTemperatureC, string Explanation, string ProfileId, string ProfileSha256);
public sealed record EmptyPayload;
public sealed record MessagePayload(string Text);
public sealed record ToolIdentity(Guid ToolCallId, string ToolName);
public sealed record ToolProgress(Guid ToolCallId, string ToolName, double Progress, string Message);
public sealed record ToolCompleted(Guid ToolCallId, string ToolName, string Summary);
public sealed record ToolFailed(Guid ToolCallId, string ToolName, string Code, string Message);
public sealed record RunFailed(string Message);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RunStartedEvent), "run.started")]
[JsonDerivedType(typeof(MessageDeltaEvent), "message.delta")]
[JsonDerivedType(typeof(ToolStartedEvent), "tool.started")]
[JsonDerivedType(typeof(ToolProgressEvent), "tool.progress")]
[JsonDerivedType(typeof(GeometryAnalyzedEvent), "geometry.analyzed")]
[JsonDerivedType(typeof(ProfileResolvedEvent), "profile.resolved")]
[JsonDerivedType(typeof(ToolCompletedEvent), "tool.completed")]
[JsonDerivedType(typeof(ToolFailedEvent), "tool.failed")]
[JsonDerivedType(typeof(ArtifactCreatedEvent), "artifact.created")]
[JsonDerivedType(typeof(SliceCreatedEvent), "slice.created")]
[JsonDerivedType(typeof(RunCompletedEvent), "run.completed")]
[JsonDerivedType(typeof(RunFailedEvent), "run.failed")]
[JsonDerivedType(typeof(RunCancelledEvent), "run.cancelled")]
public abstract record McpEvent
{
    public int SchemaVersion { get; init; } = 1;
    [JsonRequired] public Guid EventId { get; init; }
    [JsonRequired] public Guid RunId { get; init; }
    [JsonRequired] public int Sequence { get; init; }
    [JsonRequired] public DateTimeOffset Timestamp { get; init; }
    [JsonRequired] public int Revision { get; init; }
}

public sealed record RunStartedEvent(EmptyPayload Payload) : McpEvent;
public sealed record MessageDeltaEvent(MessagePayload Payload) : McpEvent;
public sealed record ToolStartedEvent(ToolIdentity Payload) : McpEvent;
public sealed record ToolProgressEvent(ToolProgress Payload) : McpEvent;
public sealed record GeometryAnalyzedEvent(GeometryReport Payload) : McpEvent;
public sealed record ProfileResolvedEvent(ProfileResolution Payload) : McpEvent;
public sealed record ToolCompletedEvent(ToolCompleted Payload) : McpEvent;
public sealed record ToolFailedEvent(ToolFailed Payload) : McpEvent;
public sealed record ArtifactCreatedEvent(RunResult Payload) : McpEvent;
public sealed record SliceCreatedEvent(ReferenceSliceResult Payload) : McpEvent;
public sealed record RunCompletedEvent(EmptyPayload Payload) : McpEvent;
public sealed record RunFailedEvent(RunFailed Payload) : McpEvent;
public sealed record RunCancelledEvent(EmptyPayload Payload) : McpEvent;

public interface IRunOrchestrator
{
    IAsyncEnumerable<McpEvent> RunAsync(RunRequest request, CancellationToken cancellationToken);
}

public sealed record MeshTopologyReport(long BoundaryEdgeCount, long NonManifoldEdgeCount,
    long InconsistentWindingEdgeCount, bool ClosedEdgeManifold);
public sealed record GeometryReport(Guid ModelId, string Sha256, long TriangleCount, double[] DimensionsMm,
    bool? Watertight, bool? HasSelfIntersections, string[] Warnings, string Format, string Units,
    MeshTopologyReport Topology);
public sealed record ValidatedModel(Guid ModelId, string Sha256, GeometryReport Geometry);
public sealed record PrinterDescriptor(string Id, string Name, double[] BuildVolumeMm, string[] MaterialIds, bool Simulated);
public sealed record MaterialDescriptor(string Id, string Name, int MinimumNozzleTemperatureC, int MaximumNozzleTemperatureC,
    int MinimumBedTemperatureC, int MaximumBedTemperatureC, bool Simulated);
public sealed record ProfileDescriptor(string Id, string Version, string Sha256, string PrinterId, string MaterialId,
    bool Simulated, string Source);
public sealed record CatalogSnapshot(int SchemaVersion, string CatalogId, string Version, bool Simulated,
    PrinterDescriptor[] Printers, MaterialDescriptor[] Materials, ProfileDescriptor[] Profiles);
public sealed record ProfileResolution(Guid ModelId, string ModelSha256, string ProfileId, string ProfileVersion,
    string ProfileSha256, string CatalogVersion, string PrinterId, string MaterialId, bool Simulated, string Source,
    bool UnitsConfirmed, double[] BuildVolumeMm, double LayerHeightMm, double InfillPercent,
    int NozzleTemperatureC, int BedTemperatureC, string[] Warnings);
public sealed record ApprovedProfile(string Id, string Sha256, string InternalPath, string PrinterId, string MaterialId);
public sealed record SliceRequest(Guid RunId, ValidatedModel Model, ApprovedProfile Profile);
public sealed record SliceArtifact(Guid ArtifactId, Guid ModelId, Guid RunId, string Sha256, long ByteLength,
    string SlicerVersion, string ProfileSha256, string ModelSha256, string Purpose);
public sealed record ReferenceSliceResult(SliceArtifact Artifact, int Revision, string PrinterId, string MaterialId,
    string ProfileId, double LayerHeightMm, double InfillPercent, int NozzleTemperatureC, int BedTemperatureC,
    string Explanation, double ElapsedMilliseconds);
public sealed record ExportArtifactRequest(Guid ArtifactId, Guid RunId, Guid ModelId, int Revision);
public sealed record ReferenceStatus(bool Available, string Message, CatalogSnapshot Catalog, string ModelSha256);
public sealed record EnqueueRequest(Guid ArtifactId, string ArtifactSha256, string PrinterId,
    Guid IdempotencyKey, Guid ApprovalId);
public sealed record QueueReceipt(Guid JobId, string State);

public interface IModelValidator
{
    Task<ValidatedModel> ValidateAsync(Guid modelId, Stream content, CancellationToken cancellationToken);
}
public interface IProfileCatalog
{
    CatalogSnapshot GetSnapshot();
    Task<ProfileResolution> ResolveAsync(RunRequest request, GeometryReport geometry, CancellationToken cancellationToken);
}
public interface ISliceEngine
{
    Task<SliceArtifact> SliceAsync(SliceRequest request, CancellationToken cancellationToken);
}
public interface IPrinterQueue
{
    Task<QueueReceipt> EnqueueAsync(EnqueueRequest request, CancellationToken cancellationToken);
}

public static class ContractJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };
}
