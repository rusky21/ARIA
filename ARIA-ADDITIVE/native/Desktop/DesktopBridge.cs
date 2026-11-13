using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using Aria.Additive.Contracts;
using Aria.Additive.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Aria.Additive.Desktop;

public sealed class DesktopBridge(Window owner, CoreWebView2 webview, SessionModels models,
    RunCoordinator runs, IProfileCatalog catalog, ReferenceStatus referenceStatus, string uiRoot, CancellationToken lifetime, DesktopDiscovery? discovery = null) : IDisposable
{
    private readonly HashSet<Guid> _seen = [];
    private bool _dialogActive;
    private bool _disposed;
    private readonly ModelPlacementWorkspace _placement = new(models, catalog, runs);
    private readonly DesktopDiscovery _discovery = discovery ?? new();
    public int StartedRuns { get; private set; }
    public int CompletedRuns { get; private set; }
    public ReferenceSliceResult? LastReferenceResult { get; private set; }

    public async void HandleMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        BridgeRequest? request = null;
        try
        {
            if (_disposed || lifetime.IsCancellationRequested || !BridgeProtocol.IsTrustedSource(args.Source)) return;
            request = BridgeProtocol.Parse(args.Source, args.WebMessageAsJson);
            if (_seen.Count >= 2048) throw new PolicyException("REQUEST_QUOTA", "Достигнут лимит операций сеанса.");
            if (!_seen.Add(request.RequestId)) throw new PolicyException("REQUEST_REPLAY", "Повтор операции отклонён.");
            if(_dialogActive&&request.Command is not ("discovery.state" or "mdns.state" or "equipment.passport" or "discovery.cancel" or "mdns.cancel" or "equipment.inspect.cancel"))
                throw new PolicyException("DIALOG_BUSY","Сначала закройте системное окно.");
            switch (request.Command)
            {
                case "mdns.state":
                    BridgeProtocol.RequireEmptyPayload(request);Reply(request,"result",_discovery.MdnsState());break;
                case "mdns.configure":
                    BridgeProtocol.RequireEmptyPayload(request);if(_dialogActive)throw new PolicyException("DIALOG_BUSY","Диалог уже открыт.");
                    _dialogActive=true;try{Reply(request,"result",_discovery.ConfigureMdns(owner));}finally{_dialogActive=false;}break;
                case "mdns.browse":
                    Reply(request,"result",await _discovery.BrowseAsync(BridgeProtocol.Payload<MdnsBrowseRequest>(request),lifetime));break;
                case "mdns.cancel":
                    Reply(request,"result",new{cancelled=_discovery.CancelBrowse(BridgeProtocol.Payload<MdnsCancelRequest>(request).BrowseId)});break;
                case "mdns.adopt":
                    Reply(request,"result",_discovery.Adopt(BridgeProtocol.Payload<MdnsAdoptRequest>(request)));break;
                case "discovery.state":
                    BridgeProtocol.RequireEmptyPayload(request); Reply(request, "result", _discovery.State()); break;
                case "equipment.passport":
                    Reply(request, "result", _discovery.Passport(BridgeProtocol.Payload<EquipmentPassportRequest>(request))); break;
                case "equipment.review":
                    _dialogActive=true;
                    try{Reply(request,"result",_discovery.Review(owner,BridgeProtocol.Payload<EquipmentReviewRequest>(request)));}finally{_dialogActive=false;}
                    break;
                case "equipment.inspect":{
                    PreparedEquipmentInspection prepared;
                    _dialogActive=true;try{prepared=_discovery.PrepareInspection(owner,BridgeProtocol.Payload<EquipmentInspectRequest>(request));}finally{_dialogActive=false;}
                    Reply(request,"result",await _discovery.InspectAsync(prepared,lifetime));break;
                }
                case "equipment.inspect.cancel":
                    Reply(request,"result",new{cancelled=_discovery.CancelInspection(BridgeProtocol.Payload<EquipmentInspectCancelRequest>(request).InspectionId)});break;
                case "discovery.configure":
                    BridgeProtocol.RequireEmptyPayload(request);
                    if (_dialogActive) throw new PolicyException("DIALOG_BUSY", "Диалог уже открыт.");
                    _dialogActive = true;
                    try { Reply(request, "result", _discovery.Configure(owner)); } finally { _dialogActive = false; }
                    break;
                case "discovery.scan":
                    Reply(request, "result", await _discovery.ScanAsync(BridgeProtocol.Payload<DiscoveryScanRequest>(request), lifetime)); break;
                case "discovery.cancel":
                    Reply(request, "result", new { cancelled = _discovery.Cancel(BridgeProtocol.Payload<DiscoveryCancelRequest>(request).ScanId) }); break;
                case "session.info":
                    BridgeProtocol.RequireEmptyPayload(request);
                    Reply(request, "result", new { desktop = true, mode = "host-catalog-demo", bridgeVersion = 1 });
                    break;
                case "catalog.list":
                    BridgeProtocol.RequireEmptyPayload(request);
                    Reply(request, "result", catalog.GetSnapshot());
                    break;
                case "reference.status":
                    BridgeProtocol.RequireEmptyPayload(request);
                    Reply(request, "result", referenceStatus);
                    break;
                case "model.demo":
                    BridgeProtocol.RequireEmptyPayload(request);
                    _placement.RequireNotApplying();
                    await ImportModelAsync(request, "Втулка_с_фланцем.stl", Path.Combine(uiRoot, "demo", "flange.stl"));
                    break;
                case "model.placement":
                    Reply(request, "result", _placement.Analyze(BridgeProtocol.Payload<ModelPlacementRequest>(request)));
                    break;
                case "model.rotate":
                    var applied = await _placement.ApplyAsync(BridgeProtocol.Payload<ModelPlacementApplyRequest>(request), lifetime);
                    LastReferenceResult = null;
                    Reply(request, "result", new { analysisId = applied.AnalysisId, sourceModelId = applied.SourceModelId,
                        sourceModelSha256 = applied.SourceModelSha256, orientationId = applied.OrientationId,
                        revision = applied.Revision, model = ModelPayload(applied.Model) });
                    break;
                case "model.pick":
                    BridgeProtocol.RequireEmptyPayload(request);
                    _placement.RequireNotApplying();
                    if (_dialogActive) throw new PolicyException("DIALOG_BUSY", "Диалог уже открыт.");
                    _dialogActive = true;
                    try
                    {
                        var dialog = new OpenFileDialog { Filter = "STL-модель (*.stl)|*.stl", Multiselect = false, Title = "Выберите модель детали" };
                        if (dialog.ShowDialog(owner) != true) { Reply(request, "result", null); break; }
                        await ImportModelAsync(request, Path.GetFileName(dialog.FileName), dialog.FileName);
                    }
                    finally { _dialogActive = false; }
                    break;
                case "run.start":
                    var command = BridgeProtocol.Payload<RunCommand>(request);
                    _placement.RequireNotApplying();
                    var stream = runs.Start(command.Request, command.Scenario, lifetime);
                    _placement.NotifyInputsChanged(command.Request.Revision);
                    LastReferenceResult = null;
                    StartedRuns++;
                    Reply(request, "accepted", new { });
                    await foreach (var item in stream)
                    {
                        if (item is SliceCreatedEvent sliced) LastReferenceResult = sliced.Payload;
                        if (item is RunFailedEvent or RunCancelledEvent) LastReferenceResult = null;
                        Reply(request, "event", JsonSerializer.SerializeToElement<McpEvent>(item, ContractJson.Options));
                        if (item is RunCompletedEvent) CompletedRuns++;
                    }
                    Reply(request, "end", new { });
                    break;
                case "run.cancel":
                    var cancel = BridgeProtocol.Payload<CancelCommand>(request);
                    Reply(request, "result", new { cancelled = runs.Cancel(cancel.RunId) });
                    break;
                case "run.invalidate":
                    var revision = BridgeProtocol.Payload<RevisionCommand>(request);
                    var currentRevision = runs.Invalidate(revision.Revision);
                    _placement.NotifyInputsChanged(currentRevision);
                    Reply(request, "result", new { revision = currentRevision });
                    break;
                case "artifact.save":
                    var selection = BridgeProtocol.Payload<ExportArtifactRequest>(request);
                    // Authorize before the modal dialog and again at export commit after the dialog.
                    var check = runs.CopyForExport(selection);
                    CryptographicOperations.ZeroMemory(check.Bytes);
                    if (_dialogActive) throw new PolicyException("DIALOG_BUSY", "Диалог уже открыт.");
                    _dialogActive = true;
                    try
                    {
                        var dialog = new SaveFileDialog { Filter = "Reference G-код (*.gcode)|*.gcode", DefaultExt = ".gcode", AddExtension = true,
                            FileName = "aria-reference-not-for-printing.gcode", Title = "Сохранить учебный G-код — не для физической печати", OverwritePrompt = true };
                        if (dialog.ShowDialog(owner) != true) { Reply(request, "result", new { saved = false, artifact = (SliceArtifact?)null }); break; }
                        var saved = await new ReferenceArtifactExporter(runs).SaveAsync(selection, dialog.FileName, lifetime);
                        Reply(request, "result", new { saved = true, artifact = saved });
                    }
                    finally { _dialogActive = false; }
                    break;
                case "report.save":
                    var export = BridgeProtocol.Payload<ExportCommand>(request);
                    if (export.Report.ValueKind != JsonValueKind.Object) throw new PolicyException("REPORT_REJECTED", "Неверный формат отчёта.");
                    if (_dialogActive) throw new PolicyException("DIALOG_BUSY", "Диалог уже открыт.");
                    _dialogActive = true;
                    try
                    {
                        var dialog = new SaveFileDialog { Filter = "Отчёт JSON (*.json)|*.json", DefaultExt = ".json", AddExtension = true,
                            FileName = "aria-demo-report.json", Title = "Сохранить демонстрационный отчёт", OverwritePrompt = true };
                        if (dialog.ShowDialog(owner) != true) { Reply(request, "result", new { saved = false }); break; }
                        if (!dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                            throw new PolicyException("REPORT_REJECTED", "Разрешён только формат JSON.");
                        await File.WriteAllTextAsync(dialog.FileName, export.Report.GetRawText(), lifetime);
                        Reply(request, "result", new { saved = true });
                    }
                    finally { _dialogActive = false; }
                    break;
            }
        }
        catch (PolicyException error) { if (request is not null) Reply(request, "error", null, new(error.Code, error.Message)); }
        catch (OperationCanceledException) { }
        catch { if (request is not null) Reply(request, "error", null, new("HOST_ERROR", "Операция не выполнена. Повторите действие.")); }
    }

    private async Task ImportModelAsync(BridgeRequest request, string name, string path)
    {
        var bytes = await ReadModelAsync(path, lifetime);
        try { var model = await models.ImportAsync(name, bytes, lifetime); _placement.ForgetAnalysis(); ReplyModel(request, model); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static async Task<byte[]> ReadModelAsync(string path, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            Path.GetExtension(path).ToLowerInvariant() != ".stl" || path[2..].Contains(':') ||
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new PolicyException("MODEL_REJECTED", "Недопустимый путь модели.");
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is 0 or > SessionModels.MaximumBytes) throw new PolicyException("MODEL_REJECTED", "Лимит STL: 5 МиБ.");
        var buffer = new byte[(int)stream.Length];
        try
        {
            await stream.ReadExactlyAsync(buffer, token);
            if (stream.ReadByte() != -1) throw new PolicyException("MODEL_REJECTED", "Файл изменился во время чтения.");
            return buffer;
        }
        catch { CryptographicOperations.ZeroMemory(buffer); throw; }
    }

    private void ReplyModel(BridgeRequest request, ImportedModel model)
        => Reply(request, "result", ModelPayload(model));

    private object ModelPayload(ImportedModel model)
    {
        var copy = models.CopyContent(model.ModelId);
        try { return new { modelId = model.ModelId, name = model.Name, sha256 = model.Sha256,
            contentBase64 = Convert.ToBase64String(copy), geometry = model.Geometry }; }
        finally { CryptographicOperations.ZeroMemory(copy); }
    }

    private void Reply(BridgeRequest request, string kind, object? payload, BridgeError? error = null)
    {
        if (_disposed || lifetime.IsCancellationRequested) return;
        webview.PostWebMessageAsJson(JsonSerializer.Serialize(new BridgeReply(1, request.RequestId, kind, payload, error), BridgeProtocol.Json));
    }

    public void Dispose() { _disposed = true; _placement.Dispose(); _discovery.Dispose(); }
}
