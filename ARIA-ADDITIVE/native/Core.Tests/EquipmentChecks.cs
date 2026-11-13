using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class EquipmentChecks
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-24T09:00:00Z");
    private static readonly string Hash = new('a', 64);
    private static EquipmentPrintIntent Intent() => new(Guid.NewGuid(), Hash, true, [72, 72, 30], "pla", "fff", .4);
    private static PrinterObservation Observation() => new(Guid.NewGuid(), 3, "fixture-model", "fff", "confirmed", Now,
        "fixture-firmware", Hash, new("rectangular", [220, 220, 250], true), ["pla", "petg"], "pla", .4, true);
    private static PreparationRoute Route() => new("fixture-route", "fixture-model", "fff", Hash, "pla", "bench-tested", Hash, "fixture-engine", "1.0");
    private static readonly EquipmentCompatibility Policy = new(new FixedClock());
    private static void Check(bool condition) { if (!condition) throw new InvalidOperationException("Equipment preflight assertion failed."); }
    private static void Reason(EquipmentCompatibilityReport result, string code, string decision)
    { Check(result.Decision == decision && result.Reasons.Any(reason => reason.Code == code) && !result.CanStartPrint); }

    public static async Task RunAsync(Func<string, Func<Task>, Task> test)
    {
        await test("equipment positive preflight binds model/configuration and never grants physical start", () => {
            var intent = Intent(); var observation = Observation(); var result = Policy.Evaluate(intent, observation, Route());
            Check(result.Decision == "compatible" && !result.CanStartPrint && result.Scope == "preflight-current-orientation");
            Check(result.ModelId == intent.ModelId && result.ModelSha256 == intent.ModelSha256 && result.InstanceId == observation.InstanceId &&
                result.ConfigurationRevision == 3 && result.ConfigurationFingerprint == Hash && result.RouteId == "fixture-route" &&
                result.ProfileSha256 == Hash && result.EngineId == "fixture-engine" && result.EngineVersion == "1.0" && result.EvaluatedAt == Now);
            return Task.CompletedTask;
        });
        await test("equipment missing units cannot become a dimensional impossibility", () => {
            var report = Policy.Evaluate(Intent() with { UnitsConfirmed = false, DimensionsMm = [999, 999, 999] }, Observation(), Route());
            Reason(report, "UNITS_UNCONFIRMED", "insufficient-data");
            Check(!report.Reasons.Any(reason => reason.Code == "BUILD_VOLUME_CURRENT_ORIENTATION"));
            return Task.CompletedTask;
        });
        await test("equipment unconfirmed identity cannot assert physical incompatibility", () => {
            var report = Policy.Evaluate(Intent(), Observation() with { IdentityState = "reported", AllowedMaterialIds = [], LoadedMaterialId = "other", NozzleDiameterMm = .8 }, Route());
            Reason(report, "IDENTITY_UNCONFIRMED", "insufficient-data");
            Check(!report.Reasons.Any(reason => reason.Classification == "incompatible"));
            return Task.CompletedTask;
        });
        await test("equipment future and stale observations fail closed while TTL boundary is valid", () => {
            foreach (var timestamp in new[] { Now.AddSeconds(1), Now.AddMinutes(-2).AddTicks(-1) })
                Reason(Policy.Evaluate(Intent(), Observation() with { ObservedAt = timestamp }, Route()), "OBSERVATION_STALE", "insufficient-data");
            Check(Policy.Evaluate(Intent(), Observation() with { ObservedAt = Now.AddMinutes(-2) }, Route()).Decision == "compatible");
            return Task.CompletedTask;
        });
        await test("equipment stale material mismatch is insufficient evidence of current incompatibility", () => {
            var result = Policy.Evaluate(Intent(), Observation() with { ObservedAt = Now.AddMinutes(-3), LoadedMaterialId = "petg" }, Route());
            Reason(result, "OBSERVATION_STALE", "insufficient-data"); Check(!result.Reasons.Any(reason => reason.Classification == "incompatible"));
            return Task.CompletedTask;
        });
        await test("equipment unknown firmware or fingerprint is insufficient data", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { FirmwareVersion = null }, Route()), "CONFIGURATION_UNKNOWN", "insufficient-data");
            Reason(Policy.Evaluate(Intent(), Observation() with { ConfigurationFingerprint = null }, Route()), "CONFIGURATION_UNKNOWN", "insufficient-data");
            return Task.CompletedTask;
        });
        await test("equipment technology mismatch and missing technology are different outcomes", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { Technology = "metal-powder-bed" }, Route()), "TECHNOLOGY_MISMATCH", "incompatible");
            Reason(Policy.Evaluate(Intent(), Observation() with { Technology = "unknown" }, Route()), "TECHNOLOGY_UNKNOWN", "insufficient-data");
            return Task.CompletedTask;
        });
        await test("equipment matching resin metadata is unsupported rather than a false positive", () => {
            var input = Intent() with { Technology = "vat-photopolymerization" };
            var observation = Observation() with { Technology = input.Technology };
            Reason(Policy.Evaluate(input, observation, Route() with { Technology = input.Technology }), "TECHNOLOGY_EVALUATOR_UNAVAILABLE", "unsupported");
            return Task.CompletedTask;
        });
        await test("equipment current-orientation envelope checks do not rotate or modify the model", () => {
            var input = Intent() with { DimensionsMm = [221, 20, 30] };
            Reason(Policy.Evaluate(input, Observation(), Route()), "BUILD_VOLUME_CURRENT_ORIENTATION", "incompatible");
            Check(input.DimensionsMm.SequenceEqual(new double[] { 221, 20, 30 }));
            Check(Policy.Evaluate(Intent() with { DimensionsMm = [220, 220, 250] }, Observation(), Route()).Decision == "compatible");
            return Task.CompletedTask;
        });
        await test("equipment unknown envelope and unverified exclusion zones do not pass", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { Envelope = null }, Route()), "BUILD_ENVELOPE_UNKNOWN", "insufficient-data");
            Reason(Policy.Evaluate(Intent(), Observation() with { Envelope = new("rectangular", [220, 220, 250], false) }, Route()), "BUILD_EXCLUSIONS_UNKNOWN", "insufficient-data");
            return Task.CompletedTask;
        });
        await test("equipment cylindrical volume is not silently treated as a rectangular bed", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { Envelope = new("cylindrical", [220, 220, 250], true) }, Route()), "BUILD_ENVELOPE_UNSUPPORTED", "unsupported");
            return Task.CompletedTask;
        });
        await test("equipment unknown materials differ from an explicit incompatible material list", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { AllowedMaterialIds = null }, Route()), "MATERIAL_SUPPORT_UNKNOWN", "insufficient-data");
            Reason(Policy.Evaluate(Intent(), Observation() with { AllowedMaterialIds = ["petg"] }, Route()), "MATERIAL_UNSUPPORTED", "incompatible");
            Reason(Policy.Evaluate(Intent(), Observation() with { AllowedMaterialIds = [] }, Route()), "MATERIAL_UNSUPPORTED", "incompatible");
            return Task.CompletedTask;
        });
        await test("equipment loaded material is not inferred from a catalog default", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { LoadedMaterialId = null }, Route()), "LOADED_MATERIAL_UNKNOWN", "insufficient-data");
            Reason(Policy.Evaluate(Intent(), Observation() with { LoadedMaterialId = "petg" }, Route()), "LOADED_MATERIAL_MISMATCH", "incompatible");
            return Task.CompletedTask;
        });
        await test("equipment installed and required nozzle must both be confirmed", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { NozzleDiameterMm = null }, Route()), "NOZZLE_UNKNOWN", "insufficient-data");
            Reason(Policy.Evaluate(Intent() with { RequiredNozzleDiameterMm = null }, Observation(), Route()), "NOZZLE_UNKNOWN", "insufficient-data");
            Reason(Policy.Evaluate(Intent(), Observation() with { NozzleDiameterMm = .8 }, Route()), "NOZZLE_MISMATCH", "incompatible");
            return Task.CompletedTask;
        });
        await test("equipment busy or unknown state does not imply permanent print impossibility", () => {
            Reason(Policy.Evaluate(Intent(), Observation() with { Ready = null }, Route()), "DEVICE_STATE_UNKNOWN", "insufficient-data");
            Reason(Policy.Evaluate(Intent(), Observation() with { Ready = false }, Route()), "DEVICE_NOT_READY", "insufficient-data");
            return Task.CompletedTask;
        });
        await test("equipment route absence and metadata-only profiles never become supported routes", () => {
            Reason(Policy.Evaluate(Intent(), Observation(), null), "PREPARATION_ROUTE_UNAVAILABLE", "unsupported");
            foreach (var qualification in new[] { "metadata-only", "reviewed" })
                Reason(Policy.Evaluate(Intent(), Observation(), Route() with { Qualification = qualification }), "PROFILE_UNQUALIFIED", "unsupported");
            return Task.CompletedTask;
        });
        await test("equipment route binding rejects another model configuration material or technology", () => {
            foreach (var route in new[] { Route() with { PrinterModelKey = "another-model" }, Route() with { ConfigurationFingerprint = new string('b', 64) },
                Route() with { MaterialId = "petg" }, Route() with { Technology = "other" } })
                Reason(Policy.Evaluate(Intent(), Observation(), route), "PROFILE_BINDING_MISMATCH", "unsupported");
            return Task.CompletedTask;
        });
        await test("equipment report retains independent causes and cannot grant start on any decision", () => {
            var result = Policy.Evaluate(Intent() with { DimensionsMm = [500, 500, 500] }, Observation() with { LoadedMaterialId = null }, null);
            Reason(result, "BUILD_VOLUME_CURRENT_ORIENTATION", "incompatible");
            Check(result.Reasons.Any(reason => reason.Code == "LOADED_MATERIAL_UNKNOWN") && result.Reasons.Any(reason => reason.Code == "PREPARATION_ROUTE_UNAVAILABLE"));
            return Task.CompletedTask;
        });
        await test("equipment rejects malformed numbers empty identity and oversized payload fields", () => {
            foreach (var input in new[] { Intent() with { ModelId = Guid.Empty }, Intent() with { ModelSha256 = "bad" }, Intent() with { DimensionsMm = [double.NaN, 1, 1] },
                Intent() with { DimensionsMm = [1, double.PositiveInfinity, 1] }, Intent() with { DimensionsMm = [0, 1, 1] }, Intent() with { DimensionsMm = [1, 1] },
                Intent() with { RequiredNozzleDiameterMm = -1 }, Intent() with { MaterialId = new string('x', 161) }, Intent() with { MaterialId = "../private" },
                Intent() with { Technology = "invented" } }) Reject(() => Policy.Evaluate(input, Observation(), Route()));
            foreach (var observation in new[] { Observation() with { InstanceId = Guid.Empty }, Observation() with { ConfigurationRevision = 0 },
                Observation() with { AllowedMaterialIds = ["pla", "pla"] }, Observation() with { AllowedMaterialIds = Enumerable.Range(0, 257).Select(index => "m" + index).ToArray() },
                Observation() with { FirmwareVersion = "firmware\nprivate" }, Observation() with { IdentityState = "guessed" }, Observation() with { ObservedAt = default },
                Observation() with { NozzleDiameterMm = double.PositiveInfinity }, Observation() with { Envelope = new("guessed", [220, 220, 250], true) } }) Reject(() => Policy.Evaluate(Intent(), observation, Route()));
            Reject(() => Policy.Evaluate(Intent(), Observation(), Route() with { Qualification = "guessed" }));
            Reject(() => Policy.Evaluate(Intent(), Observation(), Route() with { ProfileSha256 = "bad" }));
            Reject(() => Policy.Evaluate(Intent(), Observation(), Route() with { EngineVersion = new string('x', 101) }));
            Reject(() => Policy.Evaluate(Intent(), Observation() with { ModelKey = "C:\\private" }, Route()));
            Reject(() => Policy.Evaluate(Intent(), Observation(), Route() with { EngineId = "https://example.invalid" }));
            return Task.CompletedTask;
        });
    }
    private static void Reject(Action action)
    {
        try { action(); throw new InvalidOperationException("Invalid equipment input was accepted."); }
        catch (PolicyException error) { Check(error.Code == "EQUIPMENT_INPUT_REJECTED"); }
    }
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
