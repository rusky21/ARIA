using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class RunCoordinator : IAsyncDisposable
{
    private readonly SessionModels _models;
    private readonly IProfileCatalog _catalog;
    private readonly IRunPipeline _pipeline;
    private readonly ReferenceRunServices? _reference;
    private readonly object _sync = new();
    private readonly HashSet<Guid> _seen = [];
    private CancellationTokenSource? _active;
    private Task? _execution;
    private Guid _activeId;
    private bool _disposed;
    private int _revision = 1;
    private ReferenceSliceResult? _exportable;

    public RunCoordinator(SessionModels models, IRunPipeline? pipeline = null, IProfileCatalog? catalog = null, ReferenceRunServices? reference = null)
    {
        _models = models;
        _catalog = catalog ?? DemoProfileCatalog.Create();
        _pipeline = pipeline ?? new DemoRunPipeline(models, _catalog);
        _reference = reference;
    }

    public IAsyncEnumerable<McpEvent> Start(RunRequest request, string scenario, CancellationToken lifetime)
    {
        Validate(request, scenario);
        var channel = Channel.CreateBounded<McpEvent>(new BoundedChannelOptions(32)
        {
            SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait
        });
        var terminal = new TaskCompletionSource<McpEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_active is not null) throw new PolicyException("RUN_BUSY", "Предыдущая подготовка ещё завершается.");
            if (request.Revision < _revision) throw new PolicyException("STALE_REVISION", "Данные задания уже изменились.");
            if (_seen.Count >= 256) throw new PolicyException("RUN_QUOTA", "Достигнут лимит запусков сеанса.");
            if (!_seen.Add(request.RunId)) throw new PolicyException("RUN_REPLAY", "Этот запуск уже был принят.");
            _revision = request.Revision;
            _exportable = null;
            _reference?.Artifacts.Clear();
            _activeId = request.RunId;
            _active = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            _active.CancelAfter(TimeSpan.FromSeconds(90));
            _execution = ProduceAsync(request, scenario, channel.Writer, terminal, _active);
        }
        return ReadAsync(channel.Reader, terminal.Task, request.RunId, lifetime);
    }

    public int Invalidate(int revision)
    {
        if (revision < 1) throw new PolicyException("INVALID_PAYLOAD", "Неверная ревизия.");
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (revision <= _revision) return _revision;
            _revision = revision;
            _exportable = null;
            _active?.Cancel();
            _reference?.Artifacts.Clear();
            return _revision;
        }
    }

    public void RequireIdleRevision(int revision)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_active is not null) throw new PolicyException("RUN_BUSY", "Дождитесь завершения подготовки.");
            if (revision < 1 || revision != _revision) throw new PolicyException("STALE_REVISION", "Данные задания уже изменились.");
        }
    }

    public (SliceArtifact Metadata, byte[] Bytes) CopyForExport(ExportArtifactRequest request)
    {
        lock (_sync)
        {
            RequireExport(request);
            var metadata = _reference!.Artifacts.GetMetadata(request.ArtifactId);
            var bytes = _reference.Artifacts.CopyContent(request.ArtifactId);
            return (metadata, bytes);
        }
    }

    public void CommitExport(ExportArtifactRequest request, Action commit)
    {
        lock (_sync) { RequireExport(request); commit(); }
    }

    private void RequireExport(ExportArtifactRequest request)
    {
        if (_disposed || _reference is null || _active is not null || _exportable is null ||
            request.Revision != _revision || request.Revision != _exportable.Revision ||
            request.ArtifactId != _exportable.Artifact.ArtifactId || request.RunId != _exportable.Artifact.RunId ||
            request.ModelId != _exportable.Artifact.ModelId)
            throw new PolicyException("ARTIFACT_NOT_EXPORTABLE", "Артефакт чужой, устарел или запуск не завершён.");
    }

    public bool Cancel(Guid runId)
    {
        lock (_sync)
        {
            if (_exportable?.Artifact.RunId == runId)
            {
                _exportable = null;
                _reference?.Artifacts.RemoveRun(runId);
                return true;
            }
            if (runId != _activeId || _active is null) return false;
            _active.Cancel();
            return true;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task? pending;
        lock (_sync)
        {
            _disposed = true;
            _exportable = null;
            _active?.Cancel();
            pending = _execution;
        }
        if (pending is not null) await pending.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
    }

    private void Validate(RunRequest request, string scenario)
    {
        if (request is null) throw new PolicyException("RUN_REJECTED", "Не заданы параметры подготовки.");
        if (request.RunId == Guid.Empty || request.ModelId == Guid.Empty || !_models.Contains(request.ModelId))
            throw new PolicyException("MODEL_NOT_OWNED", "Модель не принадлежит текущему сеансу.");
        if (request.Revision < 1 || string.IsNullOrWhiteSpace(request.Requirements) || request.Requirements.Length > 4000 ||
            !IsCatalogId(request.MaterialId) || !IsCatalogId(request.PrinterId) ||
            scenario is not ("success" or "material_error" or "slice_timeout" or "reference"))
            throw new PolicyException("RUN_REJECTED", "Недопустимые параметры подготовки.");
        if (scenario == "reference" && _reference is null)
            throw new PolicyException("REFERENCE_UNAVAILABLE", "Комплект настоящего CLI не подготовлен.");
    }

    private static bool IsCatalogId(string? value) => value is { Length: > 0 and <= 80 } &&
        value[0] is >= 'a' and <= 'z' or >= '0' and <= '9' &&
        value.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private async IAsyncEnumerable<McpEvent> ReadAsync(ChannelReader<McpEvent> reader, Task<McpEvent> terminal, Guid runId,
        [EnumeratorCancellation] CancellationToken lifetime)
    {
        var terminalDelivered = false;
        try
        {
            await foreach (var item in reader.ReadAllAsync(lifetime).ConfigureAwait(false)) yield return item;
            var final = await terminal.WaitAsync(lifetime).ConfigureAwait(false);
            terminalDelivered = true;
            yield return final;
        }
        finally { if (!terminalDelivered) Cancel(runId); }
    }

    private async Task ProduceAsync(RunRequest request, string scenario, ChannelWriter<McpEvent> writer,
        TaskCompletionSource<McpEvent> terminal, CancellationTokenSource source)
    {
        var sequence = 0;
        McpEvent? outcome = null;
        ReferenceSliceResult? candidate = null;
        var referenceMode = scenario == "reference";
        McpEvent Stamp(McpEvent item) => item with { EventId = Guid.NewGuid(), RunId = request.RunId,
            Revision = request.Revision, Sequence = ++sequence, Timestamp = DateTimeOffset.UtcNow };
        async Task Send(McpEvent item)
        {
            if (!await writer.WaitToWriteAsync(source.Token).ConfigureAwait(false)) throw new OperationCanceledException();
            source.Token.ThrowIfCancellationRequested();
            if (!writer.TryWrite(Stamp(item))) throw new InvalidOperationException("Channel closed");
        }
        try
        {
            var geometry = _models.GetGeometry(request.ModelId);
            var guard = new PipelineEventGuard(request, geometry.Sha256, referenceMode: referenceMode);
            var pipeline = referenceMode ? _reference!.Pipeline : _pipeline;
            var catalog = referenceMode ? _reference!.Catalog : _catalog;
            await Send(new RunStartedEvent(new()));
            await foreach (var item in pipeline.ExecuteAsync(request, scenario, source.Token).WithCancellation(source.Token).ConfigureAwait(false))
            {
                source.Token.ThrowIfCancellationRequested();
                if (item is GeometryAnalyzedEvent analyzed && !SameGeometry(analyzed.Payload, geometry))
                    throw new PolicyException("PIPELINE_CONTRACT", "Отчёт не соответствует проверенной модели.");
                ProfileResolution? trustedProfile = null;
                if (item is ProfileResolvedEvent)
                {
                    trustedProfile = await catalog.ResolveAsync(request, geometry, source.Token).ConfigureAwait(false);
                    guard.BindProfile(trustedProfile);
                }
                guard.Validate(item);
                if (item is SliceCreatedEvent sliced)
                {
                    if (!referenceMode || _reference!.Artifacts.GetMetadata(sliced.Payload.Artifact.ArtifactId) != sliced.Payload.Artifact)
                        throw new PolicyException("PIPELINE_CONTRACT", "Артефакт не соответствует хранилищу host.");
                    candidate = sliced.Payload;
                }
                if (item is RunCompletedEvent or RunFailedEvent or RunCancelledEvent) { outcome = item; break; }
                var outbound = trustedProfile is not null ? new ProfileResolvedEvent(trustedProfile) : item;
                if (outbound is GeometryAnalyzedEvent) outbound = new GeometryAnalyzedEvent(geometry with {
                    DimensionsMm = geometry.DimensionsMm.ToArray(), Warnings = geometry.Warnings.ToArray()
                });
                await Send(outbound);
            }
            outcome ??= new RunFailedEvent(new("Инструменты завершились без итогового события."));
        }
        catch (OperationCanceledException) { outcome = new RunCancelledEvent(new()); }
        catch { outcome = new RunFailedEvent(new("Инструмент нарушил контракт или не завершил подготовку.")); }
        finally
        {
            lock (_sync)
            {
                if (source.IsCancellationRequested || _disposed || request.Revision != _revision)
                    outcome = new RunCancelledEvent(new());
                if (referenceMode)
                {
                    if (outcome is RunCompletedEvent && candidate is not null) _exportable = candidate;
                    else _reference!.Artifacts.RemoveRun(request.RunId);
                }
                if (_active == source) { _active = null; _activeId = Guid.Empty; }
            }
            terminal.TrySetResult(Stamp(outcome ?? new RunFailedEvent(new("Подготовка не завершена."))));
            writer.TryComplete();
            source.Dispose();
        }
    }

    private static bool SameGeometry(GeometryReport? actual, GeometryReport expected) => actual is not null &&
        actual.ModelId == expected.ModelId && actual.Sha256 == expected.Sha256 && actual.TriangleCount == expected.TriangleCount &&
        actual.Format == expected.Format && actual.Units == expected.Units && actual.Watertight == expected.Watertight &&
        actual.HasSelfIntersections == expected.HasSelfIntersections && actual.Topology == expected.Topology &&
        actual.DimensionsMm is not null && actual.Warnings is not null &&
        actual.DimensionsMm.SequenceEqual(expected.DimensionsMm) && actual.Warnings.SequenceEqual(expected.Warnings);
}
