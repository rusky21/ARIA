using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class ProfileCatalogChecks
{
    public static async Task RunAsync(Func<string, Func<Task>, Task> test)
    {
        await test("catalog resolves checked profile bytes and exposes path-free descriptors", async () => {
            var fixture = new CatalogFixture();
            var catalog = fixture.Open();
            var snapshot = catalog.GetSnapshot();
            Check(snapshot.SchemaVersion == 1 && snapshot.Simulated && snapshot.Printers.Length == 2);
            Check(snapshot.Materials.Length == 2 && snapshot.Profiles.Length == 3);
            Check(!JsonSerializer.Serialize(snapshot).Contains("fileName", StringComparison.OrdinalIgnoreCase));
            var input = Request();
            var geometry = Geometry(input.ModelId);
            var result = await catalog.ResolveAsync(input, geometry, default);
            Check(result.ModelId == input.ModelId && result.ModelSha256 == geometry.Sha256);
            Check(result.ProfileId == "demo-petg-fdm-01" && result.ProfileVersion == "1.0.0");
            Check(result.ProfileSha256 == fixture.ProfileHash(result.ProfileId));
            Check(result.CatalogVersion == snapshot.Version && result.Source == "demo" && result.Simulated);
            Check(result.UnitsConfirmed && result.BuildVolumeMm.SequenceEqual(new double[] { 220, 220, 250 }));
            Check(result.LayerHeightMm == .2 && result.InfillPercent == 30);
            Check(result.NozzleTemperatureC == 240 && result.BedTemperatureC == 80);
            var pla = await catalog.ResolveAsync(input with { MaterialId = "demo-pla", PrinterId = "demo-fdm-02" }, geometry, default);
            Check(pla.ProfileId == "demo-pla-fdm-02" && pla.NozzleTemperatureC == 210 && pla.BedTemperatureC == 60);
        });
        await test("catalog snapshots and profile resolution own independent nested arrays", async () => {
            var catalog = new CatalogFixture().Open();
            var exposed = catalog.GetSnapshot();
            exposed.Printers[0].BuildVolumeMm[0] = -1;
            exposed.Printers[0].MaterialIds[0] = "tampered";
            exposed.Printers[1] = exposed.Printers[0];
            exposed.Materials[0] = exposed.Materials[0] with { Name = "tampered" };
            exposed.Profiles[0] = exposed.Profiles[0] with { Sha256 = new string('0', 64) };
            var again = catalog.GetSnapshot();
            Check(again.Printers[0].BuildVolumeMm[0] == 220 && again.Printers[0].MaterialIds[0] == "demo-pla");
            Check(again.Printers[1].Id == "demo-fdm-02" && again.Materials[0].Name != "tampered");
            Check(again.Profiles[0].Sha256 != new string('0', 64));
            var request = Request();
            var geometry = Geometry(request.ModelId);
            var first = await catalog.ResolveAsync(request, geometry, default);
            first.BuildVolumeMm[0] = -1;
            if (first.Warnings.Length > 0) first.Warnings[0] = "tampered";
            var second = await catalog.ResolveAsync(request, geometry, default);
            Check(second.BuildVolumeMm[0] == 220 && !second.Warnings.Contains("tampered"));
            Check(geometry.DimensionsMm.SequenceEqual(new double[] { 10, 20, 30 }));
        });
        await test("catalog rejects manifest changes against the pinned expected digest", async () => {
            var fixture = new CatalogFixture();
            var expected = fixture.ManifestHash;
            fixture.Manifest["version"] = "1.0.1";
            fixture.WriteManifest();
            await Reject("CATALOG_REJECTED", () => Task.FromResult(new ProfileCatalog(fixture.Root, expected)));
            await Reject("CATALOG_REJECTED", () => Task.FromResult(new ProfileCatalog(fixture.Root, new string('z', 64))));
        });
        await test("catalog rejects root traversal UNC normalization ADS and arbitrary demo replacement", async () => {
            var fixture = new CatalogFixture();
            foreach (var root in new[] {
                Path.Combine(fixture.Root, "..", Path.GetFileName(fixture.Root)),
                @"\\server\share", "//server/share", fixture.Root + ":stream"
            }) await Reject("CATALOG_REJECTED", () => Task.FromResult(new ProfileCatalog(root, fixture.ManifestHash)));
            await Reject("CATALOG_REJECTED", () => Task.FromResult(DemoProfileCatalog.Create(fixture.Root)));
        });
        await test("catalog rechecks selected profile bytes after initialization", async () => {
            var fixture = new CatalogFixture();
            var catalog = fixture.Open();
            File.AppendAllText(fixture.ProfileFile("demo-petg-fdm-01"), "\npost_process = calc.exe\n");
            var request = Request();
            await Reject("PROFILE_REJECTED", () => catalog.ResolveAsync(request, Geometry(request.ModelId), default));
        });
        await test("catalog rejects missing and initially corrupted profile files", async () => {
            var missing = new CatalogFixture();
            File.Delete(missing.ProfileFile("demo-petg-fdm-01"));
            await Reject("PROFILE_REJECTED", () => Task.FromResult(missing.Open()));
            var altered = new CatalogFixture();
            File.AppendAllText(altered.ProfileFile("demo-pla-fdm-02"), "\n# replacement\n");
            await Reject("PROFILE_REJECTED", () => Task.FromResult(altered.Open()));
        });
        await test("catalog denies unknown IDs and incompatible printer material pairs", async () => {
            var catalog = new CatalogFixture().Open();
            var request = Request();
            foreach (var invalid in new[] {
                request with { PrinterId = "unknown-printer" },
                request with { MaterialId = "unknown-material" },
                request with { PrinterId = "demo-fdm-02" },
                request with { MaterialId = "../profile.ini" }
            }) await Reject("PROFILE_REJECTED", () => catalog.ResolveAsync(invalid, Geometry(request.ModelId), default));
        });
        await test("catalog requires explicit millimeter confirmation", async () => {
            var catalog = new CatalogFixture().Open();
            var request = Request() with { UnitsConfirmed = false };
            await Reject("UNITS_UNCONFIRMED", () => catalog.ResolveAsync(request, Geometry(request.ModelId), default));
        });
        await test("catalog compares build volume per imported axis without rotating the model", async () => {
            var catalog = new CatalogFixture().Open();
            var request = Request();
            var geometry = Geometry(request.ModelId);
            foreach (var dimensions in new double[][] { [220.001, 20, 30], [20, 220.001, 30], [20, 30, 250.001], [221, 10, 10] })
                await Reject("BUILD_VOLUME_EXCEEDED", () => catalog.ResolveAsync(request, geometry with { DimensionsMm = dimensions }, default));
            var exact = await catalog.ResolveAsync(request, geometry with { DimensionsMm = [220, 220, 250] }, default);
            Check(exact.BuildVolumeMm.SequenceEqual(new double[] { 220, 220, 250 }));
            var small = request with { PrinterId = "demo-fdm-02", MaterialId = "demo-pla" };
            await Reject("BUILD_VOLUME_EXCEEDED", () => catalog.ResolveAsync(small, geometry with { DimensionsMm = [120, 120, 120.001] }, default));
        });
        await test("catalog rejects open nonmanifold and inconsistently wound geometry", async () => {
            var catalog = new CatalogFixture().Open();
            var request = Request();
            var geometry = Geometry(request.ModelId);
            foreach (var invalid in new[] {
                geometry with { Topology = new(3, 0, 0, false), Watertight = false },
                geometry with { Topology = new(0, 1, 0, false), Watertight = false },
                geometry with { Topology = new(0, 0, 3, true) },
                geometry with { Watertight = false },
                geometry with { HasSelfIntersections = true }
            }) await Reject("GEOMETRY_REJECTED", () => catalog.ResolveAsync(request, invalid, default));
        });
        await test("catalog rejects foreign or malformed geometry and preserves unchecked warnings", async () => {
            var catalog = new CatalogFixture().Open();
            var request = Request();
            var geometry = Geometry(request.ModelId);
            foreach (var invalid in new[] {
                geometry with { ModelId = Guid.NewGuid() },
                geometry with { Sha256 = "bad" },
                geometry with { DimensionsMm = [10, 20] },
                geometry with { DimensionsMm = [0, 20, 30] },
                geometry with { DimensionsMm = [double.NaN, 20, 30] },
                geometry with { DimensionsMm = [double.PositiveInfinity, 20, 30] },
                geometry with { Units = "meters" }
            }) await Reject("GEOMETRY_REJECTED", () => catalog.ResolveAsync(request, invalid, default));
            var result = await catalog.ResolveAsync(request, geometry, default);
            Check(result.Warnings.Length > 0 && geometry.HasSelfIntersections is null && geometry.Watertight is null);
        });
        await test("catalog honors pre-cancellation without returning a profile", async () => {
            var catalog = new CatalogFixture().Open();
            var request = Request();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try { await catalog.ResolveAsync(request, Geometry(request.ModelId), cancelled.Token); throw new InvalidOperationException("Expected cancellation"); }
            catch (OperationCanceledException) { }
        });
        await test("catalog rejects executable INI features even when their hashes are trusted by the test fixture", async () => {
            foreach (var line in new[] {
                "post_process = calc.exe", "start_gcode = G28", "end_gcode = M112", "before_layer_gcode = M117 unsafe",
                "include = other.ini", "inherits = system", "unknown_key = 1", "[profile]", "url = https://example.invalid/profile.ini"
            }) {
                var fixture = new CatalogFixture();
                fixture.SetProfileContent("demo-petg-fdm-01", CatalogFixture.PetgIni + line + "\n");
                await Reject("PROFILE_REJECTED", () => Task.FromResult(fixture.Open()));
            }
        });
        await test("catalog rejects duplicate missing and multi-extruder INI parameters", async () => {
            foreach (var content in new[] {
                CatalogFixture.PetgIni + "temperature = 240\n",
                CatalogFixture.PetgIni.Replace("bed_temperature = 80\n", ""),
                CatalogFixture.PetgIni.Replace("temperature = 240", "temperature = 240,240"),
                CatalogFixture.PetgIni.Replace("temperature = 240", "temperature = 240; calc.exe"),
                CatalogFixture.PetgIni.Replace("layer_height = 0.2", "layer_height = NaN"),
                CatalogFixture.PetgIni.Replace("layer_height = 0.2", "layer_height = 0,2")
            }) {
                var fixture = new CatalogFixture();
                fixture.SetProfileContent("demo-petg-fdm-01", content);
                await Reject("PROFILE_REJECTED", () => Task.FromResult(fixture.Open()));
            }
        });
        await test("catalog rejects out-of-range INI values despite a matching digest", async () => {
            foreach (var (before, after) in new[] {
                ("layer_height = 0.2", "layer_height = 0"), ("layer_height = 0.2", "layer_height = 1.01"),
                ("fill_density = 30%", "fill_density = 101%"), ("fill_density = 30%", "fill_density = -1%"),
                ("temperature = 240", "temperature = 351"), ("temperature = 240", "temperature = 200"),
                ("bed_temperature = 80", "bed_temperature = 151"), ("bed_temperature = 80", "bed_temperature = 20"),
                ("temperature = 240", "temperature = 240.5")
            }) {
                var fixture = new CatalogFixture();
                fixture.SetProfileContent("demo-petg-fdm-01", CatalogFixture.PetgIni.Replace(before, after));
                await Reject("PROFILE_REJECTED", () => Task.FromResult(fixture.Open()));
            }
        });
        await test("catalog bounds INI files before parsing", async () => {
            var fixture = new CatalogFixture();
            fixture.SetProfileContent("demo-petg-fdm-01", CatalogFixture.PetgIni + "#" + new string('x', 16 * 1024));
            await Reject("PROFILE_REJECTED", () => Task.FromResult(fixture.Open()));
        });
        await test("catalog rejects malformed unknown duplicate and missing JSON fields", async () => {
            foreach (var mutate in new Func<string, string>[] {
                _ => "{", value => value[..^1],
                value => value.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 1, \"schemaVersion\": 1"),
                value => value.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 1, \"unknown\": true"),
                value => value.Replace("\"name\": \"Printer One\"", "\"name\": \"Printer One\", \"name\": \"duplicate\""),
                value => value.Replace("\"name\": \"Printer One\"", "\"name\": \"Printer One\", \"path\": \"any\"")
            }) {
                var fixture = new CatalogFixture();
                fixture.WriteRawManifest(mutate(fixture.Manifest.ToJsonString(ContractJson.Options)));
                await Reject("CATALOG_REJECTED", () => Task.FromResult(fixture.Open()));
            }
            var missing = new CatalogFixture();
            missing.Manifest.Remove("materials");
            missing.WriteManifest();
            await Reject("CATALOG_REJECTED", () => Task.FromResult(missing.Open()));
        });
        await test("catalog rejects invalid metadata and ambiguous profile selection", async () => {
            foreach (var mutate in new Action<JsonObject>[] {
                json => json["schemaVersion"] = 2,
                json => json["simulated"] = false,
                json => json["version"] = "latest",
                json => json["printers"]![0]!["id"] = "../printer",
                json => json["printers"]![0]!["buildVolumeMm"] = new JsonArray(220, 0, 250),
                json => json["materials"]![0]!["minimumNozzleTemperatureC"] = 400,
                json => json["materials"]![0]!["maximumNozzleTemperatureC"] = 351,
                json => json["materials"]![0]!["maximumBedTemperatureC"] = 151,
                json => json["profiles"]![0]!["version"] = "01.0.0",
                json => json["profiles"]![0]!["sha256"] = new string('G', 64),
                json => json["profiles"]![0]!["printerId"] = "missing-printer",
                json => json["profiles"]![0]!["materialId"] = "missing-material",
                json => ((JsonArray)json["printers"]!).Add(json["printers"]![0]!.DeepClone()),
                json => ((JsonArray)json["profiles"]!).Add(json["profiles"]![0]!.DeepClone()),
                json => json["profiles"]![2]!["printerId"] = "demo-fdm-01",
                json => json["profiles"]!.AsArray().RemoveAt(2)
            }) {
                var fixture = new CatalogFixture();
                mutate(fixture.Manifest);
                fixture.WriteManifest();
                await Reject("CATALOG_REJECTED", () => Task.FromResult(fixture.Open()));
            }
        });
        await test("catalog bounds manifest bytes and collection counts", async () => {
            var large = new CatalogFixture();
            large.WriteRawManifest("{\"padding\":\"" + new string('x', 128 * 1024) + "\"}");
            await Reject("CATALOG_REJECTED", () => Task.FromResult(large.Open()));
            var empty = new CatalogFixture();
            empty.Manifest["profiles"] = new JsonArray();
            empty.WriteManifest();
            await Reject("CATALOG_REJECTED", () => Task.FromResult(empty.Open()));
            var many = new CatalogFixture();
            var printers = (JsonArray)many.Manifest["printers"]!;
            for (var index = 0; index < 17; index++) {
                var copy = printers[0]!.DeepClone();
                copy["id"] = "extra-" + index;
                printers.Add(copy);
            }
            many.WriteManifest();
            await Reject("CATALOG_REJECTED", () => Task.FromResult(many.Open()));
        });
        await test("catalog rejects traversal rooted UNC ADS and alternate profile paths", async () => {
            foreach (var name in new[] {
                "../demo-petg-fdm-01.ini", "profiles/../demo-petg-fdm-01.ini", "profiles/demo-petg-fdm-01.ini:stream",
                @"\\server\share\demo-petg-fdm-01.ini", @"C:\profiles\demo-petg-fdm-01.ini", "/profiles/demo-petg-fdm-01.ini",
                "profiles/other.ini", "profiles/demo-petg-fdm-01.ini/extra"
            }) {
                var fixture = new CatalogFixture();
                fixture.Profile("demo-petg-fdm-01")["fileName"] = name;
                fixture.WriteManifest();
                await Reject("CATALOG_REJECTED", () => Task.FromResult(fixture.Open()));
            }
        });
        await test("catalog rejects symbolic profile directories when the OS permits creating them", async () => {
            var fixture = new CatalogFixture();
            var profiles = Path.Combine(fixture.Root, "profiles");
            var real = Path.Combine(fixture.Root, "profile-target");
            Directory.Move(profiles, real);
            try { Directory.CreateSymbolicLink(profiles, real); }
            catch (UnauthorizedAccessException) { Console.WriteLine("SKIP symbolic-link setup: privilege unavailable"); return; }
            catch (IOException) { Console.WriteLine("SKIP symbolic-link setup: OS policy unavailable"); return; }
            await Reject("CATALOG_REJECTED", () => Task.FromResult(fixture.Open()));
        });
        await RunGuardChecks(test);
    }

    public static Task<ProfileResolution> ResolutionAsync(RunRequest request, GeometryReport geometry)
        => new CatalogFixture().Open().ResolveAsync(request, geometry, default);

    private static async Task RunGuardChecks(Func<string, Func<Task>, Task> test)
    {
        await test("pipeline requires exactly one profile resolution inside the material tool", async () => {
            var request = Request();
            var geometry = Geometry(request.ModelId);
            var profile = await ResolutionAsync(request, geometry);
            var missing = MaterialGuard(request, geometry, profile, out var call);
            RejectSync("PIPELINE_CONTRACT", () => missing.Validate(new ToolCompletedEvent(new(call, "resolve_material", "Готово"))));
            var outside = new PipelineEventGuard(request, geometry.Sha256, profile);
            RejectSync("PIPELINE_CONTRACT", () => outside.Validate(new ProfileResolvedEvent(profile)));
            var duplicate = MaterialGuard(request, geometry, profile, out _);
            duplicate.Validate(new ProfileResolvedEvent(profile));
            RejectSync("PIPELINE_CONTRACT", () => duplicate.Validate(new ProfileResolvedEvent(profile)));
            var unbound = MaterialGuard(request, geometry, null, out _);
            RejectSync("PIPELINE_CONTRACT", () => unbound.Validate(new ProfileResolvedEvent(profile)));
        });
        await test("pipeline rejects foreign profile identities and forged trusted-profile metadata", async () => {
            var request = Request();
            var geometry = Geometry(request.ModelId);
            var profile = await ResolutionAsync(request, geometry);
            foreach (var forged in new[] {
                profile with { ModelId = Guid.NewGuid() }, profile with { ModelSha256 = new string('b', 64) },
                profile with { ProfileId = "other-profile" }, profile with { ProfileVersion = "1.0.1" },
                profile with { ProfileSha256 = new string('c', 64) }, profile with { CatalogVersion = "1.0.1" },
                profile with { PrinterId = "demo-fdm-02" }, profile with { MaterialId = "demo-pla" },
                profile with { Source = "forged" }, profile with { Simulated = false }, profile with { UnitsConfirmed = false },
                profile with { BuildVolumeMm = [221, 220, 250] }, profile with { LayerHeightMm = .3 },
                profile with { InfillPercent = 31 }, profile with { NozzleTemperatureC = 241 }, profile with { BedTemperatureC = 81 },
                profile with { Warnings = ["forged"] }
            }) {
                var guard = MaterialGuard(request, geometry, profile, out _);
                RejectSync("PIPELINE_CONTRACT", () => guard.Validate(new ProfileResolvedEvent(forged)));
            }
        });
        await test("pipeline artifact must retain the independently resolved profile and exact parameters", async () => {
            var request = Request();
            var geometry = Geometry(request.ModelId);
            var profile = await ResolutionAsync(request, geometry);
            var result = Artifact(request, profile);
            foreach (var forged in new[] {
                result with { ProfileId = "other-profile" }, result with { ProfileSha256 = new string('d', 64) },
                result with { LayerHeightMm = .21 }, result with { InfillPercent = 35 },
                result with { NozzleTemperatureC = 250 }, result with { BedTemperatureC = 85 }
            }) {
                var guard = ArtifactGuard(request, geometry, profile);
                RejectSync("PIPELINE_CONTRACT", () => guard.Validate(new ArtifactCreatedEvent(forged)));
            }
            var happy = ArtifactGuard(request, geometry, profile);
            happy.Validate(new ArtifactCreatedEvent(result));
            happy.Validate(new RunCompletedEvent(new()));
        });
        await test("coordinator policy failures never publish a profile artifact or successful completion", async () => {
            foreach (var scenario in new[] { "units", "volume", "compatibility", "geometry" }) {
                using var models = new SessionModels();
                var bytes = StlValidationChecks.Tetrahedron(scenario == "volume" ? 221 : 10);
                if (scenario == "geometry") bytes = bytes[..(84 + 3 * 50)];
                if (scenario == "geometry") System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(80, 4), 3);
                var model = await models.ImportAsync("policy.stl", bytes);
                var request = Request(model.ModelId) with {
                    UnitsConfirmed = scenario != "units",
                    PrinterId = scenario == "compatibility" ? "demo-fdm-02" : "demo-fdm-01"
                };
                await using var coordinator = new RunCoordinator(models, catalog: new CatalogFixture().Open());
                var events = new List<McpEvent>();
                await foreach (var item in coordinator.Start(request, "success", default)) events.Add(item);
                Check(events.Last() is RunFailedEvent && events.Count(item => item is RunFailedEvent) == 1);
                Check(!events.Any(item => item is ProfileResolvedEvent or ArtifactCreatedEvent or RunCompletedEvent));
                Check(!events.OfType<ToolStartedEvent>().Any(item => item.Payload.ToolName == "slice_engine"));
                Check(events.Select(item => item.Sequence).SequenceEqual(Enumerable.Range(1, events.Count)));
                var code = scenario switch { "units" => "UNITS_UNCONFIRMED", "volume" => "BUILD_VOLUME_EXCEEDED", "compatibility" => "PROFILE_REJECTED", _ => "GEOMETRY_REJECTED" };
                Check(events.OfType<ToolFailedEvent>().Single().Payload.Code == code);
            }
        });
        await test("coordinator independently denies a profile fabricated by the injected pipeline", async () => {
            using var models = new SessionModels();
            var model = await models.ImportAsync("real.stl", StlValidationChecks.Tetrahedron());
            var request = Request(model.ModelId);
            var catalog = new CatalogFixture().Open();
            var profile = await catalog.ResolveAsync(request, model.Geometry, default);
            var geometryCall = Guid.NewGuid();
            var materialCall = Guid.NewGuid();
            await using var coordinator = new RunCoordinator(models, new FakePipeline([
                new ToolStartedEvent(new(geometryCall, "analyze_geometry")), new GeometryAnalyzedEvent(model.Geometry),
                new ToolCompletedEvent(new(geometryCall, "analyze_geometry", "Готово")),
                new ToolStartedEvent(new(materialCall, "resolve_material")),
                new ProfileResolvedEvent(profile with { NozzleTemperatureC = 300 })
            ]), catalog);
            var events = new List<McpEvent>();
            await foreach (var item in coordinator.Start(request, "success", default)) events.Add(item);
            Check(events.Last() is RunFailedEvent && !events.Any(item => item is ProfileResolvedEvent or ArtifactCreatedEvent or RunCompletedEvent));
        });
        await test("coordinator rejects forged geometry metadata even when model identity and hash are correct", async () => {
            using var models = new SessionModels();
            var model = await models.ImportAsync("owned.stl", StlValidationChecks.Tetrahedron());
            foreach (var forged in new[] {
                model.Geometry with { DimensionsMm = [1, 2, 3] },
                model.Geometry with { TriangleCount = model.Geometry.TriangleCount + 1 },
                model.Geometry with { Topology = new(3, 0, 0, false), Watertight = false }
            }) {
                Check(forged.ModelId == model.ModelId && forged.Sha256 == model.Sha256);
                var call = Guid.NewGuid();
                await using var coordinator = new RunCoordinator(models, new FakePipeline([
                    new ToolStartedEvent(new(call, "analyze_geometry")), new GeometryAnalyzedEvent(forged),
                    new ToolCompletedEvent(new(call, "analyze_geometry", "Готово"))
                ]), new CatalogFixture().Open());
                var events = new List<McpEvent>();
                await foreach (var item in coordinator.Start(Request(model.ModelId), "success", default)) events.Add(item);
                Check(events.Last() is RunFailedEvent && events.Count(item => item is RunFailedEvent) == 1);
                Check(!events.Any(item => item is GeometryAnalyzedEvent or ProfileResolvedEvent or ArtifactCreatedEvent or RunCompletedEvent));
                Check(events.Select(item => item.Sequence).SequenceEqual(Enumerable.Range(1, events.Count)));
            }
        });
    }

    private static PipelineEventGuard MaterialGuard(RunRequest request, GeometryReport geometry, ProfileResolution? profile, out Guid materialCall)
    {
        var guard = new PipelineEventGuard(request, geometry.Sha256, profile);
        var geometryCall = Guid.NewGuid();
        guard.Validate(new ToolStartedEvent(new(geometryCall, "analyze_geometry")));
        guard.Validate(new GeometryAnalyzedEvent(geometry));
        guard.Validate(new ToolCompletedEvent(new(geometryCall, "analyze_geometry", "Готово")));
        materialCall = Guid.NewGuid();
        guard.Validate(new ToolStartedEvent(new(materialCall, "resolve_material")));
        return guard;
    }

    private static PipelineEventGuard ArtifactGuard(RunRequest request, GeometryReport geometry, ProfileResolution profile)
    {
        var guard = MaterialGuard(request, geometry, profile, out var materialCall);
        guard.Validate(new ProfileResolvedEvent(profile));
        guard.Validate(new ToolCompletedEvent(new(materialCall, "resolve_material", "Готово")));
        var sliceCall = Guid.NewGuid();
        guard.Validate(new ToolStartedEvent(new(sliceCall, "slice_engine")));
        guard.Validate(new ToolCompletedEvent(new(sliceCall, "slice_engine", "Готово")));
        return guard;
    }

    private static RunResult Artifact(RunRequest request, ProfileResolution profile) => new(Guid.NewGuid(), request.ModelId,
        request.Revision, request.MaterialId, request.PrinterId, true, profile.LayerHeightMm, profile.InfillPercent,
        profile.NozzleTemperatureC, profile.BedTemperatureC, "Учебный результат", profile.ProfileId, profile.ProfileSha256);

    private static RunRequest Request(Guid? modelId = null) => new(Guid.NewGuid(), modelId ?? Guid.NewGuid(), 1,
        "Учебная подготовка", "demo-petg", "demo-fdm-01", UnitsConfirmed: true);

    private static GeometryReport Geometry(Guid modelId) => new(modelId, new string('a', 64), 4, [10, 20, 30], null, null,
        ["Единицы не заданы в STL."], "binary", "assumed-mm", new(0, 0, 0, true));

    private static void Check(bool condition, string message = "Catalog assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task Reject(string code, Func<Task> action)
    {
        try { await action(); throw new InvalidOperationException($"Expected {code} rejection"); }
        catch (PolicyException error) { Check(error.Code == code, $"Expected {code}, got {error.Code}: {error.Message}"); }
    }

    private static void RejectSync(string code, Action action)
    {
        try { action(); throw new InvalidOperationException($"Expected {code} rejection"); }
        catch (PolicyException error) { Check(error.Code == code, $"Expected {code}, got {error.Code}: {error.Message}"); }
    }

    private sealed class CatalogFixture
    {
        public const string PetgIni = "layer_height = 0.2\nfill_density = 30%\ntemperature = 240\nbed_temperature = 80\n";
        private const string PlaIni = "layer_height = 0.2\nfill_density = 30%\ntemperature = 210\nbed_temperature = 60\n";
        public string Root { get; }
        public JsonObject Manifest { get; }
        public string ManifestHash => Hash(File.ReadAllBytes(Path.Combine(Root, "catalog.json")));

        public CatalogFixture()
        {
            var workspace = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(workspace.FullName, "package.json")) || !Directory.Exists(Path.Combine(workspace.FullName, "native")))
                workspace = workspace.Parent ?? throw new InvalidOperationException("Workspace root missing");
            Root = Path.Combine(workspace.FullName, ".desktop-runtime", "catalog-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "profiles"));
            foreach (var id in new[] { "demo-pla-fdm-01", "demo-petg-fdm-01", "demo-pla-fdm-02" })
                File.WriteAllText(ProfileFile(id), id.Contains("petg", StringComparison.Ordinal) ? PetgIni : PlaIni, new UTF8Encoding(false));
            Manifest = JsonSerializer.SerializeToNode(new {
                schemaVersion = 1, catalogId = "demo-catalog", version = "1.0.0", simulated = true,
                printers = new[] {
                    new { id = "demo-fdm-01", name = "Printer One", buildVolumeMm = new double[] { 220, 220, 250 }, materialIds = new[] { "demo-pla", "demo-petg" }, simulated = true },
                    new { id = "demo-fdm-02", name = "Printer Two", buildVolumeMm = new double[] { 120, 120, 120 }, materialIds = new[] { "demo-pla" }, simulated = true }
                },
                materials = new[] {
                    new { id = "demo-pla", name = "PLA", minimumNozzleTemperatureC = 190, maximumNozzleTemperatureC = 230, minimumBedTemperatureC = 40, maximumBedTemperatureC = 70, simulated = true },
                    new { id = "demo-petg", name = "PETG", minimumNozzleTemperatureC = 220, maximumNozzleTemperatureC = 260, minimumBedTemperatureC = 60, maximumBedTemperatureC = 90, simulated = true }
                },
                profiles = new[] { ProfileNode("demo-pla-fdm-01", "demo-fdm-01", "demo-pla"),
                    ProfileNode("demo-petg-fdm-01", "demo-fdm-01", "demo-petg"), ProfileNode("demo-pla-fdm-02", "demo-fdm-02", "demo-pla") }
            }, ContractJson.Options)!.AsObject();
            WriteManifest();
        }

        public ProfileCatalog Open() => new(Root, ManifestHash);
        public string ProfileFile(string id) => Path.Combine(Root, "profiles", id + ".ini");
        public string ProfileHash(string id) => Hash(File.ReadAllBytes(ProfileFile(id)));
        public JsonObject Profile(string id) => Manifest["profiles"]!.AsArray().Select(item => item!.AsObject()).Single(item => item["id"]!.GetValue<string>() == id);
        public void WriteManifest() => WriteRawManifest(Manifest.ToJsonString(ContractJson.Options));
        public void WriteRawManifest(string content) => File.WriteAllText(Path.Combine(Root, "catalog.json"), content, new UTF8Encoding(false));
        public void SetProfileContent(string id, string content)
        {
            File.WriteAllText(ProfileFile(id), content, new UTF8Encoding(false));
            Profile(id)["sha256"] = ProfileHash(id);
            WriteManifest();
        }
        private object ProfileNode(string id, string printerId, string materialId) => new {
            id, version = "1.0.0", sha256 = ProfileHash(id), printerId, materialId, simulated = true,
            source = "demo", fileName = "profiles/" + id + ".ini"
        };
        private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
