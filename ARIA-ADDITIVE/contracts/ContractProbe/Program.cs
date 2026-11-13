using System.Text.Json;
using Aria.Additive.Contracts;

var runId = Guid.Parse("11111111-1111-4111-8111-111111111111");
var modelId = Guid.Parse("22222222-2222-4222-8222-222222222222");
var callId = Guid.Parse("33333333-3333-4333-8333-333333333333");
var artifactId = Guid.Parse("44444444-4444-4444-8444-444444444444");
var timestamp = DateTimeOffset.Parse("2026-10-22T09:00:00+00:00");
var profile = new ProfileResolution(modelId, new string('a', 64), "demo-petg-fdm-01", "1.0.0", new string('b', 64),
    "1.0.0", "demo-fdm-01", "demo-petg", true, "Учебный каталог ARIA Additive", true, [220, 220, 250],
    .2, 30, 240, 80, ["Самопересечения не проверены; слайсинг демонстрационный."]);
McpEvent[] events = [
    Init(new RunStartedEvent(new())),
    Init(new MessageDeltaEvent(new("Демонстрация"))),
    Init(new ToolStartedEvent(new(callId, "analyze_geometry"))),
    Init(new ToolProgressEvent(new(callId, "analyze_geometry", 55, "Проверка"))),
    Init(new GeometryAnalyzedEvent(new(modelId, new string('a', 64), 4, [10, 10, 10], null, null,
        ["Единицы приняты за мм; самопересечения не проверены."], "binary", "assumed-mm", new(0, 0, 0, true)))),
    Init(new ProfileResolvedEvent(profile)),
    Init(new ToolCompletedEvent(new(callId, "analyze_geometry", "Готово"))),
    Init(new ToolFailedEvent(new(callId, "slice_engine", "SLICE_TIMEOUT", "Таймаут"))),
    Init(new ArtifactCreatedEvent(new(artifactId, modelId, 4, "demo-petg", "demo-fdm-01", true, .2, 30, 240, 80, "Учебный профиль", profile.ProfileId, profile.ProfileSha256))),
    Init(new SliceCreatedEvent(new(new(artifactId, modelId, runId, new string('c', 64), 1024, "2.9.6", new string('b', 64), new string('a', 64), "reference-only"),
        4, "reference-fff", "reference-pla", "reference-fff", .2, 30, 210, 60, "Синтетический fixture настоящего артефакта; не для печати.", 3500))),
    Init(new RunCompletedEvent(new())),
    Init(new RunFailedEvent(new("Ошибка"))),
    Init(new RunCancelledEvent(new()))
];
for (var i = 0; i < events.Length; i++) events[i] = events[i] with {
    Sequence = i + 1, EventId = Guid.Parse($"55555555-5555-4555-8555-{i + 1:000000000000}")
};
var json = JsonSerializer.Serialize(events, ContractJson.Options);
var roundtrip = JsonSerializer.Deserialize<McpEvent[]>(json, ContractJson.Options)!;
if (roundtrip.Length != events.Length) throw new InvalidOperationException("Contract roundtrip failed");
if (args.Length != 1) throw new ArgumentException("Provide the fixture output path");
var destination = Path.GetFullPath(args[0]);
Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
File.WriteAllText(destination, json);
var hash = new string('a', 64);
var production = new {
    catalogSnapshot = new CatalogSnapshot(1, "aria-additive-demo", "1.0.0", true,
        [new("demo-fdm-01", "Учебный FDM 01", [220, 220, 250], ["demo-petg"], true)],
        [new("demo-petg", "Учебный PETG", 220, 260, 60, 90, true)],
        [new(profile.ProfileId, profile.ProfileVersion, profile.ProfileSha256, "demo-fdm-01", "demo-petg", true, profile.Source)]),
    sliceArtifact = new SliceArtifact(artifactId, modelId, runId, hash, 1024, "pinned-test-version", hash, hash, "reference-only"),
    enqueueRequest = new EnqueueRequest(artifactId, hash, "demo-fdm-01", callId, runId),
    queueReceipt = new QueueReceipt(artifactId, "queued")
};
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!, "production.json"),
    JsonSerializer.Serialize(production, ContractJson.Options));
Console.WriteLine($"C# contract: {events.Length} event variants serialized and deserialized.");

var equipmentIntent = new EquipmentPrintIntent(modelId, hash, true, [72, 72, 30], "pla", "fff", .4);
var observation = new PrinterObservation(runId, 3, "fixture-model", "fff", "confirmed", timestamp,
    "fixture-firmware", hash, new("rectangular", [220, 220, 250], true), ["pla", "petg"], "pla", .4, true);
