using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

if (args.Length > 0)
{
    if (args[0] == "--echo") Console.Write(JsonSerializer.Serialize(args.Skip(1).ToArray()));
    else if (args[0] == "--sleep") await Task.Delay(TimeSpan.FromSeconds(60));
    else if (args[0] == "--flood") { while (true) { Console.Write(new string('x', 4096)); Console.Out.Flush(); } }
    else if (args[0] == "--spawn-child")
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Aria.Additive.Core.Tests.exe")) { UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("--sleep");
        using var child = Process.Start(info)!;
        var temporary = Path.Combine(Environment.CurrentDirectory, "child.pid.tmp");
        await File.WriteAllTextAsync(temporary, child.Id.ToString());
        File.Move(temporary, Path.Combine(Environment.CurrentDirectory, "child.pid"), overwrite: true);
        await child.WaitForExitAsync();
    }
    return 0;
}

var failed = 0;
var passed = 0;
async Task Test(string name, Func<Task> test)
{
    try { await test(); passed++; Console.WriteLine($"PASS {name}"); }
    catch (Exception error) { failed++; Console.WriteLine($"FAIL {name}: {error.GetType().Name} {error.Message}"); }
}
static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
static void Reject(string code, Action action)
{
    try { action(); throw new InvalidOperationException("Expected rejection"); }
    catch (PolicyException error) { Check(error.Code == code, $"Expected {code}, got {error.Code}"); }
}
static async Task RejectAsync(string code, Func<Task> action)
{
    try { await action(); throw new InvalidOperationException("Expected rejection"); }
    catch (PolicyException error) { Check(error.Code == code, $"Expected {code}, got {error.Code}"); }
}
string Packet(string command = "session.info", object? payload = null) => JsonSerializer.Serialize(new { version = 1,
    requestId = Guid.NewGuid(), command, payload = payload ?? new { } }, BridgeProtocol.Json);

await Test("bridge rejects foreign origin, port and credentials", () => {
    foreach (var origin in new[] { "https://evil.invalid/", "http://aria-additive.invalid/", "https://aria-additive.invalid.evil/", "https://aria-additive.invalid:444/", "https://user@aria-additive.invalid/" })
        Reject("ORIGIN_DENIED", () => BridgeProtocol.Parse(origin, Packet()));
    Check(BridgeProtocol.IsTrustedSource(BridgeProtocol.Origin + "/index.html"));
    return Task.CompletedTask;
});
await Test("bridge rejects arbitrary command and unknown fields", () => {
    Reject("COMMAND_DENIED", () => BridgeProtocol.Parse(BridgeProtocol.Origin, Packet("process.start")));
    Reject("INVALID_MESSAGE", () => BridgeProtocol.Parse(BridgeProtocol.Origin, Packet().Replace("\"version\":1", "\"version\":1,\"path\":\"C:\\\\secret\"")));
    return Task.CompletedTask;
});
await Test("bridge rejects duplicate fields and missing constructor members", () => {
    Reject("INVALID_MESSAGE", () => BridgeProtocol.Parse(BridgeProtocol.Origin, Packet().Replace("\"version\":1", "\"version\":1,\"version\":1")));
    Reject("INVALID_MESSAGE", () => BridgeProtocol.Parse(BridgeProtocol.Origin, "{}"));
    var request = BridgeProtocol.Parse(BridgeProtocol.Origin, Packet("run.start", new { scenario = "success" }));
    Reject("INVALID_PAYLOAD", () => BridgeProtocol.Payload<RunCommand>(request));
    return Task.CompletedTask;
});
await Test("bridge enforces byte budget and empty payload", () => {
    Reject("PAYLOAD_LIMIT", () => BridgeProtocol.Parse(BridgeProtocol.Origin, new string('a', BridgeProtocol.MaximumMessageBytes + 1)));
    Reject("INVALID_PAYLOAD", () => BridgeProtocol.RequireEmptyPayload(BridgeProtocol.Parse(BridgeProtocol.Origin, Packet(payload: new { path = "any" }))));
    return Task.CompletedTask;
});
await Test("artifact bridge accepts IDs and revision but rejects renderer paths or bytes", () => {
    var valid = new ExportArtifactRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1);
    var packet = BridgeProtocol.Parse(BridgeProtocol.Origin, Packet("artifact.save", valid));
    Check(BridgeProtocol.Payload<ExportArtifactRequest>(packet) == valid);
    foreach (var extra in new[] { "\"path\":\"C:\\\\result.gcode\",", "\"gcode\":\"M112\"," })
    {
        var json = JsonSerializer.Serialize(valid, BridgeProtocol.Json);
        using var parsed = JsonDocument.Parse("{" + extra + json[1..]);
        var bad = BridgeProtocol.Parse(BridgeProtocol.Origin, Packet("artifact.save", parsed.RootElement));
        Reject("INVALID_PAYLOAD", () => BridgeProtocol.Payload<ExportArtifactRequest>(bad));
    }
    return Task.CompletedTask;
});
await Test("reference bridge does not expose queue or physical print commands", () => {
    foreach (var command in new[] { "artifact.enqueue", "printer.start", "queue.add", "slice.exec" })
        Reject("COMMAND_DENIED", () => BridgeProtocol.Parse(BridgeProtocol.Origin, Packet(command)));
    return Task.CompletedTask;
});
await StlValidationChecks.RunAsync(Test);
await ProfileCatalogChecks.RunAsync(Test);

