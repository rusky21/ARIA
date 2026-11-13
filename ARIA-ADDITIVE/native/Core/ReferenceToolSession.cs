using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public interface IReferenceToolSession : IAsyncDisposable
{
    Task<GeometryReport> AnalyzeAsync(CancellationToken cancellationToken);
    Task<ProfileResolution> ResolveAsync(CancellationToken cancellationToken);
    Task<SliceArtifact> SliceAsync(IProgress<ReferenceSliceProgress> progress, CancellationToken cancellationToken);
}

public interface IReferenceToolSessionFactory
{
    Task<IReferenceToolSession> CreateAsync(RunRequest request, CancellationToken cancellationToken);
}

// Authority is supplied by the host, never reconstructed from MCP arguments.
public sealed class ReferenceToolSession(SessionModels models, IProfileCatalog catalog,
    Func<SliceRequest, IProgress<ReferenceSliceProgress>, CancellationToken, Task<SliceArtifact>> slice,
    string profilePath, RunRequest request) : IReferenceToolSession
{
    private readonly SemaphoreSlim _operation = new(1, 1);
    private int _stage;
    private bool _disposed;

    public Task<GeometryReport> AnalyzeAsync(CancellationToken cancellationToken) => Execute(0, () => {
        var geometry = models.GetGeometry(request.ModelId);
        return Task.FromResult(geometry);
    }, cancellationToken);

    public Task<ProfileResolution> ResolveAsync(CancellationToken cancellationToken) => Execute(1,
        () => catalog.ResolveAsync(request, models.GetGeometry(request.ModelId), cancellationToken), cancellationToken);

    public Task<SliceArtifact> SliceAsync(IProgress<ReferenceSliceProgress> progress, CancellationToken cancellationToken) => Execute(2, async () => {
        var geometry = models.GetGeometry(request.ModelId);
        // Re-resolve from owned geometry, not a previous client-provided result.
        var profile = await catalog.ResolveAsync(request, geometry, cancellationToken).ConfigureAwait(false);
        return await slice(new(request.RunId, new(request.ModelId, geometry.Sha256, geometry),
            new(profile.ProfileId, profile.ProfileSha256, profilePath, request.PrinterId, request.MaterialId)),
            progress, cancellationToken).ConfigureAwait(false);
    }, cancellationToken);

    private async Task<T> Execute<T>(int stage, Func<Task<T>> action, CancellationToken token)
    {
        if (!await _operation.WaitAsync(0, token).ConfigureAwait(false))
            throw new PolicyException("TOOL_BUSY", "Инструмент этого запуска уже выполняется.");
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stage != stage) throw new PolicyException("TOOL_ORDER", "Неверный порядок или повтор инструмента.");
            _stage = -1; // Failure/cancellation consumes this session; no in-session replay.
            token.ThrowIfCancellationRequested();
            var result = await action().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            _stage = stage + 1;
            return result;
        }
        finally { _operation.Release(); }
    }

    public ValueTask DisposeAsync() { _disposed = true; return ValueTask.CompletedTask; }
}
