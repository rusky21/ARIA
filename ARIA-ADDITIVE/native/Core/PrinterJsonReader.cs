using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace Aria.Additive.Core;

internal enum PrinterQuery { ServiceInfo, KlipperStatus }
internal sealed record PrinterReadReply<T>(PrinterProbeStatus Status,T? Value,DateTimeOffset ObservedAt) where T:class;

// Shared bounded transport. Endpoint selection is a closed host enum; it never accepts a URL/path/header from a caller.
internal static class PrinterJsonReader
{
    public const int MaximumResponseBytes=64*1024;
    public static readonly TimeSpan Timeout=TimeSpan.FromSeconds(3);
    internal static async Task<PrinterReadReply<T>> ReadAsync<T>(LocalPrinterProbeScope.Target target,IPAddress? source,
        PrinterQuery query,Func<JsonElement,T?> parse,TimeProvider clock,CancellationToken token,
        PrinterApiKey? apiKey=null,bool allowLoopbackKeyFixture=false) where T:class
    {
        token.ThrowIfCancellationRequested();
        if(!Enum.IsDefined(query)||query==PrinterQuery.KlipperStatus&&target.Protocol!=PrinterServiceProtocol.Moonraker)
            throw new PolicyException("EQUIPMENT_INSPECT_UNSUPPORTED","Чтение параметров доступно только для Moonraker/Klipper.");
        if(apiKey is not null&&(query!=PrinterQuery.KlipperStatus||target.Protocol!=PrinterServiceProtocol.Moonraker||
            !target.UseTls&&!(allowLoopbackKeyFixture&&target.Address.Equals(IPAddress.Loopback))))
            throw new PolicyException("EQUIPMENT_KEY_TLS_REQUIRED","Ключ доступа разрешён только через HTTPS с проверкой сертификата.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(Timeout);
        var path=query==PrinterQuery.KlipperStatus?"/printer/objects/query":target.Protocol==PrinterServiceProtocol.OctoPrint?"/api/version":"/printer/info";
        var uri=new UriBuilder(target.UseTls?"https":"http",target.Address.ToString(),target.Port,path){
            Query=query==PrinterQuery.KlipperStatus?"configfile=settings&toolhead=extruder&mcu=mcu_version":""}.Uri;
        using var handler=new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,
            Credentials=null,PreAuthenticate=false,ConnectTimeout=TimeSpan.FromSeconds(2),MaxConnectionsPerServer=1,MaxResponseHeadersLength=16,MaxResponseDrainSize=0,
            ConnectCallback=async(context,cancellation)=>{
                if(context.DnsEndPoint.Host!=target.Address.ToString()||context.DnsEndPoint.Port!=target.Port)throw new HttpRequestException("DISCOVERY_TARGET_CHANGED");
                var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                try{if(source is not null)socket.Bind(new IPEndPoint(source,0));await socket.ConnectAsync(new IPEndPoint(target.Address,target.Port),cancellation).ConfigureAwait(false);
                    return new NetworkStream(socket,ownsSocket:true);}catch{socket.Dispose();throw;}
            }};
        using var client=new HttpClient(handler){Timeout=System.Threading.Timeout.InfiniteTimeSpan};
        using var request=new HttpRequestMessage(HttpMethod.Get,uri){Version=HttpVersion.Version11,VersionPolicy=HttpVersionPolicy.RequestVersionExact};
        request.Headers.Accept.ParseAdd("application/json");
        apiKey?.Apply(request);
        PrinterReadReply<T> Result(PrinterProbeStatus status,T? value=null)=>new(status,value,clock.GetUtcNow());
        try{
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
            if(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)return Result(PrinterProbeStatus.AuthenticationRequired);
            if(response.StatusCode!=HttpStatusCode.OK)return Result(PrinterProbeStatus.NotRecognized);
            var type=response.Content.Headers.ContentType;
            if(type?.MediaType!="application/json"||type.CharSet is {} charset&&!charset.Equals("utf-8",StringComparison.OrdinalIgnoreCase)||
                response.Content.Headers.ContentEncoding.Count!=0||response.Content.Headers.ContentLength>MaximumResponseBytes)return Result(PrinterProbeStatus.ResponseRejected);
            var buffer=new byte[MaximumResponseBytes+1];
            try{
                await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);var length=0;
                while(true){var count=await stream.ReadAsync(buffer.AsMemory(length,buffer.Length-length),timeout.Token).ConfigureAwait(false);length+=count;
                    if(length>MaximumResponseBytes)return Result(PrinterProbeStatus.ResponseRejected);if(count==0)break;}
                try{_=new System.Text.UTF8Encoding(false,true).GetCharCount(buffer.AsSpan(0,length));}catch(System.Text.DecoderFallbackException){throw new JsonException();}
                using var doc=JsonDocument.Parse(buffer.AsMemory(0,length),new JsonDocumentOptions{MaxDepth=8});
                ValidateJson(doc.RootElement,query==PrinterQuery.KlipperStatus?128:64,apiKey);
                T? value;try{value=parse(doc.RootElement);}catch(InvalidOperationException){return Result(PrinterProbeStatus.ResponseRejected);}
                return value is null?Result(PrinterProbeStatus.NotRecognized):Result(PrinterProbeStatus.ServiceDetected,value);
            }finally{CryptographicOperations.ZeroMemory(buffer);}
        }
        catch(OperationCanceledException)when(!token.IsCancellationRequested){return Result(PrinterProbeStatus.TimedOut);}
        catch(JsonException){return Result(PrinterProbeStatus.ResponseRejected);}
        catch(InvalidOperationException){return Result(PrinterProbeStatus.ResponseRejected);}
        catch(HttpRequestException){return Result(PrinterProbeStatus.Unavailable);}
        catch(IOException){return Result(PrinterProbeStatus.Unavailable);}
    }
    internal static string? Version(JsonElement value,string property)
    {
        if(!value.TryGetProperty(property,out var item)||item.ValueKind!=JsonValueKind.String)return null;
        var text=item.GetString();return text is {Length:>0 and <=100}&&!string.IsNullOrWhiteSpace(text)&&
            text.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_' or '+' or ' ')?text:null;
    }
    private static void ValidateJson(JsonElement value,int maximumProperties,PrinterApiKey? apiKey)
    {
        if(value.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);var count=0;
            foreach(var p in value.EnumerateObject()){if(++count>maximumProperties||p.Name.Length>100||!names.Add(p.Name))throw new JsonException();ValidateJson(p.Value,maximumProperties,apiKey);}}
        else if(value.ValueKind==JsonValueKind.Array){var count=0;foreach(var item in value.EnumerateArray()){if(++count>256)throw new JsonException();ValidateJson(item,maximumProperties,apiKey);}}
        else if(value.ValueKind==JsonValueKind.String){var text=value.GetString()!;if(text.Length>4096||apiKey?.IsReflectedIn(text)==true)throw new JsonException();}
    }
}
