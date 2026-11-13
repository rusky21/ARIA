import { z } from 'zod';

const uuid = z.string().uuid().refine(value => value !== '00000000-0000-0000-0000-000000000000');
const hash = z.string().regex(/^[a-f0-9]{64}$/);
const dimension = z.number().finite().positive().max(100_000);
const translation = z.number().finite().min(0).max(100_000);
const rotation = z.array(z.number().int().min(-1).max(1)).length(9).superRefine((m, context) => {
  for (let row = 0; row < 3; row++) for (let other = 0; other < 3; other++) {
    let dot = 0;
    for (let column = 0; column < 3; column++) dot += m[row * 3 + column] * m[other * 3 + column];
    if (dot !== (row === other ? 1 : 0)) context.addIssue({ code: z.ZodIssueCode.custom, message: 'Invalid axis rotation' });
  }
  const determinant = m[0]*(m[4]*m[8]-m[5]*m[7])-m[1]*(m[3]*m[8]-m[5]*m[6])+m[2]*(m[3]*m[7]-m[4]*m[6]);
  if (determinant !== 1) context.addIssue({ code: z.ZodIssueCode.custom, message: 'Mirrored rotation is forbidden' });
});
export const axisPlacementCandidateSchema = z.object({
  orientationId: z.string().regex(/^axis-(?:[01][0-9]|2[0-3])$/), rotationRowMajor: rotation,
  dimensionsMm: z.tuple([dimension, dimension, dimension]),
  translationMm: z.tuple([translation, translation, translation]),
}).strict();
export const axisPlacementReportSchema = z.object({
  schemaVersion: z.literal(1), scope: z.literal('axis-aligned-24-normalized-bounds'),
  modelId: uuid, modelSha256: hash, instanceId: uuid, configurationRevision: z.number().int().min(1).max(2147483647),
  observationGeneration: z.number().int().min(1).max(Number.MAX_SAFE_INTEGER), configurationFingerprint: hash.nullable(),
  evaluatedAt: z.string().datetime({ offset: true }), clearanceMm: z.number().finite().min(0).max(20),
  decision: z.enum(['candidate-found', 'no-axis-aligned-fit', 'insufficient-data', 'unsupported']),
  reasons: z.array(z.enum(['UNITS_UNCONFIRMED', 'OBSERVATION_STALE', 'CONFIGURATION_UNCONFIRMED', 'BUILD_ENVELOPE_UNKNOWN',
    'BUILD_EXCLUSIONS_UNKNOWN', 'MODEL_BOUNDS_UNSUPPORTED', 'BUILD_ENVELOPE_UNSUPPORTED', 'NO_AXIS_ALIGNED_FIT',
    'AXIS_ALIGNED_CANDIDATE_FOUND', 'PROCESS_AND_COLLISIONS_NOT_QUALIFIED'])).min(1).max(8),
  examinedOrientations: z.union([z.literal(0), z.literal(24)]), candidates: z.array(axisPlacementCandidateSchema).max(24),
  canStartPrint: z.literal(false),
}).strict().superRefine((report, context) => {
  const issue = () => context.addIssue({ code: z.ZodIssueCode.custom, message: 'Inconsistent placement result' });
  const evaluated = report.decision === 'candidate-found' || report.decision === 'no-axis-aligned-fit';
  if (evaluated && (report.examinedOrientations !== 24 || !report.configurationFingerprint || !report.reasons.includes('PROCESS_AND_COLLISIONS_NOT_QUALIFIED'))) issue();
  if (!evaluated && (report.examinedOrientations !== 0 || report.candidates.length !== 0)) issue();
  if ((report.decision === 'candidate-found') !== (report.candidates.length > 0)) issue();
  if (report.decision === 'candidate-found' && !report.reasons.includes('AXIS_ALIGNED_CANDIDATE_FOUND')) issue();
  if (report.decision === 'no-axis-aligned-fit' && !report.reasons.includes('NO_AXIS_ALIGNED_FIT')) issue();
  if (new Set(report.candidates.map(candidate => candidate.orientationId)).size !== report.candidates.length ||
      new Set(report.candidates.map(candidate => candidate.rotationRowMajor.join(','))).size !== report.candidates.length) issue();
});
export type AxisPlacementReport = z.infer<typeof axisPlacementReportSchema>;
export type AxisPlacementCandidate = z.infer<typeof axisPlacementCandidateSchema>;

export const modelPlacementRequestSchema = z.object({
  modelId: uuid, revision: z.number().int().min(1).max(2147483646), printerId: z.string().regex(/^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,159}$/),
  unitsConfirmed: z.literal(true), clearanceMm: z.number().finite().min(0).max(20),
}).strict();
export const modelPlacementAnalysisSchema = z.object({
  analysisId: uuid, modelId: uuid, modelSha256: hash, revision: z.number().int().min(1).max(2147483646),
  printerId: z.string().min(1).max(160), catalogVersion: z.string().min(1).max(100), simulated: z.literal(true),
  scope: z.literal('educational-profile-bounds'), buildVolumeMm: z.tuple([dimension, dimension, dimension]),
  clearanceMm: z.number().finite().min(0).max(20), decision: z.enum(['candidate-found', 'no-axis-aligned-fit', 'insufficient-data']),
  examinedOrientations: z.union([z.literal(0), z.literal(24)]), candidates: z.array(axisPlacementCandidateSchema).max(24), canStartPrint: z.literal(false),
}).strict().superRefine((value, context) => {
  const issue = () => context.addIssue({ code: z.ZodIssueCode.custom, message: 'Inconsistent educational placement' });
  if ((value.decision === 'candidate-found') !== (value.candidates.length > 0)) issue();
  if (value.examinedOrientations !== (value.decision === 'insufficient-data' ? 0 : 24)) issue();
  if (new Set(value.candidates.map(c => c.orientationId)).size !== value.candidates.length ||
      new Set(value.candidates.map(c => c.rotationRowMajor.join(','))).size !== value.candidates.length) issue();
  if (value.candidates.some(c => c.dimensionsMm.some((size, axis) => size + 2 * value.clearanceMm > value.buildVolumeMm[axis]))) issue();
});
export type ModelPlacementAnalysis = z.infer<typeof modelPlacementAnalysisSchema>;
export type ModelPlacementRequest = z.infer<typeof modelPlacementRequestSchema>;
