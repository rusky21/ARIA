import { describe,expect,it } from 'vitest';
import fixture from '../contracts/fixtures/equipment-passport.json';
import discovery from '../contracts/fixtures/discovery.json';
import { equipmentPassportRequestSchema,equipmentPassportSchema,visibleEquipmentFact } from './equipmentPassportContracts';
import { DesktopBridge } from './desktopBridge';
import type { NativeTransport } from './desktopBridge';
import { discoveryScopeSchema } from './discoveryContracts';

type WireValue={text:string|null;number:number|null};
type WirePassport={schemaVersion:number;targetId:string;generation:number;evaluatedAt:string;physicalIdentityConfirmed:boolean;canStartPrint:boolean;
  facts:{key:string;state:string;value:WireValue|null;evidence:{sourceId:string;kind:string;value:WireValue;observedAt:string;expiresAt:string;isCurrent:boolean}[]}[]};
const snapshot=():WirePassport=>structuredClone(fixture.snapshots[1]);
describe('per-fact passport contract',()=>{
  it('accepts typed C# fixtures for all six states',()=>{
    const snapshots=fixture.snapshots.map(p=>equipmentPassportSchema.parse(p));
    expect(new Set(snapshots.flatMap(p=>p.facts.map(f=>f.state))).size).toBe(6);
    expect(equipmentPassportRequestSchema.parse(fixture.request)).toEqual(fixture.request);
  });
  it.each(['scope','value','url','kind','confirmed'] as const)('does not accept %s in the ID-only request',key=>{
    expect(equipmentPassportRequestSchema.safeParse({...fixture.request,[key]:'forged'}).success).toBe(false);
  });
  it.each(['identity','start','key','order','state','value','duplicate-source','source-kind','expiry','future','number','typed-nozzle','unsafe-text','unknown-technology','generation','extra'] as const)
    ('rejects forged %s facts',kind=>{
      const p=snapshot();const f=p.facts[2],e=f.evidence[0];
      if(kind==='identity')p.physicalIdentityConfirmed=true;if(kind==='start')p.canStartPrint=true;
      if(kind==='key')f.key='invented';if(kind==='order')p.facts.reverse();if(kind==='state')f.state='confirmed';
      if(kind==='value')f.value={text:'INVENTED',number:null};if(kind==='duplicate-source')f.evidence.push(structuredClone(e));
      if(kind==='source-kind')p.facts[3].evidence[0].kind='verified-adapter';
      if(kind==='expiry')e.expiresAt=e.observedAt;
      if(kind==='future'){e.observedAt=new Date(Date.parse(p.evaluatedAt)+1000).toISOString();e.expiresAt=new Date(Date.parse(e.observedAt)+120000).toISOString();}
      if(kind==='number')p.facts[3].evidence[0].value.number=Infinity;
      if(kind==='typed-nozzle')p.facts[3].evidence[0].value={text:'0.4',number:null};
      if(kind==='unsafe-text'){e.value.text='bad\nversion';f.value=e.value;}
      if(kind==='unknown-technology'){p.facts[1].value!.text='unknown';p.facts[1].evidence[0].value.text='unknown';}
      if(kind==='generation')p.generation=Number.MAX_SAFE_INTEGER+1;
      const input=kind==='extra'?{...p,url:'http://private/'}:p;
      expect(equipmentPassportSchema.safeParse(input).success).toBe(false);
    });
  it('does not accept a winner for conflicting current sources',()=>{
    const p=snapshot();p.facts[3].value={text:null,number:.6};expect(equipmentPassportSchema.safeParse(p).success).toBe(false);
  });
  it('does not accept a current top-level value from stale evidence',()=>{
    const p=snapshot();p.facts[4].value={text:'pla',number:null};expect(equipmentPassportSchema.safeParse(p).success).toBe(false);
  });
  it('can represent monotonic expiration while the wall clock still looks fresh',()=>{
    const p=snapshot();p.facts[2].evidence[0].isCurrent=false;p.facts[2].state='stale';p.facts[2].value=null;
    expect(equipmentPassportSchema.safeParse(p).success).toBe(true);
  });
  it('withdraws display value at the exact expiry and on UI clock rollback',()=>{
    const p=equipmentPassportSchema.parse(snapshot()),fact=p.facts[2],e=fact.evidence[0];
    expect(visibleEquipmentFact(fact,Date.parse(e.expiresAt)-1).state).toBe('reported');
    expect(visibleEquipmentFact(fact,Date.parse(e.expiresAt))).toEqual({state:'stale',value:null});
    expect(visibleEquipmentFact(fact,Date.parse(e.observedAt)-1)).toEqual({state:'stale',value:null});
  });
});

type Packet={requestId:string;command:string;payload:unknown};
class Transport implements NativeTransport {
  listeners=new Set<(e:MessageEvent<unknown>)=>void>();sent:Packet[]=[];onSend?:(p:Packet)=>void;
  postMessage(value:unknown){const p=value as Packet;this.sent.push(p);this.onSend?.(p);}
  addEventListener(_type:'message',fn:(e:MessageEvent<unknown>)=>void){this.listeners.add(fn);}
  removeEventListener(_type:'message',fn:(e:MessageEvent<unknown>)=>void){this.listeners.delete(fn);}
  reply(p:Packet,payload:unknown){for(const fn of this.listeners)fn({data:{version:1,requestId:p.requestId,kind:'result',payload,error:null}} as MessageEvent<unknown>);}
}
describe('passport native bridge',()=>{
  const scope=()=>discoveryScopeSchema.parse(discovery.state.scope);
  it('reads only the host-owned candidate using two IDs',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);transport.onSend=p=>transport.reply(p,fixture.snapshots[0]);
    const result=await bridge.equipmentPassport(scope(),fixture.request.targetId,new AbortController().signal);
    expect(result.facts.every(f=>f.state==='unknown')).toBe(true);
    expect(transport.sent[0]).toMatchObject({command:'equipment.passport',payload:fixture.request});bridge.dispose();
  });
  it.each(['target','time-before','time-after','old-evidence'] as const)('rejects a mismatched %s passport',async kind=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);const p:WirePassport=structuredClone(fixture.snapshots[0]);
    if(kind==='target')p.targetId=crypto.randomUUID();
    if(kind==='time-before')p.evaluatedAt=new Date(Date.parse(scope().createdAt)-1).toISOString();
    if(kind==='time-after')p.evaluatedAt=scope().expiresAt;
    if(kind==='old-evidence'){p.facts[2]={...snapshot().facts[2],state:'stale',value:null};p.facts[2].evidence[0].isCurrent=false;
      p.facts[2].evidence[0].observedAt=new Date(Date.parse(scope().createdAt)-1).toISOString();p.facts[2].evidence[0].expiresAt=new Date(Date.parse(scope().createdAt)+119999).toISOString();}
    transport.onSend=q=>transport.reply(q,p);
    await expect(bridge.equipmentPassport(scope(),fixture.request.targetId,new AbortController().signal)).rejects.toThrow();bridge.dispose();
  });
  it('rejects an unknown target before contacting the host',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);
    await expect(bridge.equipmentPassport(scope(),crypto.randomUUID(),new AbortController().signal)).rejects.toThrow();expect(transport.sent).toHaveLength(0);bridge.dispose();
  });
});
