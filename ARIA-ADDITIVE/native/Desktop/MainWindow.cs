using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aria.Additive.Contracts;
using Aria.Additive.Core;
using Aria.Additive.Mcp;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Aria.Additive.Desktop;

public sealed class MainWindow : Window
{
    private readonly WebView2 _view = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SessionModels _models = new();
    private RunCoordinator? _runs;
    private ReferenceDesktopRuntime? _reference;
    private readonly string? _smokeOutput;
    private readonly bool _startDemo;
    private DesktopBridge? _bridge;
    private bool _closed;
    private bool _smokeFinished;
    private string _smokeStep = "startup";
    private DesktopDiscovery? _desktopDiscovery;
    private DiscoverySmokeFixture? _discoveryFixture;
    private int _discoveryNoticePending;

    public MainWindow(string? smokeOutput, bool startDemo = false)
    {
        _smokeOutput = smokeOutput;
        _startDemo = startDemo;
        Title = "ARIA Additive — подготовка производства";
        Width = 1480; Height = 960; MinWidth = 900; MinHeight = 650;
        Background = new SolidColorBrush(Color.FromRgb(25, 27, 32));
        SourceInitialized += (_, _) => {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int dark = 1, caption = 0x00201b19, text = 0x00ede7e4;
            // Per-window DWM appearance; older Windows versions can reject unsupported attributes.
            _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            _ = DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
            _ = DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));
        };
        Content = _view;
        if (smokeOutput is not null) { ShowActivated = false; WindowStartupLocation = WindowStartupLocation.CenterScreen; }
        Loaded += async (_, _) => { if (_smokeOutput is not null) _ = WatchdogAsync(); await InitializeAsync(); };
        Closing += OnClosing;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private async Task InitializeAsync()
    {
        try
        {
            SmokeStage("window-loaded");
            IProfileCatalog catalog = DemoProfileCatalog.Create();
            var ui = Path.Combine(AppContext.BaseDirectory, "ui");
            if (!File.Exists(Path.Combine(ui, "index.html"))) throw new InvalidOperationException("UI_MISSING");
            if (!(await File.ReadAllTextAsync(Path.Combine(ui, "index.html"))).Contains("Content-Security-Policy", StringComparison.Ordinal))
                throw new InvalidOperationException("UI_POLICY_MISSING");
            var dataRoot = Environment.GetEnvironmentVariable("ARIA_RUNTIME_ROOT") ??
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AriaAdditive", "DemoRuntime");
            Directory.CreateDirectory(dataRoot);
            _reference = new ReferenceDesktopRuntime(AppContext.BaseDirectory, dataRoot, _models);
            var runs = new RunCoordinator(_models, catalog: catalog, reference: _reference.Services);
            _runs = runs;
            var runtime = Path.Combine(AppContext.BaseDirectory, "WebView2Runtime");
            SmokeStage("creating-webview-environment");
            var environment = await CoreWebView2Environment.CreateAsync(Directory.Exists(runtime) ? runtime : null,
                Path.Combine(dataRoot, _smokeOutput is null ? "webview-profile" : "smoke-" + Guid.NewGuid().ToString("N")));
            SmokeStage("creating-webview-control");
            await _view.EnsureCoreWebView2Async(environment);
            SmokeStage("webview-ready");
            var core = _view.CoreWebView2;
            var settings = core.Settings;
            settings.AreHostObjectsAllowed = false;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsWebMessageEnabled = true;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            core.SetVirtualHostNameToFolderMapping("aria-additive.invalid", ui, CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += (_, args) => { SmokeStage("navigation-started"); if (!BridgeProtocol.IsTrustedSource(args.Uri)) args.Cancel = true; };
            core.FrameNavigationStarting += (_, args) => args.Cancel = true;
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, args) => args.Cancel = true;
            core.BasicAuthenticationRequested += (_, args) => args.Cancel = true;
            core.ServerCertificateErrorDetected += (_, args) => args.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, args) => {
                if (!BridgeProtocol.IsTrustedSource(args.Request.Uri) &&
                    !args.Request.Uri.StartsWith("blob:" + BridgeProtocol.Origin + "/", StringComparison.Ordinal))
                    args.Response = environment.CreateWebResourceResponse(null, 403, "Denied", "Content-Type: text/plain");
            };
            if (_smokeOutput is not null) _discoveryFixture = new DiscoverySmokeFixture();
            _desktopDiscovery = _discoveryFixture?.CreateDiscovery() ?? new DesktopDiscovery();
            _desktopDiscovery.Changed += () => QueueDiscoveryNotice(core);
            _bridge = new DesktopBridge(this, core, _models, runs, catalog, _reference.Status, ui, _lifetime.Token, _desktopDiscovery);
            core.WebMessageReceived += _bridge.HandleMessage;
            core.ProcessFailed += (_, _) => { _lifetime.Cancel(); ShowFailure("Окно приложения недоступно. Перезапустите ARIA Additive."); };
            if (_smokeOutput is not null) core.NavigationCompleted += async (_, args) => {
                SmokeStage("navigation-completed-" + args.WebErrorStatus);
                if (args.IsSuccess) await SmokeTestAsync(core);
                else await FinishSmokeAsync(false, new { code = "NAVIGATION_FAILED" });
            };
            else if (_startDemo) core.NavigationCompleted += async (_, args) => {
                if (args.IsSuccess) await StartShowcaseDemoAsync(core);
            };
            SmokeStage("navigating");
            _view.Source = new Uri(BridgeProtocol.Origin + "/index.html");
        }
        catch (Exception error)
        {
            ShowFailure("Не удалось открыть приложение. Проверьте комплект файлов, целостность каталога профилей и WebView2 Runtime.");
            if (_smokeOutput is not null) await FinishSmokeAsync(false, new { code = error.GetType().Name });
        }
    }

    private async Task StartShowcaseDemoAsync(CoreWebView2 core)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            await WaitDomAsync(core, "!!document.querySelector('[data-desktop-ready=\"true\"]') && !!document.querySelector('[aria-label=\"Подтвердить миллиметры\"]:not(:disabled)')", deadline.Token);
            await core.ExecuteScriptAsync("(()=>{const units=document.querySelector('[aria-label=\"Подтвердить миллиметры\"]');if(!units.checked)units.click()})()");
            await WaitDomAsync(core, "document.querySelector('#scenario').value==='success' && !document.querySelector('[aria-label=\"Подготовить печать\"]').disabled", deadline.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
        }
        catch (OperationCanceledException) { /* The regular workspace remains usable if startup is interrupted. */ }
    }

    private async Task SmokeTestAsync(CoreWebView2 core)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(75));
            while (true)
            {
                var value = await core.ExecuteScriptAsync("JSON.stringify({ready:!!document.querySelector('[data-desktop-ready=\"true\"]'),text:document.body.innerText,canvas:!!document.querySelector('canvas')})");
                var text = JsonSerializer.Deserialize<string>(value)!;
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.GetProperty("ready").GetBoolean() && document.RootElement.GetProperty("canvas").GetBoolean() &&
                    document.RootElement.GetProperty("text").GetString()!.Contains("1 728", StringComparison.Ordinal)) break;
                await Task.Delay(100, timeout.Token);
            }
            await CaptureSmokeFrameAsync(core, "workspace");
            _smokeStep = "viewer-and-demo";
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Сечение модели\"]').click()");
            await WaitDomAsync(core, "document.querySelector('.section-controls').dataset.sectionStatus==='closed' && +document.querySelector('.section-controls').dataset.sectionSegments>0", timeout.Token);
            await using (var sectionCapture = File.Create(Path.Combine(Path.GetDirectoryName(_smokeOutput!)!, Path.GetFileNameWithoutExtension(_smokeOutput!) + "-section.png")))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, sectionCapture);
            var layouts = await VerifyLayoutsAsync(core, timeout.Token);
            _smokeStep = "discovery";
            var discovery = await VerifyDiscoveryAsync(core, timeout.Token);
            var mdns = await VerifyMdnsAsync(core,timeout.Token);
            _smokeStep = "viewer-and-demo";
            await core.ExecuteScriptAsync("(()=>{const s=document.querySelector('[aria-label=\"Высота сечения\"]');const set=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;set.call(s,'0');s.dispatchEvent(new Event('input',{bubbles:true}));})()");
            await WaitDomAsync(core, "document.querySelector('.section-controls').dataset.sectionStatus==='ambiguous' && +document.querySelector('.section-controls').dataset.sectionHeight===0", timeout.Token);
            await core.ExecuteScriptAsync("(()=>{const s=document.querySelector('[aria-label=\"Высота сечения\"]');const set=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;for(const value of ['10','20','73.1']){set.call(s,value);s.dispatchEvent(new Event('input',{bubbles:true}));}})()");
            await WaitDomAsync(core, "document.querySelector('.section-controls').dataset.sectionStatus==='closed' && Math.abs(+document.querySelector('.section-controls').dataset.sectionHeight-21.93)<.001", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('#tab-gcode').click()");
            await WaitDomAsync(core, "!document.querySelector('#dock-gcode').hidden && document.querySelector('#dock-parameters').hidden", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('#tab-gcode').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true}))");
            await WaitDomAsync(core, "document.activeElement.id==='tab-queue' && !document.querySelector('#dock-queue').hidden && document.querySelector('#dock-gcode').hidden", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('#tab-parameters').click()");
            foreach (var mode in new[] { "Рёбра", "Точки", "Поверхность" })
            {
                await core.ExecuteScriptAsync($"Array.from(document.querySelectorAll('.view-modes button')).find(b=>b.textContent==={JsonSerializer.Serialize(mode)}).click()");
                await WaitDomAsync(core, $"document.querySelector('.view-modes button[aria-pressed=true]').textContent==={JsonSerializer.Serialize(mode)}", timeout.Token);
                if (mode == "Рёбра") await CaptureSmokeFrameAsync(core, "wire");
                if (mode == "Точки")
                {
                    await Task.Delay(150, timeout.Token);
                    await using var pointCapture = File.Create(Path.Combine(Path.GetDirectoryName(_smokeOutput!)!, Path.GetFileNameWithoutExtension(_smokeOutput!) + "-points.png"));
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, pointCapture);
                }
            }
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Сечение модели\"]').click()");
            await WaitDomAsync(core, "document.querySelector('.section-controls').dataset.sectionStatus==='off'", timeout.Token);
            await WaitDomAsync(core, "!!document.querySelector('[aria-label=\"Подтвердить миллиметры\"]') && document.querySelector('[aria-label=\"Подготовить печать\"]').disabled", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подтвердить миллиметры\"]').click()");
            await WaitDomAsync(core, "!document.querySelector('[aria-label=\"Подготовить печать\"]').disabled", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
            while (_bridge!.CompletedRuns != 1) await Task.Delay(100, timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('.report-disclosure summary').click()");
            await WaitDomAsync(core, "!!document.querySelector('[data-geometry-report=\"true\"]') && document.querySelector('[data-geometry-report=\"true\"]').innerText.includes('1 728')", timeout.Token);
            await WaitDomAsync(core, "!!document.querySelector('[data-profile-report=\"true\"]') && document.querySelector('[data-profile-report=\"true\"]').innerText.includes('demo-petg-fdm-01')", timeout.Token);
            await core.ExecuteScriptAsync("(()=>{const pane=document.querySelector('.inspector-scroll');pane.scrollTop+=document.querySelector('.report-disclosure').getBoundingClientRect().top-pane.getBoundingClientRect().top-12;window.scrollTo(0,0)})()");
            await CaptureSmokeFrameAsync(core, "reports");
            await core.ExecuteScriptAsync("document.querySelector('.report-disclosure summary').click()");
            await core.ExecuteScriptAsync("document.querySelector('.inspector-scroll').scrollTop=0;window.scrollTo(0,0)");
            await CaptureSmokeFrameAsync(core, "demo-success");
            while (!JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("document.body.innerText"))!.Contains("ДЕМОНСТРАЦИЯ", StringComparison.Ordinal))
                await Task.Delay(100, timeout.Token);
            await WaitDomAsync(core, "document.querySelector('#printer option[value=\"demo-fdm-02\"]').disabled", timeout.Token);
            await core.ExecuteScriptAsync("(()=>{const s=document.querySelector('#material');s.value='demo-pla';s.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await WaitDomAsync(core, "!document.querySelector('#printer option[value=\"demo-fdm-02\"]').disabled", timeout.Token);
            await core.ExecuteScriptAsync("(()=>{const s=document.querySelector('#printer');s.value='demo-fdm-02';s.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await WaitDomAsync(core, "!!document.querySelector('.stale-badge') && document.querySelector('.result-actions .primary').disabled", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
            await WaitDomAsync(core, "!!document.querySelector('[aria-label=\"Отменить выполнение\"]')", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Отменить выполнение\"]').click()");
            await WaitDomAsync(core, "document.body.innerText.includes('Выполнение отменено') && document.querySelector('.result-actions .primary').disabled", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
            await WaitDomAsync(core, "!document.querySelector('.result-actions .primary').disabled", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('.report-disclosure summary').click()");
            await WaitDomAsync(core, "document.querySelector('[data-profile-report=\"true\"]').innerText.includes('demo-pla-fdm-02')", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('.report-disclosure summary').click()");
            await core.ExecuteScriptAsync("document.querySelector('.result-actions .primary').click()");
            await WaitDomAsync(core, "!!document.querySelector('.queue-item') && !document.querySelector('#dock-queue').hidden", timeout.Token);
            await CaptureSmokeFrameAsync(core, "demo-queue");
            // Run the public orientation workflow against host-owned bytes, then restore the reference fixture.
            _smokeStep = "orientation";
            var sourceModelId = Guid.Parse(JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("document.querySelector('.model-selection').dataset.modelId"))!);
            var sourceModelHash = _models.GetGeometry(sourceModelId).Sha256;
            var sourceDimensions = _models.GetGeometry(sourceModelId).DimensionsMm;
            await core.ExecuteScriptAsync("document.querySelector('.orientation-panel summary').click();document.querySelector('.inspector-scroll').scrollTop=0;window.scrollTo(0,0)");
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Рассчитать ориентации\"]').click()");
            await WaitDomAsync(core, "document.querySelector('.orientation-panel').dataset.placementStatus==='candidate-found' && document.querySelector('#orientation-choice').options.length===25", timeout.Token);
            await core.ExecuteScriptAsync("(()=>{const s=document.querySelector('#orientation-choice');s.value='axis-04';s.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await WaitDomAsync(core, "document.querySelector('.viewer-stage').dataset.orientationPreview==='axis-04' && document.querySelector('[aria-label=\"Сечение модели\"]').disabled", timeout.Token);
            if (Guid.Parse(JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("document.querySelector('.model-selection').dataset.modelId"))!) != sourceModelId)
                throw new InvalidOperationException("PREVIEW_CHANGED_MODEL");
            await CaptureSmokeFrameAsync(core, "orientation-preview");
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Применить ориентацию\"]').click()");
            await WaitDomAsync(core, $"document.querySelector('.model-selection').dataset.modelId!=={JsonSerializer.Serialize(sourceModelId.ToString())} && !document.querySelector('[aria-label=\"Подтвердить миллиметры\"]').disabled && !!document.querySelector('.stale-badge') && document.querySelector('.result-actions .primary').disabled", timeout.Token);
            var rotatedModelId = Guid.Parse(JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("document.querySelector('.model-selection').dataset.modelId"))!);
            var rotatedGeometry = _models.GetGeometry(rotatedModelId);
            if (rotatedGeometry.Sha256 == sourceModelHash || _models.GetGeometry(sourceModelId).Sha256 != sourceModelHash ||
                !rotatedGeometry.DimensionsMm.SequenceEqual(new double[] { sourceDimensions[0],sourceDimensions[2],sourceDimensions[1] })) throw new InvalidOperationException("ROTATED_MODEL_NOT_BOUND");
            await CaptureSmokeFrameAsync(core, "orientation-applied");
            _smokeStep = "orientation-section";
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Сечение модели\"]').click()");
            await core.ExecuteScriptAsync("(()=>{const s=document.querySelector('[aria-label=\"Высота сечения\"]');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(s,'41.3');s.dispatchEvent(new Event('input',{bubbles:true}))})()");
            await WaitDomAsync(core, "document.querySelector('.section-controls').dataset.sectionStatus==='closed'", timeout.Token);
            await CaptureSmokeFrameAsync(core, "orientation-section");
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Сечение модели\"]').click();document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
            await WaitDomAsync(core, "!document.querySelector('.result-actions .primary').disabled", timeout.Token);
            if (_bridge.CompletedRuns != 3) throw new InvalidOperationException("ROTATED_DEMO_NOT_COMPLETED");
            await core.ExecuteScriptAsync("document.querySelector('.orientation-panel summary').click()");
            // Exercise the same public screen flow with a real, packaged synthetic reference runtime.
            _smokeStep = "reference";
            if (_reference?.Status.Available != true) throw new InvalidOperationException("REFERENCE_RUNTIME_MISSING");
            await core.ExecuteScriptAsync("(()=>{const s=document.querySelector('#scenario');s.value='reference';s.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await WaitDomAsync(core, "document.querySelector('[aria-label=\"Подготовить печать\"]').disabled && document.body.innerText.includes('Для настоящего CLI откройте встроенную демо-деталь')", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('.model-import-actions .text-link').click()");
            await WaitDomAsync(core, $"document.querySelector('.model-selection').dataset.modelId==={JsonSerializer.Serialize(sourceModelId.ToString())} && !document.querySelector('[aria-label=\"Подтвердить миллиметры\"]').disabled && !document.querySelector('[aria-label=\"Подтвердить миллиметры\"]').checked", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подтвердить миллиметры\"]').click()");
            await WaitDomAsync(core, "document.querySelector('#material').value==='reference-pla' && !document.querySelector('[aria-label=\"Подготовить печать\"]').disabled", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
            await WaitDomAsync(core, "!!document.querySelector('[data-reference-artifact=\"true\"]') && !document.querySelector('[data-gcode-save=\"true\"]').disabled && document.querySelector('.result-actions .primary').disabled", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('#tab-gcode').click()");
            await WaitDomAsync(core, "!document.querySelector('#dock-gcode').hidden && document.querySelector('#dock-gcode').innerText.includes('PrusaSlicer 2.9.6')", timeout.Token);
            var first = _bridge.LastReferenceResult ?? throw new InvalidOperationException("REFERENCE_RESULT_MISSING");
            ExportArtifactRequest Selection(ReferenceSliceResult value) => new(value.Artifact.ArtifactId, value.Artifact.RunId, value.Artifact.ModelId, value.Revision);
            var selection = Selection(first);
            var exported = Path.ChangeExtension(_smokeOutput!, ".gcode");
            await new ReferenceArtifactExporter(_runs!).SaveAsync(selection, exported, timeout.Token);
            if (Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(exported, timeout.Token))) != first.Artifact.Sha256)
                throw new InvalidOperationException("EXPORT_HASH_MISMATCH");
            await core.ExecuteScriptAsync("(()=>{const t=document.querySelector('#requirements');Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(t,t.value+' ');t.dispatchEvent(new Event('input',{bubbles:true}))})()");
            await WaitDomAsync(core, "!!document.querySelector('.stale-badge') && document.querySelector('[data-gcode-save=\"true\"]').disabled", timeout.Token);
            var revoked = false;
            while (!revoked)
            {
                try { var copied = _runs!.CopyForExport(selection); CryptographicOperations.ZeroMemory(copied.Bytes); }
                catch (PolicyException error) when (error.Code == "ARTIFACT_NOT_EXPORTABLE") { revoked = true; }
                if (!revoked) await Task.Delay(50, timeout.Token);
            }
            // Observe the actual target PID from this package before cancelling, not just an animation.
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
            int? slicerPid = null;
            while (slicerPid is null)
            {
                foreach (var process in Process.GetProcessesByName("prusa-slicer-console"))
                {
                    using (process)
                    {
                        try
                        {
                            if (process.MainModule?.FileName is { } path && path.StartsWith(Path.Combine(AppContext.BaseDirectory, "slicer") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                                slicerPid = process.Id;
                        }
                        catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
                    }
                }
                if (slicerPid is null) await Task.Delay(20, timeout.Token);
            }
            await WaitDomAsync(core, "!!document.querySelector('[aria-label=\"Отменить выполнение\"]')", timeout.Token);
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Отменить выполнение\"]').click()");
            await WaitDomAsync(core, "document.body.innerText.includes('Выполнение отменено') && !document.querySelector('[data-reference-artifact=\"true\"]') && document.querySelector('[data-gcode-save=\"true\"]').disabled", timeout.Token);
            try
            {
                using var stopped = Process.GetProcessById(slicerPid.Value);
                await stopped.WaitForExitAsync(timeout.Token);
            }
            catch (ArgumentException) { }
            if (_bridge.CompletedRuns != 4) throw new InvalidOperationException("CANCELLED_RUN_COMPLETED");
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подготовить печать\"]').click()");
            await WaitDomAsync(core, "!!document.querySelector('[data-reference-artifact=\"true\"]') && !document.querySelector('[data-gcode-save=\"true\"]').disabled", timeout.Token);
            var finalReference = _bridge.LastReferenceResult ?? throw new InvalidOperationException("REFERENCE_RETRY_MISSING");
            await new ReferenceArtifactExporter(_runs!).SaveAsync(Selection(finalReference), exported, timeout.Token);
            if (Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(exported, timeout.Token))) != finalReference.Artifact.Sha256)
                throw new InvalidOperationException("RETRY_EXPORT_HASH_MISMATCH");
            var mcp = _reference.Mcp?.Snapshot() ?? throw new InvalidOperationException("MCP_MISSING");
            if (mcp.Sessions != 3 || mcp.Initialized != 3 || mcp.Discoveries != 3 || mcp.SuccessfulTools != 8 ||
                mcp.ActiveSessions != 0 || mcp.ProgressNotifications < 10 || mcp.CancellationNotifications < 1)
                throw new InvalidOperationException("MCP_ROUTE_NOT_OBSERVED");
            await core.ExecuteScriptAsync("document.querySelector('#tab-parameters').click();window.scrollTo(0,0)");
            await using (var parameterCapture = File.Create(Path.Combine(Path.GetDirectoryName(_smokeOutput!)!, Path.GetFileNameWithoutExtension(_smokeOutput!) + "-parameters.png")))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, parameterCapture);
            await core.ExecuteScriptAsync("document.querySelector('#tab-gcode').click()");
            await core.ExecuteScriptAsync("document.querySelector('.result-panel').scrollIntoView({block:'center'})");
            await WaitDomAsync(core, "(()=>{const b=document.querySelector('[data-gcode-save=\"true\"]').getBoundingClientRect();return b.left>=0 && b.right<=innerWidth})()", timeout.Token);
            await using (var resultCapture = File.Create(Path.Combine(Path.GetDirectoryName(_smokeOutput!)!, Path.GetFileNameWithoutExtension(_smokeOutput!) + "-result.png")))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, resultCapture);
            await core.ExecuteScriptAsync("window.scrollTo(0,0)");
            await using var capture = File.Create(Path.ChangeExtension(_smokeOutput!, ".png"));
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, capture);
            await FinishSmokeAsync(true, new { nativeWindow = true, webgl = true,
                bridge = true, serverGeometry = true, verifiedCatalog = true, unitsConfirmation = true, compatibilityGuard = true,
                nativeRuns = _bridge.StartedRuns, nativeCompletions = _bridge.CompletedRuns,
                staleGuard = true, cancellation = true, queue = true, realReferenceSlicing = true, hostExport = true,
                referenceQueueDenied = true, staleExportDenied = true, observedSlicerPid = slicerPid,
                layout = "neutral-workbench", layoutChecks = layouts, dockTabs = true, keyboardTabs = true, viewerModes = true,
                sectionWorker = true, sectionClosedAndCoplanar = true, sectionLatestHeight = true,
                discovery,
                mdns,
                orientation = new { candidateCount = 24, previewOnly = true, sourceModelId, sourceModelHash, rotatedModelId,
                    rotatedModelHash = rotatedGeometry.Sha256, rotatedGeometry.DimensionsMm, originalPreserved = true,
                    staleResultRevoked = true, newSection = true, rotatedDemo = true, rotatedReferenceDenied = true },
                mcp, mcpProtocolVersion = ReferenceMcpSessions.ProtocolVersion,
                realCliCancellation = true, referenceRetry = true, artifact = finalReference.Artifact,
                elapsedMilliseconds = finalReference.ElapsedMilliseconds, runtime = core.Environment.BrowserVersionString });
        }
        catch (Exception error) {
            try { await CaptureSmokeFrameAsync(core, "failure"); } catch { /* A failed capture must not hide the test failure. */ }
            var assertion = error is InvalidOperationException && System.Text.RegularExpressions.Regex.IsMatch(error.Message, "^[A-Z_]{3,80}$") ? error.Message : null;
            await FinishSmokeAsync(false, new { code = error.GetType().Name, assertion, step = _smokeStep });
        }
    }

    private async Task CaptureSmokeFrameAsync(CoreWebView2 core, string suffix)
    {
        await Task.Delay(140, _lifetime.Token);
        var path = Path.Combine(Path.GetDirectoryName(_smokeOutput!)!, Path.GetFileNameWithoutExtension(_smokeOutput!) + "-" + suffix + ".png");
        await using var capture = File.Create(path);
        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, capture);
    }

    private async Task<List<JsonElement>> VerifyLayoutsAsync(CoreWebView2 core, CancellationToken token, string suffix = "")
    {
        var results = new List<JsonElement>();
        foreach (var (width, height, zoom) in new[] { (1480, 960, 1d), (1280, 800, 1d), (900, 650, 1d), (1480, 960, 1.25), (1480, 960, 1.5) })
        {
            Width = width; Height = height; _view.ZoomFactor = zoom;
            await Task.Delay(180, token);
            if(suffix=="-passport")await core.ExecuteScriptAsync("(()=>{const b=document.querySelector('.equipment-body');b.scrollTop=b.scrollHeight;})()");
            var json = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("JSON.stringify((()=>{const canvas=document.querySelector('canvas').getBoundingClientRect();const clipped=Array.from(document.querySelectorAll('button,select,textarea,.parameter-grid strong,.selection-stats dd')).filter(e=>e.checkVisibility()).filter(e=>{const r=e.getBoundingClientRect();return r.left<-.5||r.right>innerWidth+.5}).map(e=>e.getAttribute('aria-label')||e.textContent.trim());return {width:innerWidth,height:innerHeight,devicePixelRatio:devicePixelRatio,scrollWidth:document.documentElement.scrollWidth,canvasWidth:canvas.width,canvasHeight:canvas.height,clipped}})())"))!;
            using var document = JsonDocument.Parse(json);
            var result = document.RootElement;
            if (result.GetProperty("scrollWidth").GetDouble() > result.GetProperty("width").GetDouble() + 1 ||
                result.GetProperty("clipped").GetArrayLength() != 0 || result.GetProperty("canvasWidth").GetDouble() < 100 || result.GetProperty("canvasHeight").GetDouble() < 100)
                throw new InvalidOperationException("LAYOUT_OVERFLOW: " + json);
            results.Add(result.Clone());
            await using var capture = File.Create(Path.Combine(Path.GetDirectoryName(_smokeOutput!)!, $"{Path.GetFileNameWithoutExtension(_smokeOutput!)}-layout{suffix}-{width}-{zoom * 100:0}.png"));
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, capture);
        }
        Width = 1480; Height = 960; _view.ZoomFactor = 1;
        await Task.Delay(180, token);
        return results;
    }

    private async Task FinishSmokeAsync(bool ok, object detail)
    {
        if (_smokeFinished) return;
        _smokeFinished = true;
        SmokeStage(ok ? "passed" : "failed");
        Directory.CreateDirectory(Path.GetDirectoryName(_smokeOutput!)!);
        await File.WriteAllTextAsync(_smokeOutput!, JsonSerializer.Serialize(new { ok, detail }, BridgeProtocol.Json));
        Environment.ExitCode = ok ? 0 : 1;
        Close();
    }

    private void SmokeStage(string stage)
    {
        if (_smokeOutput is not null) File.WriteAllText(_smokeOutput + ".stage", stage);
    }

    private static async Task WaitDomAsync(CoreWebView2 core, string expression, CancellationToken token)
    {
        while (!JsonSerializer.Deserialize<bool>(await core.ExecuteScriptAsync(expression).WaitAsync(TimeSpan.FromSeconds(3), token)))
            await Task.Delay(50, token);
    }

    private async Task<object> VerifyDiscoveryAsync(CoreWebView2 core, CancellationToken token)
    {
        Exception? pickerError = null;
        NativeDiscoveryPicker.PreviewForSmoke(this,new DiscoverySmokeFixture.PickerInventory(), window => {
            try {
                var dpi=VisualTreeHelper.GetDpi(window); var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)(window.ActualWidth*dpi.DpiScaleX),(int)(window.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
                bitmap.Render(window);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var output=File.Create(Path.Combine(Path.GetDirectoryName(_smokeOutput!)!,Path.GetFileNameWithoutExtension(_smokeOutput!)+"-discovery-native-picker.png"));encoder.Save(output);
            } catch(Exception error) { pickerError=error; }
        });
        if(pickerError is not null)throw new InvalidOperationException("NATIVE_PICKER_PREVIEW_FAILED",pickerError);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подключение оборудования\"]').focus();document.querySelector('[aria-label=\"Подключение оборудования\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-discovery-status=empty]') && document.querySelector('[aria-label=\"Проверить сервисы\"]').disabled && document.querySelector('.rail').hasAttribute('inert')",token);
        await CaptureSmokeFrameAsync(core,"discovery-empty");
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Выбрать область опроса\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-discovery-status=configured]') && document.querySelector('.equipment-scope').innerText.includes('Тестовый loopback')",token);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Проверить сервисы\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-target[data-probe-status=service-detected]') && document.querySelector('.equipment-target').innerText.includes('fixture-1.0')",token);
        await CaptureSmokeFrameAsync(core,"discovery-service");
        var layouts = await VerifyLayoutsAsync(core,token,"-discovery");
        await WaitDomAsync(core,"(()=>{const p=document.querySelector('.equipment-panel').getBoundingClientRect();return p.left>=0&&p.right<=innerWidth&&p.top>=0&&p.bottom<=innerHeight})()",token);
        _desktopDiscovery!.NotifyNetworkChanged();
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-discovery-status=empty]') && !document.querySelector('.equipment-target')",token);
        await CaptureSmokeFrameAsync(core,"discovery-revoked");
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Выбрать область опроса\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-discovery-status=configured]')",token);
        var request = _discoveryFixture!.Hold();
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Проверить сервисы\"]').click()");
        await request.WaitAsync(token);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Отменить опрос\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-discovery-status=cancelled]') && !document.querySelector('.equipment-target[data-probe-status=service-detected]')",token);
        await CaptureSmokeFrameAsync(core,"discovery-cancelled");
        _discoveryFixture.Release();
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Проверить сервисы\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-target[data-probe-status=service-detected]')",token);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Закрыть оборудование\"]').focus();document.querySelector('[aria-label=\"Закрыть оборудование\"]').dispatchEvent(new KeyboardEvent('keydown',{key:'Tab',shiftKey:true,bubbles:true}))");
        await WaitDomAsync(core,"document.activeElement.matches('[data-passport-review]')",token);
        await core.ExecuteScriptAsync("document.querySelector('.equipment-panel').dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))");
        await WaitDomAsync(core,"!document.querySelector('.equipment-panel') && !document.querySelector('.rail').hasAttribute('inert') && document.activeElement.getAttribute('aria-label')==='Подключение оборудования' && document.querySelector('#printer').value==='demo-fdm-01'",token);
        if (_discoveryFixture.Requests!=3) throw new InvalidOperationException("DISCOVERY_FIXTURE_TRAFFIC_MISMATCH");
        return new { fixture=true, lanScanned=false, sourceBound=true, serviceOnly=true, physicalIdentityConfirmed=false,
            requestCount=_discoveryFixture.Requests, nativePickerRendered=true, networkChangeRevoked=true, cancellation=true, retry=true, focusTrap=true, layoutChecks=layouts };
    }

    private void QueueDiscoveryNotice(CoreWebView2 core)
    {
        if (_closed || Interlocked.CompareExchange(ref _discoveryNoticePending,1,0)!=0) return;
        _ = Dispatcher.InvokeAsync(async () => {
            try { if (_closed) return; await Task.Delay(180,_lifetime.Token); if (!_closed) core.PostWebMessageAsJson("{\"version\":1,\"kind\":\"discovery.changed\"}"); }
            catch(OperationCanceledException) { }
            finally { Volatile.Write(ref _discoveryNoticePending,0); }
        });
    }

    private async Task<object> VerifyMdnsAsync(CoreWebView2 core,CancellationToken token)
    {
        _desktopDiscovery!.NotifyNetworkChanged();
        _discoveryFixture!.Moonraker=true;
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Подключение оборудования\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-discovery-status=empty]')",token);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Найти сервисы в сети\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-mdns-status=completed]') && document.querySelectorAll('[data-mdns-candidate]').length===1",token);
        await CaptureSmokeFrameAsync(core,"mdns-discovered");
        await core.ExecuteScriptAsync("document.querySelector('[data-mdns-candidate] button').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-target[data-probe-status=service-detected]') && document.querySelector('[data-mdns-candidate] button').disabled",token);
        await CaptureSmokeFrameAsync(core,"mdns-verified");
        await WaitDomAsync(core,"!!document.querySelector('[data-fact-key=controller-software-version][data-fact-state=reported]') && document.querySelector('[data-fact-key=controller-software-version]').innerText.includes('v0.12.0-fixture') && document.querySelectorAll('[data-fact-state=unknown]').length===7",token);
        await core.ExecuteScriptAsync("document.querySelector('.passport-fact details').open=true");
        await core.ExecuteScriptAsync("(()=>{const b=document.querySelector('.equipment-body');b.scrollTop=b.scrollHeight;})()");
        await WaitDomAsync(core,"(()=>{const source=document.querySelector('.passport-fact details').getBoundingClientRect(),body=document.querySelector('.equipment-body').getBoundingClientRect();return source.top>=body.top && source.bottom<=body.bottom})()",token);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Закрыть оборудование\"]').focus();document.querySelector('[aria-label=\"Закрыть оборудование\"]').dispatchEvent(new KeyboardEvent('keydown',{key:'Tab',shiftKey:true,bubbles:true}))");
        await WaitDomAsync(core,"document.activeElement.matches('[data-equipment-inspect]')",token);
        await CaptureSmokeFrameAsync(core,"passport-source");
        var passportLayouts=await VerifyLayoutsAsync(core,token,"-passport");
        if((await core.ExecuteScriptAsync("document.querySelector('.equipment-passport').innerText.includes('INVENTED-MODEL')"))!="false")throw new InvalidOperationException("PASSPORT_INVENTED_MODEL");
        var inspection=await VerifyEquipmentInspectionAsync(core,token);
        var review=await VerifyEquipmentReviewAsync(core,token);
        if(_discoveryFixture!.MdnsRequests!=1||_discoveryFixture.Requests!=6)throw new InvalidOperationException("MDNS_FIXTURE_FLOW_MISMATCH");
        _desktopDiscovery.NotifyNetworkChanged();
        await WaitDomAsync(core,"!document.querySelector('[data-mdns-candidate]') && !document.querySelector('.equipment-target') && !!document.querySelector('.equipment-panel[data-mdns-status=none]')",token);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Закрыть оборудование\"]').click()");
        await WaitDomAsync(core,"!document.querySelector('.equipment-panel') && !document.querySelector('.workspace').hasAttribute('inert')",token);
        return new{fixture=true,lanScanned=false,udpQueries=_discoveryFixture.MdnsRequests,httpRequests=1,duplicateAdvertisementsMerged=true,txtIgnored=true,
            nativeCandidateAdoption=true,networkChangeRevoked=true,physicalIdentityConfirmed=false,
            passport=new{reportedKlipperVersion=true,unknownFieldsBeforeInspection=7,hostnameNotModel=true,sourceVisible=true,layoutChecks=passportLayouts},inspection,review};
    }

    private async Task<object> VerifyEquipmentInspectionAsync(CoreWebView2 core,CancellationToken token)
    {
        foreach(var tls in new[]{false,true}){
            using var policy=new DiscoveryWorkspace(new DiscoverySmokeFixture.PickerInventory(),true);
            var scope=policy.Configure(new("picker-fixture","192.168.50.10",["192.168.50.20"],443,tls,PrinterServiceProtocol.Moonraker));
            var passport=policy.Passport(new(scope.ScopeId,scope.Targets[0].TargetId));
            var lease=policy.BeginInspection(new(scope.ScopeId,passport.TargetId,passport.Generation,Guid.NewGuid()));
            using var consent=NativeEquipmentInspection.PickForSmoke(this,lease,controls=>{
                using var password=controls.ApiKey.SecurePassword;
                if(controls.ApiKey.IsEnabled!=tls||password.Length!=0)throw new InvalidOperationException("INSPECT_KEY_TRANSPORT_UI_POLICY");
                CaptureNativeReview(controls.Window,tls?"inspection-key-https":"inspection-key-http-disabled");controls.Window.Close();});
            if(consent is not null)throw new InvalidOperationException("INSPECT_POLICY_DECLINE_FAILED");policy.AbandonInspection(lease);
        }
        _discoveryFixture!.InspectionRendered=(controls,call)=>{
            if(!controls.ApiKey.IsEnabled)throw new InvalidOperationException("INSPECT_FIXTURE_KEY_DISABLED");
            if(call==3){controls.ApiKey.Password="bad key";controls.Allow.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                if(!controls.Window.IsVisible)throw new InvalidOperationException("INSPECT_INVALID_KEY_ACCEPTED");}
            controls.ApiKey.Password=DiscoverySmokeFixture.InspectionKey;
            CaptureNativeReview(controls.Window,"inspection-native-"+call);
            if(call==1)controls.Window.Close();else controls.Allow.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        };
        async Task Click()=>await core.ExecuteScriptAsync("document.querySelector('[data-equipment-inspect]').click()");
        await Click();await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-inspection-status=declined]')",token);
        if(_discoveryFixture.Requests!=4)throw new InvalidOperationException("INSPECT_DECLINED_SENT_HTTP");
        var arrived=_discoveryFixture.Hold();await Click();await arrived.WaitAsync(token);
        await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"Отменить опрос\"]').click()");
        await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-inspection-status=cancelled]')",token);_discoveryFixture.Release();
        await Click();await WaitDomAsync(core,"!!document.querySelector('.equipment-panel[data-inspection-status=completed]') && document.querySelector('[data-fact-key=configured-nozzle-diameter-mm]').innerText.includes('0.4') && document.querySelector('[data-fact-key=active-extruder]').innerText.includes('extruder1')",token);
        await WaitDomAsync(core,"document.querySelector('[data-fact-key=firmware-version]').innerText.includes('v0.12.0-mcu-fixture') && document.querySelector('[data-fact-key=nozzle-diameter-mm]').dataset.factState==='unknown'",token);
        if(_discoveryFixture.InspectionError is not null||_discoveryFixture.InspectionCalls!=3||_discoveryFixture.Requests!=6)throw new InvalidOperationException("INSPECT_FIXTURE_FLOW_MISMATCH");
        if((await core.ExecuteScriptAsync("document.body.innerText.includes('PRIVATE_MACRO_PAYLOAD') || document.documentElement.outerHTML.includes('"+DiscoverySmokeFixture.InspectionKey+"')"))!="false")throw new InvalidOperationException("INSPECT_RAW_CONFIG_OR_KEY_LEAK");
        if(_discoveryFixture.AuthenticatedInspections!=2)throw new InvalidOperationException("INSPECT_API_KEY_NOT_SENT");
        await core.ExecuteScriptAsync("(()=>{document.querySelectorAll('.passport-fact details').forEach(d=>d.open=true);const b=document.querySelector('.equipment-body');b.scrollTop=b.scrollHeight;})()");
        await CaptureSmokeFrameAsync(core,"inspection-success");
        return new{nativeConsentForms=3,transportPolicyForms=2,httpKeyFieldDisabled=true,httpsKeyFieldEnabled=true,declinedNoHttp=true,cancelRetry=true,httpRequests=2,authenticatedRequests=2,invalidKeyKeptDialogOpen=true,secretAbsentFromDom=true,
            activeExtruderSelected=true,primaryMcuOnly=true,configuredIsNotInstalled=true,rawConfigNotPublished=true};
    }

    private async Task<object> VerifyEquipmentReviewAsync(CoreWebView2 core,CancellationToken token)
    {
        _discoveryFixture!.ReviewRendered=(controls,call)=>{
            if(controls.Save.IsEnabled)throw new InvalidOperationException("REVIEW_DEFAULT_ENABLED");
            if(call==1&&controls.Nozzle.Text.Length!=0)throw new InvalidOperationException("REVIEW_CONFIG_AUTOFILLED");
            if(call==1){CaptureNativeReview(controls.Window,"review-native-empty");controls.Window.Close();return;}
            if(call==4){controls.NozzleMode.SelectedIndex=2;controls.MaterialMode.SelectedIndex=2;}
            else{
                if(call!=3){controls.NozzleMode.SelectedIndex=1;controls.Nozzle.Text=call==5?"0.8":"0,6";}
                controls.MaterialMode.SelectedIndex=1;controls.Material.Text=call==3?"PETG":"PLA";
            }
            if(controls.Save.IsEnabled)throw new InvalidOperationException("REVIEW_ACK_NOT_REQUIRED");
            controls.Acknowledgement.IsChecked=true;
            if(!controls.Save.IsEnabled)throw new InvalidOperationException("REVIEW_VALID_INPUT_REJECTED");
            CaptureNativeReview(controls.Window,call==2?"review-native-confirm":call==4?"review-native-withdraw":"review-native-"+call);
            if(call==5)_desktopDiscovery!.NotifyNetworkChanged();
            controls.Save.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        };
        async Task Click(){await core.ExecuteScriptAsync("document.querySelector('[data-passport-review]').click()");}
        async Task Ready(){await WaitDomAsync(core,"!!document.querySelector('[data-passport-review]:not(:disabled)') && document.querySelector('.equipment-panel').dataset.discoveryStatus==='completed'",token);
            if(_discoveryFixture.ReviewError is not null)throw new InvalidOperationException("REVIEW_NATIVE_FIXTURE_FAILED",_discoveryFixture.ReviewError);}
        await Click();await Ready();
        await WaitDomAsync(core,"document.querySelector('[data-review-notice]').innerText.includes('отменено') && document.querySelectorAll('[data-fact-state=confirmed]').length===0",token);
        await Click();await Ready();
        await WaitDomAsync(core,"document.querySelector('[data-fact-key=nozzle-diameter-mm][data-fact-state=confirmed]').innerText.includes('0.6') && document.querySelector('[data-fact-key=loaded-material-id][data-fact-state=confirmed]').innerText.includes('pla')",token);
        await WaitDomAsync(core,"!!document.querySelector('[data-nozzle-comparison=different]')",token);
        await core.ExecuteScriptAsync("(()=>{document.querySelectorAll('.passport-fact details').forEach(d=>d.open=true);const b=document.querySelector('.equipment-body');b.scrollTop=b.scrollHeight;})()");
        await CaptureSmokeFrameAsync(core,"review-confirmed");
        await VerifyLayoutsAsync(core,token,"-review");
        await Click();await Ready();
        await WaitDomAsync(core,"document.querySelector('[data-fact-key=loaded-material-id]').innerText.includes('petg') && document.querySelector('[data-fact-key=nozzle-diameter-mm]').innerText.includes('0.6')",token);
        await CaptureSmokeFrameAsync(core,"review-partial");
        await Click();await Ready();
        await WaitDomAsync(core,"document.querySelector('[data-fact-key=nozzle-diameter-mm]').dataset.factState==='unknown' && document.querySelector('[data-fact-key=loaded-material-id]').dataset.factState==='unknown' && document.querySelector('[data-fact-key=controller-software-version]').dataset.factState==='reported'",token);
        await WaitDomAsync(core,"!document.querySelector('[data-nozzle-comparison]')",token);
        await CaptureSmokeFrameAsync(core,"review-withdrawn");
        await Click();
        await WaitDomAsync(core,"!document.querySelector('.equipment-target') && !!document.querySelector('.inline-error') && !!document.querySelector('.equipment-panel[data-mdns-status=none]')",token);
        if(_discoveryFixture.ReviewError is not null||_discoveryFixture.ReviewCalls!=5)throw new InvalidOperationException("REVIEW_FIXTURE_FLOW_MISMATCH");
        return new{nativeForms=5,acknowledgementRequired=true,cancelNoChange=true,selectedFieldsOnly=true,operatorProvenance=true,withdrawal=true,networkChangeDeniedCommit=true,httpRequests=0,nozzleMismatchShown=true,noConfigurationAutofill=true,physicalIdentityConfirmed=false,canStartPrint=false};
    }
    private void CaptureNativeReview(System.Windows.Window window,string suffix)
    {
        window.UpdateLayout();var visual=window.Content as FrameworkElement??window;var dpi=VisualTreeHelper.GetDpi(visual);
        var area=new Rect(0,0,visual.ActualWidth,visual.ActualHeight);var drawing=new DrawingVisual();
        using(var context=drawing.RenderOpen())context.DrawRectangle(window.Background,null,area);
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(area.Width*dpi.DpiScaleX),(int)Math.Ceiling(area.Height*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
        bitmap.Render(drawing);bitmap.Render(visual);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output=File.Create(Path.Combine(Path.GetDirectoryName(_smokeOutput!)!,Path.GetFileNameWithoutExtension(_smokeOutput!)+"-"+suffix+".png"));encoder.Save(output);
    }

    private async Task WatchdogAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(90));
        if (!_smokeFinished)
        {
            string? diagnostic = null;
            try { diagnostic = await _view.CoreWebView2.ExecuteScriptAsync("JSON.stringify({url:location.href,state:document.readyState,title:document.title})").WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (Exception error) { diagnostic = error.GetType().Name; }
            await FinishSmokeAsync(false, new { code = "DESKTOP_SMOKE_TIMEOUT", step = _smokeStep, diagnostic });
        }
    }

    private void ShowFailure(string message) => Content = new TextBlock {
        Text = message, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(40), FontSize = 18, VerticalAlignment = VerticalAlignment.Center
    };

    private async void OnClosing(object? sender, CancelEventArgs args)
    {
        if (_closed) return;
        args.Cancel = true;
        _closed = true;
        _lifetime.Cancel();
        try { if (_runs is not null) await _runs.DisposeAsync(); }
        catch (TimeoutException) { Environment.ExitCode = 2; }
        finally
        {
            _bridge?.Dispose();
            if (_bridge is null) _desktopDiscovery?.Dispose();
            if (_discoveryFixture is not null) await _discoveryFixture.DisposeAsync();
            _reference?.Dispose();
            _models.Dispose();
            _view.Dispose();
            _lifetime.Dispose();
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}
