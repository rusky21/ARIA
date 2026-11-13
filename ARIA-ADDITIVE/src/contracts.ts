import { z } from 'zod';
import { sliceArtifactSchema } from './productionContracts';

export const toolNameSchema = z.enum(['analyze_geometry', 'resolve_material', 'slice_engine']);
const catalogIdSchema = z.string().regex(/^[a-z0-9][a-z0-9-]{0,79}$/);
const sha256Schema = z.string().regex(/^[a-f0-9]{64}$/);
const volumeSchema = z.tuple([z.number().finite().positive().max(20000), z.number().finite().positive().max(20000), z.number().finite().positive().max(20000)]);
export const materialIdSchema = catalogIdSchema;
export const printerIdSchema = catalogIdSchema;
export const catalogSnapshotSchema = z.object({
  schemaVersion: z.literal(1), catalogId: catalogIdSchema, version: z.string().min(1).max(80), simulated: z.literal(true),
  printers: z.array(z.object({ id: printerIdSchema, name: z.string().min(1).max(180), buildVolumeMm: volumeSchema,
    materialIds: z.array(materialIdSchema).min(1).max(32), simulated: z.literal(true) }).strict()).min(1).max(32),
  materials: z.array(z.object({ id: materialIdSchema, name: z.string().min(1).max(180),
    minimumNozzleTemperatureC: z.number().int().min(0).max(350), maximumNozzleTemperatureC: z.number().int().min(0).max(350),
    minimumBedTemperatureC: z.number().int().min(0).max(150), maximumBedTemperatureC: z.number().int().min(0).max(150), simulated: z.literal(true) }).strict()).min(1).max(32),
  profiles: z.array(z.object({ id: catalogIdSchema, version: z.string().min(1).max(80), sha256: sha256Schema,
    printerId: printerIdSchema, materialId: materialIdSchema, simulated: z.literal(true), source: z.string().min(1).max(500) }).strict()).min(1).max(128),
}).strict().superRefine((catalog, context) => {
  const duplicate = (values: string[]) => new Set(values).size !== values.length;
  if (duplicate(catalog.printers.map(value => value.id)) || duplicate(catalog.materials.map(value => value.id)) ||
      duplicate(catalog.profiles.map(value => value.id)) || duplicate(catalog.profiles.map(value => `${value.printerId}/${value.materialId}`))) {
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Дублирующиеся записи каталога.' });
  }
  for (const material of catalog.materials) if (material.minimumNozzleTemperatureC > material.maximumNozzleTemperatureC || material.minimumBedTemperatureC > material.maximumBedTemperatureC) {
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Недопустимый диапазон материала.' });
  }
  const materialIds = new Set(catalog.materials.map(value => value.id));
  for (const printer of catalog.printers) if (duplicate(printer.materialIds) || printer.materialIds.some(id => !materialIds.has(id))) {
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Неизвестный или повторный материал оборудования.' });
  }
  for (const profile of catalog.profiles) {
    const printer = catalog.printers.find(value => value.id === profile.printerId);
    if (!printer || !materialIds.has(profile.materialId) || !printer.materialIds.includes(profile.materialId)) {
      context.addIssue({ code: z.ZodIssueCode.custom, message: 'Профиль ссылается на несовместимое оборудование или материал.' });
    }
  }
  for (const printer of catalog.printers) if (printer.materialIds.some(materialId => !catalog.profiles.some(profile => profile.printerId === printer.id && profile.materialId === materialId))) {
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Для сочетания оборудования и материала отсутствует профиль.' });
  }
});
export const profileResolutionSchema = z.object({
  modelId: z.string().uuid(), modelSha256: sha256Schema, profileId: catalogIdSchema, profileVersion: z.string().min(1).max(80),
  profileSha256: sha256Schema, catalogVersion: z.string().min(1).max(80), printerId: printerIdSchema, materialId: materialIdSchema,
  simulated: z.literal(true), source: z.string().min(1).max(500), unitsConfirmed: z.literal(true), buildVolumeMm: volumeSchema,
  layerHeightMm: z.number().finite().positive().max(1), infillPercent: z.number().finite().min(0).max(100),
  nozzleTemperatureC: z.number().int().min(0).max(350), bedTemperatureC: z.number().int().min(0).max(150),
  warnings: z.array(z.string().max(500)).max(12),
}).strict();
export const geometryReportSchema = z.object({
  modelId: z.string().uuid(),
  sha256: z.string().regex(/^[a-f0-9]{64}$/),
  triangleCount: z.number().int().min(1).max(100000),
  dimensionsMm: z.tuple([z.number().finite().min(0).max(20000), z.number().finite().min(0).max(20000), z.number().finite().min(0).max(20000)]),
  watertight: z.literal(false).nullable(),
  hasSelfIntersections: z.null(),
  warnings: z.array(z.string().max(500)).max(12),
  format: z.enum(['binary', 'ascii']),
  units: z.literal('assumed-mm'),
  topology: z.object({
    boundaryEdgeCount: z.number().int().min(0).max(300000),
    nonManifoldEdgeCount: z.number().int().min(0).max(300000),
    inconsistentWindingEdgeCount: z.number().int().min(0).max(300000),
    closedEdgeManifold: z.boolean(),
  }).strict(),
}).strict().superRefine((report, context) => {
  const topology = report.topology;
  const closed = topology.boundaryEdgeCount === 0 && topology.nonManifoldEdgeCount === 0;
  if (topology.closedEdgeManifold !== closed || report.watertight !== (closed ? null : false)) {
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Противоречивый результат проверки рёбер.' });
  }
  if (topology.boundaryEdgeCount + topology.nonManifoldEdgeCount + topology.inconsistentWindingEdgeCount > report.triangleCount * 3) {
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Число рёбер превышает ограничения геометрии.' });
  }
});
export const runRequestSchema = z.object({
  runId: z.string().uuid(),
  modelId: z.string().uuid(),
  revision: z.number().int().positive(),
  requirements: z.string().trim().min(1).max(4000),
  materialId: materialIdSchema,
  printerId: printerIdSchema,
  unitsConfirmed: z.boolean(),
}).strict();

