import { describe, expect, it } from 'vitest';
import fixture from '../contracts/fixtures/discovery.json';
import { discoveryStateSchema, discoveryScopeSchema, discoveryReportSchema, discoveryScanRequestSchema } from './discoveryContracts';

describe('C# / TypeScript discovery boundary',()=>{
  it('accepts native C# fixtures for six service outcomes without physical identity',()=>{
    expect(discoveryStateSchema.parse(fixture.state).scope?.targets).toHaveLength(6);
    expect(discoveryScanRequestSchema.parse(fixture.request).scopeId).toBe(fixture.state.scope.scopeId);
    const r=discoveryReportSchema.parse(fixture.report);expect(r.physicalIdentityConfirmed).toBe(false);expect(r.canStartPrint).toBe(false);
    expect(r.results.map(p=>p.status)).toEqual(['service-detected','authentication-required','not-recognized','response-rejected','unavailable','timed-out']);
  });
  it.each([{physicalIdentityConfirmed:true},{canStartPrint:true},{printerModel:'Guess'},{credentials:'secret'},{results:[]},
    {status:'cancelled'},{completedAt:'2000-01-01T00:00:00Z'}])('rejects misleading or inconsistent report %j',change=>{
    expect(discoveryReportSchema.safeParse({...fixture.report,...change}).success).toBe(false);
  });
  it.each(['8.8.8.8','127.0.0.1','192.168.050.1','http://192.168.50.1','192.168.50.1:80','::1','192.168.50.999'])('rejects a nonlocal or noncanonical address %s',address=>{
    const scope=structuredClone(fixture.state.scope);scope.targets[0].address=address;expect(discoveryScopeSchema.safeParse(scope).success).toBe(false);
  });
  it('allows loopback only for explicitly marked host fixtures',()=>{
    const scope=structuredClone(fixture.state.scope);scope.targets[0].address='127.0.0.1';scope.fixture=true;
    expect(discoveryScopeSchema.parse(scope).fixture).toBe(true);
  });
  it('rejects duplicate target IDs, duplicate endpoints and changed lease duration',()=>{
    const s=fixture.state.scope;
    for(const targets of [[s.targets[0],s.targets[0]],[s.targets[0],{...s.targets[0],targetId:crypto.randomUUID()}]])
      expect(discoveryScopeSchema.safeParse({...s,targets}).success).toBe(false);
    expect(discoveryScopeSchema.safeParse({...s,expiresAt:s.createdAt}).success).toBe(false);
  });
  it('does not attach a version to unrecognized or auth-only responses',()=>{
    const r=structuredClone(fixture.report);r.results[1].serviceVersion='1.10.0';expect(discoveryReportSchema.safeParse(r).success).toBe(false);
    r.results[1].serviceVersion=null;r.results[0].serviceVersion=null;expect(discoveryReportSchema.safeParse(r).success).toBe(false);
  });
  it('rejects response timestamps outside the scan interval and untrusted raw fields',()=>{
    const r=structuredClone(fixture.report);r.results[0].observedAt=new Date(Date.parse(r.completedAt)+60_000).toISOString();
    expect(discoveryReportSchema.safeParse(r).success).toBe(false);
    expect(discoveryReportSchema.safeParse({...fixture.report,results:[{...fixture.report.results[0],rawBody:'private'}]}).success).toBe(false);
  });
  it('rejects renderer endpoints, flags and paths in an ID-only request',()=>{
    for(const extra of [{url:'http://private'},{targets:[]},{fixtures:true},{headers:{}},{path:'/api/version'}])
      expect(discoveryScanRequestSchema.safeParse({...fixture.request,...extra}).success).toBe(false);
  });
});
