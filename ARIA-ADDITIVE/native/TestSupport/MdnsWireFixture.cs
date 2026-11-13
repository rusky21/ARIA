using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Aria.Additive.TestSupport;

// Test-only synthetic DNS-SD data. No real LAN address is contacted by this helper.
public static class MdnsWireFixture
{
    public static byte[] Response(byte[] query,int port,string address="127.0.0.1",string protocol="octoprint",string instance="Synthetic.fixture",
        bool ptr=true,bool srv=true,bool a=true,bool txt=true,uint ttl=120,bool compressOwner=false)
    {
        using var output=new MemoryStream();var header=new byte[12];Array.Copy(query,0,header,0,2);Set16(header,2,0x8400);Array.Copy(query,4,header,4,2);
        var records=(ptr?1:0)+(srv?1:0)+(a?1:0)+(txt?1:0);Set16(header,6,(ushort)(records>0?1:0));Set16(header,10,(ushort)Math.Max(0,records-1));output.Write(header);output.Write(query.AsSpan(12));
        string[] service=["_"+protocol,"_tcp","local"],name=[instance,..service],host=["aria-fixture","local"];
        void Record(string[] owner,ushort type,Action<Stream> data,bool compressed=false){
            if(compressed)output.Write([0xc0,0x0c]);else Name(output,owner);Write16(output,type);Write16(output,1);Write32(output,ttl);
            using var body=new MemoryStream();data(body);Write16(output,(ushort)body.Length);output.Write(body.ToArray());
        }
        if(ptr)Record(service,12,s=>Name(s,name),compressOwner);
        if(srv)Record(name,33,s=>{Write16(s,0);Write16(s,0);Write16(s,(ushort)port);Name(s,host);});
        if(a)Record(host,1,s=>s.Write(IPAddress.Parse(address).GetAddressBytes()));
        if(txt)Record(name,16,s=>{foreach(var text in new[]{"path=/private-fixture","u=fixture-user","p=fixture-password","model=INVENTED"}){var bytes=Encoding.UTF8.GetBytes(text);s.WriteByte((byte)bytes.Length);s.Write(bytes);}});
        return output.ToArray();
    }
    public static void Set16(byte[] bytes,int offset,ushort value)=>BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset),value);
    public static void Name(Stream stream,params string[] labels){foreach(var label in labels){var bytes=Encoding.UTF8.GetBytes(label);stream.WriteByte((byte)bytes.Length);stream.Write(bytes);}stream.WriteByte(0);}
    public static void Write16(Stream stream,ushort value){Span<byte> bytes=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(bytes,value);stream.Write(bytes);}
    public static void Write32(Stream stream,uint value){Span<byte> bytes=stackalloc byte[4];BinaryPrimitives.WriteUInt32BigEndian(bytes,value);stream.Write(bytes);}
    public static ushort[] QueryTypes(byte[] query){var count=BinaryPrimitives.ReadUInt16BigEndian(query.AsSpan(4));var result=new List<ushort>();var p=12;
        for(var i=0;i<count;i++){while(query[p]!=0)p+=1+query[p];p++;result.Add(BinaryPrimitives.ReadUInt16BigEndian(query.AsSpan(p)));p+=4;}return result.ToArray();}
}

public sealed class MdnsUdpFixture : IAsyncDisposable
{
    private readonly UdpClient server=new(new IPEndPoint(IPAddress.Loopback,0));private readonly CancellationTokenSource lifetime=new();private readonly Task run;
    public Func<byte[],byte[][]> Respond { get; set; }
    public int Requests;public int Port=>((IPEndPoint)server.Client.LocalEndPoint!).Port;
    public TaskCompletionSource First { get; }=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public MdnsUdpFixture(Func<byte[],byte[][]> responder){Respond=responder;run=Serve();}
    private async Task Serve(){try{while(!lifetime.IsCancellationRequested){var packet=await server.ReceiveAsync(lifetime.Token);Interlocked.Increment(ref Requests);First.TrySetResult();
        foreach(var response in Respond(packet.Buffer))await server.SendAsync(response,packet.RemoteEndPoint,lifetime.Token);}}
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}catch(SocketException)when(lifetime.IsCancellationRequested){}catch(ObjectDisposedException)when(lifetime.IsCancellationRequested){}
    }
    public async ValueTask DisposeAsync(){lifetime.Cancel();server.Dispose();await run;lifetime.Dispose();}
}
