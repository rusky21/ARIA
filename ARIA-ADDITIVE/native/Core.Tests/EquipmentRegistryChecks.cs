using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class EquipmentRegistryChecks
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.Parse("2026-10-24T09:00:00Z"); public override DateTimeOffset GetUtcNow() => Now; }
    private static EquipmentConfiguration Config() => new("fixture-model", "fff", "1.0", new("rectangular", [220,220,250], true), ["pla","petg"], "pla", .4);
    private static EquipmentPrintIntent Intent() => new(Guid.NewGuid(), new string('a',64), true, [72,72,30], "pla", "fff", .4);
    private static void Check(bool value) { if (!value) throw new InvalidOperationException("Registry assertion failed."); }
    private static void Reject(Action action) { try { action(); } catch (PolicyException) { return; } throw new InvalidOperationException("Expected policy rejection."); }
    public static async Task RunAsync(Func<string, Func<Task>, Task> test)
    {
        await test("registry owns IDs and rejects unregistered observations", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock);
            var id = registry.Register(); Check(id != Guid.Empty && registry.Read(id) is null);
            Reject(() => registry.Observe(Guid.NewGuid(), Config(), new(EquipmentEvidenceKind.DeviceReport,"fixture",clock.Now), true));
            Reject(() => registry.Evaluate(id, Intent())); return Task.CompletedTask;
        });
        await test("registry canonical fingerprint is stable across material ordering and cultures", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register();
            var a = registry.Observe(id, Config(), new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now), true);
            clock.Now = clock.Now.AddSeconds(1); var original = System.Globalization.CultureInfo.CurrentCulture;
            try {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
                var b = registry.Observe(id, Config() with { AllowedMaterialIds = ["petg","pla"] }, new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now), false);
                Check(a.Observation.ConfigurationFingerprint == b.Observation.ConfigurationFingerprint && b.Observation.ConfigurationRevision == 1 && b.Generation == 2);
            } finally { System.Globalization.CultureInfo.CurrentCulture = original; }
            return Task.CompletedTask;
        });
        await test("registry configuration ABA increments revision even when hash returns to original", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register();
            RegisteredEquipment Put(EquipmentConfiguration c) { clock.Now = clock.Now.AddSeconds(1); return registry.Observe(id,c,new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true); }
            var a = Put(Config()); var b = Put(Config() with { NozzleDiameterMm = .6 }); var c = Put(Config());
            Check(a.Observation.ConfigurationFingerprint != b.Observation.ConfigurationFingerprint && c.Observation.ConfigurationFingerprint == a.Observation.ConfigurationFingerprint);
            Check(c.Observation.ConfigurationRevision == 3); return Task.CompletedTask;
        });
        await test("registry snapshots cannot be mutated through input or output arrays", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register(); var config = Config();
            var snapshot = registry.Observe(id,config,new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true);
            config.Envelope!.SizeMm[0] = 999; config.AllowedMaterialIds![0] = "evil";
            snapshot.Observation.Envelope!.SizeMm[0] = 666; snapshot.Observation.AllowedMaterialIds![0] = "other";
            var read = registry.Read(id)!; Check(read.Observation.Envelope!.SizeMm[0] == 220 && read.Observation.AllowedMaterialIds!.Contains("pla"));
            read.Observation.Envelope.SizeMm[0] = 1; Check(registry.Read(id)!.Observation.Envelope!.SizeMm[0] == 220); return Task.CompletedTask;
        });
        await test("registry rejects stale future duplicate and reordered evidence atomically", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register();
            var initial = registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true);
            foreach (var at in new[] { clock.Now, clock.Now.AddSeconds(-1), clock.Now.AddMinutes(-3), clock.Now.AddSeconds(1) })
                Reject(() => registry.Observe(id,Config() with { NozzleDiameterMm=.6 },new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",at),true));
            Check(registry.Read(id)!.Generation == initial.Generation); return Task.CompletedTask;
        });
        await test("registry device report cannot silently become confirmed identity", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register();
            registry.Observe(id,Config(),new(EquipmentEvidenceKind.DeviceReport,"fixture",clock.Now),true);
            var report = registry.Evaluate(id,Intent()).Report;
            Check(report.Decision == "insufficient-data" && report.Reasons.Any(r=>r.Code=="IDENTITY_UNCONFIRMED") && !report.CanStartPrint);
            return Task.CompletedTask;
        });
        await test("registry never accepts caller route qualification", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register();
            registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true);
            var report = registry.Evaluate(id,Intent()).Report;
            Check(report.Decision == "unsupported" && report.RouteId is null && !report.CanStartPrint); return Task.CompletedTask;
        });
        await test("registry readiness refresh revokes assessment without changing configuration revision", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register(); var intent = Intent();
            registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true);
            var receipt = registry.Evaluate(id,intent);
            Check(registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent,out _));
            clock.Now = clock.Now.AddSeconds(1);
            Check(registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),false).Observation.ConfigurationRevision == 1);
            Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent,out _)); return Task.CompletedTask;
        });
        await test("registry assessment binds model ID and hash and expires on clock rollback or TTL", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register(); var intent = Intent();
            registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true);
            var receipt = registry.Evaluate(id,intent);
            Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent with { ModelId=Guid.NewGuid() },out _));
            Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent with { ModelSha256=new string('b',64) },out _));
            clock.Now = clock.Now.AddSeconds(-1); Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent,out _));
            clock.Now = clock.Now.AddMinutes(3); Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent,out _)); return Task.CompletedTask;
        });
        await test("registry invalid snapshots do not overwrite accepted state", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register();
            registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true); clock.Now=clock.Now.AddSeconds(1);
            foreach (var c in new[] { Config() with { NozzleDiameterMm=double.NaN }, Config() with { AllowedMaterialIds=["pla","pla"] }, Config() with { ModelKey="../unsafe" }, Config() with { Envelope=new("rectangular",[220,0,250],true) } })
                Reject(()=>registry.Observe(id,c,new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true));
            foreach (var evidence in new[] { new EquipmentEvidence((EquipmentEvidenceKind)999,"fixture",clock.Now), new EquipmentEvidence(EquipmentEvidenceKind.DeviceReport,"http://host/secret",clock.Now) })
                Reject(()=>registry.Observe(id,Config(),evidence,true));
            Check(registry.Read(id)!.Generation==1); return Task.CompletedTask;
        });
        await test("registry assessment binds all print intent fields and owns the intent dimensions", () => {
            var clock=new Clock(); var registry=new EquipmentRegistry(clock); var id=registry.Register(); var intent=Intent();
            registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true);
            var receipt=registry.Evaluate(id,intent);
            foreach(var changed in new[] { intent with { MaterialId="petg" }, intent with { Technology="other" }, intent with { UnitsConfirmed=false }, intent with { RequiredNozzleDiameterMm=.8 }, intent with { DimensionsMm=[73,72,30] } })
                Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,changed,out _));
            intent.DimensionsMm[0]=999;
            Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent,out _));
            Check(registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent with { DimensionsMm=[72,72,30] },out var report));
            report!.Reasons[0]=new("CHANGED","information","changed");
            Check(registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent with { DimensionsMm=[72,72,30] },out var again) && again!.Reasons[0].Code!="CHANGED");
            return Task.CompletedTask;
        });
        await test("registry unknown and empty facts have different fingerprints", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id = registry.Register();
            var a=registry.Observe(id,Config() with { AllowedMaterialIds=null },new(EquipmentEvidenceKind.DeviceReport,"fixture",clock.Now),null);
            clock.Now=clock.Now.AddSeconds(1);
            var b=registry.Observe(id,Config() with { AllowedMaterialIds=[] },new(EquipmentEvidenceKind.DeviceReport,"fixture",clock.Now),null);
            Check(a.Observation.ConfigurationFingerprint!=b.Observation.ConfigurationFingerprint); return Task.CompletedTask;
        });
        await test("registry rejects invalid UTF16 firmware instead of hashing replacement characters", () => {
            var clock=new Clock(); var registry=new EquipmentRegistry(clock); var id=registry.Register();
            foreach(var firmware in new[] { "fw-\ud800", "fw-\udc00" })
                Reject(()=>registry.Observe(id,Config() with { FirmwareVersion=firmware },new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true));
            Check(registry.Read(id) is null); return Task.CompletedTask;
        });
        await test("registry remove revokes receipts and bounded capacity is reusable", () => {
            var clock = new Clock(); var registry = new EquipmentRegistry(clock); var id=registry.Register(); var intent=Intent();
            registry.Observe(id,Config(),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true); var receipt=registry.Evaluate(id,intent);
            for(var i=1;i<EquipmentRegistry.MaximumDevices;i++) registry.Register(); Reject(()=>registry.Register());
            registry.Remove(id); Check(!registry.TryReadCurrentAssessment(id,receipt.AssessmentId,intent,out _));
            Check(registry.Register()!=id); return Task.CompletedTask;
        });
    }
}
