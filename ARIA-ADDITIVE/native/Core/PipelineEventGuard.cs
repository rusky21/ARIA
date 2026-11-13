using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class PipelineEventGuard(RunRequest request, string? modelSha256 = null, ProfileResolution? expectedProfile = null, bool referenceMode = false)
{
    private readonly string[] _order = ["analyze_geometry", "resolve_material", "slice_engine"];
    private int _stage;
    private Guid? _call;
    private readonly HashSet<Guid> _calls = [];
    private double _progress;
    private bool _artifact;
    private bool _geometry;
    private ProfileResolution? _expectedProfile = expectedProfile;
    private ProfileResolution? _profile;
    private bool _failed;
    private int _events;
    private int _textCharacters;

    public void BindProfile(ProfileResolution expected)
    {
        if (_expectedProfile is not null || _profile is not null) Deny();
        _expectedProfile = expected;
    }

    public void Validate(McpEvent item)
    {
        if (++_events > 256) Deny();
        switch (item)
        {
            case MessageDeltaEvent message when message.Payload?.Text is { Length: <= 4000 } text:
                _textCharacters += text.Length;
                if (_textCharacters > 12000) Deny();
                break;
            case ToolStartedEvent started:
                if (_failed || _call is not null || _stage >= _order.Length || started.Payload is null ||
                    started.Payload.ToolName != _order[_stage] || started.Payload.ToolCallId == Guid.Empty || !_calls.Add(started.Payload.ToolCallId)) Deny();
                _call = started.Payload.ToolCallId;
                _progress = 0;
                break;
            case ToolProgressEvent progress:
                RequireCall(progress.Payload?.ToolCallId, progress.Payload?.ToolName);
                if (progress.Payload is null || !double.IsFinite(progress.Payload.Progress) || progress.Payload.Progress is < 0 or > 100 ||
                    progress.Payload.Message is not { Length: <= 500 } || progress.Payload.Progress < _progress) Deny();
                _progress = progress.Payload.Progress;
                break;
            case GeometryAnalyzedEvent analyzed:
                var report = analyzed.Payload;
                if (_failed || _stage != 0 || _call is null || _geometry || report is null ||
                    report.ModelId != request.ModelId || (modelSha256 is not null && report.Sha256 != modelSha256) || report.Sha256 is not { Length: 64 } ||
                    !report.Sha256.All(value => value is >= '0' and <= '9' or >= 'a' and <= 'f') ||
                    report.TriangleCount is < 1 or > StlModelValidator.MaximumTriangles ||
                    report.DimensionsMm is not { Length: 3 } || report.DimensionsMm.Any(value => !double.IsFinite(value) || value is < 0 or > 20000) ||
                    report.Warnings is not { Length: <= 12 } || report.Warnings.Any(value => value is not { Length: <= 500 }) ||
                    report.Format is not ("binary" or "ascii") || report.Units != "assumed-mm" || report.Topology is null ||
                    report.Topology.BoundaryEdgeCount is < 0 or > 300000 || report.Topology.NonManifoldEdgeCount is < 0 or > 300000 ||
                    report.Topology.InconsistentWindingEdgeCount is < 0 or > 300000 || report.HasSelfIntersections is not null || report.Watertight is true ||
                    report.Topology.ClosedEdgeManifold != (report.Topology.BoundaryEdgeCount == 0 && report.Topology.NonManifoldEdgeCount == 0) ||
                    (report.Topology.ClosedEdgeManifold ? report.Watertight is not null : report.Watertight is not false) ||
                    report.Topology.BoundaryEdgeCount + report.Topology.NonManifoldEdgeCount + report.Topology.InconsistentWindingEdgeCount > report.TriangleCount * 3) Deny();
                _geometry = true;
                break;
            case ProfileResolvedEvent resolved:
                var profile = resolved.Payload;
                if (_failed || _stage != 1 || _call is null || !_geometry || _profile is not null || profile is null ||
                    _expectedProfile is null || !SameProfile(profile, _expectedProfile) ||
                    profile.ModelId != request.ModelId || (modelSha256 is not null && profile.ModelSha256 != modelSha256) ||
                    profile.PrinterId != request.PrinterId || profile.MaterialId != request.MaterialId ||
                    !profile.Simulated || !profile.UnitsConfirmed || !request.UnitsConfirmed) Deny();
                _profile = _expectedProfile with { BuildVolumeMm = _expectedProfile.BuildVolumeMm.ToArray(), Warnings = _expectedProfile.Warnings.ToArray() };
                break;
            case ToolCompletedEvent completed:
                RequireCall(completed.Payload?.ToolCallId, completed.Payload?.ToolName);
                if (_stage == 0 && !_geometry) Deny();
                if (_stage == 1 && _profile is null) Deny();
                if (completed.Payload?.Summary is not { Length: <= 1000 }) Deny();
                _call = null;
                _stage++;
                break;
            case ToolFailedEvent failed:
                RequireCall(failed.Payload?.ToolCallId, failed.Payload?.ToolName);
                if (failed.Payload?.Code is not ("MATERIAL_UNAVAILABLE" or "SLICE_TIMEOUT" or "GEOMETRY_REJECTED" or
                    "PROFILE_REJECTED" or "UNITS_UNCONFIRMED" or "BUILD_VOLUME_EXCEEDED" or "CATALOG_REJECTED" or "REFERENCE_MODEL_ONLY" or "SLICE_REJECTED") || failed.Payload.Message is not { Length: <= 1000 }) Deny();
                _failed = true;
                _call = null;
                break;
            case ArtifactCreatedEvent artifact:
                var result = artifact.Payload;
                if (referenceMode || _artifact || _failed || _stage != 3 || _call is not null || _profile is null || result is null || !result.Simulated ||
                    result.ArtifactId == Guid.Empty || result.ModelId != request.ModelId || result.Revision != request.Revision ||
                    result.MaterialId != request.MaterialId || result.PrinterId != request.PrinterId ||
                    !double.IsFinite(result.LayerHeightMm) || result.LayerHeightMm is <= 0 or > 1 ||
                    !double.IsFinite(result.InfillPercent) || result.InfillPercent is < 0 or > 100 ||
                    result.NozzleTemperatureC is < 0 or > 350 || result.BedTemperatureC is < 0 or > 150 ||
                    result.ProfileId != _profile.ProfileId || result.ProfileSha256 != _profile.ProfileSha256 ||
                    result.LayerHeightMm != _profile.LayerHeightMm || result.InfillPercent != _profile.InfillPercent ||
                    result.NozzleTemperatureC != _profile.NozzleTemperatureC || result.BedTemperatureC != _profile.BedTemperatureC ||
                    result.Explanation is not { Length: > 0 and <= 4000 }) Deny();
                _artifact = true;
                break;
            case SliceCreatedEvent sliced:
                var real = sliced.Payload;
                var data = real?.Artifact;
                if (!referenceMode || _artifact || _failed || _stage != 3 || _call is not null || _profile is null || real is null || data is null ||
                    data.ArtifactId == Guid.Empty || data.RunId != request.RunId || data.ModelId != request.ModelId ||
                    data.ModelSha256 != modelSha256 || data.ModelSha256 != ReferenceSliceEngine.ModelSha256 ||
                    data.Purpose != "reference-only" || data.SlicerVersion != ReferenceSliceEngine.SlicerVersion ||
                    data.ProfileSha256 != ReferenceSliceEngine.ProfileSha256 || data.ProfileSha256 != _profile.ProfileSha256 ||
                    data.Sha256 is not { Length: 64 } || !data.Sha256.All(value => value is >= '0' and <= '9' or >= 'a' and <= 'f') ||
                    data.ByteLength is <= 0 or > ReferenceGcodeValidator.MaximumBytes || real.Revision != request.Revision ||
                    real.PrinterId != request.PrinterId || real.MaterialId != request.MaterialId || real.ProfileId != _profile.ProfileId ||
                    real.LayerHeightMm != _profile.LayerHeightMm || real.InfillPercent != _profile.InfillPercent ||
                    real.NozzleTemperatureC != _profile.NozzleTemperatureC || real.BedTemperatureC != _profile.BedTemperatureC ||
                    !double.IsFinite(real.ElapsedMilliseconds) || real.ElapsedMilliseconds is < 0 or > 120000 ||
                    real.Explanation is not { Length: > 0 and <= 4000 }) Deny();
                _artifact = true;
                break;
            case RunCompletedEvent:
                if (!_artifact || _failed || _stage != 3 || _call is not null) Deny();
                break;
            case RunFailedEvent failed when failed.Payload?.Message is { Length: <= 1000 }:
                break;
            case RunCancelledEvent:
                break;
            default:
                Deny();
                break;
        }
    }

    private void RequireCall(Guid? call, string? name)
    {
        if (_failed || _call is null || call != _call || _stage >= _order.Length || name != _order[_stage]) Deny();
    }

    private static bool SameProfile(ProfileResolution a, ProfileResolution b) =>
        a.ModelId == b.ModelId && a.ModelSha256 == b.ModelSha256 && a.ProfileId == b.ProfileId &&
        a.ProfileVersion == b.ProfileVersion && a.ProfileSha256 == b.ProfileSha256 && a.CatalogVersion == b.CatalogVersion &&
        a.PrinterId == b.PrinterId && a.MaterialId == b.MaterialId && a.Simulated == b.Simulated && a.Source == b.Source &&
        a.UnitsConfirmed == b.UnitsConfirmed && a.LayerHeightMm == b.LayerHeightMm && a.InfillPercent == b.InfillPercent &&
        a.NozzleTemperatureC == b.NozzleTemperatureC && a.BedTemperatureC == b.BedTemperatureC &&
        a.BuildVolumeMm is not null && a.Warnings is not null && a.BuildVolumeMm.SequenceEqual(b.BuildVolumeMm) && a.Warnings.SequenceEqual(b.Warnings);

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Deny() => throw new PolicyException("PIPELINE_CONTRACT", "Инструмент нарушил контракт подготовки.");
}