await Test("models validate imports, own copied bytes, deduplicate and enforce quota", async () => {
    var models = new SessionModels();
    var source = StlValidationChecks.Tetrahedron();
    var original = source.ToArray();
    var first = await models.ImportAsync("safe.stl", source);
    source[0] ^= 0xff;
    Check(models.CopyContent(first.ModelId).SequenceEqual(original));
    var exposed = models.CopyContent(first.ModelId);
    exposed[0] ^= 0xff;
    Check(models.CopyContent(first.ModelId).SequenceEqual(original));
    Check((await models.ImportAsync("other.stl", original)).ModelId == first.ModelId);
    Check(first.Sha256 == Convert.ToHexStringLower(SHA256.HashData(original)));
    Check(first.Geometry.ModelId == first.ModelId && first.Geometry.Sha256 == first.Sha256);
    for (var i = 0; i < 7; i++) await models.ImportAsync($"{i}.stl", StlValidationChecks.Tetrahedron(11 + i));
    await RejectAsync("MODEL_QUOTA", async () => await models.ImportAsync("last.stl", StlValidationChecks.Tetrahedron(30)));
    await RejectAsync("MODEL_REJECTED", async () => await models.ImportAsync("any.exe", original));
    Reject("MODEL_NOT_OWNED", () => models.CopyContent(Guid.NewGuid()));
    Reject("MODEL_NOT_OWNED", () => models.GetGeometry(Guid.NewGuid()));
    models.Dispose();
    Check(!models.Contains(first.ModelId));
    Reject("MODEL_NOT_OWNED", () => models.CopyContent(first.ModelId));
    Reject("MODEL_NOT_OWNED", () => models.GetGeometry(first.ModelId));
});
RunRequest Request(Guid modelId) => new(Guid.NewGuid(), modelId, 1, "Покажи профиль", "demo-petg", "demo-fdm-01", UnitsConfirmed: true);
GeometryReport Report(Guid modelId) => new(modelId, new string('a', 64), 4, [10, 20, 30], null, null,
    ["Единицы приняты за миллиметры."], "binary", "assumed-mm", new(0, 0, 0, true));
