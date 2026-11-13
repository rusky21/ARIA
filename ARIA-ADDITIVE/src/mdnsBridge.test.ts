import { describe,expect,it } from 'vitest';
import fixture from '../contracts/fixtures/mdns.json';
import { DesktopBridge } from './desktopBridge';import type { NativeTransport } from './desktopBridge';
import { mdnsReportSchema,mdnsScopeSchema } from './mdnsContracts';
type Packet={requestId:string;command:string;payload:unknown};
class Transport implements NativeTransport{
  listeners=new Set<(e:MessageEvent<unknown>)=>void>();sent:Packet[]=[];onSend?:(p:Packet)=>void;
  postMessage(value:unknown){const p=value as Packet;this.sent.push(p);this.onSend?.(p);}
  addEventListener(_:'message',f:(e:MessageEvent<unknown>)=>void){this.listeners.add(f);}removeEventListener(_:'message',f:(e:MessageEvent<unknown>)=>void){this.listeners.delete(f);}
  reply(p:Packet,payload:unknown){for(const f of this.listeners)f({data:{version:1,requestId:p.requestId,kind:'result',payload,error:null}} as MessageEvent<unknown>);}
}
const scope=()=>mdnsScopeSchema.parse(fixture.state.scope),signal=()=>new AbortController().signal;
describe('mDNS host bridge',()=>{
  it('opens native network selection without renderer endpoints',async()=>{
    const t=new Transport(),b=new DesktopBridge(t);t.onSend=p=>t.reply(p,fixture.state.scope);await b.configureMdns(signal());
    expect(t.sent[0]).toMatchObject({command:'mdns.configure',payload:{}});b.dispose();
  });
  it('sends only scope and browse IDs',async()=>{
    const t=new Transport(),b=new DesktopBridge(t);t.onSend=p=>t.reply(p,fixture.report);
    const r=await b.browseMdns(scope(),fixture.request.browseId,signal());expect(r.canStartPrint).toBe(false);expect(t.sent[0]).toMatchObject({command:'mdns.browse',payload:fixture.request});b.dispose();
  });
  it.each(['scope','browse','fixture','start','expiry'] as const)('rejects a foreign %s binding',async kind=>{
    const t=new Transport(),b=new DesktopBridge(t),r=structuredClone(fixture.report);
    if(kind==='scope')r.scopeId=crypto.randomUUID();if(kind==='browse')r.browseId=crypto.randomUUID();if(kind==='fixture')r.fixture=true;
    if(kind==='start')r.startedAt='2000-01-01T00:00:00Z';if(kind==='expiry')r.completedAt=fixture.state.scope.expiresAt;
    t.onSend=p=>t.reply(p,r);await expect(b.browseMdns(scope(),fixture.request.browseId,signal())).rejects.toThrow();b.dispose();
  });
  it('adopts only a known candidate ID and independently binds the HTTP scope',async()=>{
    const t=new Transport(),b=new DesktopBridge(t),r=mdnsReportSchema.parse(fixture.report),c=r.candidates[0];
    const target={...fixture.state.scope,targets:[{targetId:crypto.randomUUID(),address:c.address,port:c.port,useTls:false,protocol:c.protocol}]};
    t.onSend=p=>t.reply(p,target);expect((await b.adoptMdns(scope(),r,c.candidateId,signal())).targets[0].port).toBe(5000);
    expect(t.sent[0]).toMatchObject({command:'mdns.adopt',payload:fixture.adopt});
    target.targets[0].address='192.168.50.200';await expect(b.adoptMdns(scope(),r,c.candidateId,signal())).rejects.toThrow('соответствует');b.dispose();
  });
  it('does not dispatch unknown candidate IDs',async()=>{
    const t=new Transport(),b=new DesktopBridge(t);await expect(b.adoptMdns(scope(),mdnsReportSchema.parse(fixture.report),crypto.randomUUID(),signal())).rejects.toThrow();expect(t.sent).toHaveLength(0);b.dispose();
  });
  it('sends separate native cancellation when renderer stops waiting',async()=>{
    const t=new Transport(),b=new DesktopBridge(t),controller=new AbortController();t.onSend=p=>{if(p.command==='mdns.cancel')t.reply(p,{cancelled:true});};
    const result=b.browseMdns(scope(),fixture.request.browseId,controller.signal);controller.abort();await expect(result).rejects.toThrow();expect(t.sent.map(p=>p.command)).toEqual(['mdns.browse','mdns.cancel']);b.dispose();
  });
  it('pre-cancellation has no network command',async()=>{
    const t=new Transport(),b=new DesktopBridge(t),controller=new AbortController();controller.abort();await expect(b.browseMdns(scope(),fixture.request.browseId,controller.signal)).rejects.toThrow();expect(t.sent).toHaveLength(0);b.dispose();
  });
});
