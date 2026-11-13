using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed record ReferenceRunServices(IProfileCatalog Catalog, IRunPipeline Pipeline, ReferenceArtifactStore Artifacts);

public sealed class ReferenceRunPipeline(SessionModels models, IProfileCatalog catalog, ReferenceSliceEngine engine, string profilePath,
    IReferenceToolSessionFactory? toolSessions = null) : IRunPipeline
{
    public async IAsyncEnumerable<McpEvent> ExecuteAsync(RunRequest request, string scenario,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var session = toolSessions is null
            ? new ReferenceToolSession(models, catalog, (input, progress, token) => engine.SliceAsync(input, progress, token), profilePath, request)
            : await toolSessions.CreateAsync(request, cancellationToken).ConfigureAwait(false);
        yield return new MessageDeltaEvent(new("Настоящий PrusaSlicer на учебной втулке. Параметры фиксированы; AI и физическая печать не используются. "));
        if (toolSessions is not null)
            yield return new MessageDeltaEvent(new("Локальный MCP-сеанс: протокол и три инструмента согласованы. "));
        var geometryCall = Guid.NewGuid();
        yield return new ToolStartedEvent(new(geometryCall, "analyze_geometry"));
        var geometry = await session.AnalyzeAsync(cancellationToken).ConfigureAwait(false);
        yield return new GeometryAnalyzedEvent(geometry);
        yield return new ToolCompletedEvent(new(geometryCall, "analyze_geometry", "Серверный отчёт геометрии получен."));
        var profileCall = Guid.NewGuid();
        yield return new ToolStartedEvent(new(profileCall, "resolve_material"));
        ProfileResolution? profile = null;
        PolicyException? policy = null;
        try { profile = await session.ResolveAsync(cancellationToken).ConfigureAwait(false); }
        catch (PolicyException error) { policy = error; }
        if (policy is not null)
        {
            yield return new ToolFailedEvent(new(profileCall, "resolve_material", policy.Code, policy.Message));
            yield return new RunFailedEvent(new(policy.Message));
            yield break;
        }
        yield return new ProfileResolvedEvent(profile!);
        yield return new ToolCompletedEvent(new(profileCall, "resolve_material", "Reference FFF/PLA: фиксированные параметры 0,2 мм, 30%, 210/60°C."));
        var sliceCall = Guid.NewGuid();
        yield return new ToolStartedEvent(new(sliceCall, "slice_engine"));
        var channel = Channel.CreateBounded<ReferenceSliceProgress>(16);
        SliceArtifact? artifact = null;
        Exception? failure = null;
        var elapsed = Stopwatch.StartNew();
        var execution = Execute();
        async Task Execute()
        {
            try
            {
                artifact = await session.SliceAsync(new ProgressSink(channel.Writer), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) { failure = error; }
            finally { channel.Writer.TryComplete(); }
        }
        try
        {
            await foreach (var progress in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                yield return new ToolProgressEvent(new(sliceCall, "slice_engine", progress.Progress, progress.Message));
        }
        finally { await execution.ConfigureAwait(false); }
        elapsed.Stop();
        cancellationToken.ThrowIfCancellationRequested();
        if (failure is not null || artifact is null)
        {
            // Never expose raw exception/CLI output or native paths to renderer.
            var code = failure is PolicyException error && error.Code == "PROCESS_TIMEOUT" ? "SLICE_TIMEOUT" : "SLICE_REJECTED";
            yield return new ToolFailedEvent(new(sliceCall, "slice_engine", code, "CLI не создал проверенный артефакт. Проверьте комплект и повторите запуск."));
            yield return new RunFailedEvent(new("Подготовка G-кода не завершена. Экспорт недоступен."));
            yield break;
        }
        yield return new ToolCompletedEvent(new(sliceCall, "slice_engine", "PrusaSlicer завершён; G-код проверен и сохранён в RAM."));
        yield return new SliceCreatedEvent(new(artifact, request.Revision, request.PrinterId, request.MaterialId, profile!.ProfileId,
            profile.LayerHeightMm, profile.InfillPercent, profile.NozzleTemperatureC, profile.BedTemperatureC,
            "Настоящий G-код создан PrusaSlicer 2.9.6 по фиксированному reference FFF-профилю. Это стендовый артефакт для учебной детали, не оптимизация требований и не разрешение физической печати.", elapsed.Elapsed.TotalMilliseconds));
        yield return new RunCompletedEvent(new());
    }

    private sealed class ProgressSink(ChannelWriter<ReferenceSliceProgress> writer) : IProgress<ReferenceSliceProgress>
    {
        public void Report(ReferenceSliceProgress value)
        {
            if (!writer.TryWrite(value)) throw new PolicyException("PIPELINE_CONTRACT", "Переполнен буфер progress.");
        }
    }
}
