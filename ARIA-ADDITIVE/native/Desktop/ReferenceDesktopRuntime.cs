using System.IO;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;
using Aria.Additive.Mcp;

namespace Aria.Additive.Desktop;

public sealed class ReferenceDesktopRuntime : IDisposable
{
    public ReferenceArtifactStore Artifacts { get; } = new();
    public ReferenceStatus Status { get; private set; } = new(false, "Комплект CLI не подготовлен. Демо доступно.", new ReferenceProfileCatalog().GetSnapshot(), ReferenceSliceEngine.ModelSha256);
    public ReferenceRunServices? Services { get; private set; }
    public ReferenceMcpSessions? Mcp { get; private set; }

    public ReferenceDesktopRuntime(string applicationRoot, string dataRoot, SessionModels models)
    {
        try
        {
            var reference = Path.Combine(applicationRoot, "reference");
            var slicer = Path.Combine(applicationRoot, "slicer", "prusaslicer-2.9.6");
            var worker = Path.Combine(applicationRoot, "worker");
            var gateManifest = ProcessPolicy.RequireRegularFile(reference, Path.Combine(reference, "gate-build-manifest.json"));
            if (new FileInfo(gateManifest).Length > 16 * 1024) return;
            var files = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(gateManifest)) ?? throw new JsonException();
            string[] names = ["Aria.Additive.WorkerGate.exe", "Aria.Additive.WorkerGate.dll", "Aria.Additive.Core.dll",
                "Aria.Additive.Contracts.dll", "Aria.Additive.WorkerGate.deps.json", "Aria.Additive.WorkerGate.runtimeconfig.json"];
            if (files.Count != names.Length || names.Any(name => !files.TryGetValue(name, out var hash) ||
                hash.Length != 64 || hash.Any(value => !Uri.IsHexDigit(value)) || !File.Exists(Path.Combine(worker, name))) ||
                !File.Exists(Path.Combine(slicer, "prusa-slicer-console.exe"))) return;
            var catalog = new ReferenceProfileCatalog();
            var profile = Path.Combine(reference, "reference-fff.ini");
            Directory.CreateDirectory(dataRoot);
            var engine = new ReferenceSliceEngine(models, Artifacts,
                new ContainedProcessRunner(new(Path.Combine(worker, "Aria.Additive.WorkerGate.exe"), files)), slicer,
                Path.Combine(reference, "prusaslicer-2.9.6-files.json"), profile, Path.Combine(dataRoot, "reference-jobs"));
            Mcp = new(request => new ReferenceToolSession(models, catalog,
                (input, progress, token) => engine.SliceAsync(input, progress, token), profile, request));
            Services = new(catalog, new ReferenceRunPipeline(models, catalog, engine, profile, Mcp), Artifacts);
            Status = new(true, "MCP в host · PrusaSlicer 2.9.6 · только встроенная втулка · временные файлы на диске · физическая печать закрыта", catalog.GetSnapshot(), ReferenceSliceEngine.ModelSha256);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PolicyException or JsonException)
        { /* No cloud or demo substitution for a requested real run. */ }
    }

    public void Dispose() => Artifacts.Dispose();
}