await Test("run denies foreign model and invalid profile", async () => {
    using var models = new SessionModels();
    var model = await models.ImportAsync("a.stl", StlValidationChecks.Tetrahedron());
    await using var coordinator = new RunCoordinator(models);
    Reject("MODEL_NOT_OWNED", () => coordinator.Start(Request(Guid.NewGuid()), "success", default));
    Reject("RUN_REJECTED", () => coordinator.Start(Request(model.ModelId) with { MaterialId = "custom.ini" }, "success", default));
});
await Test("run preserves sequence, successful result and one terminal event", async () => {
    using var models = new SessionModels();
    var model = await models.ImportAsync("a.stl", StlValidationChecks.Tetrahedron());
    await using var coordinator = new RunCoordinator(models);
    var request = Request(model.ModelId);
    var events = new List<McpEvent>();
    await foreach (var item in coordinator.Start(request, "success", default)) events.Add(item);
    Check(events.Select(item => item.Sequence).SequenceEqual(Enumerable.Range(1, events.Count)));
    Check(events.Count(item => item is RunCompletedEvent or RunFailedEvent or RunCancelledEvent) == 1);
    Check(events.OfType<ArtifactCreatedEvent>().Single().Payload.ModelId == model.ModelId);
    var geometry = events.OfType<GeometryAnalyzedEvent>().Single().Payload;
    Check(geometry.ModelId == model.ModelId && geometry.Sha256 == model.Sha256);
    Check(geometry.TriangleCount == 4 && geometry.DimensionsMm.SequenceEqual(new double[] { 10, 20, 30 }));
    var profile = events.OfType<ProfileResolvedEvent>().Single().Payload;
    var artifact = events.OfType<ArtifactCreatedEvent>().Single().Payload;
    Check(profile.ModelId == model.ModelId && profile.ModelSha256 == model.Sha256 && profile.UnitsConfirmed);
    Check(profile.ProfileId == artifact.ProfileId && profile.ProfileSha256 == artifact.ProfileSha256);
    Check(profile.LayerHeightMm == artifact.LayerHeightMm && profile.InfillPercent == artifact.InfillPercent);
    Check(profile.NozzleTemperatureC == artifact.NozzleTemperatureC && profile.BedTemperatureC == artifact.BedTemperatureC);
    Reject("RUN_REPLAY", () => coordinator.Start(request, "success", default));
});
await Test("run handles busy and authenticated cancellation without artifact", async () => {
    using var models = new SessionModels();
    var model = await models.ImportAsync("a.stl", StlValidationChecks.Tetrahedron());
    await using var coordinator = new RunCoordinator(models);
    var request = Request(model.ModelId);
    var events = new List<McpEvent>();
    var stream = coordinator.Start(request, "success", default);
    Reject("RUN_BUSY", () => coordinator.Start(Request(model.ModelId), "success", default));
    Check(!coordinator.Cancel(Guid.NewGuid()));
    await foreach (var item in stream) { events.Add(item); if (item is ToolStartedEvent) Check(coordinator.Cancel(request.RunId)); }
    Check(events.Last() is RunCancelledEvent && !events.Any(item => item is ArtifactCreatedEvent));
});
await Test("run failure never publishes artifact", async () => {
    using var models = new SessionModels();
    var model = await models.ImportAsync("a.stl", StlValidationChecks.Tetrahedron());
    await using var coordinator = new RunCoordinator(models);
    var events = new List<McpEvent>();
    await foreach (var item in coordinator.Start(Request(model.ModelId), "material_error", default)) events.Add(item);
    Check(events.Last() is RunFailedEvent && !events.Any(item => item is ArtifactCreatedEvent));
});
await Test("pipeline cannot report success without artifact or start tools out of order", async () => {
    foreach (var invalid in new McpEvent[] { new RunCompletedEvent(new()), new ToolStartedEvent(new(Guid.NewGuid(), "slice_engine")) })
    {
        using var models = new SessionModels();
        var model = await models.ImportAsync("a.stl", StlValidationChecks.Tetrahedron());
        await using var coordinator = new RunCoordinator(models, new FakePipeline([invalid]));
        var events = new List<McpEvent>();
        await foreach (var item in coordinator.Start(Request(model.ModelId), "success", default)) events.Add(item);
        Check(events.Last() is RunFailedEvent && !events.Any(item => item is RunCompletedEvent));
    }
});
await Test("terminal cancellation survives full backpressure queue without sequence gaps", async () => {
    using var models = new SessionModels();
    var model = await models.ImportAsync("a.stl", StlValidationChecks.Tetrahedron());
    await using var coordinator = new RunCoordinator(models, new FakePipeline(Enumerable.Range(0, 100)
        .Select(_ => (McpEvent)new MessageDeltaEvent(new("x"))).ToArray()));
    var request = Request(model.ModelId);
    var stream = coordinator.Start(request, "success", default);
    await Task.Delay(30);
    Check(coordinator.Cancel(request.RunId));
    var events = new List<McpEvent>();
    await foreach (var item in stream) events.Add(item);
    Check(events.Count == 33 && events.Last() is RunCancelledEvent);
    Check(events.Select(item => item.Sequence).SequenceEqual(Enumerable.Range(1, events.Count)));
});
await Test("pipeline cannot attach artifact belonging to another model", async () => {
    var input = Request(Guid.NewGuid());
    var geometry = Report(input.ModelId);
    var profile = await ProfileCatalogChecks.ResolutionAsync(input, geometry);
    var guard = new PipelineEventGuard(input, geometry.Sha256, profile);
    foreach (var name in new[] { "analyze_geometry", "resolve_material", "slice_engine" })
    {
        var id = Guid.NewGuid();
        guard.Validate(new ToolStartedEvent(new(id, name)));
        if (name == "analyze_geometry") guard.Validate(new GeometryAnalyzedEvent(geometry));
        if (name == "resolve_material") guard.Validate(new ProfileResolvedEvent(profile));
        guard.Validate(new ToolCompletedEvent(new(id, name, "Готово")));
    }
    Reject("PIPELINE_CONTRACT", () => guard.Validate(new ArtifactCreatedEvent(new(Guid.NewGuid(), Guid.NewGuid(), 1,
        "demo-petg", "demo-fdm-01", true, .2, 30, 240, 80, "Учебный профиль", profile.ProfileId, profile.ProfileSha256))));
});

