import { z } from 'zod';

const uuid = z.string().uuid().refine(v => v !== '00000000-0000-0000-0000-000000000000');
const time = z.string().datetime({ offset: true });
export const discoveryProtocolSchema = z.enum(['octoprint','moonraker']);
const address = z.string().max(15).refine(v => /^(?:0|[1-9]\d{0,2})(?:\.(?:0|[1-9]\d{0,2})){3}$/.test(v) && v.split('.').every(x => +x <= 255));
export const discoveryTargetSchema = z.object({targetId:uuid,address,port:z.number().int().min(1).max(65535),useTls:z.boolean(),protocol:discoveryProtocolSchema}).strict();
export const discoveryScopeSchema = z.object({scopeId:uuid,networkLabel:z.string().min(1).max(160),createdAt:time,expiresAt:time,fixture:z.boolean(),
  targets:z.array(discoveryTargetSchema).min(1).max(8)}).strict().superRefine((scope,ctx) => {
  const bad = () => ctx.addIssue({code:z.ZodIssueCode.custom,message:'Invalid discovery scope'});
  if (Date.parse(scope.expiresAt)-Date.parse(scope.createdAt) !== 300_000 || new Set(scope.targets.map(t=>t.targetId)).size !== scope.targets.length ||
      new Set(scope.targets.map(t=>`${t.address}:${t.port}:${t.useTls}:${t.protocol}`)).size !== scope.targets.length) bad();
  for (const t of scope.targets) {
    const [a,b] = t.address.split('.').map(Number);
    if (!(a===10 || a===172 && b>=16 && b<=31 || a===192 && b===168 || scope.fixture && t.address==='127.0.0.1')) bad();
  }
});
export const discoveryStateSchema = z.object({scope:discoveryScopeSchema.nullable(),activeScanId:uuid.nullable()}).strict();
export const discoveryChangedNoticeSchema = z.object({version:z.literal(1),kind:z.literal('discovery.changed')}).strict();
export const discoveryScanRequestSchema = z.object({scopeId:uuid,scanId:uuid}).strict();
export const discoveryProbeSchema = z.object({targetId:uuid,protocol:discoveryProtocolSchema,
  status:z.enum(['service-detected','authentication-required','not-recognized','response-rejected','unavailable','timed-out']),
  serviceVersion:z.string().min(1).max(100).regex(/^[A-Za-z0-9._+ -]+$/).nullable(),observedAt:time}).strict().superRefine((probe,ctx)=>{
  if ((probe.status==='service-detected') !== (probe.serviceVersion !== null) || probe.serviceVersion?.trim()==='')
    ctx.addIssue({code:z.ZodIssueCode.custom,message:'Invalid service version state'});
});
export const discoveryReportSchema = z.object({scopeId:uuid,scanId:uuid,status:z.enum(['completed','cancelled','scope-changed','timed-out']),
  startedAt:time,completedAt:time,fixture:z.boolean(),results:z.array(discoveryProbeSchema).max(8),physicalIdentityConfirmed:z.literal(false),canStartPrint:z.literal(false)
}).strict().superRefine((report,ctx)=>{
  const start=Date.parse(report.startedAt),end=Date.parse(report.completedAt);
  if (end<start || report.status==='completed' && report.results.length===0 || report.status!=='completed' && report.results.length!==0 || new Set(report.results.map(p=>p.targetId)).size!==report.results.length ||
    report.results.some(p=>Date.parse(p.observedAt)<start || Date.parse(p.observedAt)>end)) ctx.addIssue({code:z.ZodIssueCode.custom,message:'Invalid discovery report'});
});
export type DiscoveryScope = z.infer<typeof discoveryScopeSchema>;
export type DiscoveryState = z.infer<typeof discoveryStateSchema>;
export type DiscoveryReport = z.infer<typeof discoveryReportSchema>;
