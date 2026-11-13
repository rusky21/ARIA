using System.Text.Json;
using System.Text.Json.Serialization;
using Aria.Additive.Contracts;
using Aria.Additive.Core;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Aria.Additive.Mcp;

public sealed record McpDiagnostics(int Sessions, int ActiveSessions, int Initialized, int Discoveries,
    int SuccessfulTools, int ProgressNotifications, int CancellationNotifications);

public sealed class ReferenceMcpSessions(Func<RunRequest, IReferenceToolSession> authority) : IReferenceToolSessionFactory
{
    public const string ProtocolVersion = "2025-11-25";
    private int _sessions, _active, _initialized, _discoveries, _tools, _progress, _cancel;
    public McpDiagnostics Snapshot() => new(Volatile.Read(ref _sessions), Volatile.Read(ref _active),
        Volatile.Read(ref _initialized), Volatile.Read(ref _discoveries), Volatile.Read(ref _tools),
        Volatile.Read(ref _progress), Volatile.Read(ref _cancel));

    public async Task<IReferenceToolSession> CreateAsync(RunRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = authority(request);
        Interlocked.Increment(ref _sessions); Interlocked.Increment(ref _active);
        var session = new ReferenceMcpSession(service, request, cancellationToken, kind => {
            if (kind == McpWireMessage.Initialized) Interlocked.Increment(ref _initialized);
            if (kind == McpWireMessage.Progress) Interlocked.Increment(ref _progress);
            if (kind == McpWireMessage.Cancelled) Interlocked.Increment(ref _cancel);
        }, () => Interlocked.Increment(ref _tools), () => Interlocked.Decrement(ref _active));
        try
        {
            await session.ConnectAsync(cancellationToken).ConfigureAwait(false);
            Interlocked.Increment(ref _discoveries);
            return session;
        }
        catch { await session.DisposeAsync().ConfigureAwait(false); throw; }
    }
}

public sealed class ReferenceMcpSession : IReferenceToolSession
{
    private static readonly string[] Names = ["analyze_geometry", "resolve_material", "slice_engine"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true, MaxDepth = 16
    };
    private readonly IReferenceToolSession _authority;
    private readonly RunRequest _request;
    private readonly CancellationToken _runLifetime;
    private readonly BoundedMcpStream _requests;
    private readonly BoundedMcpStream _responses;
    private readonly CancellationTokenSource _stop = new();
    private readonly Action _toolSucceeded;
    private readonly Action _closed;
    private readonly object _sync = new();
    private TaskCompletionSource _idle = Completed();
    private bool _invoking;
    private bool _closing;
    private McpServer? _server;
    private McpClient? _client;
    private Task? _serverTask;
    private Task? _disposeTask;
    public string? NegotiatedProtocolVersion => _client?.NegotiatedProtocolVersion;

    internal ReferenceMcpSession(IReferenceToolSession authority, RunRequest request, CancellationToken runLifetime,
        Action<McpWireMessage> observe, Action toolSucceeded, Action closed)
    {
        _authority = authority; _request = request; _runLifetime = runLifetime;
        _requests = new(observe); _responses = new(observe);
        _toolSucceeded = toolSucceeded; _closed = closed;
    }

    private static TaskCompletionSource Completed() { var source = new TaskCompletionSource(); source.SetResult(); return source; }

