using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class ReferenceWorkflowChecks
{
    private static void Check(bool value) { if (!value) throw new InvalidOperationException("Reference workflow assertion failed"); }
    private static void Reject(string code, Action action)
    {
        try { action(); throw new InvalidOperationException("Expected rejection"); }
        catch (PolicyException error) { Check(error.Code == code); }
    }
    private static async Task RejectAsync(string code, Func<Task> action)
    {
        try { await action(); throw new InvalidOperationException("Expected rejection"); }
        catch (PolicyException error) { Check(error.Code == code); }
    }
    private static async Task<List<McpEvent>> Collect(IAsyncEnumerable<McpEvent> stream)
    {
        var result = new List<McpEvent>();
        await foreach (var item in stream) result.Add(item);
        return result;
    }
    private static ExportArtifactRequest Export(ReferenceSliceResult result) => new(result.Artifact.ArtifactId,
        result.Artifact.RunId, result.Artifact.ModelId, result.Revision);

    public static async Task RunAsync(Func<string, Func<Task>, Task> test, string workspace)
    {
        await test("reference mode is denied when runtime is absent without substituting demo", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = new RunCoordinator(fixture.Models);
            Reject("REFERENCE_UNAVAILABLE", () => runs.Start(fixture.Request, "reference", default));
        });
        await test("reference profile binds synthetic model units and fixed full-profile identity", async () => {
            using var fixture = await Fixture.Create(workspace);
            var profile = await fixture.Catalog.ResolveAsync(fixture.Request, fixture.Model.Geometry, default);
            Check(profile.ProfileSha256 == ReferenceSliceEngine.ProfileSha256 && profile.LayerHeightMm == .2 && profile.NozzleTemperatureC == 210);
            await RejectAsync("UNITS_UNCONFIRMED", () => fixture.Catalog.ResolveAsync(fixture.Request with { UnitsConfirmed = false }, fixture.Model.Geometry, default));
            await RejectAsync("PROFILE_REJECTED", () => fixture.Catalog.ResolveAsync(fixture.Request with { MaterialId = "demo-petg" }, fixture.Model.Geometry, default));
            await RejectAsync("REFERENCE_MODEL_ONLY", () => fixture.Catalog.ResolveAsync(fixture.Request, fixture.Model.Geometry with { Sha256 = new string('0', 64) }, default));
            var snapshot = fixture.Catalog.GetSnapshot(); snapshot.Printers[0].BuildVolumeMm[0] = 1;
            Check(fixture.Catalog.GetSnapshot().Printers[0].BuildVolumeMm[0] == 220);
        });
        await test("reference coordinator requires owned artifact metadata and one terminal with contiguous sequence", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = fixture.Coordinator();
            var events = await Collect(runs.Start(fixture.Request, "reference", default));
            Check(events.Last() is RunCompletedEvent && events.Count(item => item is RunCompletedEvent or RunFailedEvent or RunCancelledEvent) == 1);
            Check(events.OfType<SliceCreatedEvent>().Count() == 1 && !events.Any(item => item is ArtifactCreatedEvent));
            Check(events.Select(item => item.Sequence).SequenceEqual(Enumerable.Range(1, events.Count)));
            var result = events.OfType<SliceCreatedEvent>().Single().Payload;
            var copy = runs.CopyForExport(Export(result));
            Check(copy.Metadata == result.Artifact && copy.Metadata.Sha256 == Convert.ToHexStringLower(SHA256.HashData(copy.Bytes)));
            CryptographicOperations.ZeroMemory(copy.Bytes);
        });
        foreach (var behavior in new[] { "forged", "missing", "demo", "failed" })
        await test("reference coordinator rejects or revokes invalid artifact: " + behavior, async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = fixture.Coordinator(behavior);
            var events = await Collect(runs.Start(fixture.Request, "reference", default));
            Check(events.Last() is RunFailedEvent && !events.Any(item => item is RunCompletedEvent));
            if (fixture.Pipeline!.Last is { } last)
            {
                Reject("ARTIFACT_NOT_EXPORTABLE", () => runs.CopyForExport(Export(last)));
                Reject("ARTIFACT_NOT_OWNED", () => fixture.Artifacts.CopyContent(last.Artifact.ArtifactId));
            }
        });
        await test("demo mode refuses the real slice event even with otherwise valid pipeline output", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = new RunCoordinator(fixture.Models, new FixturePipeline(fixture.Models, fixture.Catalog, fixture.Artifacts, "normal"), fixture.Catalog);
            var events = await Collect(runs.Start(fixture.Request, "success", default));
            Check(events.Last() is RunFailedEvent && !events.Any(item => item is SliceCreatedEvent));
        });
        await test("reference cancellation after candidate publication removes bytes and export authority", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = fixture.Coordinator("wait");
            var stream = runs.Start(fixture.Request, "reference", default);
            var events = new List<McpEvent>();
            await foreach (var item in stream)
            {
                events.Add(item);
                if (item is SliceCreatedEvent sliced)
                {
                    Reject("ARTIFACT_NOT_EXPORTABLE", () => runs.CopyForExport(Export(sliced.Payload)));
                    Check(runs.Cancel(fixture.Request.RunId));
                }
            }
            Check(events.Last() is RunCancelledEvent);
            Reject("ARTIFACT_NOT_OWNED", () => fixture.Artifacts.CopyContent(fixture.Pipeline!.Last!.Artifact.ArtifactId));
        });
        await test("server invalidation revokes export and rejects older run revisions", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = fixture.Coordinator();
            var result = (await Collect(runs.Start(fixture.Request, "reference", default))).OfType<SliceCreatedEvent>().Single().Payload;
            foreach (var bad in new[] { Export(result) with { ArtifactId = Guid.NewGuid() }, Export(result) with { RunId = Guid.NewGuid() },
                Export(result) with { ModelId = Guid.NewGuid() }, Export(result) with { Revision = 2 } })
                Reject("ARTIFACT_NOT_EXPORTABLE", () => runs.CopyForExport(bad));
            var snapshot = runs.CopyForExport(Export(result));
            CryptographicOperations.ZeroMemory(snapshot.Bytes);
            Check(runs.Invalidate(2) == 2 && runs.Invalidate(1) == 2);
            var committed = false;
            Reject("ARTIFACT_NOT_EXPORTABLE", () => runs.CommitExport(Export(result), () => committed = true));
            Check(!committed);
            Reject("ARTIFACT_NOT_OWNED", () => fixture.Artifacts.CopyContent(result.Artifact.ArtifactId));
            Reject("STALE_REVISION", () => runs.Start(fixture.Request with { RunId = Guid.NewGuid() }, "reference", default));
        });
        await test("explicit late cancellation revokes a completed export without normal stream completion revoking it", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = fixture.Coordinator();
            var result = (await Collect(runs.Start(fixture.Request, "reference", default))).OfType<SliceCreatedEvent>().Single().Payload;
            Check(runs.Cancel(fixture.Request.RunId));
            Reject("ARTIFACT_NOT_EXPORTABLE", () => runs.CopyForExport(Export(result)));
        });
        await test("export writes authoritative bytes atomically and preserves destination on cancellation", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = fixture.Coordinator();
            var result = (await Collect(runs.Start(fixture.Request, "reference", default))).OfType<SliceCreatedEvent>().Single().Payload;
            var folder = Path.Combine(workspace, ".desktop-runtime", "export-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "result.gcode");
            var exporter = new ReferenceArtifactExporter(runs);
            var receipt = await exporter.SaveAsync(Export(result), path, default);
            Check(receipt == result.Artifact && Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(path))) == receipt.Sha256);
            await File.WriteAllTextAsync(path, "preserve-existing-file");
            using var stop = new CancellationTokenSource(); stop.Cancel();
            try { await exporter.SaveAsync(Export(result), path, stop.Token); throw new InvalidOperationException("Expected cancellation"); }
            catch (OperationCanceledException) { }
            Check(await File.ReadAllTextAsync(path) == "preserve-existing-file");
            Check(!Directory.EnumerateFiles(folder, ".aria-export-*").Any());
            foreach (var bad in new[] { @"\\server\share\result.gcode", path + ":stream", Path.Combine(folder, "result.exe") })
                await RejectAsync("PATH_DENIED", () => exporter.SaveAsync(Export(result), bad, default));
        });
        await test("new run revokes the preceding reference artifact", async () => {
            using var fixture = await Fixture.Create(workspace);
            await using var runs = fixture.Coordinator();
            var old = (await Collect(runs.Start(fixture.Request, "reference", default))).OfType<SliceCreatedEvent>().Single().Payload;
            var next = await Collect(runs.Start(fixture.Request with { RunId = Guid.NewGuid(), Revision = 2 }, "reference", default));
            Check(next.Last() is RunCompletedEvent);
            Reject("ARTIFACT_NOT_EXPORTABLE", () => runs.CopyForExport(Export(old)));
            Reject("ARTIFACT_NOT_OWNED", () => fixture.Artifacts.CopyContent(old.Artifact.ArtifactId));
        });
    }

    private sealed class Fixture : IDisposable
    {
        public SessionModels Models { get; } = new();
        public ReferenceArtifactStore Artifacts { get; } = new();
        public ReferenceProfileCatalog Catalog { get; } = new();
        public ImportedModel Model { get; private set; } = null!;
        public RunRequest Request { get; private set; } = null!;
        public FixturePipeline? Pipeline { get; private set; }
        public static async Task<Fixture> Create(string workspace)
        {
            var fixture = new Fixture();
            fixture.Model = await fixture.Models.ImportAsync("flange.stl", await File.ReadAllBytesAsync(Path.Combine(workspace, "public", "demo", "flange.stl")));
            fixture.Request = new(Guid.NewGuid(), fixture.Model.ModelId, 1, "Reference smoke", "reference-pla", "reference-fff", true);
            return fixture;
        }
        public RunCoordinator Coordinator(string behavior = "normal")
        {
            Pipeline = new(Models, Catalog, Artifacts, behavior);
            return new(Models, reference: new(Catalog, Pipeline, Artifacts));
        }
        public void Dispose() { Models.Dispose(); Artifacts.Dispose(); }
    }

    // Explicit synthetic component fixture. Real CLI is tested by the packaged desktop smoke.
    private sealed class FixturePipeline(SessionModels models, IProfileCatalog catalog, ReferenceArtifactStore artifacts, string behavior) : IRunPipeline
    {
        public ReferenceSliceResult? Last { get; private set; }
        public async IAsyncEnumerable<McpEvent> ExecuteAsync(RunRequest request, string scenario,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var geometry = models.GetGeometry(request.ModelId);
            var call = Guid.NewGuid();
            yield return new ToolStartedEvent(new(call, "analyze_geometry"));
            yield return new GeometryAnalyzedEvent(geometry);
            yield return new ToolCompletedEvent(new(call, "analyze_geometry", "Fixture geometry"));
            call = Guid.NewGuid();
            yield return new ToolStartedEvent(new(call, "resolve_material"));
            var profile = await catalog.ResolveAsync(request, geometry, cancellationToken);
            yield return new ProfileResolvedEvent(profile);
            yield return new ToolCompletedEvent(new(call, "resolve_material", "Fixture profile"));
            call = Guid.NewGuid();
            yield return new ToolStartedEvent(new(call, "slice_engine"));
            yield return new ToolCompletedEvent(new(call, "slice_engine", "Fixture output, no CLI"));
            var bytes = ReferenceSlicingChecks.Gcode();
            var metadata = artifacts.Add(request.RunId, request.ModelId, geometry.Sha256, bytes);
            CryptographicOperations.ZeroMemory(bytes);
            Last = new(metadata, request.Revision, request.PrinterId, request.MaterialId, profile.ProfileId, .2, 30, 210, 60, "Component fixture; not real slicing", 10);
            if (behavior == "forged") Last = Last with { Artifact = metadata with { Sha256 = new string('0', 64) } };
            if (behavior == "missing") artifacts.Clear();
            if (behavior == "demo") yield return new ArtifactCreatedEvent(new(Guid.NewGuid(), request.ModelId, request.Revision,
                request.MaterialId, request.PrinterId, true, .2, 30, 210, 60, "Demo", profile.ProfileId, profile.ProfileSha256));
            else yield return new SliceCreatedEvent(Last);
            if (behavior == "wait") await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            if (behavior == "failed") yield return new RunFailedEvent(new("Fixture failure"));
            else yield return new RunCompletedEvent(new());
        }
    }
}
