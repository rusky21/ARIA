using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Aria.Additive.Core;

public sealed record MdnsDatagram(byte[] Buffer,int Length,IPEndPoint Sender);
public interface IMdnsChannel : IAsyncDisposable {
    int ExpectedResponderPort { get; }
    ValueTask SendAsync(ReadOnlyMemory<byte> packet,CancellationToken token);
    ValueTask<MdnsDatagram> ReceiveAsync(CancellationToken token);
}
public interface IMdnsChannelFactory { IMdnsChannel Open(IPAddress source); }

public sealed class MdnsUdpChannelFactory : IMdnsChannelFactory
{
    private readonly int? fixturePort;
    public MdnsUdpChannelFactory() { }
    private MdnsUdpChannelFactory(int port) { if(port is <1 or >65535)throw new ArgumentOutOfRangeException(nameof(port));fixturePort=port; }
    public static MdnsUdpChannelFactory LoopbackFixture(int port)=>new(port);
    public IMdnsChannel Open(IPAddress source)
    {
        if(fixturePort is not null ? !source.Equals(IPAddress.Loopback) : !NetworkScopeAuthority.Private(source))
            throw new PolicyException("MDNS_NETWORK_REJECTED","Недопустимый интерфейс mDNS.");
        return new Channel(source,fixturePort);
    }
    private sealed class Channel : IMdnsChannel
    {
        private readonly Socket socket=new(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
        private readonly IPEndPoint destination;
        public int ExpectedResponderPort => destination.Port;
        public Channel(IPAddress source,int? fixturePort)
        {
            destination=new(fixturePort is null?IPAddress.Parse("224.0.0.251"):IPAddress.Loopback,fixturePort??5353);
            try {
                socket.Bind(new IPEndPoint(source,0));
                if(((IPEndPoint)socket.LocalEndPoint!).Port==5353)throw new SocketException((int)SocketError.AddressAlreadyInUse);
                if(fixturePort is null){socket.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastInterface,source.GetAddressBytes());socket.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastTimeToLive,255);socket.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastLoopback,false);}
            }catch{socket.Dispose();throw;}
        }
        public async ValueTask SendAsync(ReadOnlyMemory<byte> packet,CancellationToken token) { _=await socket.SendToAsync(packet,SocketFlags.None,destination,token).ConfigureAwait(false); }
        public async ValueTask<MdnsDatagram> ReceiveAsync(CancellationToken token)
        {
            var buffer=new byte[BoundedDns.MaximumPacketBytes+1];
            try {
                var result=await socket.ReceiveFromAsync(buffer.AsMemory(),SocketFlags.None,new IPEndPoint(IPAddress.Any,0),token).ConfigureAwait(false);
                return new(buffer,result.ReceivedBytes,(IPEndPoint)result.RemoteEndPoint);
            } catch(SocketException e)when(e.SocketErrorCode==SocketError.MessageSize){return new(buffer,buffer.Length,new IPEndPoint(IPAddress.Any,0));}
            catch{CryptographicOperations.ZeroMemory(buffer);throw;}
        }
        public ValueTask DisposeAsync(){socket.Dispose();return ValueTask.CompletedTask;}
    }
}
