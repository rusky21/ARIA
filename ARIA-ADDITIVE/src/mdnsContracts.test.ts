import { describe,expect,it } from 'vitest';
import fixture from '../contracts/fixtures/mdns.json';
import { mdnsStateSchema,mdnsReportSchema,mdnsBrowseRequestSchema,mdnsAdoptRequestSchema } from './mdnsContracts';

describe('C# / TypeScript mDNS boundary',()=>{
  it('accepts native fixtures without upgrading announcements to physical identity',()=>{
    expect(mdnsStateSchema.parse(fixture.state).scope?.scopeId).toBe(fixture.request.scopeId);
    const r=mdnsReportSchema.parse(fixture.report);expect(r.candidates).toHaveLength(2);expect(r.canStartPrint).toBe(false);expect(r.physicalIdentityConfirmed).toBe(false);
    expect(mdnsAdoptRequestSchema.parse(fixture.adopt).candidateId).toBe(r.candidates[0].candidateId);
  });
  it.each([{canStartPrint:true},{physicalIdentityConfirmed:true},{hostname:'private.local'},{txt:{p:'secret'}},{status:'cancelled'},
    {rejectedDatagrams:5},{receivedDatagrams:66},{sentQueries:16},{completedAt:'2000-01-01T00:00:00Z'}])('rejects inconsistent or unsafe report %j',change=>{
      expect(mdnsReportSchema.safeParse({...fixture.report,...change}).success).toBe(false);
  });
  it.each(['8.8.8.8','127.0.0.1','192.168.050.20','private.local','192.168.50.999'])('rejects unapproved address form %s',address=>{
    const r=structuredClone(fixture.report);r.candidates[0].address=address;expect(mdnsReportSchema.safeParse(r).success).toBe(false);
  });
  it('caps the announcement lifetime and rejects duplicate endpoints or IDs',()=>{
    const r=structuredClone(fixture.report);r.candidates[0].expiresAt=new Date(Date.parse(r.completedAt)+10_001).toISOString();expect(mdnsReportSchema.safeParse(r).success).toBe(false);
    r.candidates[0].expiresAt=r.completedAt;expect(mdnsReportSchema.safeParse(r).success).toBe(false);
    const c=fixture.report.candidates[0];for(const other of [c,{...c,candidateId:crypto.randomUUID()}])expect(mdnsReportSchema.safeParse({...fixture.report,candidates:[c,other]}).success).toBe(false);
  });
  it('allows no candidates for a bounded search without declaring printer absence',()=>{
    expect(mdnsReportSchema.parse({...fixture.report,candidates:[]}).status).toBe('completed');
    expect(mdnsReportSchema.parse({...fixture.report,status:'limited',candidates:[]}).canStartPrint).toBe(false);
  });
  it('allows only IDs in browse and adoption requests',()=>{
    for(const extra of [{address:'192.168.50.20'},{port:5000},{url:'http://private/'},{credentials:'secret'},{fixture:true}]){
      expect(mdnsBrowseRequestSchema.safeParse({...fixture.request,...extra}).success).toBe(false);expect(mdnsAdoptRequestSchema.safeParse({...fixture.adopt,...extra}).success).toBe(false);
    }
  });
});
