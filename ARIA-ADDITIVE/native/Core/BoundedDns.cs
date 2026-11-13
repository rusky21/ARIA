using System.Buffers.Binary;
using System.Text;

namespace Aria.Additive.Core;

public sealed class DnsWireException : Exception;

public sealed class LocalDnsName
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly byte[][] labels;
    public string Key { get; }
    public int LabelCount => labels.Length;
    private LocalDnsName(byte[][] values)
    {
        if (values.Length > 32 || 1 + values.Sum(x => x.Length+1) > 255) throw new DnsWireException();
        foreach (var value in values) if (value.Length is < 1 or > 63 || Utf8.GetString(value).Any(char.IsControl)) throw new DnsWireException();
        labels=values.Select(x=>x.ToArray()).ToArray();
        Key=string.Join('/',labels.Select(value=>Convert.ToHexString(value.Select(b=>b is >=65 and <=90 ? (byte)(b+32) : b).ToArray())));
    }
    public static LocalDnsName FromLabels(params string[] values) => new(values.Select(Utf8.GetBytes).ToArray());
    public static LocalDnsName FromDotted(string value) => FromLabels(value.TrimEnd('.').Split('.'));
    internal static LocalDnsName FromWire(List<byte[]> values) => new(values.ToArray());
    public bool IsInstanceOf(LocalDnsName service) => labels.Length==service.labels.Length+1 &&
        string.Join('/',Key.Split('/').Skip(1))==service.Key;
    public bool IsLocal => labels.Length is >=2 and <=8 && Key.Split('/')[^1]=="6C6F63616C";
    internal void Write(Stream output) { foreach(var label in labels){output.WriteByte((byte)label.Length);output.Write(label);}output.WriteByte(0); }
}

public sealed record LocalDnsQuestion(LocalDnsName Name, ushort Type) { public string Key => Name.Key+":"+Type; }
public sealed record LocalDnsRecord(LocalDnsName Owner, ushort Type, uint Ttl, LocalDnsName? Target, ushort Port, string? Address, ushort Priority=0, ushort Weight=0)
{
    public string Key => Owner.Key+":"+Type+":"+Target?.Key+":"+Port+":"+Address+":"+Priority+":"+Weight;
}
public sealed record LocalDnsResponse(LocalDnsQuestion[] Questions, LocalDnsRecord[] Records);

// Bounded subset for legacy unicast mDNS replies; TXT values are never decoded or retained.
public static class BoundedDns
{
    public const int MaximumPacketBytes=9000;
    public static readonly LocalDnsName OctoPrint=LocalDnsName.FromDotted("_octoprint._tcp.local.");
    public static readonly LocalDnsName Moonraker=LocalDnsName.FromDotted("_moonraker._tcp.local.");
    public static byte[] Query(ushort id, IReadOnlyList<LocalDnsQuestion> questions)
    {
        if(id==0 || questions.Count is <1 or >8 || questions.Any(q=>!q.Name.IsLocal || q.Type is not (1 or 12 or 33)))throw new DnsWireException();
        using var output=new MemoryStream();var header=new byte[12];BinaryPrimitives.WriteUInt16BigEndian(header,id);BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4),(ushort)questions.Count);output.Write(header);
        Span<byte> tail=stackalloc byte[4];foreach(var q in questions){q.Name.Write(output);BinaryPrimitives.WriteUInt16BigEndian(tail,q.Type);BinaryPrimitives.WriteUInt16BigEndian(tail[2..],1);output.Write(tail);}
        if(output.Length>2048)throw new DnsWireException();return output.ToArray();
    }
    public static LocalDnsResponse Response(ReadOnlySpan<byte> packet, ushort expectedId)
    {
        try { return new Reader(packet).Read(expectedId); }
        catch(DecoderFallbackException){throw new DnsWireException();}
    }
    private ref struct Reader(ReadOnlySpan<byte> packet)
    {
        private readonly ReadOnlySpan<byte> data=packet;
        private readonly HashSet<int> labelStarts=[];
        private int cursor;
        private ushort U16(){if(cursor+2>data.Length)throw new DnsWireException();var v=BinaryPrimitives.ReadUInt16BigEndian(data[cursor..]);cursor+=2;return v;}
        private uint U32(){if(cursor+4>data.Length)throw new DnsWireException();var v=BinaryPrimitives.ReadUInt32BigEndian(data[cursor..]);cursor+=4;return v;}
        private LocalDnsName Name(int limit)
        {
            var labels=new List<byte[]>();var p=cursor;var end=-1;var hops=0;var expanded=1;
            while(true){
                if(p>=data.Length || end<0 && p>=limit || ++hops>64)throw new DnsWireException();
                var start=p;var length=data[p++];
                if((length&0xc0)==0xc0){
                    if(p>=data.Length || end<0 && p>=limit)throw new DnsWireException();var target=((length&0x3f)<<8)|data[p++];
                    if(target>=start || !labelStarts.Contains(target))throw new DnsWireException();labelStarts.Add(start);if(end<0)end=p;p=target;continue;
                }
                if(length>63)throw new DnsWireException();labelStarts.Add(start);
                if(length==0){cursor=end<0?p:end;return LocalDnsName.FromWire(labels);}
                if(p+length>data.Length || end<0 && p+length>limit || (expanded+=length+1)>255 || labels.Count>=32)throw new DnsWireException();
                labels.Add(data.Slice(p,length).ToArray());p+=length;
            }
        }
        public LocalDnsResponse Read(ushort id)
        {
            if(data.Length is <12 or >MaximumPacketBytes || id==0 || U16()!=id)throw new DnsWireException();
            var flags=U16();if((flags&0x8000)==0 || (flags&~0x8400)!=0)throw new DnsWireException();
            var qd=U16();var answers=U16();var ns=U16();var additional=U16();var count=answers+ns+additional;
            if(qd is <1 or >8 || count>64)throw new DnsWireException();
            var questions=new List<LocalDnsQuestion>();var records=new List<LocalDnsRecord>();
            for(var i=0;i<qd;i++){var name=Name(data.Length);var type=U16();if(U16()!=1 || type is not(1 or 12 or 33))throw new DnsWireException();questions.Add(new(name,type));}
            for(var i=0;i<count;i++){
                var name=Name(data.Length);var type=U16();if(U16()!=1)throw new DnsWireException();var ttl=U32();var size=U16();var end=cursor+size;
                if(end>data.Length)throw new DnsWireException();
                if(type==12){var target=Name(end);records.Add(new(name,type,ttl,target,0,null));}
                else if(type==33){if(size<7)throw new DnsWireException();var priority=U16();var weight=U16();var port=U16();var target=Name(end);records.Add(new(name,type,ttl,target,port,null,priority,weight));}
                else if(type==1){if(size!=4)throw new DnsWireException();var address=new System.Net.IPAddress(data.Slice(cursor,4)).ToString();cursor=end;records.Add(new(name,type,ttl,null,0,address));}
                else if(type==16){var strings=0;while(cursor<end){if(++strings>64)throw new DnsWireException();cursor+=1+data[cursor];if(cursor>end)throw new DnsWireException();}}
                else {if(type==28 && size!=16)throw new DnsWireException();cursor=end;}
                if(cursor!=end)throw new DnsWireException();
            }
            if(cursor!=data.Length)throw new DnsWireException();return new(questions.ToArray(),records.ToArray());
        }
    }
}
