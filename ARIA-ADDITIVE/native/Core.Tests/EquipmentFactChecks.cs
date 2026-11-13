using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class EquipmentFactChecks
{
    private sealed class Clock : TimeProvider {
        public DateTimeOffset Now=DateTimeOffset.Parse("2026-10-24T12:00:00Z"); public long Tick;
        public override DateTimeOffset GetUtcNow()=>Now;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
        public override long GetTimestamp()=>Tick;
        public void Advance(int seconds){Now=Now.AddSeconds(seconds);Tick+=TimeSpan.FromSeconds(seconds).Ticks;}
    }
    private static void Check(bool value){if(!value)throw new InvalidOperationException("Equipment fact assertion failed.");}
    private static void Reject(Action action){try{action();}catch(PolicyException e){Check(e.Code=="EQUIPMENT_FACT_REJECTED");return;}throw new InvalidOperationException("Expected fact rejection.");}
    private static EquipmentFactInput Text(string key,string value)=>new(key,new(value,null));
    private static EquipmentFactInput Nozzle(double value)=>new("nozzle-diameter-mm",new(null,value));
    private static EquipmentFact Fact(EquipmentFactStore store,Guid id,string key)=>store.Read(id).Facts.Single(f=>f.Key==key);
    public static async Task RunAsync(Func<string,Func<Task>,Task> test)
    {
        await test("fact store owns bounded target IDs and starts with eight unknown fields",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);var result=store.Read(id);
            Check(result.Facts.Length==8&&result.Facts.All(f=>f.State=="unknown"&&f.Value is null&&f.Evidence.Length==0));
            Check(!result.PhysicalIdentityConfirmed&&!result.CanStartPrint);Reject(()=>store.Register(id));Reject(()=>store.Read(Guid.NewGuid()));Reject(()=>store.Register(Guid.Empty));
            for(var i=1;i<64;i++)store.Register(Guid.NewGuid());Reject(()=>store.Register(Guid.NewGuid()));return Task.CompletedTask;
        });
        await test("partial updates never freshen omitted material and nozzle facts",()=>{
            var clock=new Clock();var store=new EquipmentFactStore(clock);var id=Guid.NewGuid();store.Register(id);
            store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4),Text("loaded-material-id","pla")]);clock.Advance(100);
            store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,2,[Text("firmware-version","v1")]);clock.Advance(20);
            Check(Fact(store,id,"nozzle-diameter-mm").State=="stale"&&Fact(store,id,"loaded-material-id").Value is null);
            Check(Fact(store,id,"firmware-version").State=="reported");return Task.CompletedTask;
        });
        await test("catalog evidence stays reference and never confirms a printer",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);store.Observe(id,"catalog",EquipmentFactEvidenceKind.Catalog,1,[Text("model-key","test-model")]);
            Check(Fact(store,id,"model-key").State=="reference"&&!store.Read(id).PhysicalIdentityConfirmed);return Task.CompletedTask;
        });
        await test("conflicting sources do not pick the most authoritative or most recent value",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);
            store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]);store.Observe(id,"operator",EquipmentFactEvidenceKind.OperatorConfirmation,1,[Nozzle(.6)]);
            var fact=Fact(store,id,"nozzle-diameter-mm");Check(fact.State=="conflict"&&fact.Value is null&&fact.Evidence.Length==2);return Task.CompletedTask;
        });
        await test("agreeing evidence may confirm a field but not physical identity or print start",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);
            store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]);store.Observe(id,"operator",EquipmentFactEvidenceKind.OperatorConfirmation,1,[Nozzle(.4)]);
            Check(Fact(store,id,"nozzle-diameter-mm").State=="confirmed"&&Fact(store,id,"nozzle-diameter-mm").Value!.Number==.4);
            Check(!store.Read(id).CanStartPrint&&!store.Read(id).PhysicalIdentityConfirmed);return Task.CompletedTask;
        });
        await test("explicit withdrawal resolves conflict without refreshing another source",()=>{
            var clock=new Clock();var store=new EquipmentFactStore(clock);var id=Guid.NewGuid();store.Register(id);
            store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]);clock.Advance(60);
            store.Observe(id,"operator",EquipmentFactEvidenceKind.OperatorConfirmation,1,[Nozzle(.6)]);
            store.Observe(id,"operator",EquipmentFactEvidenceKind.OperatorConfirmation,2,[new("nozzle-diameter-mm",null)]);
            Check(Fact(store,id,"nozzle-diameter-mm").State=="reported");clock.Advance(60);Check(Fact(store,id,"nozzle-diameter-mm").State=="stale");return Task.CompletedTask;
        });
        await test("replay, reordered sequence and reused source trust upgrades are rejected",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,2,[Nozzle(.4)]);
            var generation=store.Read(id).Generation;
            foreach(var sequence in new long[]{-1,0,1,2})Reject(()=>store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,sequence,[Nozzle(.6)]));
            Reject(()=>store.Observe(id,"device",EquipmentFactEvidenceKind.VerifiedAdapter,3,[Nozzle(.6)]));Check(store.Read(id).Generation==generation);return Task.CompletedTask;
        });
        await test("invalid mixed batches are atomic, and duplicate keys cannot overwrite facts",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);var generation=store.Read(id).Generation;
            foreach(var batch in new EquipmentFactInput[][]{[],[Nozzle(.4),Nozzle(.6)],[Nozzle(.4),Text("loaded-material-id","bad material")],[new("unknown",null)],[null!]})
                Reject(()=>store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,batch));
            Check(store.Read(id).Generation==generation&&store.Read(id).Facts.All(f=>f.State=="unknown"));return Task.CompletedTask;
        });
        await test("fact values reject wrong types, nonfinite numbers and unsafe strings",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);
            foreach(var fact in new[]{Nozzle(0),Nozzle(-.4),Nozzle(11),Nozzle(double.NaN),Nozzle(double.PositiveInfinity),
                new EquipmentFactInput("nozzle-diameter-mm",new("0.4",null)),new("firmware-version",new(null,.4)),new("firmware-version",new("v1",.4)),
                Text("model-key","bad/path"),Text("firmware-version","v1\nfoo"),Text("firmware-version","   "),Text("technology","unknown"),Text("loaded-material-id",new string('a',101))})
                Reject(()=>store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[fact]));return Task.CompletedTask;
        });
        await test("fact observations reject malformed sources and undefined evidence kinds",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);
            foreach(var source in new[]{"",".bad","bad/source","bad\nsource",new string('a',101)})Reject(()=>store.Observe(id,source,EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]));
            Reject(()=>store.Observe(id,"device",(EquipmentFactEvidenceKind)999,1,[Nozzle(.4)]));return Task.CompletedTask;
        });
        await test("source quota remains bounded even after explicit withdrawals",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);
            for(var i=0;i<8;i++)store.Observe(id,"source-"+i,EquipmentFactEvidenceKind.DeviceReport,1,[new("model-key",null)]);
            Reject(()=>store.Observe(id,"source-8",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]));return Task.CompletedTask;
        });
        await test("monotonic TTL revokes evidence even with a frozen wall clock",()=>{
            var clock=new Clock();var store=new EquipmentFactStore(clock);var id=Guid.NewGuid();store.Register(id);store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]);
            clock.Tick=TimeSpan.FromSeconds(119).Ticks;Check(Fact(store,id,"nozzle-diameter-mm").State=="reported");clock.Tick=TimeSpan.FromSeconds(120).Ticks;
            var generation=store.Read(id).Generation;Check(Fact(store,id,"nozzle-diameter-mm").State=="stale"&&Fact(store,id,"nozzle-diameter-mm").Value is null);
            Check(store.Read(id).Generation==generation);return Task.CompletedTask;
        });
        await test("clock rollback and monotonic rollback revoke evidence permanently",()=>{
            foreach(var monotonic in new[]{false,true}){var clock=new Clock();var store=new EquipmentFactStore(clock);var id=Guid.NewGuid();store.Register(id);
                store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]);if(monotonic)clock.Tick=-1;else clock.Now=clock.Now.AddTicks(-1);
                Check(Fact(store,id,"nozzle-diameter-mm").State=="stale");clock.Now=DateTimeOffset.Parse("2026-10-24T12:00:00Z");clock.Tick=0;
                Check(Fact(store,id,"nozzle-diameter-mm").State=="stale");}return Task.CompletedTask;
        });
        await test("delayed observations keep their original timestamp and remaining TTL",()=>{
            var clock=new Clock();var store=new EquipmentFactStore(clock);var id=Guid.NewGuid();store.Register(id);var observed=clock.Now;clock.Advance(100);
            store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)],observed);Check(Fact(store,id,"nozzle-diameter-mm").Evidence[0].ObservedAt==observed);
            clock.Tick+=TimeSpan.FromSeconds(20).Ticks;Check(Fact(store,id,"nozzle-diameter-mm").State=="stale");return Task.CompletedTask;
        });
        await test("future, expired and regressive timestamps cannot replace fresh evidence",()=>{
            var clock=new Clock();var store=new EquipmentFactStore(clock);var id=Guid.NewGuid();store.Register(id);store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]);
            foreach(var at in new[]{clock.Now.AddTicks(1),clock.Now.AddSeconds(-120),clock.Now.AddSeconds(-1),default(DateTimeOffset)})
                Reject(()=>store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,2,[Nozzle(.6)],at));
            Check(Fact(store,id,"nozzle-diameter-mm").Value!.Number==.4);return Task.CompletedTask;
        });
        await test("expiration of one conflicting claim recomputes the remaining fact",()=>{
            var clock=new Clock();var store=new EquipmentFactStore(clock);var id=Guid.NewGuid();store.Register(id);store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,[Nozzle(.4)]);clock.Advance(60);
            store.Observe(id,"operator",EquipmentFactEvidenceKind.OperatorConfirmation,1,[Nozzle(.6)]);Check(Fact(store,id,"nozzle-diameter-mm").State=="conflict");clock.Advance(60);
            var fact=Fact(store,id,"nozzle-diameter-mm");Check(fact.State=="confirmed"&&fact.Value!.Number==.6&&fact.Evidence.Count(e=>e.IsCurrent)==1);return Task.CompletedTask;
        });
        await test("fact snapshots and batch arrays are detached from store ownership",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);var batch=new[]{Nozzle(.4)};store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,1,batch);batch[0]=Nozzle(.6);
            var snapshot=store.Read(id);snapshot.Facts[3].Evidence[0]=snapshot.Facts[3].Evidence[0] with {Value=new(null,.8)};snapshot.Facts[3]=snapshot.Facts[3] with {Value=new(null,1)};
            Check(Fact(store,id,"nozzle-diameter-mm").Value!.Number==.4);store.Clear();Reject(()=>store.Read(id));return Task.CompletedTask;
        });
        await test("fact observation count is bounded independently of source count",()=>{
            var store=new EquipmentFactStore();var id=Guid.NewGuid();store.Register(id);
            for(var i=1;i<=4096;i++)store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,i,[Nozzle(.4)]);
            Reject(()=>store.Observe(id,"device",EquipmentFactEvidenceKind.DeviceReport,4097,[Nozzle(.4)]));return Task.CompletedTask;
        });
        await test("passport bridge accepts IDs only and has no fact write operation",()=>{
            string Packet(string command,object payload)=>JsonSerializer.Serialize(new{version=1,requestId=Guid.NewGuid(),command,payload},BridgeProtocol.Json);
            var request=new EquipmentPassportRequest(Guid.NewGuid(),Guid.NewGuid());
            Check(BridgeProtocol.Payload<EquipmentPassportRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet("equipment.passport",request)))==request);
            foreach(var key in new[]{"value","sourceId","kind","observedAt","url","firmwareVersion","confirmed"}){
                var raw=JsonSerializer.Serialize(request,BridgeProtocol.Json);using var json=JsonDocument.Parse(raw[..^1]+",\""+key+"\":\"forged\"}");
                try{BridgeProtocol.Payload<EquipmentPassportRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet("equipment.passport",json.RootElement)));throw new InvalidOperationException("Write accepted");}catch(PolicyException e){Check(e.Code=="INVALID_PAYLOAD");}}
            try{BridgeProtocol.Parse(BridgeProtocol.Origin,Packet("equipment.observe",request));throw new InvalidOperationException("Write operation accepted");}catch(PolicyException e){Check(e.Code=="COMMAND_DENIED");}
            return Task.CompletedTask;
        });
    }
}