await Test("pipeline rejects backwards progress and reused tool call ids", () => {
    var input = Request(Guid.NewGuid());
    var guard = new PipelineEventGuard(input);
    var call = Guid.NewGuid();
    guard.Validate(new ToolStartedEvent(new(call, "analyze_geometry")));
    guard.Validate(new ToolProgressEvent(new(call, "analyze_geometry", 55, "Проверка")));
    Reject("PIPELINE_CONTRACT", () => guard.Validate(new ToolProgressEvent(new(call, "analyze_geometry", 20, "Проверка"))));
    guard.Validate(new GeometryAnalyzedEvent(Report(input.ModelId)));
    guard.Validate(new ToolCompletedEvent(new(call, "analyze_geometry", "Готово")));
    Reject("PIPELINE_CONTRACT", () => guard.Validate(new ToolStartedEvent(new(call, "resolve_material"))));
    return Task.CompletedTask;
});
await Test("pipeline requires one geometry report inside the analysis tool", () => {
    var input = Request(Guid.NewGuid());
    var missing = new PipelineEventGuard(input);
    var call = Guid.NewGuid();
    missing.Validate(new ToolStartedEvent(new(call, "analyze_geometry")));
    Reject("PIPELINE_CONTRACT", () => missing.Validate(new ToolCompletedEvent(new(call, "analyze_geometry", "Готово"))));
    var outside = new PipelineEventGuard(input);
    Reject("PIPELINE_CONTRACT", () => outside.Validate(new GeometryAnalyzedEvent(Report(input.ModelId))));
    var duplicate = new PipelineEventGuard(input);
    duplicate.Validate(new ToolStartedEvent(new(call, "analyze_geometry")));
    duplicate.Validate(new GeometryAnalyzedEvent(Report(input.ModelId)));
    Reject("PIPELINE_CONTRACT", () => duplicate.Validate(new GeometryAnalyzedEvent(Report(input.ModelId))));
    return Task.CompletedTask;
});
await Test("coordinator rejects geometry hash that differs from its owned model", async () => {
    using var models = new SessionModels();
    var model = await models.ImportAsync("a.stl", StlValidationChecks.Tetrahedron());
    var forged = model.Geometry with { Sha256 = model.Sha256[0] == 'a' ? new string('b', 64) : new string('a', 64) };
    var call = Guid.NewGuid();
    await using var coordinator = new RunCoordinator(models, new FakePipeline([
        new ToolStartedEvent(new(call, "analyze_geometry")), new GeometryAnalyzedEvent(forged),
        new ToolCompletedEvent(new(call, "analyze_geometry", "Готово"))
    ]));
    var events = new List<McpEvent>();
    await foreach (var item in coordinator.Start(Request(model.ModelId), "success", default)) events.Add(item);
    Check(events.Last() is RunFailedEvent);
    Check(!events.Any(item => item is GeometryAnalyzedEvent or ArtifactCreatedEvent or RunCompletedEvent));
    Check(events.Select(item => item.Sequence).SequenceEqual(Enumerable.Range(1, events.Count)));
});

var nativeRoot = new DirectoryInfo(AppContext.BaseDirectory);
while (nativeRoot.Name != "native") nativeRoot = nativeRoot.Parent ?? throw new InvalidOperationException("Native root missing");
var gateRoot = Path.Combine(nativeRoot.FullName, "WorkerGate", "bin", "Release", "net10.0");
var gateExe = Path.Combine(gateRoot, "Aria.Additive.WorkerGate.exe");
var files = Directory.GetFiles(gateRoot).ToDictionary(file => Path.GetFileName(file)!, file => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))));
var gate = new VerifiedProgram(gateExe, files!);
var runner = new ContainedProcessRunner(gate);
var workRoot = Path.Combine(nativeRoot.Parent!.FullName, ".desktop-runtime", "process-tests");
Directory.CreateDirectory(workRoot);
var probe = Path.Combine(AppContext.BaseDirectory, "Aria.Additive.Core.Tests.exe");
var limits = new ProcessLimits(TimeSpan.FromSeconds(10));

