using System.Net;
using System.Text.Json;
using Aria.Additive.Contracts;
using Aria.Additive.Core;
using Aria.Additive.TestSupport;

internal static class MdnsChecks
{
    private sealed class Inventory:IHostNetworkInventory {public HostNetworkAdapter[] Values=[new("fixture","Loopback fixture","127.0.0.1",8,[])];public HostNetworkAdapter[] Read()=>Values;}
    private sealed class Clock:TimeProvider {public DateTimeOffset Now=DateTimeOffset.Parse("2026-10-24T12:00:00Z");public long Milliseconds;public override DateTimeOffset GetUtcNow()=>Now;public override long GetTimestamp()=>Milliseconds;public override long TimestampFrequency=>1000;}
    private sealed class Flood : IMdnsChannelFactory {
        public IMdnsChannel Open(IPAddress source)=>new Session();
        private sealed class Session:IMdnsChannel{
            private byte[] query=[];public int ExpectedResponderPort=>5353;
            public ValueTask SendAsync(ReadOnlyMemory<byte> data,CancellationToken token){query=data.ToArray();return ValueTask.CompletedTask;}
            public ValueTask<MdnsDatagram> ReceiveAsync(CancellationToken token){token.ThrowIfCancellationRequested();var data=MdnsWireFixture.Response(query,80);return ValueTask.FromResult(new MdnsDatagram(data,data.Length,new(IPAddress.Loopback,5353)));}
            public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
        }
    }
    private static readonly HostNetworkSelection Selected=new("fixture","127.0.0.1");
    private static byte[] Query()=>BoundedDns.Query(123,[new(BoundedDns.OctoPrint,12),new(BoundedDns.Moonraker,12)]);
    private static void Check(bool ok){if(!ok)throw new InvalidOperationException("mDNS assertion failed.");}
    private static void RejectDns(byte[] data){try{BoundedDns.Response(data,123);}catch(DnsWireException){return;}throw new InvalidOperationException("Expected DNS rejection");}
    private static async Task Reject(string code,Func<Task> action){try{await action();}catch(PolicyException e){Check(e.Code==code);return;}throw new InvalidOperationException("Expected "+code);}
    private static Task Reject(string code,Action action)=>Reject(code,()=>{action();return Task.CompletedTask;});

