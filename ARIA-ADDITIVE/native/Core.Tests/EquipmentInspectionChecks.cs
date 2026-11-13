using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class EquipmentInspectionChecks
{
    private const string Body="{\"result\":{\"eventtime\":99,\"status\":{\"mcu\":{\"mcu_version\":\"v0.12-mcu\"},\"toolhead\":{\"extruder\":\"extruder1\"},\"configfile\":{\"settings\":{\"extruder\":{\"nozzle_diameter\":0.8},\"extruder1\":{\"nozzle_diameter\":0.4},\"gcode_macro PRIVATE\":{\"gcode\":\"PRIVATE_MACRO_PAYLOAD\"}}},\"model\":\"INVENTED_MODEL\",\"material\":\"pla\"}}}";
    private sealed class Inventory:IHostNetworkInventory{public HostNetworkAdapter[] Read()=>[new("fixture","Synthetic loopback","127.0.0.1",8,[])];}
    private sealed class Clock:TimeProvider{public DateTimeOffset Now=DateTimeOffset.Parse("2026-10-25T12:00:00Z");public long Tick;public override DateTimeOffset GetUtcNow()=>Now;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;public override long GetTimestamp()=>Tick;public void Advance(int seconds){Now=Now.AddSeconds(seconds);Tick+=TimeSpan.FromSeconds(seconds).Ticks;}}
    private static HostDiscoverySelection Selection(Server server,PrinterServiceProtocol protocol=PrinterServiceProtocol.Moonraker)=>new("fixture","127.0.0.1",["127.0.0.1"],server.Port,false,protocol);
    private static EquipmentPassportRequest Read(DiscoveryScopeDescriptor s)=>new(s.ScopeId,s.Targets[0].TargetId);
    private static HostEquipmentInspection Begin(DiscoveryWorkspace w,DiscoveryScopeDescriptor s,Guid? operation=null){var p=w.Passport(Read(s));return w.BeginInspection(new(s.ScopeId,p.TargetId,p.Generation,operation??Guid.NewGuid()));}
    private static void Check(bool value){if(!value)throw new InvalidOperationException("Inspection assertion failed.");}
    private static async Task Reject(string code,Func<Task> action){try{await action();}catch(PolicyException e){Check(e.Code==code);return;}throw new InvalidOperationException("Expected "+code);}
    private static Task Reject(string code,Action action)=>Reject(code,()=>{action();return Task.CompletedTask;});
    public static async Task RunAsync(Func<string,Func<Task>,Task> test)
    {
        await test("inspection sends one fixed source-bound GET and publishes only three reported configuration facts",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var id=Guid.NewGuid();var r=await w.InspectAsync(Begin(w,s,id),true);
            Check(r.Status=="completed"&&r.Passport!.SchemaVersion==2&&r.Passport.Facts.Count(f=>f.State=="reported")==3&&!r.PhysicalIdentityConfirmed&&!r.CanStartPrint);
            var request=await server.First.Task;Check(request.StartsWith("GET /printer/objects/query?configfile=settings&toolhead=extruder&mcu=mcu_version HTTP/1.1\r\n",StringComparison.Ordinal));
            Check(!request.Contains("Authorization:",StringComparison.OrdinalIgnoreCase)&&!request.Contains("Cookie:",StringComparison.OrdinalIgnoreCase)&&server.Requests==1&&server.SourceLoopback);
            Check(!w.CancelInspection(id));
        });
        await test("active extruder selects its settings and configured nozzle never populates the installed nozzle",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var p=(await w.InspectAsync(Begin(w,s),true)).Passport!;
            Check(p.Facts.Single(f=>f.Key=="configured-nozzle-diameter-mm").Value!.Number==.4&&p.Facts.Single(f=>f.Key=="active-extruder").Value!.Text=="extruder1");
            Check(p.Facts.Where(f=>f.Key is "model-key" or "technology" or "nozzle-diameter-mm" or "loaded-material-id").All(f=>f.State=="unknown"));
            var json=JsonSerializer.Serialize(p);Check(!json.Contains("PRIVATE_MACRO_PAYLOAD",StringComparison.Ordinal)&&!json.Contains("INVENTED_MODEL",StringComparison.Ordinal));
        });
        await test("missing or unsupported active extruder leaves its configuration unknown without guessing extruder zero",async()=>{
            foreach(var body in new[]{Body.Replace("\"extruder1\"}","\"custom-tool\"}",StringComparison.Ordinal),"{\"result\":{\"status\":{\"mcu\":{\"mcu_version\":\"v1\"}}}}"}){
                await using var server=new Server{Data=Encoding.UTF8.GetBytes(body)};using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var r=await w.InspectAsync(Begin(w,s),true);
                Check(r.Status=="completed"&&r.Passport!.Facts.Single(f=>f.Key=="configured-nozzle-diameter-mm").Value is null&&r.Passport.Facts.Single(f=>f.Key=="active-extruder").Value is null);}
        });
        await test("native decline, pending cancellation and pre-cancelled lifetime create no HTTP and no fresh evidence",async()=>{
            foreach(var mode in new[]{"decline","cancel","token"}){await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var id=Guid.NewGuid();var lease=Begin(w,s,id);
                using var cts=new CancellationTokenSource();if(mode=="cancel")Check(w.CancelInspection(id));if(mode=="token")cts.Cancel();
                var r=await w.InspectAsync(lease,mode!="decline",cts.Token);Check(r.Status==(mode=="decline"?"declined":"cancelled")&&server.Requests==0&&r.Passport!.Generation==1);w.RequireIdle();}
        });
        await test("inspection binds target protocol, scope and snapshot generation before native permission",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server,PrinterServiceProtocol.OctoPrint));
            await Reject("EQUIPMENT_INSPECT_UNSUPPORTED",()=>Begin(w,s));s=w.Configure(Selection(server));
            foreach(var r in new[]{new EquipmentInspectRequest(Guid.NewGuid(),s.Targets[0].TargetId,1,Guid.NewGuid()),new(s.ScopeId,Guid.NewGuid(),1,Guid.NewGuid())})await Reject("DISCOVERY_SCOPE_STALE",()=>w.BeginInspection(r));
            await Reject("EQUIPMENT_INSPECT_STALE",()=>w.BeginInspection(new(s.ScopeId,s.Targets[0].TargetId,2,Guid.NewGuid())));Check(server.Requests==0);
        });
        await test("inspection reservation blocks configure, scan and review until cleanup",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);
            await Reject("DISCOVERY_BUSY",()=>w.Configure(Selection(server)));await Reject("DISCOVERY_BUSY",()=>w.ScanAsync(new(s.ScopeId,Guid.NewGuid())));
            await Reject("DISCOVERY_BUSY",()=>w.BeginReview(new(s.ScopeId,s.Targets[0].TargetId,1)));w.AbandonInspection(lease);w.RequireIdle();Check(server.Requests==0);
        });
        await test("inspection cancellation is ID-bound and cleanup completes before retry",async()=>{
            await using var server=new Server(hold:true);using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var id=Guid.NewGuid();var lease=Begin(w,s,id);var pending=w.InspectAsync(lease,true);
            await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));Check(!w.CancelInspection(Guid.NewGuid())&&w.CancelInspection(id));var r=await pending;
            Check(r.Status=="cancelled"&&r.Passport!.Facts.All(f=>f.State=="unknown"));w.RequireIdle();server.Release();Check((await w.InspectAsync(Begin(w,s),true)).Status=="completed");
        });
        await test("network change during inspection cancels IO and publishes no passport",async()=>{
            await using var server=new Server(hold:true);using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var pending=w.InspectAsync(Begin(w,s),true);
            await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));w.NetworkChanged();var r=await pending;Check(r.Status=="scope-changed"&&r.Passport is null&&w.State().Scope is null);w.RequireIdle();
        });
        await test("UTC, monotonic deadline and rollback are rechecked after native permission before HTTP",async()=>{
            foreach(var kind in new[]{"utc","mono","rollback"}){await using var server=new Server();var clock=new Clock();using var w=new DiscoveryWorkspace(new Inventory(),true,clock);var s=w.Configure(Selection(server));var lease=Begin(w,s);
                if(kind=="utc")clock.Now=lease.ExpiresAt;if(kind=="mono")clock.Tick=TimeSpan.FromMinutes(2).Ticks;if(kind=="rollback")clock.Tick=-1;
                var r=await w.InspectAsync(lease,true);Check(r.Status=="scope-changed"&&r.Passport is null&&server.Requests==0);w.RequireIdle();}
        });
        await test("a failed retry withdraws only its reported facts and preserves operator confirmations",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));await w.InspectAsync(Begin(w,s),true);
            var p=w.Passport(Read(s));w.CommitReview(w.BeginReview(new(s.ScopeId,p.TargetId,p.Generation)),new(true,[new("nozzle-diameter-mm",new(null,.6)),new("loaded-material-id",new("petg",null))]));
            server.Data=Encoding.UTF8.GetBytes("{}");var r=await w.InspectAsync(Begin(w,s),true);Check(r.Status=="not-recognized");
            Check(r.Passport!.Facts.Count(f=>f.State=="confirmed")==2&&r.Passport.Facts.Where(f=>f.Key is "firmware-version" or "configured-nozzle-diameter-mm" or "active-extruder").All(f=>f.State=="unknown"));
        });
        await test("configured and operator nozzles are separate facts, not a hidden trust override",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));await w.InspectAsync(Begin(w,s),true);var p=w.Passport(Read(s));
            var r=w.CommitReview(w.BeginReview(new(s.ScopeId,p.TargetId,p.Generation)),new(true,[new("nozzle-diameter-mm",new(null,.6))]));
            Check(r.Facts.Single(f=>f.Key=="configured-nozzle-diameter-mm").Value!.Number==.4&&r.Facts.Single(f=>f.Key=="nozzle-diameter-mm").Value!.Number==.6&&!r.CanStartPrint);
        });
        await test("inspection handles auth and redirects without credentials or following new endpoints",async()=>{
            foreach(var code in new[]{401,403,302,500}){await using var server=new Server{Status=code};using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));
                var r=await w.InspectAsync(Begin(w,s),true);Check(r.Status==(code is 401 or 403?"authentication-required":"not-recognized")&&server.Requests==1);}
        });
        await test("malformed known fields, duplicate JSON, excessive depth and invalid Unicode reject the whole response",async()=>{
            foreach(var body in new[]{Body.Replace("0.4","0"),Body.Replace("0.4","1e999"),Body.Replace("0.4","\"0.4\""),Body.Replace("\"v0.12-mcu\"","\"bad\\nversion\""),
                Body.Replace("\"extruder1\"}","true}"),"{\"result\":1,\"result\":2}","[[[[[[[[[0]]]]]]]]]",Body.Replace("v0.12-mcu","\\uD800"),Body.Replace("\"settings\":{","\"settings\":{\"nozzle\":{\"x\":1},")+"trailing"}){
                await using var server=new Server{Data=Encoding.UTF8.GetBytes(body)};using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));
                var r=await w.InspectAsync(Begin(w,s),true);Check(r.Status=="response-rejected"&&r.Passport!.Facts.All(f=>f.State=="unknown"));}
        });
        await test("inspection bounds response bytes, chunked bodies, JSON object counts and content types",async()=>{
            foreach(var mode in new[]{"length","chunked","properties","media","encoding","utf8"}){await using var server=new Server();
                if(mode is "length" or "chunked")server.Data=Encoding.UTF8.GetBytes(new string(' ',65537));if(mode=="chunked")server.Chunked=true;
                if(mode=="properties")server.Data=Encoding.UTF8.GetBytes("{"+string.Join(',',Enumerable.Range(0,129).Select(i=>"\"p"+i+"\":0"))+"}");
                if(mode=="media")server.Media="text/plain";if(mode=="encoding")server.EncodingHeader=true;if(mode=="utf8")server.Data=[0xc0,0xaf];
                using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));Check((await w.InspectAsync(Begin(w,s),true)).Status=="response-rejected");}
        });
        await test("inspection has a three-second response deadline and releases its busy state",async()=>{
            await using var server=new Server(hold:true);using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var r=await w.InspectAsync(Begin(w,s),true).WaitAsync(TimeSpan.FromSeconds(5));
            Check(r.Status=="timed-out");w.RequireIdle();
        });
        await test("inspection operation IDs and host capsules cannot be replayed or executed concurrently",async()=>{
            await using var server=new Server(hold:true);using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var id=Guid.NewGuid();var lease=Begin(w,s,id);var pending=w.InspectAsync(lease,true);
            await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));await Reject("EQUIPMENT_INSPECT_STALE",()=>w.InspectAsync(lease,true));w.AbandonInspection(lease);await Reject("DISCOVERY_BUSY",()=>w.RequireIdle());
            w.CancelInspection(id);await pending;await Reject("DISCOVERY_REPLAY",()=>Begin(w,s,id));await Reject("EQUIPMENT_INSPECT_STALE",()=>w.InspectAsync(lease,true));
        });
        await test("evidence expiration during native permission invalidates its base generation before IO",async()=>{
            await using var server=new Server();var clock=new Clock();using var w=new DiscoveryWorkspace(new Inventory(),true,clock);var s=w.Configure(Selection(server));var p=w.Passport(Read(s));
            w.CommitReview(w.BeginReview(new(s.ScopeId,p.TargetId,p.Generation)),new(true,[new("nozzle-diameter-mm",new(null,.6))]));clock.Advance(100);var lease=Begin(w,s);clock.Advance(20);
            Check((await w.InspectAsync(lease,true)).Status=="scope-changed"&&server.Requests==0);
        });
        await test("inspection bridge accepts only owned IDs and generation, never paths, values or approval",async()=>{
            string Packet(object payload)=>JsonSerializer.Serialize(new{version=1,requestId=Guid.NewGuid(),command="equipment.inspect",payload},BridgeProtocol.Json);
            var r=new EquipmentInspectRequest(Guid.NewGuid(),Guid.NewGuid(),1,Guid.NewGuid());Check(BridgeProtocol.Payload<EquipmentInspectRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet(r)))==r);
            foreach(var key in new[]{"url","path","query","headers","credentials","apiKey","password","authorization","useApiKey","allowInsecure","approved","values","firmwareVersion","configuredNozzleMm"}){
                var json=JsonSerializer.Serialize(r,BridgeProtocol.Json);using var doc=JsonDocument.Parse(json[..^1]+",\""+key+"\":\"forged\"}");
                await Reject("INVALID_PAYLOAD",()=>BridgeProtocol.Payload<EquipmentInspectRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet(doc.RootElement))));}
        });
    }
    private sealed class Server:IAsyncDisposable
    {
        private readonly TcpListener listener=new(IPAddress.Loopback,0);private readonly CancellationTokenSource life=new();private readonly Task run;private readonly TaskCompletionSource barrier=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public byte[] Data=Encoding.UTF8.GetBytes(Body);public int Status=200;public string Media="application/json";public bool Chunked,EncodingHeader,SourceLoopback;public int Requests;public int Port{get;}
        public TaskCompletionSource<string> First {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Server(bool hold=false){listener.Start();Port=((IPEndPoint)listener.LocalEndpoint).Port;if(!hold)barrier.TrySetResult();run=Serve();}public void Release()=>barrier.TrySetResult();
        private async Task Serve(){try{while(!life.IsCancellationRequested){using var client=await listener.AcceptTcpClientAsync(life.Token);SourceLoopback=((IPEndPoint)client.Client.RemoteEndPoint!).Address.Equals(IPAddress.Loopback);
            await using var stream=client.GetStream();var bytes=new byte[4096];var length=0;while(length<bytes.Length){var n=await stream.ReadAsync(bytes.AsMemory(length),life.Token);if(n==0)break;length+=n;if(Encoding.ASCII.GetString(bytes,0,length).Contains("\r\n\r\n",StringComparison.Ordinal))break;}
            Interlocked.Increment(ref Requests);First.TrySetResult(Encoding.ASCII.GetString(bytes,0,length));await barrier.Task.WaitAsync(life.Token);var body=Data;
            var header=Encoding.ASCII.GetBytes("HTTP/1.1 "+Status+" Result\r\nContent-Type: "+Media+"\r\n"+(Chunked?"Transfer-Encoding: chunked":"Content-Length: "+body.Length)+(EncodingHeader?"\r\nContent-Encoding: gzip":"")+(Status==302?"\r\nLocation: http://127.0.0.1:1/other":"")+"\r\nConnection: close\r\n\r\n");
            try{await stream.WriteAsync(header,life.Token);if(Chunked)await stream.WriteAsync(Encoding.ASCII.GetBytes(body.Length.ToString("x")+"\r\n"),life.Token);await stream.WriteAsync(body,life.Token);if(Chunked)await stream.WriteAsync(Encoding.ASCII.GetBytes("\r\n0\r\n\r\n"),life.Token);}catch(IOException){}
        }}catch(OperationCanceledException)when(life.IsCancellationRequested){}catch(SocketException)when(life.IsCancellationRequested){}}
        public async ValueTask DisposeAsync(){life.Cancel();listener.Stop();await run;life.Dispose();}
    }
}
