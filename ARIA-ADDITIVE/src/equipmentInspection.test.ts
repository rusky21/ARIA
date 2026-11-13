import {describe,expect,it} from 'vitest';
import fixture from '../contracts/fixtures/equipment-inspection.json';
import {equipmentInspectRequestSchema,equipmentInspectReportSchema} from './equipmentInspectionContracts';
import {equipmentPassportSchema,nozzleConfigurationComparison} from './equipmentPassportContracts';
import {discoveryScopeSchema} from './discoveryContracts';
import {DesktopBridge} from './desktopBridge';
import type {NativeTransport} from './desktopBridge';
const scope=()=>discoveryScopeSchema.parse(fixture.scope),base=()=>equipmentPassportSchema.parse(fixture.before),signal=()=>new AbortController().signal;
const completed=()=>equipmentInspectReportSchema.parse(fixture.reports[0]);
describe('bounded Klipper inspection contracts',()=>{
  it('accepts typed C# request and all nine outcomes with the v2 passport',()=>{
    expect(equipmentInspectRequestSchema.parse(fixture.request).expectedGeneration).toBe(1);
    for(const r of fixture.reports)expect(equipmentInspectReportSchema.safeParse(r).success).toBe(true);
    expect(completed().passport?.schemaVersion).toBe(2);expect(completed().passport?.facts).toHaveLength(8);
  });
  it.each(['url','query','headers','credentials','apiKey','password','authorization','useApiKey','allowInsecure','approved','values','firmwareVersion','configuredNozzleMm'])('refuses renderer asserted %s',key=>{
    expect(equipmentInspectRequestSchema.safeParse({...fixture.request,[key]:'forged'}).success).toBe(false);
  });
  it('rejects v1/six-field passports instead of silently upgrading their meaning',()=>{
    const p=base();expect(equipmentPassportSchema.safeParse({...p,schemaVersion:1,facts:p.facts.slice(0,6)}).success).toBe(false);
  });
  it.each(['source','firmware','extruder'])('rejects a trailing newline in %s evidence',kind=>{
    const p=completed().passport!,f=p.facts.find(f=>f.key===(kind==='extruder'?'active-extruder':'firmware-version'))!;
    if(kind==='source')f.evidence[0].sourceId+='\n';else{f.value!.text+='\n';f.evidence[0].value={...f.value!};}
    expect(equipmentPassportSchema.safeParse(p).success).toBe(false);
  });
  it.each(['time','target','null','identity','start'] as const)('rejects inconsistent %s inspection report',kind=>{
    const r=completed();if(kind==='time')r.completedAt=new Date(Date.parse(r.startedAt)-1).toISOString();if(kind==='target')r.targetId=crypto.randomUUID();if(kind==='null')r.passport=null;
    const input=kind==='identity'?{...r,physicalIdentityConfirmed:true}:kind==='start'?{...r,canStartPrint:true}:r;expect(equipmentInspectReportSchema.safeParse(input).success).toBe(false);
  });
  it('compares configured and installed values without granting compatibility or print authority',()=>{
    const p=completed().passport!,f=p.facts.find(f=>f.key==='nozzle-diameter-mm')!,now=Date.parse(p.evaluatedAt);
    expect(nozzleConfigurationComparison(p,now)).toBe('unknown');
    f.value={text:null,number:.6};f.state='confirmed';f.evidence=[{sourceId:'operator-review',kind:'operator-confirmation',value:{...f.value},observedAt:p.evaluatedAt,expiresAt:new Date(now+120000).toISOString(),isCurrent:true}];
    expect(equipmentPassportSchema.safeParse(p).success).toBe(true);expect(nozzleConfigurationComparison(p,now)).toBe('different');
    f.value.number=.4;f.evidence[0].value={...f.value};expect(nozzleConfigurationComparison(p,now)).toBe('same');expect(p.canStartPrint).toBe(false);
    expect(nozzleConfigurationComparison(p,now+120000)).toBe('unknown');
  });
  it('does not compare a catalog-only installed-nozzle suggestion as actual equipment',()=>{
    const p=completed().passport!,f=p.facts.find(f=>f.key==='nozzle-diameter-mm')!;f.value={text:null,number:.6};f.state='reference';
    f.evidence=[{sourceId:'catalog',kind:'catalog',value:{...f.value},observedAt:p.evaluatedAt,expiresAt:new Date(Date.parse(p.evaluatedAt)+120000).toISOString(),isCurrent:true}];
    expect(equipmentPassportSchema.safeParse(p).success).toBe(true);expect(nozzleConfigurationComparison(p,Date.parse(p.evaluatedAt))).toBe('unknown');
  });
});
type Packet={requestId:string;command:string;payload:unknown};
class Transport implements NativeTransport{
  sent:Packet[]=[];listeners=new Set<(e:MessageEvent<unknown>)=>void>();onSend?:(p:Packet)=>void;
  postMessage(v:unknown){const p=v as Packet;this.sent.push(p);this.onSend?.(p);}
  addEventListener(_t:'message',f:(e:MessageEvent<unknown>)=>void){this.listeners.add(f);}
  removeEventListener(_t:'message',f:(e:MessageEvent<unknown>)=>void){this.listeners.delete(f);}
  reply(p:Packet,payload:unknown){for(const f of this.listeners)f({data:{version:1,requestId:p.requestId,kind:'result',payload,error:null}} as MessageEvent<unknown>);}
}
describe('inspection bridge',()=>{
  it('sends only IDs and base generation; values and native consent are absent',async()=>{
    const t=new Transport(),b=new DesktopBridge(t);t.onSend=p=>t.reply(p,fixture.reports[0]);const r=await b.inspectEquipment(scope(),base(),fixture.request.inspectionId,signal());
    expect(r.status).toBe('completed');expect(t.sent[0]).toMatchObject({command:'equipment.inspect',payload:fixture.request});
    expect(Object.keys(t.sent[0].payload as object).sort()).toEqual(['expectedGeneration','inspectionId','scopeId','targetId']);b.dispose();
  });
  it.each(['scope','target','operation','generation','time'] as const)('rejects forged %s response binding',async kind=>{
    const t=new Transport(),b=new DesktopBridge(t),r=completed();if(kind==='scope')r.scopeId=crypto.randomUUID();if(kind==='target'){r.targetId=crypto.randomUUID();r.passport!.targetId=r.targetId;}
    if(kind==='operation')r.inspectionId=crypto.randomUUID();if(kind==='generation')r.passport!.generation=1;if(kind==='time')r.startedAt='2000-01-01T00:00:00Z';
    t.onSend=p=>t.reply(p,r);await expect(b.inspectEquipment(scope(),base(),fixture.request.inspectionId,signal())).rejects.toThrow();b.dispose();
  });
  it('keeps declined and scope-changed results distinct from successful reads',async()=>{
    for(const status of ['declined','scope-changed']){const t=new Transport(),b=new DesktopBridge(t);t.onSend=p=>t.reply(p,fixture.reports.find(r=>r.status===status));
      const r=await b.inspectEquipment(scope(),base(),fixture.request.inspectionId,signal());expect(r.status).toBe(status);b.dispose();}
  });
  it('abort sends separate ID-only cancellation and does not accept late data',async()=>{
    const t=new Transport(),b=new DesktopBridge(t),c=new AbortController();t.onSend=p=>{if(p.command==='equipment.inspect.cancel')t.reply(p,{cancelled:true});};
    const result=b.inspectEquipment(scope(),base(),fixture.request.inspectionId,c.signal);c.abort();await expect(result).rejects.toThrow();
    expect(t.sent.map(p=>p.command)).toEqual(['equipment.inspect','equipment.inspect.cancel']);expect(t.sent[1].payload).toEqual({inspectionId:fixture.request.inspectionId});b.dispose();
  });
  it('unsupported service and precancellation never open a native prompt',async()=>{
    const t=new Transport(),b=new DesktopBridge(t),octo=scope();octo.targets[0].protocol='octoprint';await expect(b.inspectEquipment(octo,base(),fixture.request.inspectionId,signal())).rejects.toThrow();
    const c=new AbortController();c.abort();await expect(b.inspectEquipment(scope(),base(),fixture.request.inspectionId,c.signal)).rejects.toThrow();expect(t.sent).toHaveLength(0);b.dispose();
  });
});