    public static async Task RunAsync(Func<string,Func<Task>,Task> test)
    {
        await test("DNS codec decodes bounded PTR SRV A and ignores TXT credentials",()=>{
            var q=Query();var packet=MdnsWireFixture.Response(q,5000);var result=BoundedDns.Response(packet,123);
            Check(result.Questions.Length==2&&result.Records.Length==3&&result.Records.Single(x=>x.Type==33).Port==5000);
            Check(!JsonSerializer.Serialize(result).Contains("fixture-password",StringComparison.Ordinal));return Task.CompletedTask;
        });
        await test("DNS names preserve literal dots and Unicode without ambiguous flattened keys",()=>{
            var dotted=LocalDnsName.FromLabels("A.B","_octoprint","_tcp","local");var nested=LocalDnsName.FromLabels("A","B","_octoprint","_tcp","local");
            Check(dotted.Key!=nested.Key&&dotted.IsInstanceOf(BoundedDns.OctoPrint)&&!nested.IsInstanceOf(BoundedDns.OctoPrint));
            var packet=MdnsWireFixture.Response(Query(),80,instance:"Втулка.CNC");Check(BoundedDns.Response(packet,123).Records[0].Target!.IsInstanceOf(BoundedDns.OctoPrint));return Task.CompletedTask;
        });
        await test("DNS compression accepts a prior label boundary and rejects loops or arbitrary data pointers",()=>{
            var q=Query();var packet=MdnsWireFixture.Response(q,80,compressOwner:true);Check(BoundedDns.Response(packet,123).Records.Length==3);
            foreach(var target in new[]{q.Length,q.Length+1,14,9000}){var bad=packet.ToArray();bad[q.Length]=(byte)(0xc0|(target>>8));bad[q.Length+1]=(byte)target;RejectDns(bad);}
            return Task.CompletedTask;
        });
        await test("DNS rejects every truncated prefix, trailing bytes and excessive header counts",()=>{
            var packet=MdnsWireFixture.Response(Query(),80);for(var i=0;i<packet.Length;i++)RejectDns(packet[..i]);RejectDns([..packet,0]);
            foreach(var offset in new[]{4,6,8,10}){var bad=packet.ToArray();MdnsWireFixture.Set16(bad,offset,65535);RejectDns(bad);}return Task.CompletedTask;
        });
        await test("DNS rejects foreign IDs, queries, TC, errors and cache flush in legacy replies",()=>{
            var packet=MdnsWireFixture.Response(Query(),80,compressOwner:true);
            foreach(var flag in new ushort[]{0,0x8600,0x8401,0x8480,0x8440}){var bad=packet.ToArray();MdnsWireFixture.Set16(bad,2,flag);RejectDns(bad);}
            var changed=packet.ToArray();MdnsWireFixture.Set16(changed,0,124);RejectDns(changed);
            changed=packet.ToArray();MdnsWireFixture.Set16(changed,Query().Length+4,0x8001);RejectDns(changed);return Task.CompletedTask;
        });
        await test("DNS bounds label lengths RDATA and packet size before reading",()=>{
            var packet=MdnsWireFixture.Response(Query(),80,compressOwner:true);var bad=packet.ToArray();bad[12]=64;RejectDns(bad);
            bad=packet.ToArray();MdnsWireFixture.Set16(bad,Query().Length+10,65535);RejectDns(bad);RejectDns(new byte[9001]);
            try{LocalDnsName.FromLabels(new string('x',64),"local");throw new InvalidOperationException("Expected name rejection");}catch(DnsWireException){}
            return Task.CompletedTask;
        });
        await test("DNS malformed UTF8 is rejected while arbitrary TXT bytes stay opaque",()=>{
            var q=Query();var packet=MdnsWireFixture.Response(q,80,instance:"A");var bad=packet.ToArray();
            var ownerLength=BoundedDns.Query(123,[new(BoundedDns.OctoPrint,12)]).Length-12-4;
            bad[q.Length+ownerLength+10+1]=0xff;RejectDns(bad);
            return Task.CompletedTask;
        });
        await test("DNS deterministic malformed corpus has bounded failures rather than runtime errors",()=>{
            var random=new Random(1453);for(var i=0;i<2500;i++){var data=new byte[random.Next(0,1024)];random.NextBytes(data);try{BoundedDns.Response(data,123);}catch(DnsWireException){}}
            var seed=MdnsWireFixture.Response(Query(),80,compressOwner:true);for(var i=0;i<1500;i++){var data=seed.ToArray();data[random.Next(12,data.Length)]=(byte)random.Next(256);try{BoundedDns.Response(data,123);}catch(DnsWireException){}}
            return Task.CompletedTask;
        });
        await test("mDNS follows missing SRV and A records using only local DNS questions",async()=>{
            await using var server=new MdnsUdpFixture(q=>{
                var types=MdnsWireFixture.QueryTypes(q);return [MdnsWireFixture.Response(q,5000,ptr:types.Contains((ushort)12),srv:types.Contains((ushort)33),a:types.Contains((ushort)1),txt:false)];});
            var inventory=new Inventory();var access=NetworkScopeAuthority.AuthorizeNetwork(Selected,inventory,true);
            var result=await new MdnsBrowseEngine(MdnsUdpChannelFactory.LoopbackFixture(server.Port)).BrowseAsync(access,true,default);
            Check(result.Status=="completed"&&result.Endpoints.Length==1&&result.Endpoints[0].Port==5000&&result.SentQueries==3&&server.Requests==3);
        });
        await test("mDNS deduplicates advertisements by endpoint and never exports names or TXT",async()=>{
            await using var server=new MdnsUdpFixture(q=>[MdnsWireFixture.Response(q,5000),MdnsWireFixture.Response(q,5000,instance:"Other")]);
            using var workspace=new MdnsWorkspace(new Inventory(),true,MdnsUdpChannelFactory.LoopbackFixture(server.Port));var scope=workspace.Configure(Selected);
            var result=await workspace.BrowseAsync(new(scope.ScopeId,Guid.NewGuid()));Check(result.Candidates.Length==1&&!result.CanStartPrint&&!result.PhysicalIdentityConfirmed);
            var json=JsonSerializer.Serialize(result);Check(!json.Contains("fixture-password")&&!json.Contains("aria-fixture")&&!json.Contains("INVENTED"));
        });
        await test("mDNS never adopts a delegated A address or a foreign service type",async()=>{
            await using var server=new MdnsUdpFixture(q=>[MdnsWireFixture.Response(q,80,address:"8.8.8.8")]);
            using var workspace=new MdnsWorkspace(new Inventory(),true,MdnsUdpChannelFactory.LoopbackFixture(server.Port));var s=workspace.Configure(Selected);
            Check((await workspace.BrowseAsync(new(s.ScopeId,Guid.NewGuid()))).Candidates.Length==0);
            server.Respond=q=>[MdnsWireFixture.Response(q,80,protocol:"http")];
            Check((await workspace.BrowseAsync(new(s.ScopeId,Guid.NewGuid()))).Candidates.Length==0);
        });
        await test("mDNS goodbye removes a candidate instead of preserving stale cached data",async()=>{
            await using var server=new MdnsUdpFixture(q=>[MdnsWireFixture.Response(q,80),MdnsWireFixture.Response(q,80,ttl:0)]);
            using var workspace=new MdnsWorkspace(new Inventory(),true,MdnsUdpChannelFactory.LoopbackFixture(server.Port));var s=workspace.Configure(Selected);
            Check((await workspace.BrowseAsync(new(s.ScopeId,Guid.NewGuid()))).Candidates.Length==0);
        });
        await test("mDNS adoption binds receipt and candidate IDs, consumes once and preserves unknown identity",async()=>{
            await using var server=new MdnsUdpFixture(q=>[MdnsWireFixture.Response(q,5000)]);
            var inventory=new Inventory();using var workspace=new MdnsWorkspace(inventory,true,MdnsUdpChannelFactory.LoopbackFixture(server.Port));var s=workspace.Configure(Selected);var id=Guid.NewGuid();var r=await workspace.BrowseAsync(new(s.ScopeId,id));var c=r.Candidates.Single();
            await Reject("MDNS_SCOPE_STALE",()=>workspace.Adopt(new(s.ScopeId,Guid.NewGuid(),c.CandidateId)));
            await Reject("MDNS_SCOPE_STALE",()=>workspace.Adopt(new(s.ScopeId,id,Guid.NewGuid())));
            var selected=workspace.Adopt(new(s.ScopeId,id,c.CandidateId));Check(selected.Addresses.SequenceEqual(new[]{"127.0.0.1"})&&selected.Port==5000&&!selected.UseTls);
            await Reject("MDNS_REPLAY",()=>workspace.Adopt(new(s.ScopeId,id,c.CandidateId)));
            await Reject("MDNS_REPLAY",()=>workspace.BrowseAsync(new(s.ScopeId,id)));
        });
        await test("mDNS TTL is capped at ten seconds and expires by monotonic time despite frozen UTC",async()=>{
            var clock=new Clock();await using var server=new MdnsUdpFixture(q=>[MdnsWireFixture.Response(q,80,ttl:uint.MaxValue)]);
            using var workspace=new MdnsWorkspace(new Inventory(),true,MdnsUdpChannelFactory.LoopbackFixture(server.Port),clock);var s=workspace.Configure(Selected);var id=Guid.NewGuid();var r=await workspace.BrowseAsync(new(s.ScopeId,id));var c=r.Candidates.Single();
            Check(c.ExpiresAt-r.CompletedAt==TimeSpan.FromSeconds(10));clock.Milliseconds+=10_000;
            await Reject("MDNS_CANDIDATE_EXPIRED",()=>workspace.Adopt(new(s.ScopeId,id,c.CandidateId)));
            clock.Milliseconds+=300_000;Check(workspace.State().Scope is null);
        });
        await test("mDNS cancellation stays busy until socket cleanup and network change withdraws scope",async()=>{
            await using var server=new MdnsUdpFixture(_=>[]);using var workspace=new MdnsWorkspace(new Inventory(),true,MdnsUdpChannelFactory.LoopbackFixture(server.Port));var s=workspace.Configure(Selected);var id=Guid.NewGuid();var pending=workspace.BrowseAsync(new(s.ScopeId,id));
            await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));Check(!workspace.Cancel(Guid.NewGuid()));await Reject("MDNS_BUSY",()=>workspace.Configure(Selected));workspace.NetworkChanged();
            var r=await pending.WaitAsync(TimeSpan.FromSeconds(3));Check(r.Status=="scope-changed"&&r.Candidates.Length==0&&workspace.State().ActiveBrowseId is null&&workspace.State().Scope is null);
        });
        await test("mDNS explicit cancellation and precancellation publish no candidates",async()=>{
            await using var server=new MdnsUdpFixture(_=>[]);using var workspace=new MdnsWorkspace(new Inventory(),true,MdnsUdpChannelFactory.LoopbackFixture(server.Port));var s=workspace.Configure(Selected);var id=Guid.NewGuid();using var cts=new CancellationTokenSource();cts.Cancel();
            try{await workspace.BrowseAsync(new(s.ScopeId,id),cts.Token);throw new InvalidOperationException("Expected cancellation");}catch(OperationCanceledException){}
            Check(server.Requests==0);var pending=workspace.BrowseAsync(new(s.ScopeId,id));await server.First.Task.WaitAsync(TimeSpan.FromSeconds(3));Check(workspace.Cancel(id));Check((await pending).Status=="cancelled");
        });
        await test("mDNS traffic budgets reject a flooded partial cohort",async()=>{
            using var workspace=new MdnsWorkspace(new Inventory(),true,new Flood());var s=workspace.Configure(Selected);var r=await workspace.BrowseAsync(new(s.ScopeId,Guid.NewGuid()));
            Check(r.Status=="limited"&&r.Candidates.Length==0&&r.ReceivedDatagrams<=65);
        });
        await test("mDNS bridge rejects renderer addresses TXT headers and fixture flags",async()=>{
            string Packet(object payload)=>JsonSerializer.Serialize(new{version=1,requestId=Guid.NewGuid(),command="mdns.adopt",payload},BridgeProtocol.Json);
            var request=new MdnsAdoptRequest(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
            Check(BridgeProtocol.Payload<MdnsAdoptRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet(request)))==request);
            foreach(var extra in new[]{"\"address\":\"192.168.1.2\",","\"port\":80,","\"txt\":{},","\"headers\":{},","\"fixtures\":true,"}){
                using var data=JsonDocument.Parse("{"+extra+JsonSerializer.Serialize(request,BridgeProtocol.Json)[1..]);
                await Reject("INVALID_PAYLOAD",()=>BridgeProtocol.Payload<MdnsAdoptRequest>(BridgeProtocol.Parse(BridgeProtocol.Origin,Packet(data.RootElement))));
            }
        });
        await test("mDNS scope revalidation blocks changed gateway or NIC before any UDP",async()=>{
            await using var server=new MdnsUdpFixture(q=>[MdnsWireFixture.Response(q,80)]);var inventory=new Inventory();using var workspace=new MdnsWorkspace(inventory,true,MdnsUdpChannelFactory.LoopbackFixture(server.Port));var s=workspace.Configure(Selected);
            inventory.Values=[];await Reject("MDNS_SCOPE_STALE",()=>workspace.BrowseAsync(new(s.ScopeId,Guid.NewGuid())));Check(server.Requests==0);
        });
        await test("explicit-IP scope also uses monotonic expiry when UTC stops advancing",()=>{
            var clock=new Clock();var inventory=new Inventory();using var workspace=new DiscoveryWorkspace(inventory,true,clock);workspace.Configure(new("fixture","127.0.0.1",["127.0.0.1"],80,false,PrinterServiceProtocol.OctoPrint));
            clock.Milliseconds=300_000;Check(workspace.State().Scope is null);return Task.CompletedTask;
        });
    }
}
