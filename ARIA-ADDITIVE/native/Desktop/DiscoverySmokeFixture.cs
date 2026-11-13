using System.Net;
using System.IO;
using System.Net.Sockets;
using System.Text;
using Aria.Additive.Core;
using Aria.Additive.TestSupport;

namespace Aria.Additive.Desktop;

// Only instantiated by the explicit --smoke-test harness. It never scans the LAN.
public sealed class DiscoverySmokeFixture : IAsyncDisposable
{
    internal sealed class PickerInventory : IHostNetworkInventory {
        public HostNetworkAdapter[] Read() => [new("picker-fixture","Синтетическая сеть · только проверка окна","192.168.50.10",24,["192.168.50.1"])];
    }
    private sealed class Inventory : IHostNetworkInventory {
        public HostNetworkAdapter[] Read() => [new("fixture","Loopback fixture · не принтер","127.0.0.1",8,[])];
    }
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task run;
    private volatile Task? barrier;
    private TaskCompletionSource? release;
    private volatile TaskCompletionSource? arrived;
    private int requests;
    private readonly MdnsUdpFixture mdns;
    public volatile bool Moonraker;
    public int ReviewCalls {get;private set;}
    public Exception? ReviewError {get;private set;}
    internal Action<EquipmentReviewControls,int>? ReviewRendered {get;set;}
    public int InspectionCalls {get;private set;}
    internal const string InspectionKey="synthetic-native-api-key-18";
    public int AuthenticatedInspections {get;private set;}
    public Exception? InspectionError {get;private set;}
    internal Action<InspectionConsentControls,int>? InspectionRendered {get;set;}
    public int MdnsRequests=>mdns.Requests;
    public int Requests => Volatile.Read(ref requests);
    public int Port { get; }
    public DiscoverySmokeFixture() { listener.Start(); Port=((IPEndPoint)listener.LocalEndpoint).Port; run=ServeAsync();
        mdns=new(q=>[MdnsWireFixture.Response(q,Port,protocol:Moonraker?"moonraker":"octoprint"),MdnsWireFixture.Response(q,Port,protocol:Moonraker?"moonraker":"octoprint",instance:"Second fixture")]); }
    public DesktopDiscovery CreateDiscovery() => new(new Inventory(), _ => new("fixture","127.0.0.1",["127.0.0.1"],Port,false,PrinterServiceProtocol.OctoPrint), fixtures:true,
        mdnsChannels:MdnsUdpChannelFactory.LoopbackFixture(mdns.Port),networkPicker:_=>new("fixture","127.0.0.1"),
        reviewPicker:(owner,lease)=>{var call=++ReviewCalls;return NativeEquipmentReview.PickForSmoke(owner,lease,controls=>{
            try{if(ReviewRendered is null)throw new InvalidOperationException("REVIEW_FIXTURE_UNEXPECTED");ReviewRendered(controls,call);}
            catch(Exception error){ReviewError=error;controls.Window.Close();}
        });},inspectionPicker:(owner,lease)=>{var call=++InspectionCalls;return NativeEquipmentInspection.PickForSmoke(owner,lease,controls=>{
            try{if(InspectionRendered is null)throw new InvalidOperationException("INSPECT_FIXTURE_UNEXPECTED");InspectionRendered(controls,call);}
            catch(Exception error){InspectionError=error;controls.Window.Close();}
        });});
    public Task Hold() { release=new(TaskCreationOptions.RunContinuationsAsynchronously); arrived=new(TaskCreationOptions.RunContinuationsAsynchronously); barrier=release.Task; return arrived.Task; }
    public void Release() { release?.TrySetResult(); barrier=null; }
    private async Task ServeAsync()
    {
        try {
            while (!lifetime.IsCancellationRequested) {
                using var client=await listener.AcceptTcpClientAsync(lifetime.Token); await using var stream=client.GetStream();
                var buffer=new byte[4096];var length=0;var complete=false;
                while(length<buffer.Length) {var count=await stream.ReadAsync(buffer.AsMemory(length),lifetime.Token);if(count==0)break;length+=count;if(Encoding.ASCII.GetString(buffer,0,length).Contains("\r\n\r\n",StringComparison.Ordinal)){complete=true;break;}}
                var inspection=Moonraker&&complete&&Encoding.ASCII.GetString(buffer,0,length).StartsWith("GET /printer/objects/query?configfile=settings&toolhead=extruder&mcu=mcu_version HTTP/1.1\r\n",StringComparison.Ordinal);
                var valid=inspection||complete && Encoding.ASCII.GetString(buffer,0,length).StartsWith(Moonraker?"GET /printer/info HTTP/1.1\r\n":"GET /api/version HTTP/1.1\r\n",StringComparison.Ordinal);
                Interlocked.Increment(ref requests);arrived?.TrySetResult(); if(barrier is {} wait)await wait.WaitAsync(lifetime.Token);
                var authorized=!inspection||Encoding.ASCII.GetString(buffer,0,length).Split("\r\n").Any(h=>h=="X-Api-Key: "+InspectionKey);
                if(inspection&&authorized)AuthenticatedInspections++;
                var body=valid?(Moonraker?"{\"result\":{\"state\":\"ready\",\"software_version\":\"v0.12.0-fixture\",\"hostname\":\"INVENTED-MODEL\"}}":"{\"api\":\"0.1\",\"server\":\"fixture-1.0\",\"text\":\"OctoPrint fixture-1.0\"}"):"{}";
                if(inspection)body="{\"result\":{\"status\":{\"mcu\":{\"mcu_version\":\"v0.12.0-mcu-fixture\"},\"toolhead\":{\"extruder\":\"extruder1\"},\"configfile\":{\"settings\":{\"extruder\":{\"nozzle_diameter\":0.8},\"extruder1\":{\"nozzle_diameter\":0.4},\"gcode_macro PRIVATE\":{\"gcode\":\"PRIVATE_MACRO_PAYLOAD\"}}}}}}";
                var response=Encoding.ASCII.GetBytes("HTTP/1.1 "+(!authorized?"401 Unauthorized":valid?"200 OK":"404 Not Found")+"\r\nContent-Type: application/json\r\nContent-Length: "+body.Length+"\r\nConnection: close\r\n\r\n"+body);
                try {await stream.WriteAsync(response,lifetime.Token);} catch(IOException) { }
            }
        } catch(OperationCanceledException) when(lifetime.IsCancellationRequested) { }
        catch(SocketException) when(lifetime.IsCancellationRequested) { }
    }
    public async ValueTask DisposeAsync() { lifetime.Cancel();listener.Stop();await run;await mdns.DisposeAsync();lifetime.Dispose(); }
}
