using System.Net;
using System.Net.Sockets;
using System.Text;
using Aria.Additive.Core;

internal static class LocalPrinterProbeChecks
{
    private const string Octo = "{\"api\":\"0.1\",\"server\":\"1.11.0\",\"text\":\"OctoPrint 1.11.0\"}";
    private const string Moon = "{\"result\":{\"state\":\"ready\",\"software_version\":\"v0.12.0-test\",\"hostname\":\"private-printer\",\"config_file\":\"/private/printer.cfg\"}}";
    private static void Check(bool value) { if (!value) throw new InvalidOperationException("Probe assertion failed."); }
    private static void Reject(Action action) { try { action(); } catch (PolicyException) { return; } throw new InvalidOperationException("Expected rejection."); }
    private static byte[] Response(string body, string status = "200 OK", string headers = "Content-Type: application/json\r\n")
    { var bytes=Encoding.UTF8.GetBytes(body); return [..Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{headers}Content-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"),..bytes]; }
    private static LocalPrinterProbeScope Scope(Server server, PrinterServiceProtocol protocol=PrinterServiceProtocol.OctoPrint) =>
        new([new(IPAddress.Loopback, server.Port, false, protocol)], allowLoopbackFixtures:true);

    public static async Task RunAsync(Func<string, Func<Task>, Task> test)
    {
        await test("discovery scope rejects public loopback IPv6 link-local and excessive targets before network", () => {
            foreach(var address in new[] { "8.8.8.8","127.0.0.1","169.254.169.254","0.0.0.0","255.255.255.255","::1","::ffff:192.168.1.2","fe80::1" })
                Reject(()=>new LocalPrinterProbeScope([new(IPAddress.Parse(address),80,false,PrinterServiceProtocol.OctoPrint)]));
            Reject(()=>new LocalPrinterProbeScope([]));
            Reject(()=>new LocalPrinterProbeScope(Enumerable.Repeat(new PrinterProbeEndpoint(IPAddress.Parse("192.168.1.2"),80,false,PrinterServiceProtocol.OctoPrint),9)));
            foreach(var port in new[] { 0,65536 }) Reject(()=>new LocalPrinterProbeScope([new(IPAddress.Parse("10.1.2.3"),port,false,PrinterServiceProtocol.OctoPrint)]));
            Reject(()=>new LocalPrinterProbeScope([new(IPAddress.Parse("10.1.2.3"),80,false,(PrinterServiceProtocol)999)])); return Task.CompletedTask;
        });
        await test("discovery sends only the fixed GET without ambient credentials and deduplicates approved targets", async () => {
            await using var server=new Server(Response(Octo));
            var endpoint=new PrinterProbeEndpoint(IPAddress.Loopback,server.Port,false,PrinterServiceProtocol.OctoPrint);
            var results=await new LocalPrinterProber().ScanAsync(new([endpoint,endpoint],true));
            Check(results.Length==1 && results[0].TargetId!=Guid.Empty && results[0].Status==PrinterProbeStatus.ServiceDetected && results[0].ServiceVersion=="1.11.0");
            var request=await server.Request.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Check(request.StartsWith("GET /api/version HTTP/1.1\r\n",StringComparison.Ordinal));
            foreach(var header in new[] { "Authorization:","Cookie:","X-Api-Key:","Proxy-Authorization:" }) Check(!request.Contains(header,StringComparison.OrdinalIgnoreCase));
        });
        await test("discovery Moonraker exposes only service version and keeps physical facts absent", async () => {
            await using var server=new Server(Response(Moon));
            var result=(await new LocalPrinterProber().ScanAsync(Scope(server,PrinterServiceProtocol.Moonraker)))[0];
            Check(result.Status==PrinterProbeStatus.ServiceDetected && result.ServiceVersion=="v0.12.0-test");
            Check((await server.Request.Task).StartsWith("GET /printer/info HTTP/1.1",StringComparison.Ordinal));
            var json=System.Text.Json.JsonSerializer.Serialize(result);
            Check(!json.Contains("private") && !json.Contains("config_file") && !json.Contains("Ready") && !json.Contains("Nozzle"));
        });
        await test("discovery authentication state does not prove service or printer identity", async () => {
            foreach(var status in new[] { "401 Unauthorized","403 Forbidden" }) {
                await using var server=new Server(Response("SECRET error",status));
                var result=(await new LocalPrinterProber().ScanAsync(Scope(server)))[0];
                Check(result.Status==PrinterProbeStatus.AuthenticationRequired && result.ServiceVersion is null);
            }
        });
        await test("discovery does not follow redirect to another local endpoint", async () => {
            await using var forbidden=new Server(Response(Octo));
            await using var redirect=new Server(Response("","302 Found",$"Location: http://127.0.0.1:{forbidden.Port}/api/version\r\n"));
            var result=(await new LocalPrinterProber().ScanAsync(Scope(redirect)))[0];
            Check(result.Status==PrinterProbeStatus.NotRecognized && !forbidden.Request.Task.IsCompleted);
        });
        await test("discovery rejects malformed duplicate deep and nonfinite service payloads", async () => {
            foreach(var body in new[] { "{", "[]", "{\"server\":NaN}",
                "{\"api\":\"0.1\",\"server\":\"1\",\"server\":\"2\",\"text\":\"OctoPrint 2\"}",
                "{\"extra\":{\"x\":1,\"x\":2},\"api\":\"0.1\",\"server\":\"1\",\"text\":\"OctoPrint 1\"}",
                "{\"extra\":"+new string('[',10)+"0"+new string(']',10)+"}",
                "{\"extra\":\"\\ud800\",\"api\":\"0.1\",\"server\":\"1\",\"text\":\"OctoPrint 1\"}",
                "{\"api\":\"0.1\",\"server\":\"/private/SECRET\",\"text\":\"OctoPrint /private/SECRET\"}" }) {
                await using var server=new Server(Response(body));
                var result=(await new LocalPrinterProber().ScanAsync(Scope(server)))[0];
                Check(result.Status is PrinterProbeStatus.ResponseRejected or PrinterProbeStatus.NotRecognized && result.ServiceVersion is null);
            }
        });
        await test("discovery bounds actual chunked response bytes without trusting Content-Length", async () => {
            var body=new string('x',LocalPrinterProber.MaximumResponseBytes+1);
            var response=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n{body.Length:x}\r\n{body}\r\n0\r\n\r\n");
            await using var server=new Server(response);
            Check((await new LocalPrinterProber().ScanAsync(Scope(server)))[0].Status==PrinterProbeStatus.ResponseRejected);
        });
        await test("discovery rejects oversized declared body compressed content and foreign media type", async () => {
            foreach(var response in new[] {
                Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 1000000\r\nConnection: close\r\n\r\n"),
                Response(Octo,headers:"Content-Type: text/html\r\n"),
                Response(Octo,headers:"Content-Type: application/json\r\nContent-Encoding: gzip\r\n"),
                Response(Octo,headers:"Content-Type: application/json; charset=iso-8859-1\r\n") }) {
                await using var server=new Server(response);
                Check((await new LocalPrinterProber().ScanAsync(Scope(server)))[0].Status==PrinterProbeStatus.ResponseRejected);
            }
        });
        await test("discovery bad UTF8 is rejected with no raw diagnostic", async () => {
            var prefix=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 3\r\nConnection: close\r\n\r\n");
            await using var server=new Server([..prefix,0xff,0xff,0xff]);
            Check((await new LocalPrinterProber().ScanAsync(Scope(server)))[0].Status==PrinterProbeStatus.ResponseRejected);
        });
        await test("discovery deadline terminates an unresponsive local response", async () => {
            await using var server=new Server(null);
            var started=System.Diagnostics.Stopwatch.StartNew();
            var result=(await new LocalPrinterProber().ScanAsync(Scope(server)))[0];
            Check(result.Status==PrinterProbeStatus.TimedOut && started.Elapsed<TimeSpan.FromSeconds(6));
        });
        await test("discovery cancellation and busy guard release only after network cleanup", async () => {
            await using var server=new Server(null); var prober=new LocalPrinterProber(); using var cancellation=new CancellationTokenSource();
            var pending=prober.ScanAsync(Scope(server),cancellation.Token);
            await server.Request.Task.WaitAsync(TimeSpan.FromSeconds(2));
            try { await prober.ScanAsync(Scope(server)); throw new InvalidOperationException("Expected busy"); }
            catch(PolicyException error) { Check(error.Code=="DISCOVERY_BUSY"); }
            cancellation.Cancel();
            try { await pending; throw new InvalidOperationException("Expected cancellation"); } catch(OperationCanceledException) { }
            await using var retry=new Server(Response(Octo)); Check((await prober.ScanAsync(Scope(retry)))[0].Status==PrinterProbeStatus.ServiceDetected);
        });
        await test("discovery precancellation creates no network request", async () => {
            await using var server=new Server(Response(Octo)); using var cancellation=new CancellationTokenSource(); cancellation.Cancel();
            try { await new LocalPrinterProber().ScanAsync(Scope(server),cancellation.Token); throw new InvalidOperationException("Expected cancellation"); }
            catch(OperationCanceledException) { } Check(!server.Request.Task.IsCompleted);
        });
        await test("discovery allows at most two simultaneous probes and completes the bounded queue", async () => {
            var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var servers=Enumerable.Range(0,4).Select(_=>new Server(Response(Octo),release.Task)).ToArray();
            try {
                var scope=new LocalPrinterProbeScope(servers.Select(server=>new PrinterProbeEndpoint(IPAddress.Loopback,server.Port,false,PrinterServiceProtocol.OctoPrint)),true);
                var scan=new LocalPrinterProber().ScanAsync(scope);
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(2));
                while(servers.Count(server=>server.Request.Task.IsCompleted)<2) await Task.Delay(10,deadline.Token);
                await Task.Delay(80,deadline.Token); Check(servers.Count(server=>server.Request.Task.IsCompleted)==2);
                release.SetResult(); var result=await scan; Check(result.Length==4 && result.All(r=>r.Status==PrinterProbeStatus.ServiceDetected));
            } finally { release.TrySetResult(); foreach(var server in servers) await server.DisposeAsync(); }
        });
    }

    private sealed class Server : IAsyncDisposable
    {
        private readonly TcpListener listener=new(IPAddress.Loopback,0);
        private readonly CancellationTokenSource lifetime=new();
        private readonly Task run;
        public int Port { get; }
        public TaskCompletionSource<string> Request { get; }=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Server(byte[]? response,Task? responseBarrier=null)
        {
            listener.Start(); Port=((IPEndPoint)listener.LocalEndpoint).Port; run=ServeAsync(response,responseBarrier);
        }
        private async Task ServeAsync(byte[]? response,Task? responseBarrier)
        {
            try {
                using var client=await listener.AcceptTcpClientAsync(lifetime.Token); await using var stream=client.GetStream();
                var buffer=new byte[8192]; var length=0;
                while(length<buffer.Length) {
                    var count=await stream.ReadAsync(buffer.AsMemory(length),lifetime.Token); if(count==0) return; length+=count;
                    var request=Encoding.ASCII.GetString(buffer,0,length);
                    if(request.Contains("\r\n\r\n",StringComparison.Ordinal)) { Request.TrySetResult(request); break; }
                }
                if(responseBarrier is not null) await responseBarrier.WaitAsync(lifetime.Token);
                if(response is null) await Task.Delay(Timeout.Infinite,lifetime.Token);
                else await stream.WriteAsync(response,lifetime.Token);
            }
            catch(OperationCanceledException) when(lifetime.IsCancellationRequested) { }
            catch(SocketException) when(lifetime.IsCancellationRequested) { }
            catch(IOException) { } // Probe may intentionally reject headers and close before the body is written.
        }
        public async ValueTask DisposeAsync() { lifetime.Cancel(); listener.Stop(); await run; lifetime.Dispose(); }
    }
}
