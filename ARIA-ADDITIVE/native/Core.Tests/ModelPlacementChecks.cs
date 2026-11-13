using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class ModelPlacementChecks
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.Parse("2026-10-24T12:00:00Z"); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Catalog : IProfileCatalog
    {
        public string Version = "fixture-1"; public double[] Bed = [200, 200, 200]; public bool Simulated = true;
        public CatalogSnapshot GetSnapshot() => new(1, "fixture", Version, Simulated,
            [new("fixture-printer", "Fixture", Bed.ToArray(), [], Simulated)], [], []);
        public Task<ProfileResolution> ResolveAsync(RunRequest request, GeometryReport geometry, CancellationToken token) => throw new NotSupportedException();
    }
    private static void Check(bool value) { if (!value) throw new InvalidOperationException("Model placement assertion failed."); }
    private static async Task Reject(string code, Func<Task> action) { try { await action(); } catch (PolicyException e) { Check(e.Code == code); return; } throw new InvalidOperationException("Expected " + code); }
    private static Task Reject(string code, Action action) => Reject(code, () => { action(); return Task.CompletedTask; });
    private static ModelPlacementAnalysis Analyze(ModelPlacementWorkspace workspace, Guid id, int revision = 1) => workspace.Analyze(new(id, revision, "fixture-printer", true, 2));
    private static ModelPlacementApplyRequest Select(ModelPlacementAnalysis a) => new(a.AnalysisId, a.Candidates.First(c => c.OrientationId != "axis-00").OrientationId, a.Revision);

    public static async Task RunAsync(Func<string, Func<Task>, Task> test)
    {
        await test("owned rotation applies all 23 nonidentity rotations to binary and precise ASCII without changing source", async () => {
            foreach (var ascii in new[] { false, true }) {
                string[] ids;
                using (var models = new SessionModels()) {
                    var model = await models.ImportAsync("box.stl", Box(ascii)); await using var runs = new RunCoordinator(models);
                    using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs);
                    var a = Analyze(workspace, model.ModelId);
                    Check(a.Simulated && !a.CanStartPrint && a.Scope == "educational-profile-bounds" && a.Candidates.Length == 24);
                    ids = a.Candidates.Where(c => c.OrientationId != "axis-00").Select(c => c.OrientationId).ToArray();
                }
                foreach (var id in ids) {
                    using var models = new SessionModels(); var source = Box(ascii); var model = await models.ImportAsync("box.stl", source);
                    await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs);
                    var a = Analyze(workspace, model.ModelId); var candidate = a.Candidates.Single(c => c.OrientationId == id);
                    var applied = await workspace.ApplyAsync(new(a.AnalysisId, id, a.Revision), default);
                    Check(applied.Model.ModelId != model.ModelId && applied.Model.Sha256 != model.Sha256 && applied.Revision == 2);
                    Check(applied.SourceModelId == model.ModelId && applied.SourceModelSha256 == model.Sha256);
                    Check(applied.Model.Geometry.DimensionsMm.SequenceEqual(candidate.DimensionsMm));
                    Check(applied.Model.Geometry.Topology == model.Geometry.Topology && applied.Model.Geometry.TriangleCount == 12);
                    Check(models.CopyContent(model.ModelId).SequenceEqual(source));
                    var before = Vectors(source, ascii); var after = Vectors(models.CopyContent(applied.Model.ModelId), ascii);
                    for (var vector = 0; vector < before.Length; vector++) for (var row = 0; row < 3; row++)
                        Check(after[vector][row] == Enumerable.Range(0, 3).Sum(col => candidate.RotationRowMajor[row * 3 + col] * before[vector][col]));
                    runs.RequireIdleRevision(2);
                }
            }
        });
        await test("placement receipt rejects foreign IDs, wrong selection, revision and identity rotation", async () => {
            using var models = new SessionModels(); var model = await models.ImportAsync("box.stl", Box(false));
            await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs);
            var a = Analyze(workspace, model.ModelId); var selected = Select(a);
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(selected with { AnalysisId = Guid.NewGuid() }, default));
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(selected with { Revision = 2 }, default));
            await Reject("PLACEMENT_SELECTION_REJECTED", () => workspace.ApplyAsync(selected with { OrientationId = "axis-99" }, default));
            await Reject("PLACEMENT_NO_CHANGE", () => workspace.ApplyAsync(selected with { OrientationId = "axis-00" }, default));
            await workspace.ApplyAsync(selected, default);
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(selected, default));
        });
        await test("placement receipts expire on time rollback, TTL, replacement and input invalidation", async () => {
            using var models = new SessionModels(); var model = await models.ImportAsync("box.stl", Box(false)); var clock = new Clock();
            await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs, clock);
            var a = Analyze(workspace, model.ModelId); clock.Now = clock.Now.AddMinutes(3);
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(Select(a), default));
            a = Analyze(workspace, model.ModelId); clock.Now = clock.Now.AddSeconds(-1);
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(Select(a), default));
            a = Analyze(workspace, model.ModelId); Analyze(workspace, model.ModelId);
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(Select(a), default));
            a = Analyze(workspace, model.ModelId); runs.Invalidate(2); workspace.NotifyInputsChanged(2);
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(Select(a), default));
        });
        await test("renderer cannot mutate cached rotation, dimensions or build envelope", async () => {
            using var models = new SessionModels(); var model = await models.ImportAsync("box.stl", Box(false));
            await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs);
            var a = Analyze(workspace, model.ModelId); var selected = Select(a); var expected = a.Candidates.Single(c => c.OrientationId == selected.OrientationId).DimensionsMm.ToArray();
            a.BuildVolumeMm[0] = 0; foreach (var c in a.Candidates) { Array.Fill(c.RotationRowMajor, 0); Array.Fill(c.DimensionsMm, 999); }
            var result = await workspace.ApplyAsync(selected, default); Check(result.Model.Geometry.DimensionsMm.SequenceEqual(expected));
        });
        await test("catalog version or bounds changes revoke the planning receipt", async () => {
            foreach (var changeVersion in new[] { false, true }) {
                using var models = new SessionModels(); var model = await models.ImportAsync("box.stl", Box(false)); var catalog = new Catalog();
                await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, catalog, runs);
                var a = Analyze(workspace, model.ModelId); if (changeVersion) catalog.Version = "fixture-2"; else catalog.Bed[0]++;
                await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(Select(a), default));
            }
        });
        await test("pre-cancelled rotation preserves its receipt and original content", async () => {
            using var models = new SessionModels(); var bytes = Box(true); var model = await models.ImportAsync("box.stl", bytes);
            await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs);
            var a = Analyze(workspace, model.ModelId); using var cts = new CancellationTokenSource(); cts.Cancel();
            try { await workspace.ApplyAsync(Select(a), cts.Token); throw new InvalidOperationException("Expected cancellation"); } catch (OperationCanceledException) { }
            Check(models.CopyContent(model.ModelId).SequenceEqual(bytes)); await workspace.ApplyAsync(Select(a), default);
        });
        await test("rotation quota failure still revokes old revision and consumes its receipt", async () => {
            using var models = new SessionModels(); ImportedModel? first = null;
            for (var i = 0; i < 8; i++) { var model = await models.ImportAsync("box.stl", Box(false, 72 + i)); first ??= model; }
            await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs);
            var a = Analyze(workspace, first!.ModelId);
            await Reject("MODEL_QUOTA", () => workspace.ApplyAsync(Select(a), default)); runs.RequireIdleRevision(2);
            await Reject("PLACEMENT_STALE", () => workspace.ApplyAsync(Select(a), default));
        });
        await test("educational planning rejects unconfirmed units, physical catalog and invalid bounds requests", async () => {
            using var models = new SessionModels(); var model = await models.ImportAsync("box.stl", Box(false)); var catalog = new Catalog();
            await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, catalog, runs);
            await Reject("UNITS_UNCONFIRMED", () => workspace.Analyze(new(model.ModelId, 1, "fixture-printer", false, 2)));
            await Reject("PLACEMENT_TARGET_REJECTED", () => workspace.Analyze(new(model.ModelId, 1, "foreign", true, 2)));
            foreach (var clearance in new[] { -1, double.NaN, double.PositiveInfinity, 21 })
                await Reject("PLACEMENT_INPUT_REJECTED", () => workspace.Analyze(new(model.ModelId, 1, "fixture-printer", true, clearance)));
            catalog.Simulated = false; await Reject("PLACEMENT_TARGET_REJECTED", () => Analyze(workspace, model.ModelId));
            catalog.Simulated = true; catalog.Bed = [9, 9, 9]; var a = Analyze(workspace, model.ModelId);
            Check(a.Decision == "no-axis-aligned-fit" && a.ExaminedOrientations == 24 && a.Candidates.Length == 0);
        });
        await test("rotation bridge accepts only receipt ID, orientation ID and revision", () => {
            var valid = new ModelPlacementApplyRequest(Guid.NewGuid(), "axis-01", 1);
            string Packet(object payload) => JsonSerializer.Serialize(new { version = 1, requestId = Guid.NewGuid(), command = "model.rotate", payload }, BridgeProtocol.Json);
            var parsed = BridgeProtocol.Parse(BridgeProtocol.Origin, Packet(valid)); Check(BridgeProtocol.Payload<ModelPlacementApplyRequest>(parsed) == valid);
            foreach (var extra in new[] { "\"path\":\"private\",", "\"rotationRowMajor\":[1,0,0,0,1,0,0,0,1],", "\"contentBase64\":\"YWJj\"," }) {
                using var json = JsonDocument.Parse("{" + extra + JsonSerializer.Serialize(valid, BridgeProtocol.Json)[1..]);
                var bad = BridgeProtocol.Parse(BridgeProtocol.Origin, Packet(json.RootElement));
                try { BridgeProtocol.Payload<ModelPlacementApplyRequest>(bad); throw new InvalidOperationException("Expected rejection"); } catch (PolicyException e) { Check(e.Code == "INVALID_PAYLOAD"); }
            }
            return Task.CompletedTask;
        });
        await test("ASCII rotation remains invariant under decimal-comma UI culture", async () => {
            var previous = CultureInfo.CurrentCulture;
            try {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU"); using var models = new SessionModels(); var model = await models.ImportAsync("box.stl", Box(true));
                await using var runs = new RunCoordinator(models); using var workspace = new ModelPlacementWorkspace(models, new Catalog(), runs);
                var a = Analyze(workspace, model.ModelId); var result = await workspace.ApplyAsync(Select(a), default);
                Check(result.Model.Geometry.Topology.ClosedEdgeManifold && !Encoding.ASCII.GetString(models.CopyContent(result.Model.ModelId)).Contains(','));
            } finally { CultureInfo.CurrentCulture = previous; }
        });
    }

    // Offset box tests rotation about source origin, including precision beyond float32 for ASCII.
    private static byte[] Box(bool ascii, double sizeX = 72)
    {
        double ox = ascii ? .12345678912345678 : .125, oy = -7.25, oz = 3.5;
        double[][] p = [[ox,oy,oz],[ox+sizeX,oy,oz],[ox+sizeX,oy+30,oz],[ox,oy+30,oz],[ox,oy,oz+10],[ox+sizeX,oy,oz+10],[ox+sizeX,oy+30,oz+10],[ox,oy+30,oz+10]];
        int[][] faces = [[0,2,1],[0,3,2],[4,5,6],[4,6,7],[0,1,5],[0,5,4],[1,2,6],[1,6,5],[2,3,7],[2,7,6],[3,0,4],[3,4,7]];
        if (!ascii) {
            using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream); writer.Write(new byte[80]); writer.Write((uint)faces.Length);
            foreach (var face in faces) { foreach (var n in new[] { .25f, -.5f, .75f }) writer.Write(n); foreach (var index in face) foreach (var v in p[index]) writer.Write((float)v); writer.Write((ushort)7); }
            return stream.ToArray();
        }
        var text = new StringBuilder("solid box\n");
        foreach (var face in faces) { text.Append("facet normal 0.25 -0.5 0.75\nouter loop\n"); foreach (var i in face) text.Append("vertex ").AppendJoin(' ', p[i].Select(v => v.ToString("R", CultureInfo.InvariantCulture))).Append('\n'); text.Append("endloop\nendfacet\n"); }
        return Encoding.ASCII.GetBytes(text.Append("endsolid box\n").ToString());
    }
    private static double[][] Vectors(byte[] bytes, bool ascii)
    {
        if (ascii) return Encoding.ASCII.GetString(bytes).Split('\n').Where(line => line.StartsWith("vertex ") || line.StartsWith("facet normal "))
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(3).Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        var result = new List<double[]>();
        for (var i = 0; i < 12; i++) for (var v = 0; v < 4; v++) result.Add(Enumerable.Range(0,3).Select(axis => (double)BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(84+i*50+v*12+axis*4))).ToArray());
        return result.ToArray();
    }
}
