import { describe, expect, it } from 'vitest';
import fixture from '../contracts/fixtures/discovery.json';
import { DesktopBridge } from './desktopBridge';
import type { NativeTransport } from './desktopBridge';
import { discoveryScopeSchema } from './discoveryContracts';

type Packet={requestId:string;command:string;payload:unknown};
class Transport implements NativeTransport {
  listeners=new Set<(e:MessageEvent<unknown>)=>void>(); sent:Packet[]=[]; onSend?:(p:Packet)=>void;
  postMessage(value:unknown){const p=value as Packet;this.sent.push(p);this.onSend?.(p);}
  addEventListener(_type:'message',fn:(e:MessageEvent<unknown>)=>void){this.listeners.add(fn);}
  removeEventListener(_type:'message',fn:(e:MessageEvent<unknown>)=>void){this.listeners.delete(fn);}
  reply(p:Packet,payload:unknown){for(const listener of this.listeners)listener({data:{version:1,requestId:p.requestId,kind:'result',payload,error:null}} as MessageEvent<unknown>);}
}
const signal=()=>new AbortController().signal;
describe('native discovery bridge',()=>{
  it('delivers only strict host invalidation notices and releases subscriptions',()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);let calls=0;const stop=bridge.watchDiscovery(()=>calls++);
    for(const data of [{version:1,kind:'discovery.changed',url:'private'},{version:2,kind:'discovery.changed'},{version:1,kind:'discovery.changed'}])
      for(const listener of transport.listeners)listener({data} as MessageEvent<unknown>);
    expect(calls).toBe(1);stop();for(const listener of transport.listeners)listener({data:{version:1,kind:'discovery.changed'}} as MessageEvent<unknown>);
    expect(calls).toBe(1);bridge.dispose();expect(transport.listeners.size).toBe(0);
  });
  it('opens native scope selection with no renderer parameters',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);transport.onSend=p=>transport.reply(p,fixture.state.scope);
    expect((await bridge.configureDiscovery(signal()))?.scopeId).toBe(fixture.state.scope.scopeId);
    expect(transport.sent[0]).toMatchObject({command:'discovery.configure',payload:{}});bridge.dispose();
  });
  it('sends only scope and scan IDs and accepts a bound host result',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);transport.onSend=p=>transport.reply(p,fixture.report);
    const report=await bridge.scanDiscovery(discoveryScopeSchema.parse(fixture.state.scope),fixture.request.scanId,signal());
    expect(report.canStartPrint).toBe(false);expect(transport.sent[0]).toMatchObject({command:'discovery.scan',payload:fixture.request});
    expect(Object.keys(transport.sent[0].payload as object).sort()).toEqual(['scanId','scopeId']);bridge.dispose();
  });
  it.each(['scope','scan','fixture','target','protocol','count','created','expired','physical'] as const)('rejects a forged %s binding',async kind=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport);const r=structuredClone(fixture.report);
    if(kind==='scope')r.scopeId=crypto.randomUUID();if(kind==='scan')r.scanId=crypto.randomUUID();if(kind==='fixture')r.fixture=true;
    if(kind==='target')r.results[0].targetId=crypto.randomUUID();if(kind==='protocol')r.results[0].protocol='moonraker';
    if(kind==='count')r.results.pop();if(kind==='created')r.startedAt='2000-01-01T00:00:00Z';
    if(kind==='expired')r.completedAt=fixture.state.scope.expiresAt;if(kind==='physical')r.physicalIdentityConfirmed=true;
    transport.onSend=p=>transport.reply(p,r);
    await expect(bridge.scanDiscovery(discoveryScopeSchema.parse(fixture.state.scope),fixture.request.scanId,signal())).rejects.toThrow();bridge.dispose();
  });
  it('aborts the renderer wait and sends a separate authenticated native cancellation',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport),controller=new AbortController();
    transport.onSend=p=>{if(p.command==='discovery.cancel')transport.reply(p,{cancelled:true});};
    const result=bridge.scanDiscovery(discoveryScopeSchema.parse(fixture.state.scope),fixture.request.scanId,controller.signal);
    controller.abort();await expect(result).rejects.toThrow();
    expect(transport.sent.map(p=>p.command)).toEqual(['discovery.scan','discovery.cancel']);
    expect(transport.sent[1].payload).toEqual({scanId:fixture.request.scanId});bridge.dispose();
  });
  it('a pre-aborted request never starts network work',async()=>{
    const transport=new Transport(),bridge=new DesktopBridge(transport),controller=new AbortController();controller.abort();
    await expect(bridge.scanDiscovery(discoveryScopeSchema.parse(fixture.state.scope),fixture.request.scanId,controller.signal)).rejects.toThrow();
    expect(transport.sent).toHaveLength(0);bridge.dispose();
  });
});
