using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class DiscoveryWorkspaceChecks
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now=DateTimeOffset.Parse("2026-10-24T12:00:00Z"); public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class Inventory : IHostNetworkInventory {
        public HostNetworkAdapter[] Adapters = [new("ethernet","Fixture Ethernet","192.168.10.10",24,["192.168.10.1"]),new("wifi","Fixture Wi-Fi","192.168.10.11",24,[])];
        public bool Unavailable;
        public HostNetworkAdapter[] Read() => Unavailable ? throw new PolicyException("NETWORK_UNAVAILABLE","fixture") : Adapters;
    }
    private static HostDiscoverySelection Selection(string[]? addresses=null) => new("ethernet","192.168.10.10",addresses??["192.168.10.50"],80,false,PrinterServiceProtocol.OctoPrint);
    private static Inventory Loopback() => new() { Adapters=[new("fixture","Loopback fixture","127.0.0.1",8,[])] };
    private static HostDiscoverySelection Selection(Server server) => new("fixture","127.0.0.1",["127.0.0.1"],server.Port,false,PrinterServiceProtocol.OctoPrint);
    private static void Check(bool value) { if(!value)throw new InvalidOperationException("Discovery workspace assertion failed."); }
    private static async Task Reject(string code,Func<Task> action) { try {await action();}catch(PolicyException e){Check(e.Code==code);return;}throw new InvalidOperationException("Expected "+code); }
    private static Task Reject(string code,Action action) => Reject(code,()=>{action();return Task.CompletedTask;});

    public static async Task RunAsync(Func<string,Func<Task>,Task> test)
    {
        await test("native scope authorizes only canonical explicit addresses on the selected subnet",async()=>{
            var inventory=new Inventory(); var approved=NetworkScopeAuthority.Authorize(Selection(),inventory);
            Check(approved.Adapter.InterfaceId=="ethernet");
            foreach(var text in new[]{"8.8.8.8","0.0.0.0","127.0.0.1","169.254.1.2","192.168.11.50","192.168.10.0","192.168.10.255","192.168.10.1","192.168.10.10","192.168.10.11","192.168.010.50","0xc0a80a32","3232238130","http://192.168.10.50","192.168.10.50:80","192.168.10.50/24","::ffff:192.168.10.50"})
                await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(Selection([text]),inventory));
        });
        await test("native scope uses the actual subnet mask for directed broadcast and membership",async()=>{
            var inventory=new Inventory {Adapters=[new("ethernet","Fixture","192.168.10.130",25,[])]};
            var input=Selection(["192.168.10.129"]) with {SourceAddress="192.168.10.130"}; _=NetworkScopeAuthority.Authorize(input,inventory);
            foreach(var text in new[]{"192.168.10.128","192.168.10.255","192.168.10.127"}) await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(input with {Addresses=[text]},inventory));
            inventory.Adapters=[new("ethernet","Fixture","10.1.2.3",8,[])]; input=input with {SourceAddress="10.1.2.3",Addresses=["10.0.0.255"]}; _=NetworkScopeAuthority.Authorize(input,inventory);
            await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(input with {Addresses=["10.255.255.255"]},inventory));
        });
        await test("scope rejects missing or ambiguous NIC, unsupported masks and excessive native input",async()=>{
            var inventory=new Inventory();
            foreach(var input in new[]{Selection() with {InterfaceId="missing"},Selection() with {SourceAddress="192.168.10.12"},Selection([]),Selection(Enumerable.Repeat("192.168.10.50",9).ToArray()),Selection() with {Port=0},Selection() with {Port=65536},Selection() with {Protocol=(PrinterServiceProtocol)999}})
                await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(input,inventory));
            foreach(var prefix in new[]{0,7,31,32,33}) {inventory.Adapters=[new("ethernet","Fixture","192.168.10.10",prefix,[])];await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(Selection(),inventory));}
            inventory.Adapters=[inventory.Adapters[0] with {PrefixLength=24},inventory.Adapters[0] with {PrefixLength=24}];
            await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(Selection(),inventory));
        });
        await test("production workspace cannot authorize loopback fixture or a public source interface",async()=>{
            await using var server=new Server(); using var workspace=new DiscoveryWorkspace(Loopback());
            await Reject("DISCOVERY_SCOPE_REJECTED",()=>workspace.Configure(Selection(server)));
            var inventory=new Inventory {Adapters=[new("ethernet","Fixture","8.8.8.2",24,[])]};
            await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(Selection(["8.8.8.3"]) with {SourceAddress="8.8.8.2"},inventory));
            Check(server.Requests==0);
        });
        await test("native scope excludes private addresses on nonselectable or tunnel interfaces",async()=>{
            var inventory=new Inventory();inventory.Adapters=[..inventory.Adapters,new("tunnel","Fixture tunnel","192.168.10.12",32,[],false)];
            await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(Selection(["192.168.10.12"]),inventory));
            inventory.Adapters[2]=inventory.Adapters[2] with {PrefixLength=24};
            await Reject("DISCOVERY_SCOPE_REJECTED",()=>NetworkScopeAuthority.Authorize(Selection() with {InterfaceId="tunnel",SourceAddress="192.168.10.12"},inventory));
        });
        await test("workspace owns scope IDs, deduplicates targets and copies native and renderer arrays",()=>{
            var inventory=new Inventory();using var workspace=new DiscoveryWorkspace(inventory);var input=Selection(["192.168.10.50","192.168.10.50"]);
            var scope=workspace.Configure(input);Check(scope.Targets.Length==1 && !scope.Fixture);
            input.Addresses[0]="8.8.8.8";scope.Targets[0]=scope.Targets[0] with {Address="8.8.8.8"};
            var state=workspace.State();Check(state.Scope!.Targets[0].Address=="192.168.10.50" && state.Scope.ScopeId==scope.ScopeId && state.ActiveScanId is null);
            return Task.CompletedTask;
        });
        await test("scope lease expires at the exact TTL boundary and on clock rollback before network",async()=>{
            await using var server=new Server();var clock=new Clock();using var workspace=new DiscoveryWorkspace(Loopback(),true,clock);
            var a=workspace.Configure(Selection(server));clock.Now=a.ExpiresAt;
            await Reject("DISCOVERY_SCOPE_STALE",()=>workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid())));
            a=workspace.Configure(Selection(server));clock.Now=a.CreatedAt.AddTicks(-1);
            await Reject("DISCOVERY_SCOPE_STALE",()=>workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid())));Check(server.Requests==0 && workspace.State().Scope is null);
        });
        await test("scope refresh revokes changed NIC, prefix, new gateway or unavailable inventory",()=>{
            foreach(var kind in new[]{"removed","prefix","gateway","unavailable"}){
                var inventory=new Inventory();using var workspace=new DiscoveryWorkspace(inventory);workspace.Configure(Selection());
                if(kind=="removed")inventory.Adapters=[];
                if(kind=="prefix")inventory.Adapters[0]=inventory.Adapters[0] with {PrefixLength=16};
                if(kind=="gateway")inventory.Adapters[0]=inventory.Adapters[0] with {Gateways=["192.168.10.50"]};
                if(kind=="unavailable")inventory.Unavailable=true;
                Check(workspace.State().Scope is null);
            }
            return Task.CompletedTask;
        });
        await test("configured scan uses real HTTP fixture and publishes only service evidence",async()=>{
            await using var server=new Server();using var workspace=new DiscoveryWorkspace(Loopback(),true);var a=workspace.Configure(Selection(server));var id=Guid.NewGuid();
            var report=await workspace.ScanAsync(new(a.ScopeId,id));
            Check(report.ScopeId==a.ScopeId && report.ScanId==id && report.Fixture && !report.PhysicalIdentityConfirmed && !report.CanStartPrint);
            Check(report.Status=="completed" && report.Results.Length==1 && report.Results[0].TargetId==a.Targets[0].TargetId && report.Results[0].ServiceVersion=="1.10.0");
            var request=await server.First.Task;Check(request.StartsWith("GET /api/version HTTP/1.1\r\n",StringComparison.Ordinal));
            Check(!JsonSerializer.Serialize(report).Contains("printerModel",StringComparison.OrdinalIgnoreCase));Check(workspace.State().ActiveScanId is null);
        });
        await test("scan refuses foreign scopes and replayed IDs without extra traffic",async()=>{
            await using var server=new Server();using var workspace=new DiscoveryWorkspace(Loopback(),true);var a=workspace.Configure(Selection(server));var id=Guid.NewGuid();
            await Reject("DISCOVERY_SCOPE_STALE",()=>workspace.ScanAsync(new(Guid.NewGuid(),id)));Check(server.Requests==0);
            await workspace.ScanAsync(new(a.ScopeId,id));
            await Reject("DISCOVERY_REPLAY",()=>workspace.ScanAsync(new(a.ScopeId,id)));Check(server.Requests==1);
            var b=workspace.Configure(Selection(server));await Reject("DISCOVERY_SCOPE_STALE",()=>workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid())));Check(b.ScopeId!=a.ScopeId);
        });
        await test("cancellation is authenticated by scan ID and busy remains until HTTP cleanup",async()=>{
            await using var server=new Server(hold:true);using var workspace=new DiscoveryWorkspace(Loopback(),true);var a=workspace.Configure(Selection(server));var id=Guid.NewGuid();var pending=workspace.ScanAsync(new(a.ScopeId,id));
            await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));Check(workspace.State().ActiveScanId==id && !workspace.Cancel(Guid.NewGuid()));
            await Reject("DISCOVERY_BUSY",()=>workspace.Configure(Selection(server)));
            await Reject("DISCOVERY_BUSY",()=>workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid())));
            Check(workspace.Cancel(id));var report=await pending.WaitAsync(TimeSpan.FromSeconds(3));Check(report.Status=="cancelled" && report.Results.Length==0 && workspace.State().ActiveScanId is null && !workspace.Cancel(id));
            await using var retry=new Server();var b=workspace.Configure(Selection(retry));Check((await workspace.ScanAsync(new(b.ScopeId,Guid.NewGuid()))).Status=="completed");
        });
        await test("network change cancels an active scan and withdraws all results",async()=>{
            await using var server=new Server(hold:true);using var workspace=new DiscoveryWorkspace(Loopback(),true);var a=workspace.Configure(Selection(server));var pending=workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid()));
            await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));workspace.NetworkChanged();
            var report=await pending.WaitAsync(TimeSpan.FromSeconds(3));Check(report.Status=="scope-changed" && report.Results.Length==0 && workspace.State().Scope is null);
        });
        await test("expiry during a successful HTTP response cannot publish a fresh-looking result",async()=>{
            await using var server=new Server(hold:true);var clock=new Clock();using var workspace=new DiscoveryWorkspace(Loopback(),true,clock);var a=workspace.Configure(Selection(server));var pending=workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid()));
            await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));clock.Now=a.ExpiresAt;server.Release();
            var report=await pending;Check(report.Status=="scope-changed" && report.Results.Length==0 && workspace.State().Scope is null);
        });
        await test("pre-cancelled scan has no network side effect and scope remains reusable",async()=>{
            await using var server=new Server();using var workspace=new DiscoveryWorkspace(Loopback(),true);var a=workspace.Configure(Selection(server));using var cts=new CancellationTokenSource();cts.Cancel();
            try{await workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid()),cts.Token);throw new InvalidOperationException("Expected cancellation");}catch(OperationCanceledException){}
            Check(server.Requests==0);Check((await workspace.ScanAsync(new(a.ScopeId,Guid.NewGuid()))).Status=="completed");
        });
        await test("OctoPrint version never populates firmware or physical printer facts",async()=>{
            await using var server=new Server();using var workspace=new DiscoveryWorkspace(Loopback(),true);var scope=workspace.Configure(Selection(server));
            await workspace.ScanAsync(new(scope.ScopeId,Guid.NewGuid()));var passport=workspace.Passport(new(scope.ScopeId,scope.Targets[0].TargetId));
            Check(passport.Facts.All(f=>f.State=="unknown")&&!passport.PhysicalIdentityConfirmed&&server.Requests==1);
        });
        await test("Moonraker info populates only a reported host-software version from the existing fixed request",async()=>{
            await using var server=new Server {Body="{\"result\":{\"state\":\"ready\",\"software_version\":\"v0.12-fixture\",\"hostname\":\"NOT-A-MODEL\",\"model\":\"INVENTED\",\"nozzle_diameter\":0.4,\"material\":\"pla\"}}"};
            using var workspace=new DiscoveryWorkspace(Loopback(),true);var scope=workspace.Configure(Selection(server) with {Protocol=PrinterServiceProtocol.Moonraker});
            await workspace.ScanAsync(new(scope.ScopeId,Guid.NewGuid()));var passport=workspace.Passport(new(scope.ScopeId,scope.Targets[0].TargetId));
            Check(passport.Facts.Single(f=>f.Key=="controller-software-version").Value!.Text=="v0.12-fixture"&&passport.Facts.Single(f=>f.Key=="controller-software-version").State=="reported");
            Check(passport.Facts.Where(f=>f.Key!="controller-software-version").All(f=>f.State=="unknown"));Check((await server.First.Task).StartsWith("GET /printer/info HTTP/1.1\r\n",StringComparison.Ordinal));
            Check(server.Requests==1&&!JsonSerializer.Serialize(passport).Contains("INVENTED",StringComparison.Ordinal));
        });
        await test("unrecognized retry withdraws its former host-software claim",async()=>{
            await using var server=new Server {Body="{\"result\":{\"state\":\"ready\",\"software_version\":\"v1\"}}"};using var workspace=new DiscoveryWorkspace(Loopback(),true);
            var scope=workspace.Configure(Selection(server) with {Protocol=PrinterServiceProtocol.Moonraker});var request=new EquipmentPassportRequest(scope.ScopeId,scope.Targets[0].TargetId);
            await workspace.ScanAsync(new(scope.ScopeId,Guid.NewGuid()));Check(workspace.Passport(request).Facts.Any(f=>f.State=="reported"));server.Body="{}";
            await workspace.ScanAsync(new(scope.ScopeId,Guid.NewGuid()));Check(workspace.Passport(request).Facts.All(f=>f.State=="unknown"));Check(server.Requests==2);
        });
        await test("passport reads revalidate scope, target ownership, freshness and network without new HTTP",async()=>{
            await using var server=new Server {Body="{\"result\":{\"state\":\"ready\",\"software_version\":\"v1\"}}"};var clock=new Clock();using var workspace=new DiscoveryWorkspace(Loopback(),true,clock);
            var scope=workspace.Configure(Selection(server) with {Protocol=PrinterServiceProtocol.Moonraker});var request=new EquipmentPassportRequest(scope.ScopeId,scope.Targets[0].TargetId);
            await workspace.ScanAsync(new(scope.ScopeId,Guid.NewGuid()));clock.Now=clock.Now.AddMinutes(2);var passport=workspace.Passport(request);
            Check(passport.Facts.Single(f=>f.Key=="controller-software-version").State=="stale"&&server.Requests==1);
            await Reject("DISCOVERY_SCOPE_STALE",()=>workspace.Passport(request with {ScopeId=Guid.NewGuid()}));await Reject("DISCOVERY_SCOPE_STALE",()=>workspace.Passport(request with {TargetId=Guid.NewGuid()}));
            workspace.NetworkChanged();await Reject("DISCOVERY_SCOPE_STALE",()=>workspace.Passport(request));
            var next=workspace.Configure(Selection(server));Check(workspace.Passport(new(next.ScopeId,next.Targets[0].TargetId)).Facts.All(f=>f.State=="unknown"));
        });
        await test("discovery bridge accepts opaque IDs and rejects renderer URLs, scopes and credentials",async()=>{
            string Packet(string command,object payload)=>JsonSerializer.Serialize(new{version=1,requestId=Guid.NewGuid(),command,payload},BridgeProtocol.Json);
            var input=new DiscoveryScanRequest(Guid.NewGuid(),Guid.NewGuid());
            Check(BridgeProtocol.Payload<DiscoveryScanRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet("discovery.scan",input)))==input);
            foreach(var extra in new[]{"\"url\":\"http://private/\",","\"sourceAddress\":\"192.168.1.2\",","\"headers\":{},","\"credentials\":\"secret\",","\"targets\":[],","\"fixtures\":true,"}){
                using var json=JsonDocument.Parse("{"+extra+JsonSerializer.Serialize(input,BridgeProtocol.Json)[1..]);
                await Reject("INVALID_PAYLOAD",()=>BridgeProtocol.Payload<DiscoveryScanRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet("discovery.scan",json.RootElement))));
            }
            await Reject("INVALID_PAYLOAD",()=>BridgeProtocol.RequireEmptyPayload(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet("discovery.configure",new{url="private"}))));
            await Reject("COMMAND_DENIED",()=>BridgeProtocol.Parse(BridgeProtocol.Origin,Packet("discovery.fetch",new{})));
        });
    }

    private sealed class Server : IAsyncDisposable
    {
        private readonly TcpListener listener=new(IPAddress.Loopback,0);private readonly CancellationTokenSource lifetime=new();private readonly Task run;
        private readonly TaskCompletionSource barrier=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> First=new(TaskCreationOptions.RunContinuationsAsynchronously);public int Requests;public int Port{get;}
        public string Body="{\"api\":\"0.1\",\"server\":\"1.10.0\",\"text\":\"OctoPrint 1.10.0\"}";
        public Server(bool hold=false){listener.Start();Port=((IPEndPoint)listener.LocalEndpoint).Port;if(!hold)barrier.TrySetResult();run=Serve();}
        public void Release()=>barrier.TrySetResult();
        private async Task Serve(){try{while(!lifetime.IsCancellationRequested){using var client=await listener.AcceptTcpClientAsync(lifetime.Token);await using var stream=client.GetStream();var buffer=new byte[4096];var length=0;
            while(length<buffer.Length){var count=await stream.ReadAsync(buffer.AsMemory(length),lifetime.Token);if(count==0)break;length+=count;if(Encoding.ASCII.GetString(buffer,0,length).Contains("\r\n\r\n",StringComparison.Ordinal))break;}
            Interlocked.Increment(ref Requests);First.TrySetResult(Encoding.ASCII.GetString(buffer,0,length));await barrier.Task.WaitAsync(lifetime.Token);
            var body=Body;var response=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: "+body.Length+"\r\nConnection: close\r\n\r\n"+body);
            try{await stream.WriteAsync(response,lifetime.Token);}catch(IOException){}
        }}catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}catch(SocketException)when(lifetime.IsCancellationRequested){}}
        public async ValueTask DisposeAsync(){lifetime.Cancel();listener.Stop();await run;lifetime.Dispose();}
    }
}
