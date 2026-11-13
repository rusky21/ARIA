import { z } from 'zod';

const uuid = z.string().uuid().refine(v => v !== '00000000-0000-0000-0000-000000000000');
const time = z.string().datetime({ offset: true });
const identifier = z.string().min(1).max(100).regex(/^[A-Za-z0-9][A-Za-z0-9_.-]*$/).refine(v=>!/[\s]/.test(v));
export const equipmentFactKeys = ['model-key','technology','firmware-version','nozzle-diameter-mm','loaded-material-id','controller-software-version','configured-nozzle-diameter-mm','active-extruder'] as const;
const valueSchema = z.object({ text:z.string().min(1).max(100).nullable(), number:z.number().finite().positive().max(10).nullable() }).strict()
  .refine(v => (v.text === null) !== (v.number === null));
const evidenceSchema = z.object({ sourceId:identifier, kind:z.enum(['catalog','device-report','operator-confirmation','verified-adapter']),
  value:valueSchema, observedAt:time, expiresAt:time, isCurrent:z.boolean() }).strict().refine(e => Date.parse(e.expiresAt)-Date.parse(e.observedAt) === 120_000);
const factSchema = z.object({ key:z.enum(equipmentFactKeys), state:z.enum(['unknown','reference','reported','confirmed','conflict','stale']),
  value:valueSchema.nullable(), evidence:z.array(evidenceSchema).max(8) }).strict();
const technologies = new Set(['fff','vat-photopolymerization','polymer-powder-bed','metal-powder-bed','binder-jetting','directed-energy-deposition','material-jetting','other']);
const equal = (a:z.infer<typeof valueSchema>|null,b:z.infer<typeof valueSchema>|null) => a?.text===b?.text && a?.number===b?.number;
export const equipmentPassportRequestSchema = z.object({ scopeId:uuid,targetId:uuid }).strict();
export const equipmentReviewRequestSchema = equipmentPassportRequestSchema.extend({expectedGeneration:z.number().int().min(1).max(Number.MAX_SAFE_INTEGER)}).strict();
export const equipmentPassportSchema = z.object({ schemaVersion:z.literal(2), targetId:uuid, generation:z.number().int().min(1).max(Number.MAX_SAFE_INTEGER),
  evaluatedAt:time, facts:z.array(factSchema).length(8), physicalIdentityConfirmed:z.literal(false),canStartPrint:z.literal(false) }).strict().superRefine((passport,ctx)=>{
  const reject=()=>ctx.addIssue({code:z.ZodIssueCode.custom,message:'Invalid equipment fact provenance'});
  const now=Date.parse(passport.evaluatedAt);
  const sourceKinds=new Map<string,string>();
  for (let i=0;i<passport.facts.length;i++) {
    const fact=passport.facts[i];
    if(fact.key!==equipmentFactKeys[i] || new Set(fact.evidence.map(e=>e.sourceId)).size!==fact.evidence.length) reject();
    for(const e of fact.evidence){if(sourceKinds.has(e.sourceId)&&sourceKinds.get(e.sourceId)!==e.kind)reject();sourceKinds.set(e.sourceId,e.kind);}
    for (const value of [...fact.evidence.map(e=>e.value),...(fact.value?[fact.value]:[])]) {
      if(fact.key==='nozzle-diameter-mm'||fact.key==='configured-nozzle-diameter-mm') { if(value.text!==null||value.number===null)reject(); }
      else if(value.number!==null||value.text===null)reject();
      else if(fact.key==='firmware-version'||fact.key==='controller-software-version') { if(/[^A-Za-z0-9._+ -]/.test(value.text)||!value.text.trim())reject(); }
      else if(fact.key==='technology') { if(!technologies.has(value.text))reject(); }
      else if(fact.key==='active-extruder'){if(!/^extruder([1-9][0-9]{0,2})?$/.test(value.text)||!identifier.safeParse(value.text).success)reject();}
      else if(!identifier.safeParse(value.text).success)reject();
    }
    const current=fact.evidence.filter(e=>e.isCurrent);
    if(current.some(e=>Date.parse(e.observedAt)>now||Date.parse(e.expiresAt)<=now))reject();
    const values=current.map(e=>e.value).filter((v,index,all)=>all.findIndex(other=>equal(v,other))===index);
    const expected=current.length===0?(fact.evidence.length===0?'unknown':'stale'):values.length>1?'conflict':
      current.some(e=>e.kind==='operator-confirmation'||e.kind==='verified-adapter')?'confirmed':current.some(e=>e.kind==='device-report')?'reported':'reference';
    if(fact.state!==expected||!equal(fact.value,values.length===1?values[0]:null))reject();
  }
  if(sourceKinds.size>8)reject();
});
export type EquipmentPassport = z.infer<typeof equipmentPassportSchema>;
export type EquipmentFact = EquipmentPassport['facts'][number];
// Presentation only. The host re-evaluates monotonic freshness; this never grants print authority.
export function visibleEquipmentFact(fact:EquipmentFact,now:number):Pick<EquipmentFact,'state'|'value'> {
  return fact.evidence.some(e=>e.isCurrent&&(now<Date.parse(e.observedAt)||now>=Date.parse(e.expiresAt))) ? {state:'stale',value:null} : fact;
}
export function nozzleConfigurationComparison(passport:EquipmentPassport,now:number):'different'|'same'|'unknown'{
  const values=['nozzle-diameter-mm','configured-nozzle-diameter-mm'].map(key=>{const fact=passport.facts.find(f=>f.key===key);if(!fact)return null;
    const shown=visibleEquipmentFact(fact,now);return shown.state==='confirmed'||shown.state==='reported'?shown.value?.number??null:null;});
  return values.some(v=>v===null)?'unknown':values[0]===values[1]?'same':'different';
}
