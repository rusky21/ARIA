using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class HostEquipmentInspection
{
    internal EquipmentInspectRequest Request {get;}
    internal LocalPrinterProbeScope.Target Endpoint {get;}
    internal System.Net.IPAddress? Source {get;}
    internal CancellationTokenSource Cancellation {get;}
    internal long Tick {get;}
    internal bool Executing;
    internal bool Closing;
    internal PrinterApiKey? ApiKey;
    public DiscoveryTargetDescriptor Target {get;}
    public DateTimeOffset CreatedAt {get;}
    public DateTimeOffset ExpiresAt {get;}
    public bool Fixture {get;}
    public bool CanUseApiKey => Target.UseTls || Fixture && Endpoint.Address.Equals(System.Net.IPAddress.Loopback);
    internal HostEquipmentInspection(EquipmentInspectRequest request,LocalPrinterProbeScope.Target endpoint,System.Net.IPAddress? source,
        DiscoveryTargetDescriptor target,DateTimeOffset at,DateTimeOffset expires,long tick,bool fixture,CancellationTokenSource cancellation)
    {Request=request;Endpoint=endpoint;Source=source;Target=target;CreatedAt=at;ExpiresAt=expires;Tick=tick;Fixture=fixture;Cancellation=cancellation;}
}

public sealed partial class DiscoveryWorkspace
{
    private HostEquipmentInspection? inspection;
    public HostEquipmentInspection BeginInspection(EquipmentInspectRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock(sync){
            RequireIdle();var passport=Passport(new(request.ScopeId,request.TargetId));
            if(request.ExpectedGeneration<=0||passport.Generation!=request.ExpectedGeneration||request.InspectionId==Guid.Empty)throw InspectStale();
            var endpoint=authorized!.Scope.Targets.Single(t=>t.Id==request.TargetId);
            if(endpoint.Protocol!=PrinterServiceProtocol.Moonraker)throw new PolicyException("EQUIPMENT_INSPECT_UNSUPPORTED","Чтение параметров доступно только для Moonraker/Klipper.");
            if(seen.Count>=128||!seen.Add(request.InspectionId))throw new PolicyException("DISCOVERY_REPLAY","Повторная или слишком частая операция отклонена.");
            var now=clock.GetUtcNow();var expires=now+ReviewLifetime;if(expires>scope!.ExpiresAt)expires=scope.ExpiresAt;
            active=new CancellationTokenSource();inspection=new(request,endpoint,authorized.Scope.SourceAddress,scope.Targets.Single(t=>t.TargetId==request.TargetId),
                now,expires,clock.GetTimestamp(),scope.Fixture,active);return inspection;
        }
    }
    public bool CancelInspection(Guid id){lock(sync){if(inspection?.Request.InspectionId!=id||active is null||inspection.Closing)return false;active.Cancel();
        if(!inspection.Executing){inspection.ApiKey?.Dispose();inspection.ApiKey=null;}return true;}}
    public void SetInspectionApiKey(HostEquipmentInspection lease,PrinterApiKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock(sync){
            ObjectDisposedException.ThrowIf(disposed,this);Refresh();
            if(lease is null||!ReferenceEquals(inspection,lease)||lease.Executing||lease.ApiKey is not null||lease.Cancellation.IsCancellationRequested||
                scope?.ScopeId!=lease.Request.ScopeId||!InspectionFresh(lease)||facts.Read(lease.Request.TargetId).Generation!=lease.Request.ExpectedGeneration)throw InspectStale();
            if(!lease.CanUseApiKey)throw new PolicyException("EQUIPMENT_KEY_TLS_REQUIRED","Ключ доступа разрешён только через HTTPS с проверкой сертификата.");
            lease.ApiKey=key.Copy();
        }
    }
    public async Task<EquipmentInspectReport> InspectAsync(HostEquipmentInspection lease,bool approved,CancellationToken token=default)
    {
        lock(sync){if(lease is null||!ReferenceEquals(inspection,lease)||lease.Executing)throw InspectStale();lease.Executing=true;}
        var status=approved?"completed":"declined";PrinterReadReply<KlipperStatusFacts>? reply=null;
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,lease.Cancellation.Token);
        try{
            lock(sync){
                ObjectDisposedException.ThrowIf(disposed,this);Refresh();
                if(scope?.ScopeId!=lease.Request.ScopeId||!InspectionFresh(lease)||facts.Read(lease.Request.TargetId).Generation!=lease.Request.ExpectedGeneration)status="scope-changed";
                else if(linked.IsCancellationRequested)status="cancelled";
            }
            if(status=="completed"){
                try{reply=await PrinterJsonReader.ReadAsync(lease.Endpoint,lease.Source,PrinterQuery.KlipperStatus,KlipperStatusReader.Parse,clock,linked.Token,lease.ApiKey,lease.Fixture).ConfigureAwait(false);
                    status=reply.Status==PrinterProbeStatus.ServiceDetected?"completed":Status(reply.Status);}
                catch(OperationCanceledException){status="cancelled";}
            }
            lock(sync){
                ObjectDisposedException.ThrowIf(disposed,this);Refresh();var end=clock.GetUtcNow();
                if(scope?.ScopeId!=lease.Request.ScopeId||!InspectionFresh(lease)||end<lease.CreatedAt||
                    facts.Read(lease.Request.TargetId).Generation!=lease.Request.ExpectedGeneration){status="scope-changed";}
                else if(linked.IsCancellationRequested)status="cancelled";
                if(reply is not null&&status is not ("cancelled" or "scope-changed")){
                    var value=reply.Value;
                    facts.Observe(lease.Request.TargetId,"moonraker-status",EquipmentFactEvidenceKind.DeviceReport,++observationSequence,
                        [new("firmware-version",value?.PrimaryMcuVersion is {} firmware?new(firmware,null):null),
                         new("configured-nozzle-diameter-mm",value?.ConfiguredNozzleMm is {} nozzle?new(null,nozzle):null),
                         new("active-extruder",value?.ActiveExtruder is {} extruder?new(extruder,null):null)],reply.ObservedAt);
                }
                var passport=status=="scope-changed"?null:facts.Read(lease.Request.TargetId);end=clock.GetUtcNow();
                if(end<lease.CreatedAt){status="scope-changed";passport=null;end=lease.CreatedAt;}
                lease.Closing=true; // Seal terminal publication under the same lock as commit/cancel.
                return new(lease.Request.ScopeId,lease.Request.TargetId,lease.Request.InspectionId,status,lease.CreatedAt,end,passport,false,false);
            }
        }finally{lock(sync){lease.ApiKey?.Dispose();lease.ApiKey=null;if(ReferenceEquals(inspection,lease)){inspection=null;if(ReferenceEquals(active,lease.Cancellation))active=null;}}lease.Cancellation.Dispose();}
    }
    // Used only if the native approval dialog throws before InspectAsync can take ownership.
    public void AbandonInspection(HostEquipmentInspection lease)
    {lock(sync){if(!ReferenceEquals(inspection,lease)||lease.Executing)return;lease.ApiKey?.Dispose();lease.ApiKey=null;inspection=null;if(ReferenceEquals(active,lease.Cancellation))active=null;lease.Cancellation.Dispose();}}
    private bool InspectionFresh(HostEquipmentInspection lease){var now=clock.GetUtcNow();var age=clock.GetElapsedTime(lease.Tick,clock.GetTimestamp());
        return now>=lease.CreatedAt&&now<lease.ExpiresAt&&age>=TimeSpan.Zero&&age<lease.ExpiresAt-lease.CreatedAt;}
    private static PolicyException InspectStale()=>new("EQUIPMENT_INSPECT_STALE","Кандидат или паспорт изменились. Обновите сведения и повторите чтение.");
}
