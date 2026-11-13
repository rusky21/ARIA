import { z } from 'zod';
import { discoveryProtocolSchema, discoveryTargetSchema } from './discoveryContracts';
const uuid=z.string().uuid().refine(v=>v!=='00000000-0000-0000-0000-000000000000'),time=z.string().datetime({offset:true});
export const mdnsScopeSchema=z.object({scopeId:uuid,networkLabel:z.string().min(1).max(160),createdAt:time,expiresAt:time,fixture:z.boolean()}).strict().superRefine((s,c)=>{
  if(Date.parse(s.expiresAt)-Date.parse(s.createdAt)!==300_000)c.addIssue({code:z.ZodIssueCode.custom,message:'Invalid mDNS scope lease'});
});
export const mdnsStateSchema=z.object({scope:mdnsScopeSchema.nullable(),activeBrowseId:uuid.nullable()}).strict();
export const mdnsBrowseRequestSchema=z.object({scopeId:uuid,browseId:uuid}).strict();
export const mdnsAdoptRequestSchema=z.object({scopeId:uuid,browseId:uuid,candidateId:uuid}).strict();
export const mdnsCandidateSchema=z.object({candidateId:uuid,address:discoveryTargetSchema.shape.address,port:z.number().int().min(1).max(65535),protocol:discoveryProtocolSchema,expiresAt:time}).strict();
export const mdnsReportSchema=z.object({scopeId:uuid,browseId:uuid,status:z.enum(['completed','cancelled','scope-changed','limited','unavailable']),startedAt:time,completedAt:time,fixture:z.boolean(),
  candidates:z.array(mdnsCandidateSchema).max(16),receivedDatagrams:z.number().int().min(0).max(65),rejectedDatagrams:z.number().int().min(0).max(65),sentQueries:z.number().int().min(0).max(15),
  physicalIdentityConfirmed:z.literal(false),canStartPrint:z.literal(false)}).strict().superRefine((r,c)=>{
    const bad=()=>c.addIssue({code:z.ZodIssueCode.custom,message:'Inconsistent mDNS result'});const end=Date.parse(r.completedAt);
    if(end<Date.parse(r.startedAt)||r.rejectedDatagrams>r.receivedDatagrams||r.status!=='completed'&&r.candidates.length>0||
      new Set(r.candidates.map(x=>x.candidateId)).size!==r.candidates.length||new Set(r.candidates.map(x=>`${x.address}:${x.port}:${x.protocol}`)).size!==r.candidates.length)bad();
    for(const x of r.candidates){const [a,b]=x.address.split('.').map(Number);const expiry=Date.parse(x.expiresAt);
      if(!(a===10||a===172&&b>=16&&b<=31||a===192&&b===168||r.fixture&&x.address==='127.0.0.1')||expiry<=end||expiry>end+10_000)bad();}
});
export type MdnsScope=z.infer<typeof mdnsScopeSchema>;
export type MdnsReport=z.infer<typeof mdnsReportSchema>;
