using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

if (args.Length != 1 || !Path.IsPathFullyQualified(args[0])) throw new ArgumentException("Expected prepared workspace root.");
var root = Path.GetFullPath(args[0]);
var reports = Path.Combine(root, "artifacts");
Directory.CreateDirectory(reports);
var reportPath = Path.Combine(reports, "sprint-4-slicer-benchmark.json");
await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { ok = false, state = "running", checkedAtUtc = DateTimeOffset.UtcNow }));
var gateRoot = Path.Combine(root, "native", "WorkerGate", "bin", "Release", "net10.0");
// Written by slicer-benchmark.mjs immediately after the trusted local build. Not a production trust anchor.
var gateFiles = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(Path.Combine(root, ".vendor-cache", "gate-build-manifest.json")))!;
var runner = new ContainedProcessRunner(new(Path.Combine(gateRoot, "Aria.Additive.WorkerGate.exe"), gateFiles));
using var models = new SessionModels();
using var artifacts = new ReferenceArtifactStore();
var bytes = await File.ReadAllBytesAsync(Path.Combine(root, "public", "demo", "flange.stl"));
var model = await models.ImportAsync("flange.stl", bytes);
CryptographicOperations.ZeroMemory(bytes);
var profile = Path.Combine(root, "reference", "reference-fff.ini");
var jobParent = Path.Combine(root, ".slicer-jobs");
Directory.CreateDirectory(jobParent);
var jobs = Path.Combine(jobParent, "reference");
var engine = new ReferenceSliceEngine(models, artifacts, runner,
    Path.Combine(root, "vendor", "prusaslicer-2.9.6", "PrusaSlicer-2.9.6"),
    Path.Combine(root, "reference", "prusaslicer-2.9.6-files.json"), profile, jobs);
var run = Guid.NewGuid();
var request = new SliceRequest(run, new(model.ModelId, model.Sha256, model.Geometry),
    new("reference-fff", ReferenceSliceEngine.ProfileSha256, profile, "reference-fff", "reference-pla"));
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(110));
var elapsed = Stopwatch.StartNew();
SliceArtifact artifact;
try { artifact = await engine.SliceAsync(request, timeout.Token); }
catch (Exception error)
{
    await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { ok = false, state = "failed",
        code = error is PolicyException policy ? policy.Code : error.GetType().Name, checkedAtUtc = DateTimeOffset.UtcNow }));
    throw;
}
elapsed.Stop();
var gcode = artifacts.CopyContent(artifact.ArtifactId);
try
{
    var inspection = ReferenceGcodeValidator.Inspect(gcode);
    if (artifact.Sha256 != Convert.ToHexStringLower(SHA256.HashData(gcode)) || artifact.ModelId != model.ModelId ||
        artifact.RunId != run || artifact.ModelSha256 != model.Sha256 || Directory.EnumerateFileSystemEntries(jobs).Any())
        throw new InvalidOperationException("Benchmark provenance or cleanup failed.");
    var output = Path.Combine(reports, "sprint-4-reference.gcode");
    // Explicit developer export of public synthetic data; private models are denied by the engine.
    await File.WriteAllBytesAsync(output, gcode);
    var report = new {
        ok = true, checkedAtUtc = DateTimeOffset.UtcNow, purpose = "reference-only", simulated = false,
        artifact, inspection, elapsedMilliseconds = elapsed.Elapsed.TotalMilliseconds,
        bundleManifestSha256 = ReferenceSliceEngine.ManifestSha256, stagedFilesRemoved = true,
        limitations = new[] { "Not approved for physical printing", "Desktop slice_engine still simulated",
            "No restricted process identity, network denial or hard disk quota", "Limited reference G-code grammar, not firmware certification",
            "Temporary synthetic STL/profile/G-code are disk-backed; deletion is not secure erase" }
    };
    await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(report, ContractJson.Options));
    Console.WriteLine(JsonSerializer.Serialize(report, ContractJson.Options));
}
finally { CryptographicOperations.ZeroMemory(gcode); }