export const runResultSchema = z.object({
  artifactId: z.string().uuid(),
  modelId: z.string().uuid(),
  revision: z.number().int().positive(),
  materialId: materialIdSchema,
  printerId: printerIdSchema,
  simulated: z.literal(true),
  layerHeightMm: z.number().positive().max(1),
  infillPercent: z.number().min(0).max(100),
  nozzleTemperatureC: z.number().int().min(0).max(350),
  bedTemperatureC: z.number().int().min(0).max(150),
  explanation: z.string().min(1).max(4000),
  profileId: catalogIdSchema,
  profileSha256: sha256Schema,
}).strict();

export const referenceSliceResultSchema = z.object({
  artifact: sliceArtifactSchema,
  revision: z.number().int().positive().max(2147483647), printerId: printerIdSchema, materialId: materialIdSchema,
  profileId: catalogIdSchema, layerHeightMm: z.number().finite().positive().max(1),
  infillPercent: z.number().finite().min(0).max(100), nozzleTemperatureC: z.number().int().min(0).max(350),
  bedTemperatureC: z.number().int().min(0).max(150), explanation: z.string().min(1).max(4000),
  elapsedMilliseconds: z.number().finite().min(0).max(120000),
}).strict();
export const referenceStatusSchema = z.object({ available: z.boolean(), message: z.string().max(1000), catalog: catalogSnapshotSchema, modelSha256: sha256Schema }).strict();

const envelope = {
  schemaVersion: z.literal(1),
  eventId: z.string().uuid(),
  runId: z.string().uuid(),
  sequence: z.number().int().positive(),
  timestamp: z.string().datetime({ offset: true }),
  revision: z.number().int().positive(),
};
const toolIdentity = z.object({ toolCallId: z.string().uuid(), toolName: toolNameSchema }).strict();
const event = <T extends string, P extends z.ZodTypeAny>(type: T, payload: P) =>
  z.object({ ...envelope, type: z.literal(type), payload }).strict();

export const mcpEventSchema = z.discriminatedUnion('type', [
  event('run.started', z.object({}).strict()),
  event('message.delta', z.object({ text: z.string().max(4000) }).strict()),
  event('tool.started', toolIdentity),
  event('tool.progress', toolIdentity.extend({ progress: z.number().min(0).max(100), message: z.string().max(500) })),
  event('tool.completed', toolIdentity.extend({ summary: z.string().max(1000) })),
  event('tool.failed', toolIdentity.extend({ code: z.enum(['GEOMETRY_REJECTED', 'MATERIAL_UNAVAILABLE', 'SLICE_TIMEOUT', 'PROFILE_REJECTED', 'UNITS_UNCONFIRMED', 'BUILD_VOLUME_EXCEEDED', 'CATALOG_REJECTED', 'REFERENCE_MODEL_ONLY', 'SLICE_REJECTED']), message: z.string().max(1000) })),
  event('geometry.analyzed', geometryReportSchema),
  event('profile.resolved', profileResolutionSchema),
  event('artifact.created', runResultSchema),
  event('slice.created', referenceSliceResultSchema),
  event('run.completed', z.object({}).strict()),
  event('run.failed', z.object({ message: z.string().max(1000) }).strict()),
  event('run.cancelled', z.object({}).strict()),
]);

export type McpEvent = z.infer<typeof mcpEventSchema>;
export type GeometryReport = z.infer<typeof geometryReportSchema>;
export type CatalogSnapshot = z.infer<typeof catalogSnapshotSchema>;
export type ProfileResolution = z.infer<typeof profileResolutionSchema>;
export type RunRequest = z.infer<typeof runRequestSchema>;
export type RunResult = z.infer<typeof runResultSchema>;
export type ReferenceSliceResult = z.infer<typeof referenceSliceResultSchema>;
export type ReferenceStatus = z.infer<typeof referenceStatusSchema>;
export type ToolName = z.infer<typeof toolNameSchema>;
export type MaterialId = z.infer<typeof materialIdSchema>;
export type PrinterId = z.infer<typeof printerIdSchema>;
export type MockScenario = 'success' | 'material_error' | 'slice_timeout';
export type RunScenario = MockScenario | 'reference';

export interface AdditiveAdapter {
  readonly mode: 'mock' | 'local';
  run(request: RunRequest, signal: AbortSignal): AsyncIterable<McpEvent>;
}
