import { z } from 'zod';

const text = (maximum = 160) => z.string().min(1).max(maximum).refine(value => value.trim().length > 0 && !/[\p{Cc}\p{Cs}]/u.test(value));
const id = (maximum = 160) => z.string().min(1).max(maximum).regex(/^[a-zA-Z0-9][a-zA-Z0-9_.-]*$/);
const hash = z.string().regex(/^[a-f0-9]{64}$/);
const dimensions = z.tuple([z.number().finite().positive().max(100_000), z.number().finite().positive().max(100_000), z.number().finite().positive().max(100_000)]);
const diameter = z.number().finite().positive().max(10).nullable();
const uuid = z.string().uuid().refine(value => value !== '00000000-0000-0000-0000-000000000000');
export const equipmentTechnologySchema = z.enum(['fff', 'vat-photopolymerization', 'polymer-powder-bed', 'metal-powder-bed', 'binder-jetting', 'directed-energy-deposition', 'material-jetting', 'other', 'unknown']);
export const equipmentPrintIntentSchema = z.object({
  modelId: uuid, modelSha256: hash, unitsConfirmed: z.boolean(), dimensionsMm: dimensions,
  materialId: id(), technology: equipmentTechnologySchema, requiredNozzleDiameterMm: diameter,
}).strict();
export const printerObservationSchema = z.object({
  instanceId: uuid, configurationRevision: z.number().int().min(1).max(2147483647), modelKey: id().nullable(),
  technology: equipmentTechnologySchema, identityState: z.enum(['unverified', 'reported', 'confirmed']),
  observedAt: z.string().datetime({ offset: true }), firmwareVersion: text(100).nullable(), configurationFingerprint: hash.nullable(),
  envelope: z.object({ shape: z.enum(['rectangular', 'cylindrical', 'other']), sizeMm: dimensions, exclusionsChecked: z.boolean() }).strict().nullable(),
  allowedMaterialIds: z.array(id()).max(256).refine(values => new Set(values).size === values.length).nullable(),
  loadedMaterialId: id().nullable(), nozzleDiameterMm: diameter, ready: z.boolean().nullable(),
}).strict();
export const preparationRouteSchema = z.object({
  routeId: id(), printerModelKey: id(), technology: equipmentTechnologySchema,
  configurationFingerprint: hash, materialId: id(), qualification: z.enum(['metadata-only', 'reviewed', 'bench-tested']),
  profileSha256: hash, engineId: id(100), engineVersion: text(100),
}).strict();
export const equipmentCompatibilityReportSchema = z.object({
  schemaVersion: z.literal(1), scope: z.literal('preflight-current-orientation'),
  decision: z.enum(['compatible', 'incompatible', 'insufficient-data', 'unsupported']),
  modelId: uuid, modelSha256: hash, instanceId: uuid, configurationRevision: z.number().int().min(1).max(2147483647),
  configurationFingerprint: hash.nullable(), routeId: id().nullable(), profileSha256: hash.nullable(),
  engineId: id(100).nullable(), engineVersion: text(100).nullable(), evaluatedAt: z.string().datetime({ offset: true }),
  canStartPrint: z.literal(false), reasons: z.array(z.object({
    code: z.string().regex(/^[A-Z_]{1,80}$/), classification: z.enum(['incompatible', 'insufficient-data', 'unsupported', 'information']), message: text(300),
  }).strict()).min(1).max(24),
}).strict().superRefine((report, context) => {
  const expected = (['incompatible', 'insufficient-data', 'unsupported'] as const).find(value => report.reasons.some(reason => reason.classification === value)) ?? 'compatible';
  if (report.decision !== expected) context.addIssue({ code: z.ZodIssueCode.custom, message: 'Decision disagrees with reasons' });
  if (report.decision === 'compatible' && (!report.configurationFingerprint || !report.routeId || !report.profileSha256 || !report.engineId || !report.engineVersion))
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Compatible preflight requires bound route and configuration' });
});
export type EquipmentPrintIntent = z.infer<typeof equipmentPrintIntentSchema>;
export type PrinterObservation = z.infer<typeof printerObservationSchema>;
export type PreparationRoute = z.infer<typeof preparationRouteSchema>;
export type EquipmentCompatibilityReport = z.infer<typeof equipmentCompatibilityReportSchema>;
