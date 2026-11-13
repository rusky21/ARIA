using System.Net.Sockets;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class MdnsWorkspace(IHostNetworkInventory inventory,bool fixtures=false,IMdnsChannelFactory? channels=null,TimeProvider? timeProvider=null) : IDisposable
{
    private readonly object sync=new();private readonly TimeProvider clock=timeProvider??TimeProvider.System;
    private readonly MdnsBrowseEngine engine=new(channels,timeProvider);private readonly HashSet<Guid> seen=[];
    private HostNetworkSelection? selection;private HostNetworkAccess? access;private MdnsScopeDescriptor? scope;private long createdTick;
    private CancellationTokenSource? active;private Guid? activeId;private bool disposed;private int configurations;
    private Guid? lastBrowse;private readonly Dictionary<Guid,MdnsEndpoint> candidates=[];private readonly HashSet<Guid> adopted=[];
    public void RequireIdle(){lock(sync){ObjectDisposedException.ThrowIf(disposed,this);if(active is not null)throw Denied("MDNS_BUSY");}}
    public MdnsScopeDescriptor Configure(HostNetworkSelection input)
    {
        lock(sync){RequireIdle();if(configurations>=64)throw Denied("MDNS_QUOTA");
            var approved=NetworkScopeAuthority.AuthorizeNetwork(input,inventory,fixtures);var now=clock.GetUtcNow();
            selection=input with{};access=approved;createdTick=clock.GetTimestamp();candidates.Clear();adopted.Clear();lastBrowse=null;configurations++;
            scope=new(Guid.NewGuid(),approved.Adapter.Name+" · "+approved.Adapter.Address+"/"+approved.Adapter.PrefixLength,now,now.AddMinutes(5),fixtures);return scope;
        }
    }
    public MdnsState State(){lock(sync){ObjectDisposedException.ThrowIf(disposed,this);Refresh();return new(scope,activeId);}}
    public void NetworkChanged(){lock(sync){if(!disposed)Revoke();}}
    private void Revoke(){scope=null;selection=null;access=null;lastBrowse=null;candidates.Clear();adopted.Clear();active?.Cancel();}
    private void Refresh()
    {
        if(scope is null)return;var now=clock.GetUtcNow();var age=clock.GetElapsedTime(createdTick,clock.GetTimestamp());
        if(now<scope.CreatedAt||now>=scope.ExpiresAt||age<TimeSpan.Zero||age>=TimeSpan.FromMinutes(5)){Revoke();return;}
        try{var live=NetworkScopeAuthority.AuthorizeNetwork(selection!,inventory,fixtures);
            if(live.Adapter.PrefixLength!=access!.Adapter.PrefixLength||!live.ExcludedAddresses.SequenceEqual(access.ExcludedAddresses))Revoke();
        }catch(PolicyException){Revoke();}
    }
    public async Task<MdnsBrowseReport> BrowseAsync(MdnsBrowseRequest request,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();MdnsScopeDescriptor current;HostNetworkAccess approved;CancellationTokenSource lease;DateTimeOffset start;
        lock(sync){RequireIdle();Refresh();if(scope is null||scope.ScopeId!=request.ScopeId||request.BrowseId==Guid.Empty)throw Denied("MDNS_SCOPE_STALE");
            if(seen.Count>=128||!seen.Add(request.BrowseId))throw Denied("MDNS_REPLAY");
            current=scope;approved=access!;lastBrowse=null;candidates.Clear();adopted.Clear();start=clock.GetUtcNow();
            lease=CancellationTokenSource.CreateLinkedTokenSource(token);active=lease;activeId=request.BrowseId;
        }
        MdnsBrowseOutcome outcome=new("cancelled",[],0,0,0);
        try{
            try{outcome=await engine.BrowseAsync(approved,fixtures,lease.Token).ConfigureAwait(false);}
            catch(OperationCanceledException)when(!token.IsCancellationRequested){}
            catch(SocketException){outcome=new("unavailable",[],0,0,0);}
            lock(sync){token.ThrowIfCancellationRequested();ObjectDisposedException.ThrowIf(disposed,this);Refresh();var status=outcome.Status;
                if(scope?.ScopeId!=current.ScopeId)status="scope-changed";else if(lease.IsCancellationRequested)status="cancelled";
                var end=clock.GetUtcNow();if(end<start){status="scope-changed";Revoke();end=start;}
                var output=new List<MdnsCandidate>();
                if(status=="completed"){
                    foreach(var endpoint in outcome.Endpoints){var age=clock.GetElapsedTime(endpoint.CreatedTick,clock.GetTimestamp());var remaining=endpoint.Lifetime-age;if(age<TimeSpan.Zero||remaining<TimeSpan.FromMilliseconds(1))continue;
                        var id=Guid.NewGuid();candidates.Add(id,endpoint);output.Add(new(id,endpoint.Address,endpoint.Port,endpoint.Protocol,end+remaining));}
                    lastBrowse=request.BrowseId;
                }
                return new(current.ScopeId,request.BrowseId,status,start,end,fixtures,output.ToArray(),outcome.ReceivedDatagrams,outcome.RejectedDatagrams,outcome.SentQueries,false,false);
            }
        }finally{lock(sync){if(ReferenceEquals(active,lease)){active=null;activeId=null;}}lease.Dispose();}
    }
    public HostDiscoverySelection Adopt(MdnsAdoptRequest request)
    {
        lock(sync){RequireIdle();Refresh();
            if(scope is null||scope.ScopeId!=request.ScopeId||lastBrowse!=request.BrowseId||!candidates.TryGetValue(request.CandidateId,out var value))throw Denied("MDNS_SCOPE_STALE");
            var age=clock.GetElapsedTime(value.CreatedTick,clock.GetTimestamp());if(age<TimeSpan.Zero||age>=value.Lifetime)throw Denied("MDNS_CANDIDATE_EXPIRED");
            if(!adopted.Add(request.CandidateId))throw Denied("MDNS_REPLAY");
            var input=new HostDiscoverySelection(selection!.InterfaceId,selection.SourceAddress,[value.Address],value.Port,false,
                value.Protocol=="octoprint"?PrinterServiceProtocol.OctoPrint:PrinterServiceProtocol.Moonraker);
            _=NetworkScopeAuthority.Authorize(input,inventory,fixtures);return input;
        }
    }
    public bool Cancel(Guid id){lock(sync){if(active is null||activeId!=id)return false;active.Cancel();return true;}}
    private static PolicyException Denied(string code)=>new(code,code switch{
        "MDNS_BUSY"=>"Предыдущий поиск mDNS ещё завершается.","MDNS_CANDIDATE_EXPIRED"=>"Объявление уже истекло. Повторите поиск в сети.",
        _=>"Область или результат mDNS отсутствует, устарел или уже использован. Повторите выбор сети и поиск."
    });
    public void Dispose(){lock(sync){disposed=true;Revoke();}}
}