    internal async Task ConnectAsync(CancellationToken cancellationToken)
    {
        _server = McpServer.Create(new StreamServerTransport(_requests, _responses, "aria-reference", NullLoggerFactory.Instance),
            new McpServerOptions {
                ServerInfo = new() { Name = "aria-additive-reference", Version = "0.1.0" },
                ProtocolVersion = ReferenceMcpSessions.ProtocolVersion, InitializationTimeout = TimeSpan.FromSeconds(5), ScopeRequests = false,
                Capabilities = new() { Tools = new() { ListChanged = false } },
                Handlers = new() {
                    ListToolsHandler = (context, token) => {
                        if (context.Params?.Cursor is not null) throw new McpProtocolException("No pagination cursor.", McpErrorCode.InvalidParams);
                        return ValueTask.FromResult(new ListToolsResult { Tools = DescribeTools() });
                    },
                    CallToolHandler = InvokeAsync
                }
            }, NullLoggerFactory.Instance);
        _serverTask = _server.RunAsync(_stop.Token);
        _client = await McpClient.CreateAsync(new StreamClientTransport(_requests, _responses, NullLoggerFactory.Instance),
            new McpClientOptions { ClientInfo = new() { Name = "aria-native-orchestrator", Version = "0.1.0" },
                ProtocolVersion = ReferenceMcpSessions.ProtocolVersion, InitializationTimeout = TimeSpan.FromSeconds(5) },
            NullLoggerFactory.Instance, cancellationToken).ConfigureAwait(false);
        if (_client.NegotiatedProtocolVersion != ReferenceMcpSessions.ProtocolVersion || _client.ServerCapabilities.Tools is null)
            throw new PolicyException("MCP_NEGOTIATION", "Не согласован локальный MCP-протокол.");
        var tools = await _client.ListToolsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!tools.Select(tool => tool.Name).Order().SequenceEqual(Names.Order()))
            throw new PolicyException("MCP_TOOLS", "Не совпал разрешённый набор инструментов.");
    }

    public static List<Tool> DescribeTools() => Names.Select((name, index) => new Tool {
        Name = name,
        Description = index switch {
            0 => "Read the host-owned STL geometry report for this approved run.",
            1 => "Resolve the fixed educational FFF profile using host-confirmed units and owned geometry.",
            _ => "Run the pinned PrusaSlicer only for the built-in synthetic flange. No physical printing or export."
        },
        InputSchema = JsonSerializer.SerializeToElement(new {
            type = "object", additionalProperties = false,
            properties = new {
                runId = new { type = "string", format = "uuid" },
                modelId = new { type = "string", format = "uuid" },
                revision = new { type = "integer", minimum = 1, maximum = int.MaxValue }
            }, required = new[] { "runId", "modelId", "revision" }
        })
    }).ToList();

    private async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> context, CancellationToken cancellationToken)
    {
        var call = context.Params ?? throw new McpProtocolException("Missing tool request.", McpErrorCode.InvalidParams);
        if (!Names.Contains(call.Name, StringComparer.Ordinal)) throw new McpProtocolException("Tool not allowed.", McpErrorCode.InvalidParams);
        if (!ArgumentsMatch(call.Arguments)) return Error("MCP_ARGUMENTS");
        lock (_sync)
        {
            if (_closing) return Error("MCP_CLOSED");
            if (_invoking) return Error("TOOL_BUSY");
            _invoking = true; _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _runLifetime, _stop.Token);
        try
        {
            object result;
            if (call.Name == Names[0]) result = await _authority.AnalyzeAsync(lifetime.Token).ConfigureAwait(false);
            else if (call.Name == Names[1]) result = await _authority.ResolveAsync(lifetime.Token).ConfigureAwait(false);
            else
            {
                var last = -1d;
                result = await _authority.SliceAsync(new InlineProgress<ReferenceSliceProgress>(value => {
                    if (!double.IsFinite(value.Progress) || value.Progress <= last || value.Progress > 100 || value.Message.Length > 240)
                        throw new PolicyException("MCP_PROGRESS", "Неверный progress инструмента.");
                    last = value.Progress;
                    if (call.ProgressToken is { } token)
                        _server!.NotifyProgressAsync(token, new() { Progress = (float)value.Progress, Total = 100, Message = value.Message },
                            cancellationToken: lifetime.Token).GetAwaiter().GetResult();
                }), lifetime.Token).ConfigureAwait(false);
            }
            lifetime.Token.ThrowIfCancellationRequested();
            var data = JsonSerializer.SerializeToElement(result, result.GetType(), Json);
            lock (_sync)
            {
                // CancelAsync dispatches linked callbacks asynchronously. A tool can finish before its
                // linked token observes shutdown; closing must independently forbid late success.
                if (_closing) throw new OperationCanceledException("MCP session is closing.");
                lifetime.Token.ThrowIfCancellationRequested();
                _toolSucceeded();
            }
            return new() { Content = [new TextContentBlock { Text = data.GetRawText() }], StructuredContent = data, IsError = false };
        }
        catch (OperationCanceledException) { throw; }
        catch (PolicyException error) { return Error(error.Code is "MODEL_NOT_OWNED" or "TOOL_ORDER" or "UNITS_UNCONFIRMED" or "PROFILE_REJECTED" or "REFERENCE_MODEL_ONLY" ? error.Code : "MCP_TOOL_REJECTED"); }
        catch { return Error("MCP_TOOL_FAILED"); }
        finally { lock (_sync) { _invoking = false; _idle.TrySetResult(); } }
    }

    private bool ArgumentsMatch(IDictionary<string, JsonElement>? arguments)
    {
        try
        {
            return arguments is { Count: 3 } && arguments.TryGetValue("runId", out var run) && run.TryGetGuid(out var runId) && runId == _request.RunId &&
                arguments.TryGetValue("modelId", out var model) && model.TryGetGuid(out var modelId) && modelId == _request.ModelId &&
                arguments.TryGetValue("revision", out var revision) && revision.TryGetInt32(out var number) && number == _request.Revision;
        }
        catch (InvalidOperationException) { return false; }
    }
    private static CallToolResult Error(string code) => new() { IsError = true,
        Content = [new TextContentBlock { Text = "Операция инструмента отклонена политикой host." }],
        StructuredContent = JsonSerializer.SerializeToElement(new { code }) };

    // Public only to allow a future policy-controlled planner to use this same bounded session.
    public async Task<CallToolResult> CallAsync(string name, IReadOnlyDictionary<string, object?> arguments,
        IProgress<ProgressNotificationValue>? progress, CancellationToken cancellationToken)
    {
        lock (_sync) ObjectDisposedException.ThrowIf(_closing, this);
        if (_client is null) throw new PolicyException("MCP_UNAVAILABLE", "Сеанс MCP не подключён.");
        if (name.Length > 80 || arguments.Count > 8 || arguments.Values.Any(value =>
            value is string text ? text.Length > 128 : value is not (null or Guid or int or double or bool)))
            return Error("MCP_ARGUMENTS");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _runLifetime);
        deadline.CancelAfter(TimeSpan.FromSeconds(name == Names[2] ? 85 : 5));
        deadline.Token.ThrowIfCancellationRequested();
        var id = new RequestId(Guid.NewGuid().ToString("N"));
        var progressToken = new ProgressToken(Guid.NewGuid().ToString("N"));
        await using var subscription = _client.RegisterNotificationHandler(NotificationMethods.ProgressNotification, (notification, token) => {
            var value = notification.Params?.Deserialize<ProgressNotificationParams>(Json);
            if (value is not null && value.ProgressToken == progressToken) progress?.Report(value.Progress);
            return ValueTask.CompletedTask;
        });
        var call = new CallToolRequestParams { Name = name,
            Arguments = arguments.ToDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value, Json)),
            Meta = progress is null ? null : new System.Text.Json.Nodes.JsonObject { ["progressToken"] = progressToken.ToString() } };
        try
        {
            return await _client.SendRequestAsync<CallToolRequestParams, CallToolResult>(RequestMethods.ToolsCall, call,
                Json, id, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            // Await the notification with an independent budget before tearing down the transport.
            // The request ID is explicit, so late/duplicate cancellation cannot target another call.
            using var notifyDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try { await _client.SendNotificationAsync(NotificationMethods.CancelledNotification,
                new CancelledNotificationParams { RequestId = id }, Json, notifyDeadline.Token).ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or McpException or OperationCanceledException or ObjectDisposedException) { }
            throw;
        }
    }

    private Dictionary<string, object?> Arguments() => new() { ["runId"] = _request.RunId, ["modelId"] = _request.ModelId, ["revision"] = _request.Revision };
    private async Task<T> ReadAsync<T>(string name, IProgress<ProgressNotificationValue>? progress, CancellationToken token)
    {
        var result = await CallAsync(name, Arguments(), progress, token).ConfigureAwait(false);
        if (result.IsError == true || result.StructuredContent is not { ValueKind: JsonValueKind.Object } data)
        {
            var code = result.StructuredContent is { } error && error.TryGetProperty("code", out var value) ? value.GetString() : null;
            throw new PolicyException(code ?? "MCP_RESULT", "Локальный MCP-инструмент не выполнил операцию.");
        }
        try { return data.Deserialize<T>(Json) ?? throw new JsonException(); }
        catch (JsonException) { throw new PolicyException("MCP_RESULT", "Неверный формат результата MCP."); }
    }
    public Task<GeometryReport> AnalyzeAsync(CancellationToken cancellationToken) => ReadAsync<GeometryReport>(Names[0], null, cancellationToken);
    public Task<ProfileResolution> ResolveAsync(CancellationToken cancellationToken) => ReadAsync<ProfileResolution>(Names[1], null, cancellationToken);
    public Task<SliceArtifact> SliceAsync(IProgress<ReferenceSliceProgress> progress, CancellationToken cancellationToken) =>
        ReadAsync<SliceArtifact>(Names[2], new InlineProgress<ProgressNotificationValue>(value => {
            if (!double.IsFinite(value.Progress) || value.Progress < 0 || value.Progress > 100 || value.Total != 100 || value.Message is null || value.Message.Length > 240)
                throw new PolicyException("MCP_PROGRESS", "Неверный progress MCP.");
            progress.Report(new(value.Progress, value.Message));
        }), cancellationToken);

    public ValueTask DisposeAsync()
    {
        lock (_sync) return new(_disposeTask ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        Task idle;
        lock (_sync) { _closing = true; idle = _idle.Task; }
        try
        {
            try
            {
                await _stop.CancelAsync().ConfigureAwait(false);
                try { if (_client is not null) await _client.DisposeAsync().ConfigureAwait(false); }
                finally { if (_server is not null) await _server.DisposeAsync().ConfigureAwait(false); }
                try { if (_serverTask is not null) await _serverTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }
            finally
            {
                // Do not release the coordinator's busy state while a tool can still publish bytes.
                // RunCoordinator owns the outer run/shutdown deadlines; cleanup itself stays fail-closed.
                await idle.ConfigureAwait(false);
                await _authority.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally { _requests.Dispose(); _responses.Dispose(); _stop.Dispose(); _closed(); }
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T> { public void Report(T value) => report(value); }
}