var route = new PreparationRoute("fixture-route", "fixture-model", "fff", hash, "pla", "bench-tested", hash, "fixture-engine", "1.0");
var decisions = new[] { "compatible", "incompatible", "insufficient-data", "unsupported" };
var equipment = new {
    intent = equipmentIntent, observation, route,
    reports = decisions.Select(decision => new EquipmentCompatibilityReport(1, "preflight-current-orientation", decision,
        modelId, hash, runId, 3, hash, route.RouteId, route.ProfileSha256, route.EngineId, route.EngineVersion, timestamp, false,
        [new("FIXTURE_REASON", decision == "compatible" ? "information" : decision, "Synthetic DTO fixture; not a physical printer result.")])).ToArray()
};
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!, "equipment.json"),
    JsonSerializer.Serialize(equipment, ContractJson.Options));
Console.WriteLine("C# equipment contracts: intent, observation, route and four preflight decisions serialized.");

// Synthetic typed boundary fixture, not a result from a connected physical printer.
var placement = new AxisPlacementReport(1, "axis-aligned-24-normalized-bounds", modelId, hash, runId, 3, 7, hash,
    timestamp, 2, "candidate-found", ["AXIS_ALIGNED_CANDIDATE_FOUND", "PROCESS_AND_COLLISIONS_NOT_QUALIFIED"], 24,
    [new("axis-00", [1,0,0,0,1,0,0,0,1], [72,72,30], [74,74,2])], false);
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!, "placement.json"), JsonSerializer.Serialize(placement, ContractJson.Options));
Console.WriteLine("C# placement contract: normalized axis planning fixture serialized.");

var modelPlacement = new ModelPlacementAnalysis(callId, modelId, hash, 4, "demo-fdm-01", "1.0.0", true,
    "educational-profile-bounds", [220,220,250], 2, "candidate-found", 24,
    [new("axis-01", [1,0,0,0,-1,0,0,0,-1], [72,72,30], [74,146,32])], false);
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!, "model-placement.json"), JsonSerializer.Serialize(new {
    request = new ModelPlacementRequest(modelId, 4, "demo-fdm-01", true, 2),
    analysis = modelPlacement, apply = new ModelPlacementApplyRequest(callId, "axis-01", 4)
}, ContractJson.Options));
Console.WriteLine("C# model placement contracts: educational request, receipt and ID-only rotation serialized.");

var discoveryTargets = Enumerable.Range(0,6).Select(i => new DiscoveryTargetDescriptor(Guid.Parse($"66666666-6666-4666-8666-{i+1:000000000000}"), "192.168.50."+(20+i), 80, false, "octoprint")).ToArray();
var discoveryScope = new DiscoveryScopeDescriptor(callId, "Synthetic DTO fixture · 192.168.50.10/24", timestamp, timestamp.AddMinutes(5), false, discoveryTargets);
var discoveryStatuses = new[] { "service-detected", "authentication-required", "not-recognized", "response-rejected", "unavailable", "timed-out" };
var discoveryReport = new DiscoveryScanReport(callId, runId, "completed", timestamp.AddSeconds(1), timestamp.AddSeconds(3), false,
    discoveryTargets.Select((target,i) => new DiscoveryProbeResult(target.TargetId, target.Protocol, discoveryStatuses[i], i==0 ? "1.10.0" : null, timestamp.AddSeconds(2))).ToArray(), false, false);
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!, "discovery.json"), JsonSerializer.Serialize(new {
    state = new DiscoveryState(discoveryScope, null), request = new DiscoveryScanRequest(callId, runId), report = discoveryReport
}, ContractJson.Options));
Console.WriteLine("C# discovery contracts: native scope, ID-only request and six service outcomes serialized.");

var mdnsScope=new MdnsScopeDescriptor(callId,"Synthetic mDNS DTO · 192.168.50.10/24",timestamp,timestamp.AddMinutes(5),false);
var mdnsReport=new MdnsBrowseReport(callId,runId,"completed",timestamp.AddSeconds(1),timestamp.AddSeconds(2),false,
    [new(modelId,"192.168.50.20",5000,"octoprint",timestamp.AddSeconds(10)),new(artifactId,"192.168.50.21",7125,"moonraker",timestamp.AddSeconds(10))],4,1,3,false,false);
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!,"mdns.json"),JsonSerializer.Serialize(new{
    state=new MdnsState(mdnsScope,null),request=new MdnsBrowseRequest(callId,runId),adopt=new MdnsAdoptRequest(callId,runId,modelId),report=mdnsReport
},ContractJson.Options));
Console.WriteLine("C# mDNS contracts: native network scope, endpoint candidates and ID-only adoption serialized.");

EquipmentFactEvidence FactEvidence(string source,string kind,EquipmentFactValue value,bool current=true) =>
    new(source,kind,value,current?timestamp:timestamp.AddMinutes(-3),current?timestamp.AddMinutes(2):timestamp.AddMinutes(-1),current);
