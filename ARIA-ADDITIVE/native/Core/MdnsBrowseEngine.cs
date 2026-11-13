using System.Net;
using System.Security.Cryptography;

namespace Aria.Additive.Core;

public sealed record MdnsEndpoint(string Address,int Port,string Protocol,long CreatedTick,TimeSpan Lifetime);
public sealed record MdnsBrowseOutcome(string Status,MdnsEndpoint[] Endpoints,int ReceivedDatagrams,int RejectedDatagrams,int SentQueries);

public sealed class MdnsBrowseEngine(IMdnsChannelFactory? factory=null,TimeProvider? timeProvider=null)
{
    private readonly IMdnsChannelFactory channels=factory??new MdnsUdpChannelFactory();
    private readonly TimeProvider clock=timeProvider??TimeProvider.System;
    public static readonly TimeSpan BrowseDuration=TimeSpan.FromSeconds(2);
    private sealed record Entry(LocalDnsRecord Record,long Tick,TimeSpan Lifetime);

    public async Task<MdnsBrowseOutcome> BrowseAsync(HostNetworkAccess access,bool fixtures,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();await using var channel=channels.Open(NetworkScopeAuthority.CanonicalAddress(access.Adapter.Address));
        var id=(ushort)RandomNumberGenerator.GetInt32(1,65536);var issued=new Dictionary<string,LocalDnsQuestion>(StringComparer.Ordinal);
        var entries=new Dictionary<string,Dictionary<string,Entry>>(StringComparer.Ordinal);var received=0;var rejected=0;var bytes=0;var sent=0;var limited=false;
        using var window=CancellationTokenSource.CreateLinkedTokenSource(token);window.CancelAfter(BrowseDuration);
        async Task Send(LocalDnsQuestion[] questions) {
            foreach(var question in questions)issued.Add(question.Key,question);
            var packet=BoundedDns.Query(id,questions);try{await channel.SendAsync(packet,window.Token).ConfigureAwait(false);sent++;}finally{CryptographicOperations.ZeroMemory(packet);}
        }
        try {
            await Send([new(BoundedDns.OctoPrint,12),new(BoundedDns.Moonraker,12)]).ConfigureAwait(false);
            while(true){
                var frame=await channel.ReceiveAsync(window.Token).ConfigureAwait(false);
                try {
                    if(++received>64 || (bytes+=Math.Max(0,frame.Length))>128*1024){limited=true;break;}
                    if(frame.Length is <12 or >BoundedDns.MaximumPacketBytes || frame.Length>frame.Buffer.Length ||
                        frame.Sender.Port!=channel.ExpectedResponderPort || !NetworkScopeAuthority.AllowsPeer(access,frame.Sender.Address,fixtures)){rejected++;continue;}
                    LocalDnsResponse response;try{response=BoundedDns.Response(frame.Buffer.AsSpan(0,frame.Length),id);}catch(DnsWireException){rejected++;continue;}
                    if(response.Questions.Any(q=>!issued.ContainsKey(q.Key))){rejected++;continue;}
                    var sender=frame.Sender.Address.ToString();
                    if(!entries.TryGetValue(sender,out var records)){if(entries.Count>=32){limited=true;break;}entries.Add(sender,records=new(StringComparer.Ordinal));}
                    foreach(var record in response.Records){
                        if(!record.Owner.IsLocal || record.Type==33 && (record.Target?.IsLocal!=true || record.Port==0))continue;
                        if(record.Type==1 && record.Address!=sender)continue;
                        if(record.Type==12 && !(record.Owner.Key==BoundedDns.OctoPrint.Key && record.Target?.IsInstanceOf(BoundedDns.OctoPrint)==true ||
                            record.Owner.Key==BoundedDns.Moonraker.Key && record.Target?.IsInstanceOf(BoundedDns.Moonraker)==true))continue;
                        if(record.Ttl==0)records.Remove(record.Key);
                        else {if(!records.ContainsKey(record.Key) && entries.Values.Sum(x=>x.Count)>=256){limited=true;break;}
                            records[record.Key]=new(record,clock.GetTimestamp(),TimeSpan.FromSeconds(Math.Min(10u,record.Ttl)));}
                    }
                    if(limited)break;
                    var follow=new List<LocalDnsQuestion>();
                    foreach(var value in records.Values.ToArray()){
                        if(!Alive(value))continue;var r=value.Record;LocalDnsQuestion? question=null;
                        if(r.Type==12 && r.Target is {} instance && !records.Values.Any(e=>Alive(e)&&e.Record.Type==33&&e.Record.Owner.Key==instance.Key))question=new(instance,33);
                        if(r.Type==33 && r.Target is {} host && records.Values.Any(e=>Alive(e)&&e.Record.Type==12&&e.Record.Target?.Key==r.Owner.Key) &&
                            !records.Values.Any(e=>Alive(e)&&e.Record.Type==1&&e.Record.Owner.Key==host.Key))question=new(host,1);
                        if(question is not null && !issued.ContainsKey(question.Key) && !follow.Any(q=>q.Key==question.Key))follow.Add(question);
                    }
                    if(issued.Count+follow.Count>16){limited=true;break;}
                    foreach(var batch in follow.Chunk(7))await Send(batch).ConfigureAwait(false);
                }finally{CryptographicOperations.ZeroMemory(frame.Buffer);}
            }
        }catch(OperationCanceledException){if(token.IsCancellationRequested)return new("cancelled",[],received,rejected,sent);}
        if(token.IsCancellationRequested)return new("cancelled",[],received,rejected,sent);
        if(limited)return new("limited",[],received,rejected,sent);
        var output=new Dictionary<string,MdnsEndpoint>(StringComparer.Ordinal);
        foreach(var (sender,records) in entries) foreach(var pointer in records.Values.Where(e=>Alive(e)&&e.Record.Type==12)){
            var p=pointer.Record;var service=p.Owner.Key==BoundedDns.OctoPrint.Key?"octoprint":"moonraker";
            var srv=records.Values.Where(e=>Alive(e)&&e.Record.Type==33&&e.Record.Owner.Key==p.Target?.Key).ToArray();if(srv.Length!=1)continue;
            var s=srv[0];var address=records.Values.SingleOrDefault(e=>Alive(e)&&e.Record.Type==1&&e.Record.Owner.Key==s.Record.Target?.Key&&e.Record.Address==sender);if(address is null)continue;
            var remaining=new[]{Remaining(pointer),Remaining(s),Remaining(address)}.Min();if(remaining<=TimeSpan.Zero)continue;
            var key=sender+":"+s.Record.Port+":"+service;var endpoint=new MdnsEndpoint(sender,s.Record.Port,service,clock.GetTimestamp(),remaining);
            if(!output.TryGetValue(key,out var old)||remaining<old.Lifetime)output[key]=endpoint;
            if(output.Count>16)return new("limited",[],received,rejected,sent);
        }
        return new("completed",output.Values.OrderBy(e=>e.Address,StringComparer.Ordinal).ThenBy(e=>e.Port).ThenBy(e=>e.Protocol,StringComparer.Ordinal).ToArray(),received,rejected,sent);
    }
    private bool Alive(Entry value)=>Remaining(value)>TimeSpan.Zero;
    private TimeSpan Remaining(Entry value){var age=clock.GetElapsedTime(value.Tick,clock.GetTimestamp());return age<TimeSpan.Zero?TimeSpan.Zero:value.Lifetime-age;}
}
