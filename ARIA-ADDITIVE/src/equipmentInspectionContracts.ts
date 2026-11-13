import {z} from 'zod';
import {equipmentPassportSchema,equipmentReviewRequestSchema} from './equipmentPassportContracts';
const uuid=z.string().uuid().refine(v=>v!=='00000000-0000-0000-0000-000000000000');
const time=z.string().datetime({offset:true});
export const equipmentInspectRequestSchema=equipmentReviewRequestSchema.extend({inspectionId:uuid}).strict();
export const equipmentInspectCancelSchema=z.object({inspectionId:uuid}).strict();
export const equipmentInspectReportSchema=z.object({scopeId:uuid,targetId:uuid,inspectionId:uuid,
  status:z.enum(['completed','declined','cancelled','scope-changed','authentication-required','not-recognized','response-rejected','unavailable','timed-out']),
  startedAt:time,completedAt:time,passport:equipmentPassportSchema.nullable(),physicalIdentityConfirmed:z.literal(false),canStartPrint:z.literal(false),
}).strict().superRefine((r,ctx)=>{
  if(Date.parse(r.completedAt)<Date.parse(r.startedAt)||(r.status==='scope-changed')!==(r.passport===null)||
    r.passport&&(r.passport.targetId!==r.targetId||Date.parse(r.passport.evaluatedAt)<Date.parse(r.startedAt)||Date.parse(r.passport.evaluatedAt)>Date.parse(r.completedAt)))
    ctx.addIssue({code:z.ZodIssueCode.custom,message:'Invalid inspection report'});
});
export type EquipmentInspectionReport=z.infer<typeof equipmentInspectReportSchema>;