EquipmentFact Unknown(string key)=>new(key,"unknown",null,[]);
var unknownPassport=new EquipmentPassport(2,discoveryTargets[0].TargetId,1,timestamp,
    [Unknown("model-key"),Unknown("technology"),Unknown("firmware-version"),Unknown("nozzle-diameter-mm"),Unknown("loaded-material-id"),Unknown("controller-software-version"),Unknown("configured-nozzle-diameter-mm"),Unknown("active-extruder")],false,false);
var mixedPassport=unknownPassport with {Generation=6,Facts=[
    new("model-key","reference",new("fixture-model",null),[FactEvidence("catalog","catalog",new("fixture-model",null))]),
    new("technology","confirmed",new("fff",null),[FactEvidence("operator","operator-confirmation",new("fff",null))]),
    new("firmware-version","reported",new("firmware-fixture",null),[FactEvidence("service-info","device-report",new("firmware-fixture",null))]),
    new("nozzle-diameter-mm","conflict",null,[FactEvidence("service-info","device-report",new(null,.4)),FactEvidence("operator","operator-confirmation",new(null,.6))]),
    new("loaded-material-id","stale",null,[FactEvidence("service-info","device-report",new("pla",null),false)]),
    new("controller-software-version","reported",new("v0.12.0-fixture",null),[FactEvidence("service-info","device-report",new("v0.12.0-fixture",null))]),Unknown("configured-nozzle-diameter-mm"),Unknown("active-extruder")]};
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!,"equipment-passport.json"),JsonSerializer.Serialize(new {
    request=new EquipmentPassportRequest(discoveryScope.ScopeId,discoveryTargets[0].TargetId), snapshots=new[]{unknownPassport,mixedPassport}
},ContractJson.Options));
Console.WriteLine("C# equipment passport: ID-only read and six per-fact evidence states serialized.");
var reviewedPassport=unknownPassport with {Generation=2,EvaluatedAt=timestamp.AddSeconds(1),Facts=unknownPassport.Facts.Select(f=>f.Key switch{
    "nozzle-diameter-mm"=>new EquipmentFact(f.Key,"confirmed",new(null,.6),[FactEvidence("operator-review","operator-confirmation",new(null,.6))]),
    "loaded-material-id"=>new EquipmentFact(f.Key,"confirmed",new("petg",null),[FactEvidence("operator-review","operator-confirmation",new("petg",null))]),_=>f}).ToArray()};
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!,"equipment-review.json"),JsonSerializer.Serialize(new{
    request=new EquipmentReviewRequest(discoveryScope.ScopeId,unknownPassport.TargetId,unknownPassport.Generation),before=unknownPassport,updated=reviewedPassport
},ContractJson.Options));
Console.WriteLine("C# equipment review: ID/generation-only request and operator-provenance response serialized.");
var inspectScope=discoveryScope with {Targets=[discoveryTargets[0] with {Protocol="moonraker",Port=7125}]};
var inspectedPassport=unknownPassport with {Generation=2,EvaluatedAt=timestamp.AddSeconds(2),Facts=unknownPassport.Facts.Select(f=>{
    EquipmentFactValue? value=f.Key switch{"firmware-version"=>new("v0.12.0-mcu-fixture",null),"configured-nozzle-diameter-mm"=>new(null,.4),"active-extruder"=>new("extruder1",null),_=>null};
    return value is null?f:new EquipmentFact(f.Key,"reported",value,[new("moonraker-status","device-report",value,timestamp.AddSeconds(2),timestamp.AddSeconds(122),true)]);
}).ToArray()};
var inspectStatuses=new[]{"completed","declined","cancelled","scope-changed","authentication-required","not-recognized","response-rejected","unavailable","timed-out"};
File.WriteAllText(Path.Combine(Path.GetDirectoryName(destination)!,"equipment-inspection.json"),JsonSerializer.Serialize(new{
    scope=inspectScope,before=unknownPassport,request=new EquipmentInspectRequest(inspectScope.ScopeId,unknownPassport.TargetId,1,artifactId),
    reports=inspectStatuses.Select(status=>new EquipmentInspectReport(inspectScope.ScopeId,unknownPassport.TargetId,artifactId,status,timestamp.AddSeconds(1),timestamp.AddSeconds(3),
        status=="scope-changed"?null:status=="completed"?inspectedPassport:unknownPassport with {EvaluatedAt=timestamp.AddSeconds(2)},false,false)).ToArray()
},ContractJson.Options));
Console.WriteLine("C# equipment inspection: fixed-target request, eight-field v2 passport and nine outcomes serialized.");

McpEvent Init(McpEvent value) => value with {
    EventId = Guid.NewGuid(), RunId = runId, Sequence = 1, Revision = 4, Timestamp = timestamp
};
