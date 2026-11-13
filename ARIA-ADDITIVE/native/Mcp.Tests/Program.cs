using System.Text;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;
using Aria.Additive.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

var passed = 0; var failed = 0;
async Task Test(string name, Func<Task> action) {
    try { await action().WaitAsync(TimeSpan.FromSeconds(12)); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception error) { failed++; Console.WriteLine($"FAIL {name}: {error.GetType().Name} {error.Message}"); }
}
static void Check(bool value) { if (!value) throw new InvalidOperationException("MCP assertion failed"); }
static async Task Rejected(Func<Task> action) {
    try { await action(); throw new InvalidOperationException("Expected rejection"); }
    catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException or McpException or PolicyException) { }
}
static RunRequest Request(bool units = true) => new(Guid.NewGuid(), Guid.NewGuid(), 3, "public test requirement", "reference-pla", "reference-fff", units);
static Dictionary<string, object?> Args(RunRequest request) => new() { ["runId"] = request.RunId, ["modelId"] = request.ModelId, ["revision"] = request.Revision };

await Test("bounded stream preserves fragmented UTF8 JSON frames", async () => {
    using var stream = new BoundedMcpStream();
    var frame = Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"method\":\"ping\",\"params\":{\"text\":\"деталь\"}}\n");
    foreach (var part in frame.Chunk(3)) await stream.WriteAsync(part);
    var output = new byte[frame.Length]; var offset = 0;
    while (offset < output.Length) offset += await stream.ReadAsync(output.AsMemory(offset, Math.Min(7, output.Length - offset)));
    Check(frame.SequenceEqual(output) && stream.Messages == 1 && stream.Bytes == frame.Length);
});
await Test("bounded stream rejects malformed batch duplicate nested and invalid UTF8 before SDK allocation", async () => {
    foreach (var frame in new[] { "[]\n", "{bad}\n", "{\"id\":1,\"id\":2}\n", "{\"params\":{\"modelId\":1,\"modelId\":2}}\n" }) {
        using var stream = new BoundedMcpStream(); await Rejected(async () => await stream.WriteAsync(Encoding.UTF8.GetBytes(frame)));
    }
    using var utf8 = new BoundedMcpStream();
    await Rejected(async () => await utf8.WriteAsync(new byte[] { (byte)'{', 0xff, (byte)'}', (byte)'\n' }));
});
await Test("bounded stream denies oversized unterminated input", async () => {
    using var stream = new BoundedMcpStream();
    await Rejected(async () => await stream.WriteAsync(new byte[BoundedMcpStream.MaximumMessageBytes + 1]));
});
await Test("bounded stream enforces session bytes and message count", async () => {
    using var count = new BoundedMcpStream(); var ping = "{\"method\":\"ping\"}\n"u8.ToArray();
    for (var index = 0; index < BoundedMcpStream.MaximumMessages; index++) { await count.WriteAsync(ping); var read = new byte[ping.Length]; Check(await count.ReadAsync(read) == read.Length); }
    await Rejected(async () => await count.WriteAsync(ping));
    using var total = new BoundedMcpStream(); var frame = Encoding.UTF8.GetBytes("{\"text\":\"" + new string('x', 62000) + "\"}\n");
    for (var index = 0; index < 8; index++) { await total.WriteAsync(frame); var read = new byte[frame.Length]; Check(await total.ReadAsync(read) == frame.Length); }
    await Rejected(async () => await total.WriteAsync(frame));
});
await Test("backpressure waits and cancellation releases a full bounded stream", async () => {
    using var stream = new BoundedMcpStream(); var frame = "{\"method\":\"ping\"}\n"u8.ToArray();
    for (var index = 0; index < 8; index++) await stream.WriteAsync(frame);
    using var cancellation = new CancellationTokenSource();
    var blocked = stream.WriteAsync(frame, cancellation.Token).AsTask(); Check(!blocked.IsCompleted);
    cancellation.Cancel(); await Rejected(() => blocked);
});
await Test("closing a partial-frame read and full-queue write wakes pending operations", async () => {
    using var input = new BoundedMcpStream(); await input.WriteAsync("{\"method\":\"ping\"}"u8.ToArray());
    var read = input.ReadAsync(new byte[20]).AsTask(); Check(!read.IsCompleted); input.Dispose(); await Rejected(() => read);
    using var output = new BoundedMcpStream(); var frame = "{\"method\":\"ping\"}\n"u8.ToArray();
    for (var index = 0; index < 8; index++) await output.WriteAsync(frame);
    var write = output.WriteAsync(frame).AsTask(); Check(!write.IsCompleted); output.Dispose(); await Rejected(() => write);
});
await Test("official SDK negotiates pinned protocol and discovers exactly three tools", async () => {
    var request = Request(); var factory = new ReferenceMcpSessions(_ => new FakeTools(request));
    await using (var session = (ReferenceMcpSession)await factory.CreateAsync(request, default)) {
        Check(session.NegotiatedProtocolVersion == ReferenceMcpSessions.ProtocolVersion);
        var descriptors = ReferenceMcpSession.DescribeTools(); Check(descriptors.Count == 3);
        Check(descriptors.All(tool => tool.InputSchema.GetProperty("additionalProperties").ValueKind == JsonValueKind.False));
        await Rejected(async () => await session.CallAsync("process.start", Args(request), null, default));
    }
    var stats = factory.Snapshot(); Check(stats.Initialized == 1 && stats.Discoveries == 1 && stats.ActiveSessions == 0 && stats.SuccessfulTools == 0);
});
await Test("MCP denies foreign model run revision extra path flags and wrong types without invoking authority", async () => {
    var request = Request(); var fake = new FakeTools(request); var factory = new ReferenceMcpSessions(_ => fake);
    await using var session = (ReferenceMcpSession)await factory.CreateAsync(request, default);
    foreach (var pair in new (string, object?)[] { ("modelId", Guid.NewGuid()), ("runId", Guid.NewGuid()), ("revision", 2), ("revision", "3"), ("revision", 3.1), ("modelId", null), ("path", "C:/secret.stl"), ("flags", "--load bad"), ("unitsConfirmed", true) }) {
        var args = Args(request); args[pair.Item1] = pair.Item2;
        var result = await session.CallAsync("analyze_geometry", args, null, default); Check(result.IsError == true);
    }
    Check(fake.Analyses == 0);
    Check((await session.AnalyzeAsync(default)).ModelId == request.ModelId && fake.Analyses == 1);
});
await Test("MCP progress arrives before tool completion and results retain bound IDs", async () => {
    var request = Request(); var fake = new FakeTools(request) { ProgressAck = new(TaskCreationOptions.RunContinuationsAsynchronously) }; var factory = new ReferenceMcpSessions(_ => fake);
    await using (var session = await factory.CreateAsync(request, default)) {
        await session.AnalyzeAsync(default); await session.ResolveAsync(default);
        var progress = new List<double>();
        var artifact = await session.SliceAsync(new Sink<ReferenceSliceProgress>(value => { Check(!fake.SliceCompleted); progress.Add(value.Progress); if (value.Progress == 45) fake.ProgressAck?.TrySetResult(); }), default);
        Check(artifact.RunId == request.RunId && artifact.ModelId == request.ModelId && progress.SequenceEqual(new[] { 5d, 45d }));
    }
    Check(factory.Snapshot().SuccessfulTools == 3 && factory.Snapshot().ProgressNotifications == 2 && fake.Disposed);
});
await Test("MCP cancellation reaches authority and disposal waits for its cleanup", async () => {
    var request = Request(); var fake = new FakeTools(request) { BlockSlice = true }; var factory = new ReferenceMcpSessions(_ => fake);
    var session = await factory.CreateAsync(request, default);
    await session.AnalyzeAsync(default); await session.ResolveAsync(default);
    using var cancel = new CancellationTokenSource();
    var pending = session.SliceAsync(new Sink<ReferenceSliceProgress>(_ => { }), cancel.Token);
    await fake.SliceStarted.Task.WaitAsync(TimeSpan.FromSeconds(3)); cancel.Cancel();
    await Rejected(() => pending);
    try { await fake.SliceCancelled.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
    catch (TimeoutException) { Console.WriteLine("CANCEL DIAGNOSTIC " + JsonSerializer.Serialize(factory.Snapshot())); await session.DisposeAsync(); throw; }
    Check(factory.Snapshot().CancellationNotifications > 0);
    await session.DisposeAsync();
    Check(fake.Cancelled && fake.Disposed && !fake.SliceCompleted && factory.Snapshot().ActiveSessions == 0);
});
await Test("host run cancellation ends MCP operation without a successful late result", async () => {
    using var cancel = new CancellationTokenSource(); var request = Request();
    var fake = new FakeTools(request) { BlockSlice = true }; var factory = new ReferenceMcpSessions(_ => fake);
    var session = await factory.CreateAsync(request, cancel.Token);
    await session.AnalyzeAsync(default); await session.ResolveAsync(default);
    var pending = session.SliceAsync(new Sink<ReferenceSliceProgress>(_ => { }), default);
    await fake.SliceStarted.Task.WaitAsync(TimeSpan.FromSeconds(3)); cancel.Cancel();
    await Rejected(() => pending); await session.DisposeAsync();
    Check(fake.Cancelled && factory.Snapshot().SuccessfulTools == 2);
});
await Test("tool exceptions do not expose native paths or raw diagnostics", async () => {
    var request = Request(); var factory = new ReferenceMcpSessions(_ => new FakeTools(request) { Fail = true });
    await using var session = (ReferenceMcpSession)await factory.CreateAsync(request, default);
    var result = await session.CallAsync("analyze_geometry", Args(request), null, default);
    var json = JsonSerializer.Serialize(result);
    Check(result.IsError == true && !json.Contains("private-path") && !json.Contains("STACK_SECRET"));
});
await Test("concurrent disposal shares completion and refuses to finish before an uncooperative tool exits", async () => {
    var request = Request(); var fake = new FakeTools(request) { IgnoreCancellation = true }; var factory = new ReferenceMcpSessions(_ => fake);
    var session = await factory.CreateAsync(request, default);
    await session.AnalyzeAsync(default); await session.ResolveAsync(default);
    using var cancel = new CancellationTokenSource();
    var pending = session.SliceAsync(new Sink<ReferenceSliceProgress>(_ => { }), cancel.Token);
    await fake.SliceStarted.Task.WaitAsync(TimeSpan.FromSeconds(3)); cancel.Cancel(); await Rejected(() => pending);
    var first = session.DisposeAsync().AsTask(); var second = session.DisposeAsync().AsTask();
    if (!ReferenceEquals(first, second)) throw new InvalidOperationException("Concurrent disposal returned different tasks.");
    if (first.IsCompleted || fake.Disposed || factory.Snapshot().ActiveSessions != 1)
        throw new InvalidOperationException("Disposal released authority before the blocked tool exited.");
    fake.Release.TrySetResult(); await Task.WhenAll(first, second);
    Check(fake.Disposed && factory.Snapshot().ActiveSessions == 0);
    if (factory.Snapshot().SuccessfulTools != 2)
        throw new InvalidOperationException("Shutdown published late tool success: " + factory.Snapshot().SuccessfulTools);
});
await Test("real policy denies tool reorder replay and client unit override", async () => {
    using var models = new SessionModels();
    var workspace = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
    var imported = await models.ImportAsync("flange.stl", await File.ReadAllBytesAsync(Path.Combine(workspace, "public/demo/flange.stl")));
    var request = Request(false) with { ModelId = imported.ModelId }; var engineCalls = 0;
    var factory = new ReferenceMcpSessions(run => new ReferenceToolSession(models, new ReferenceProfileCatalog(),
        (input, progress, token) => { engineCalls++; throw new InvalidOperationException(); }, "host-only-profile", run));
    await using var session = (ReferenceMcpSession)await factory.CreateAsync(request, default);
    var early = await session.CallAsync("slice_engine", Args(request), null, default); Check(early.IsError == true);
    Check((await session.AnalyzeAsync(default)).Sha256 == ReferenceSliceEngine.ModelSha256);
    var replay = await session.CallAsync("analyze_geometry", Args(request), null, default); Check(replay.IsError == true);
    await Rejected(async () => await session.ResolveAsync(default));
    Check(engineCalls == 0);
});
await Test("real policy revalidates owned geometry and uses only the host profile path", async () => {
    using var models = new SessionModels(); var workspace = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
    var imported = await models.ImportAsync("flange.stl", await File.ReadAllBytesAsync(Path.Combine(workspace, "public/demo/flange.stl")));
    var request = Request() with { ModelId = imported.ModelId }; SliceRequest? actual = null;
    var factory = new ReferenceMcpSessions(run => new ReferenceToolSession(models, new ReferenceProfileCatalog(),
        (input, progress, token) => { actual = input; return Task.FromResult(new SliceArtifact(Guid.NewGuid(), input.Model.ModelId, input.RunId,
            new string('a', 64), 123, "2.9.6", input.Profile.Sha256, input.Model.Sha256, "reference-only")); }, "host-only-profile", run));
    await using var session = await factory.CreateAsync(request, default);
    await session.AnalyzeAsync(default); await session.ResolveAsync(default);
    await session.SliceAsync(new Sink<ReferenceSliceProgress>(_ => { }), default);
    Check(actual?.Profile.InternalPath == "host-only-profile" && actual.Model.ModelId == imported.ModelId && actual.Model.Sha256 == ReferenceSliceEngine.ModelSha256);
});

Console.WriteLine($"MCP checks: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

sealed class Sink<T>(Action<T> report) : IProgress<T> { public void Report(T value) => report(value); }
sealed class FakeTools(RunRequest request) : IReferenceToolSession
{
    public int Analyses; public bool Disposed; public bool Fail; public bool BlockSlice; public bool Cancelled; public bool SliceCompleted; public bool IgnoreCancellation;
    public TaskCompletionSource? ProgressAck;
    public TaskCompletionSource SliceStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource SliceCancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<GeometryReport> AnalyzeAsync(CancellationToken token) {
        Analyses++; if (Fail) throw new IOException("C:/private-path/STACK_SECRET");
        return Task.FromResult(new GeometryReport(request.ModelId, ReferenceSliceEngine.ModelSha256, 1728, [72,72,30], null, null, [], "binary", "assumed-mm", new(0,0,0,true)));
    }
    public Task<ProfileResolution> ResolveAsync(CancellationToken token) => Task.FromResult(new ProfileResolution(request.ModelId,
        ReferenceSliceEngine.ModelSha256,"reference-fff","1.0.0",ReferenceSliceEngine.ProfileSha256,"1.0.0",request.PrinterId,request.MaterialId,true,"test",true,[220,220,250],.2,30,210,60,[]));
    public async Task<SliceArtifact> SliceAsync(IProgress<ReferenceSliceProgress> progress, CancellationToken token) {
        progress.Report(new(5,"Validating")); SliceStarted.TrySetResult();
        if (IgnoreCancellation) {
            await Release.Task; SliceCompleted = true;
            return new(Guid.NewGuid(),request.ModelId,request.RunId,new string('a',64),123,"2.9.6",ReferenceSliceEngine.ProfileSha256,ReferenceSliceEngine.ModelSha256,"reference-only");
        }
        try { await Task.Delay(BlockSlice ? 30000 : 120, token); }
        catch (OperationCanceledException) { await Task.Delay(30); Cancelled = true; SliceCancelled.TrySetResult(); throw; }
        progress.Report(new(45,"Slicing")); if (ProgressAck is not null) await ProgressAck.Task.WaitAsync(token);
        SliceCompleted = true;
        return new(Guid.NewGuid(),request.ModelId,request.RunId,new string('a',64),123,"2.9.6",ReferenceSliceEngine.ProfileSha256,ReferenceSliceEngine.ModelSha256,"reference-only");
    }
    public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
}
