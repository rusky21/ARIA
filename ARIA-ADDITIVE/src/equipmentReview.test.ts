import {describe,expect,it} from 'vitest';
import fixture from '../contracts/fixtures/equipment-review.json';
import discovery from '../contracts/fixtures/discovery.json';
import {equipmentPassportSchema,equipmentReviewRequestSchema} from './equipmentPassportContracts';
import {DesktopBridge} from './desktopBridge';
import type {NativeTransport} from './desktopBridge';
import {discoveryScopeSchema} from './discoveryContracts';

type Packet={requestId:string;command:string;payload:unknown};
class Transport implements NativeTransport{
  listeners=new Set<(event:MessageEvent<unknown>)=>void>();sent:Packet[]=[];onSend?:(packet:Packet)=>void;
  postMessage(value:unknown){const p=value as Packet;this.sent.push(p);this.onSend?.(p);}
  addEventListener(_type:'message',fn:(event:MessageEvent<unknown>)=>void){this.listeners.add(fn);}
  removeEventListener(_type:'message',fn:(event:MessageEvent<unknown>)=>void){this.listeners.delete(fn);}
  reply(p:Packet,payload:unknown){for(const fn of this.listeners)fn({data:{version:1,requestId:p.requestId,kind:'result',payload,error:null}} as MessageEvent<unknown>);}
}
const scope=()=>discoveryScopeSchema.parse(discovery.state.scope),before=()=>equipmentPassportSchema.parse(fixture.before),signal=()=>new AbortController().signal;
describe('native equipment review',()=>{
  it('accepts the typed C# request and explicitly attributed confirmations',()=>{
    expect(equipmentReviewRequestSchema.parse(fixture.request).expectedGeneration).toBe(1);
    const updated=equipmentPassportSchema.parse(fixture.updated);
    expect(updated.facts.filter(f=>f.state==='confirmed')).toHaveLength(2);expect(updated.physicalIdentityConfirmed).toBe(false);expect(updated.canStartPrint).toBe(false);
  });
  it.each(['changes','value','sourceId','kind','materialId','nozzleDiameterMm','acknowledged','expiresAt'] as const)('rejects renderer asserted %s',key=>{
    expect(equipmentReviewRequestSchema.safeParse({...fixture.request,[key]:'forged'}).success).toBe(false);
  });
  it.each([0,-1,1.5,Number.MAX_SAFE_INTEGER+1])('rejects invalid generation %s',generation=>{
    expect(equipmentReviewRequestSchema.safeParse({...fixture.request,expectedGeneration:generation}).success).toBe(false);
  });
  it('opens native review using only two IDs and an exact generation',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);transport.onSend=p=>transport.reply(p,fixture.updated);
    expect((await bridge.reviewEquipment(scope(),before(),signal()))?.generation).toBe(2);
    expect(transport.sent[0]).toMatchObject({command:'equipment.review',payload:fixture.request});
    expect(Object.keys(transport.sent[0].payload as object).sort()).toEqual(['expectedGeneration','scopeId','targetId']);bridge.dispose();
  });
  it('treats native cancel as no result rather than a fresh passport',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);transport.onSend=p=>transport.reply(p,null);
    expect(await bridge.reviewEquipment(scope(),before(),signal())).toBeNull();bridge.dispose();
  });
  it.each(['target','same-generation','older-generation','old-time','expired-scope','identity','start'] as const)('rejects a forged %s review response',async kind=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);const p=structuredClone(fixture.updated);
    if(kind==='target')p.targetId=crypto.randomUUID();if(kind==='same-generation')p.generation=1;if(kind==='older-generation')p.generation=0;
    if(kind==='old-time')p.evaluatedAt=new Date(Date.parse(fixture.before.evaluatedAt)-1).toISOString();if(kind==='expired-scope')p.evaluatedAt=scope().expiresAt;
    if(kind==='identity')p.physicalIdentityConfirmed=true;if(kind==='start')p.canStartPrint=true;transport.onSend=q=>transport.reply(q,p);
    await expect(bridge.reviewEquipment(scope(),before(),signal())).rejects.toThrow();bridge.dispose();
  });
  it('does not open a dialog for a foreign target',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport),p=before();p.targetId=crypto.randomUUID();
    await expect(bridge.reviewEquipment(scope(),p,signal())).rejects.toThrow();expect(transport.sent).toHaveLength(0);bridge.dispose();
  });
  it('does not open a dialog for a pre-aborted request',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport),controller=new AbortController();controller.abort();
    await expect(bridge.reviewEquipment(scope(),before(),controller.signal)).rejects.toThrow();expect(transport.sent).toHaveLength(0);bridge.dispose();
  });
});
