using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class PrinterApiKeyChecks
{
    private const string Key="synthetic-one-shot-api-key-18";
    private sealed class Inventory(bool local=true):IHostNetworkInventory {
        public HostNetworkAdapter[] Read()=>[new("fixture","Synthetic only",local?"127.0.0.1":"192.168.50.10",local?8:24,[])]; }
    private sealed class Clock:TimeProvider {
        public DateTimeOffset Now=DateTimeOffset.Parse("2026-10-25T12:00:00Z");public long Tick;
        public override DateTimeOffset GetUtcNow()=>Now;public override long GetTimestamp()=>Tick;public override long TimestampFrequency=>TimeSpan.TicksPerSecond; }
    private static SecureString Secure(string text){var s=new SecureString();foreach(var c in text)s.AppendChar(c);return s;}
    private static PrinterApiKey ApiKey(string text=Key){using var s=Secure(text);return PrinterApiKey.Create(s);}
    private static void Check(bool value){if(!value)throw new InvalidOperationException("API key assertion failed");}
    private static void Reject(string code,Action action){try{action();}catch(PolicyException e){Check(e.Code==code);return;}throw new InvalidOperationException("Expected "+code);}
    private static HostDiscoverySelection Selection(Server s,bool tls=false)=>new("fixture","127.0.0.1",["127.0.0.1"],s.Port,tls,PrinterServiceProtocol.Moonraker);
    private static HostEquipmentInspection Begin(DiscoveryWorkspace w,DiscoveryScopeDescriptor s,Guid? operation=null){var p=w.Passport(new(s.ScopeId,s.Targets[0].TargetId));return w.BeginInspection(new(s.ScopeId,p.TargetId,p.Generation,operation??Guid.NewGuid()));}
    public static async Task RunAsync(Func<string,Func<Task>,Task> test)
    {
        await test("API key rejects empty, oversized, whitespace, CRLF, control and non-ASCII input without echo",()=>{
            foreach(var value in new[]{"",new string('a',257),"a b"," a","a\t","a\r\nX:bad","a\0","a\u007f","ключ","\ud800"})
                Reject("EQUIPMENT_KEY_INVALID",()=>{using var key=ApiKey(value);});
            using var max=ApiKey(new string('!',256));Check(max.ToString().Contains("redacted"));return Task.CompletedTask;
        });
        await test("API key copies SecureString and has no public serializable secret",()=>{
            using var password=Secure(Key);using var key=PrinterApiKey.Create(password);password.Clear();
            Check(JsonSerializer.Serialize(key,BridgeProtocol.Json)=="{}"&&!key.ToString().Contains(Key));key.Dispose();key.Dispose();return Task.CompletedTask;
        });
        await test("one-shot authenticated inspection uses only the fixed GET header and keeps identity unknown",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);
            using(var key=ApiKey())w.SetInspectionApiKey(lease,key); // Caller disposal cannot invalidate the host-owned copy.
            var r=await w.InspectAsync(lease,true);Check(r.Status=="completed"&&server.Requests==1&&server.Authenticated==1);
            Check(server.Last!.StartsWith("GET /printer/objects/query?configfile=settings&toolhead=extruder&mcu=mcu_version HTTP/1.1\r\n"));
            Check(!server.Last.Split("\r\n")[0].Contains(Key)&&!server.Last.Contains("Authorization:")&&!server.Last.Contains("Cookie:"));
            Check(!JsonSerializer.Serialize(r,BridgeProtocol.Json).Contains(Key)&&!JsonSerializer.Serialize(lease,BridgeProtocol.Json).Contains(Key)&&!r.PhysicalIdentityConfirmed&&!r.CanStartPrint);
        });
        await test("inspection key is not retained for a retry or service scan",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);using var key=ApiKey();w.SetInspectionApiKey(lease,key);
            Check((await w.InspectAsync(lease,true)).Status=="completed");Check((await w.InspectAsync(Begin(w,s),true)).Status=="authentication-required");
            await w.ScanAsync(new(s.ScopeId,Guid.NewGuid()));Check(server.Requests==3&&server.Authenticated==1&&!server.Last!.Contains("X-Api-Key:"));
        });
        await test("wrong key yields authentication-required without a retry or secret in the report",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);using var key=ApiKey("wrong-fixture-key");w.SetInspectionApiKey(lease,key);
            var r=await w.InspectAsync(lease,true);Check(r.Status=="authentication-required"&&server.Requests==1&&server.Authenticated==0&&!JsonSerializer.Serialize(r,BridgeProtocol.Json).Contains("wrong-fixture-key"));
        });
        await test("plain or JSON-escaped full key reflection rejects the response before fact publication",async()=>{
            foreach(var escaped in new[]{false,true}){await using var server=new Server();var reflected=escaped?string.Concat(Key.Select(c=>"\\u"+((int)c).ToString("x4"))):Key;
                server.Body="{\"result\":{\"status\":{\"mcu\":{\"mcu_version\":\""+reflected+"\"}}}}";
                using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);using var key=ApiKey();w.SetInspectionApiKey(lease,key);
                var r=await w.InspectAsync(lease,true);Check(r.Status=="response-rejected"&&r.Passport!.Facts.All(f=>f.State=="unknown")&&!JsonSerializer.Serialize(r,BridgeProtocol.Json).Contains(Key));}
        });
        await test("credentials never follow a redirect",async()=>{
            await using var other=new Server();await using var server=new Server{RedirectPort=other.Port};using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));
            var lease=Begin(w,s);using var key=ApiKey();w.SetInspectionApiKey(lease,key);Check((await w.InspectAsync(lease,true)).Status=="not-recognized");Check(server.Requests==1&&other.Requests==0);
        });
        await test("HTTP key is denied for private LAN even when fixtures are enabled",async()=>{
            foreach(var fixtures in new[]{false,true}){using var w=new DiscoveryWorkspace(new Inventory(false),fixtures);var s=w.Configure(new("fixture","192.168.50.10",["192.168.50.20"],7125,false,PrinterServiceProtocol.Moonraker));
                var lease=Begin(w,s);Check(!lease.CanUseApiKey);using var key=ApiKey();Reject("EQUIPMENT_KEY_TLS_REQUIRED",()=>w.SetInspectionApiKey(lease,key));Check((await w.InspectAsync(lease,false)).Status=="declined");}
        });
        await test("HTTPS key capability is allowed on an approved LAN target without sending on decline",async()=>{
            using var w=new DiscoveryWorkspace(new Inventory(false));var s=w.Configure(new("fixture","192.168.50.10",["192.168.50.20"],443,true,PrinterServiceProtocol.Moonraker));
            var lease=Begin(w,s);Check(lease.CanUseApiKey);using var key=ApiKey();w.SetInspectionApiKey(lease,key);Check((await w.InspectAsync(lease,false)).Status=="declined");
        });
        await test("untrusted HTTPS certificate is rejected before any API key HTTP request",async()=>{
            await using var server=new Server(tls:true);using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server,true));var lease=Begin(w,s);using var key=ApiKey();w.SetInspectionApiKey(lease,key);
            Check((await w.InspectAsync(lease,true)).Status=="unavailable"&&server.Requests==0);
        });
        await test("native decline, pre-cancel and abandon send no stored key",async()=>{
            foreach(var mode in new[]{"decline","cancel","abandon"}){await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var id=Guid.NewGuid();var lease=Begin(w,s,id);using var key=ApiKey();w.SetInspectionApiKey(lease,key);
                if(mode=="abandon")w.AbandonInspection(lease);else {if(mode=="cancel")w.CancelInspection(id);Check((await w.InspectAsync(lease,mode!="decline")).Status==(mode=="cancel"?"cancelled":"declined"));}
                Check(server.Requests==0);Check((await w.InspectAsync(Begin(w,s),true)).Status=="authentication-required"&&server.Authenticated==0);}
        });
        await test("key attachment requires the owned fresh reservation and cannot replace a key",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);using var key=ApiKey();w.SetInspectionApiKey(lease,key);
            Reject("EQUIPMENT_INSPECT_STALE",()=>w.SetInspectionApiKey(lease,key));using var other=new DiscoveryWorkspace(new Inventory(),true);other.Configure(Selection(server));Reject("EQUIPMENT_INSPECT_STALE",()=>other.SetInspectionApiKey(lease,key));
            w.AbandonInspection(lease);Reject("EQUIPMENT_INSPECT_STALE",()=>w.SetInspectionApiKey(lease,key));Check(server.Requests==0);
        });
        await test("expired UTC or monotonic reservation cannot acquire or send credentials",async()=>{
            foreach(var kind in new[]{"utc","mono"}){await using var server=new Server();var clock=new Clock();using var w=new DiscoveryWorkspace(new Inventory(),true,clock);var s=w.Configure(Selection(server));var lease=Begin(w,s);using var key=ApiKey();
                if(kind=="utc")clock.Now=lease.ExpiresAt;else clock.Tick=TimeSpan.FromMinutes(2).Ticks;
                Reject("EQUIPMENT_INSPECT_STALE",()=>w.SetInspectionApiKey(lease,key));Check((await w.InspectAsync(lease,true)).Status=="scope-changed"&&server.Requests==0);}
        });
        await test("network revocation before send prevents credential use",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);using var key=ApiKey();w.SetInspectionApiKey(lease,key);w.NetworkChanged();
            Reject("EQUIPMENT_INSPECT_STALE",()=>w.SetInspectionApiKey(lease,key));Check((await w.InspectAsync(lease,true)).Status=="scope-changed"&&server.Requests==0);
        });
        await test("authenticated IO cancellation releases busy state and key before retry",async()=>{
            await using var server=new Server(hold:true);using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var id=Guid.NewGuid();var lease=Begin(w,s,id);using var key=ApiKey();w.SetInspectionApiKey(lease,key);var task=w.InspectAsync(lease,true);
            await server.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(3));Reject("EQUIPMENT_INSPECT_STALE",()=>w.SetInspectionApiKey(lease,key));Check(w.CancelInspection(id));Check((await task).Status=="cancelled");w.RequireIdle();server.Release();
            Check((await w.InspectAsync(Begin(w,s),true)).Status=="authentication-required"&&server.Authenticated==1);
        });
        await test("disposed credential is rejected without consuming the reservation",async()=>{
            await using var server=new Server();using var w=new DiscoveryWorkspace(new Inventory(),true);var s=w.Configure(Selection(server));var lease=Begin(w,s);var key=ApiKey();key.Dispose();
            try{w.SetInspectionApiKey(lease,key);throw new InvalidOperationException("Expected disposal rejection");}catch(ObjectDisposedException){}
            Check((await w.InspectAsync(lease,false)).Status=="declined"&&server.Requests==0);
        });
    }
    private sealed class Server:IAsyncDisposable
    {
        private readonly TcpListener listener=new(IPAddress.Loopback,0);private readonly CancellationTokenSource life=new();private readonly Task run;
        private readonly TaskCompletionSource barrier=new(TaskCreationOptions.RunContinuationsAsynchronously);private readonly bool tls;
        public int Port{get;}public int Requests,Authenticated,RedirectPort;public string? Last;public string Body="{\"result\":{\"status\":{\"mcu\":{\"mcu_version\":\"v0.12-test\"}}}}";
        public TaskCompletionSource Arrived {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Server(bool hold=false,bool tls=false){this.tls=tls;listener.Start();Port=((IPEndPoint)listener.LocalEndpoint).Port;if(!hold)barrier.TrySetResult();run=Serve();}public void Release()=>barrier.TrySetResult();
        private async Task Serve(){try{while(!life.IsCancellationRequested){using var client=await listener.AcceptTcpClientAsync(life.Token);await using var network=client.GetStream();
            if(tls){using var rsa=RSA.Create(2048);var cr=new CertificateRequest("CN=untrusted-fixture.invalid",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);using var cert=cr.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddMinutes(5));
                await using var ssl=new SslStream(network,true);try{await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=cert},life.Token);var b=new byte[1];if(await ssl.ReadAsync(b,life.Token)>0)Requests++;}catch(IOException){}catch(System.Security.Authentication.AuthenticationException){}continue;}
            var bytes=new byte[4096];var length=0;while(length<bytes.Length){var n=await network.ReadAsync(bytes.AsMemory(length),life.Token);if(n==0)break;length+=n;if(Encoding.ASCII.GetString(bytes,0,length).Contains("\r\n\r\n"))break;}
            Last=Encoding.ASCII.GetString(bytes,0,length);Requests++;var authenticated=Last.Split("\r\n").Any(h=>h=="X-Api-Key: "+Key);if(authenticated)Authenticated++;Arrived.TrySetResult();await barrier.Task.WaitAsync(life.Token);
            var body=Body;var status=RedirectPort!=0?302:authenticated?200:401;
            var reply=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+" Result\r\nContent-Type: application/json\r\nContent-Length: "+body.Length+(RedirectPort!=0?"\r\nLocation: http://127.0.0.1:"+RedirectPort+"/other":"")+"\r\nConnection: close\r\n\r\n"+body);
            try{await network.WriteAsync(reply,life.Token);}catch(IOException){}
        }}catch(OperationCanceledException)when(life.IsCancellationRequested){}catch(SocketException)when(life.IsCancellationRequested){}}
        public async ValueTask DisposeAsync(){life.Cancel();listener.Stop();await run;life.Dispose();}
    }
}
