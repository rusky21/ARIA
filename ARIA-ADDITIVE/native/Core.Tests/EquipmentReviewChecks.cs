using System.Globalization;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class EquipmentReviewChecks
{
    private sealed class Clock:TimeProvider{
        public DateTimeOffset Now=DateTimeOffset.Parse("2026-10-25T12:00:00Z");public long Tick;
        public override DateTimeOffset GetUtcNow()=>Now;public override long TimestampFrequency=>TimeSpan.TicksPerSecond;public override long GetTimestamp()=>Tick;
        public void Advance(int seconds){Now=Now.AddSeconds(seconds);Tick+=TimeSpan.FromSeconds(seconds).Ticks;}
    }
    private sealed class Inventory:IHostNetworkInventory{
        public HostNetworkAdapter[] Adapters=[new("fixture","Synthetic Ethernet","192.168.50.10",24,[])];public HostNetworkAdapter[] Read()=>Adapters;
    }
    private static HostDiscoverySelection Selection()=>new("fixture","192.168.50.10",["192.168.50.20","192.168.50.21"],80,false,PrinterServiceProtocol.OctoPrint);
    private static EquipmentPassportRequest Read(DiscoveryScopeDescriptor scope,int i=0)=>new(scope.ScopeId,scope.Targets[i].TargetId);
    private static HostEquipmentReview Begin(DiscoveryWorkspace workspace,DiscoveryScopeDescriptor scope,int i=0){var r=Read(scope,i);return workspace.BeginReview(new(r.ScopeId,r.TargetId,workspace.Passport(r).Generation));}
    private static EquipmentReviewSelection Change(params EquipmentFactInput[] changes)=>new(true,changes);
    private static EquipmentFactInput Nozzle(double n)=>new("nozzle-diameter-mm",new(null,n));
    private static EquipmentFactInput Material(string text)=>new("loaded-material-id",new(text,null));
    private static void Check(bool value){if(!value)throw new InvalidOperationException("Equipment review assertion failed.");}
    private static void Reject(string code,Action action){try{action();}catch(PolicyException e){Check(e.Code==code);return;}throw new InvalidOperationException("Expected "+code);}
    public static async Task RunAsync(Func<string,Func<Task>,Task> test)
    {
        await test("native review records only selected operator facts without establishing physical identity",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());var result=w.CommitReview(Begin(w,s),Change(Nozzle(.6),Material("petg")));
            Check(result.Facts.Count(f=>f.State=="confirmed")==2&&result.Facts.Count(f=>f.State=="unknown")==6&&!result.CanStartPrint&&!result.PhysicalIdentityConfirmed);
            Check(result.Facts.SelectMany(f=>f.Evidence).All(e=>e.SourceId==EquipmentReviewFields.OperatorSource&&e.Kind=="operator-confirmation"));
            Check(w.Passport(Read(s,1)).Facts.All(f=>f.State=="unknown"));return Task.CompletedTask;
        });
        await test("native nozzle entry accepts comma and dot invariantly but rejects unsafe or excessive syntax",()=>{
            var old=CultureInfo.CurrentCulture;try{foreach(var culture in new[]{"ru-RU","en-US"}){CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(culture);
                Check(EquipmentReviewFields.Nozzle(" 0,4 ").Number==.4&&EquipmentReviewFields.Nozzle("0.6").Number==.6&&EquipmentReviewFields.Nozzle("10").Number==10);
                foreach(var text in new[]{"0","-1","11","1e-1","NaN","Infinity","1,2.3","0.0001","0.4;cmd","",new string('1',17)})Reject("EQUIPMENT_REVIEW_INPUT",()=>EquipmentReviewFields.Nozzle(text));}}
            finally{CultureInfo.CurrentCulture=old;}return Task.CompletedTask;
        });
        await test("native material entry normalizes explicit codes and rejects paths, controls and Unicode confusables",()=>{
            Check(EquipmentReviewFields.Material(" PA-CF ").Text=="pa-cf");foreach(var text in new[]{"",".pla","bad path","../../pla","p\nla","рla",new string('a',101)})
                Reject("EQUIPMENT_REVIEW_INPUT",()=>EquipmentReviewFields.Material(text));return Task.CompletedTask;
        });
        await test("cancelled review changes neither generation nor evidence freshness",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());var before=w.Passport(Read(s));var lease=Begin(w,s);w.EndReview(lease);
            Check(w.Passport(Read(s)).Generation==before.Generation);Reject("EQUIPMENT_REVIEW_STALE",()=>w.CommitReview(lease,Change(Nozzle(.4))));w.RequireIdle();return Task.CompletedTask;
        });
        await test("partial review preserves the old nozzle timestamp and expires it independently",()=>{
            var clock=new Clock();using var w=new DiscoveryWorkspace(new Inventory(),timeProvider:clock);var s=w.Configure(Selection());
            var a=w.CommitReview(Begin(w,s),Change(Nozzle(.4),Material("pla")));var nozzle=a.Facts.Single(f=>f.Key=="nozzle-diameter-mm").Evidence[0];clock.Advance(100);
            var b=w.CommitReview(Begin(w,s),Change(Material("petg")));Check(b.Facts.Single(f=>f.Key=="nozzle-diameter-mm").Evidence[0].ObservedAt==nozzle.ObservedAt);
            clock.Advance(20);var c=w.Passport(Read(s));Check(c.Facts.Single(f=>f.Key=="nozzle-diameter-mm").State=="stale"&&c.Facts.Single(f=>f.Key=="loaded-material-id").State=="confirmed");return Task.CompletedTask;
        });
        await test("withdrawal removes only the chosen operator fact and leaves another chosen field unchanged",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());w.CommitReview(Begin(w,s),Change(Nozzle(.4),Material("pla")));
            var result=w.CommitReview(Begin(w,s),Change(new EquipmentFactInput("nozzle-diameter-mm",null)));
            Check(result.Facts.Single(f=>f.Key=="nozzle-diameter-mm").State=="unknown"&&result.Facts.Single(f=>f.Key=="loaded-material-id").Value!.Text=="pla");return Task.CompletedTask;
        });
        await test("review rejects acknowledgement omission, empty or excessive native changes atomically",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());
            foreach(var input in new[]{new EquipmentReviewSelection(false,[Nozzle(.4)]),Change(),Change(Nozzle(.4),Material("pla"),Material("petg")),null!}){
                var before=w.Passport(Read(s)).Generation;var lease=Begin(w,s);Reject("EQUIPMENT_REVIEW_INPUT",()=>w.CommitReview(lease,input));Check(w.Passport(Read(s)).Generation==before);w.RequireIdle();}
            return Task.CompletedTask;
        });
        await test("review cannot write firmware, model, technology or controller facts",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());foreach(var key in new[]{"firmware-version","model-key","technology","controller-software-version","other"}){
                Reject("EQUIPMENT_REVIEW_INPUT",()=>w.CommitReview(Begin(w,s),Change(new EquipmentFactInput(key,new("invented",null)))));}
            Check(w.Passport(Read(s)).Facts.All(f=>f.State=="unknown"));return Task.CompletedTask;
        });
        await test("store validation rejects duplicate keys and malformed native values before any mutation",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());foreach(var input in new[]{Change(Nozzle(.4),Nozzle(.6)),Change(Nozzle(.4),Material("bad path")),Change(Nozzle(double.NaN))}){
                var before=w.Passport(Read(s)).Generation;Reject("EQUIPMENT_FACT_REJECTED",()=>w.CommitReview(Begin(w,s),input));Check(w.Passport(Read(s)).Generation==before);}
            return Task.CompletedTask;
        });
        await test("review opening binds exact snapshot generation before showing native controls",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());var before=w.Passport(Read(s));w.CommitReview(Begin(w,s),Change(Nozzle(.4)));
            Reject("EQUIPMENT_REVIEW_STALE",()=>w.BeginReview(new(s.ScopeId,before.TargetId,before.Generation)));w.RequireIdle();return Task.CompletedTask;
        });
        await test("foreign scopes, targets and invalid generations cannot open a review",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());
            Reject("DISCOVERY_SCOPE_STALE",()=>w.BeginReview(new(Guid.NewGuid(),s.Targets[0].TargetId,1)));
            Reject("DISCOVERY_SCOPE_STALE",()=>w.BeginReview(new(s.ScopeId,Guid.NewGuid(),1)));
            foreach(var generation in new long[]{0,-1,2,long.MaxValue})Reject("EQUIPMENT_REVIEW_STALE",()=>w.BeginReview(new(s.ScopeId,s.Targets[0].TargetId,generation)));return Task.CompletedTask;
        });
        await test("native review owns the busy lease until cancellation or commit cleanup",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());var lease=Begin(w,s);
            Reject("DISCOVERY_BUSY",()=>w.RequireIdle());Reject("DISCOVERY_BUSY",()=>w.Configure(Selection()));Reject("DISCOVERY_BUSY",()=>Begin(w,s));
            Check(w.Passport(Read(s)).Generation==1);w.EndReview(lease);w.RequireIdle();return Task.CompletedTask;
        });
        await test("UTC and monotonic review deadlines reject at the exact boundary",()=>{
            foreach(var mono in new[]{false,true}){var clock=new Clock();using var w=new DiscoveryWorkspace(new Inventory(),timeProvider:clock);var s=w.Configure(Selection());var lease=Begin(w,s);
                if(mono)clock.Tick=TimeSpan.FromMinutes(2).Ticks;else clock.Now=lease.ExpiresAt;Reject("EQUIPMENT_REVIEW_STALE",()=>w.CommitReview(lease,Change(Nozzle(.4))));
                Check(w.Passport(Read(s)).Facts.All(f=>f.State=="unknown"));w.RequireIdle();}return Task.CompletedTask;
        });
        await test("UTC or monotonic rollback consumes the review without creating claims",()=>{
            foreach(var mono in new[]{false,true}){var clock=new Clock();using var w=new DiscoveryWorkspace(new Inventory(),timeProvider:clock);var s=w.Configure(Selection());clock.Advance(20);var lease=Begin(w,s);
                if(mono)clock.Tick--;else clock.Now=clock.Now.AddTicks(-1);Reject("EQUIPMENT_REVIEW_STALE",()=>w.CommitReview(lease,Change(Nozzle(.4))));w.RequireIdle();}return Task.CompletedTask;
        });
        await test("existing evidence expiration while a dialog is open revokes its generation",()=>{
            var clock=new Clock();using var w=new DiscoveryWorkspace(new Inventory(),timeProvider:clock);var s=w.Configure(Selection());w.CommitReview(Begin(w,s),Change(Nozzle(.4)));clock.Advance(100);
            var lease=Begin(w,s);clock.Advance(20);Reject("EQUIPMENT_REVIEW_STALE",()=>w.CommitReview(lease,Change(Material("petg"))));Check(w.Passport(Read(s)).Facts.Single(f=>f.Key=="loaded-material-id").State=="unknown");return Task.CompletedTask;
        });
        await test("network revoke during native interaction prevents commit and holds busy until cleanup",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());var lease=Begin(w,s);w.NetworkChanged();Reject("DISCOVERY_BUSY",()=>w.RequireIdle());
            Reject("DISCOVERY_SCOPE_STALE",()=>w.CommitReview(lease,Change(Nozzle(.4))));w.RequireIdle();var next=w.Configure(Selection());Check(w.Passport(Read(next)).Facts.All(f=>f.State=="unknown"));return Task.CompletedTask;
        });
        await test("changed NIC or gateway is revalidated after native dialog completion",()=>{
            foreach(var kind in new[]{"removed","prefix","gateway"}){var inventory=new Inventory();using var w=new DiscoveryWorkspace(inventory);var s=w.Configure(Selection());var lease=Begin(w,s);
                inventory.Adapters=kind=="removed"?[]:[inventory.Adapters[0] with {PrefixLength=kind=="prefix"?25:24,Gateways=kind=="gateway"?["192.168.50.20"]:[]}];
                Reject("DISCOVERY_SCOPE_STALE",()=>w.CommitReview(lease,Change(Nozzle(.4))));Check(w.State().Scope is null);}return Task.CompletedTask;
        });
        await test("foreign review capsule does not consume the active host capsule",()=>{
            using var a=new DiscoveryWorkspace(new Inventory());using var b=new DiscoveryWorkspace(new Inventory());var sa=a.Configure(Selection());var sb=b.Configure(Selection());var la=Begin(a,sa);var lb=Begin(b,sb);
            Reject("EQUIPMENT_REVIEW_STALE",()=>a.CommitReview(lb,Change(Nozzle(.6))));a.CommitReview(la,Change(Nozzle(.4)));b.EndReview(lb);return Task.CompletedTask;
        });
        await test("review snapshot arrays cannot alter internal generation or evidence and commit is one-shot",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());var lease=Begin(w,s);var snapshot=lease.Passport;snapshot.Facts[0]=snapshot.Facts[0] with{State="confirmed",Value=new("invented",null)};
            Check(lease.Passport.Facts[0].State=="unknown");w.CommitReview(lease,Change(Nozzle(.4)));Reject("EQUIPMENT_REVIEW_STALE",()=>w.CommitReview(lease,Change(Nozzle(.6))));return Task.CompletedTask;
        });
        await test("review quota counts cancellations and cannot be reset by reconfiguration",()=>{
            using var w=new DiscoveryWorkspace(new Inventory());var s=w.Configure(Selection());for(var i=0;i<64;i++)w.EndReview(Begin(w,s));
            Reject("EQUIPMENT_REVIEW_QUOTA",()=>Begin(w,s));s=w.Configure(Selection());Reject("EQUIPMENT_REVIEW_QUOTA",()=>Begin(w,s));return Task.CompletedTask;
        });
        await test("review bridge accepts only IDs and generation, never asserted values or acknowledgement",()=>{
            string Packet(object payload)=>JsonSerializer.Serialize(new{version=1,requestId=Guid.NewGuid(),command="equipment.review",payload},BridgeProtocol.Json);
            var r=new EquipmentReviewRequest(Guid.NewGuid(),Guid.NewGuid(),1);Check(BridgeProtocol.Payload<EquipmentReviewRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet(r)))==r);
            foreach(var key in new[]{"value","changes","acknowledged","sourceId","kind","nozzleDiameterMm","materialId","expiresAt"}){
                var json=JsonSerializer.Serialize(r,BridgeProtocol.Json);using var doc=JsonDocument.Parse(json[..^1]+",\""+key+"\":\"forged\"}");
                Reject("INVALID_PAYLOAD",()=>BridgeProtocol.Payload<EquipmentReviewRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet(doc.RootElement))));}
            return Task.CompletedTask;
        });
    }
}