await Test("argv preserves spaces, quotes, flags and shell metacharacters", async () => {
    string[] arguments = ["space value", "quote\"value", "literal; marker", "--not-a-flag", "trail\\"];
    var result = await runner.RunAsync(new(probe, ["--echo", .. arguments], workRoot), limits, default);
    Check(result.ExitCode == 0, $"Gate exit: {result.ExitCode}");
    Check(JsonSerializer.Deserialize<string[]>(result.StandardOutput)!.SequenceEqual(arguments));
});
await Test("runner rejects changed managed gate dependency", async () => {
    var altered = new Dictionary<string, string>(files!) { ["Aria.Additive.WorkerGate.dll"] = new string('0', 64) };
    await RejectAsync("HASH_MISMATCH", () => new ContainedProcessRunner(new(gateExe, altered)).RunAsync(new(probe, ["--echo"], workRoot), limits, default));
});
await Test("runner enforces output cap before timeout", async () => {
    var started = Stopwatch.StartNew();
    await RejectAsync("OUTPUT_LIMIT", () => runner.RunAsync(new(probe, ["--flood"], workRoot), limits with { MaximumOutputBytes = 8192 }, default));
    Check(started.Elapsed < TimeSpan.FromSeconds(5));
});
await Test("runner enforces deadline", async () => {
    await RejectAsync("PROCESS_TIMEOUT", () => runner.RunAsync(new(probe, ["--sleep"], workRoot), limits with { Timeout = TimeSpan.FromMilliseconds(600) }, default));
});
await Test("cancellation kills child tree", async () => {
    var pidFile = Path.Combine(workRoot, "child.pid");
    if (File.Exists(pidFile)) File.Delete(pidFile);
    using var cancelled = new CancellationTokenSource();
    var pending = runner.RunAsync(new(probe, ["--spawn-child"], workRoot), limits, cancelled.Token);
    using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(6));
    while (!File.Exists(pidFile)) await Task.Delay(20, wait.Token);
    var pid = int.Parse(await File.ReadAllTextAsync(pidFile));
    cancelled.Cancel();
    try { await pending; throw new InvalidOperationException("Expected cancellation"); }
    catch (OperationCanceledException) { }
    try { using var child = Process.GetProcessById(pid); await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)); Check(child.HasExited, "Descendant survived"); }
    catch (ArgumentException) { }
});
await Test("paths and argv construction reject traversal, UNC and ADS", () => {
    var regular = Path.Combine(workRoot, "model.stl");
    File.WriteAllBytes(regular, [1]);
    Check(ProcessPolicy.RequireRegularFile(workRoot, regular) == regular);
    Reject("PATH_DENIED", () => ProcessPolicy.RequireRegularFile(workRoot, Path.Combine(workRoot, "..", "outside.stl")));
    Reject("PATH_DENIED", () => ProcessPolicy.RequireRegularFile(workRoot, @"\\server\part.stl"));
    Reject("PATH_DENIED", () => ProcessPolicy.RequireRegularFile(workRoot, regular + ":stream"));
    var launch = ProcessPolicy.SlicerCommand(probe, workRoot, regular, Path.Combine(workRoot, "approved.ini"), Path.Combine(workRoot, "result.gcode"));
    Check(launch.Arguments.Length == 6 && launch.Arguments[0] == "--load");
    return Task.CompletedTask;
});
await Test("verified program files stay locked against replacement during execution", async () => {
    var locked = Path.Combine(workRoot, "locked.exe");
    File.WriteAllBytes(locked, [1, 2, 3]);
    var manifest = new Dictionary<string, string> { ["locked.exe"] = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(locked))) };
    using (await ProgramLease.OpenAsync(new(locked, manifest), ["locked.exe"], default))
    {
        try { File.WriteAllBytes(locked, [9]); throw new InvalidOperationException("File replacement was allowed"); }
        catch (IOException) { }
    }
    File.WriteAllBytes(locked, [9]);
});
await ReferenceSlicingChecks.RunAsync(Test, runner, nativeRoot.Parent!.FullName);
await ReferenceWorkflowChecks.RunAsync(Test, nativeRoot.Parent!.FullName);
await EquipmentChecks.RunAsync(Test);
await EquipmentRegistryChecks.RunAsync(Test);
await EquipmentFactChecks.RunAsync(Test);
await EquipmentReviewChecks.RunAsync(Test);
await EquipmentInspectionChecks.RunAsync(Test);
await PrinterApiKeyChecks.RunAsync(Test);
await LocalPrinterProbeChecks.RunAsync(Test);
await AxisPlacementChecks.RunAsync(Test);
await ModelPlacementChecks.RunAsync(Test);
await DiscoveryWorkspaceChecks.RunAsync(Test);
await MdnsChecks.RunAsync(Test);

Console.WriteLine($"Native checks: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

sealed class FakePipeline(McpEvent[] events) : IRunPipeline
{
    public async IAsyncEnumerable<McpEvent> ExecuteAsync(RunRequest request, string scenario,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        foreach (var item in events) { cancellationToken.ThrowIfCancellationRequested(); yield return item; }
    }
}
