import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { MockAdapter } from './mockAdapter';
import { catalogSnapshotSchema, geometryReportSchema, mcpEventSchema, runRequestSchema } from './contracts';
import type { GeometryReport, McpEvent, MockScenario, RunRequest } from './contracts';
import { applyEvent, initialRun } from './state';
import { validateStl } from './stlValidation';
import { enqueueRequestSchema, queueReceiptSchema, sliceArtifactSchema } from './productionContracts';

const request = (): RunRequest => ({ runId: crypto.randomUUID(), modelId: crypto.randomUUID(), revision: 4, requirements: 'Покажи параметры', materialId: 'demo-petg', printerId: 'demo-fdm-01', unitsConfirmed: true });
async function collect(scenario: MockScenario, input = request()) {
  const events: McpEvent[] = [];
  for await (const event of new MockAdapter(scenario, 0).run(input, new AbortController().signal)) events.push(event);
  return { events, input };
}
const reduceRun = (input: RunRequest, events: McpEvent[]) => events.reduce(applyEvent, { ...initialRun(input.revision, input.modelId), runId: input.runId, status: 'running' as const });
const geometry = (modelId: string): GeometryReport => ({ modelId, sha256: 'a'.repeat(64), triangleCount: 12,
  dimensionsMm: [10, 20, 30], watertight: null, hasSelfIntersections: null, warnings: ['Единицы приняты за мм.'],
  format: 'binary', units: 'assumed-mm', topology: { boundaryEdgeCount: 0, nonManifoldEdgeCount: 0,
    inconsistentWindingEdgeCount: 0, closedEdgeManifold: true } });

describe('Контракт и жизненный цикл', () => {
  it('проводит инструменты по порядку и формирует результат выбранного профиля', async () => {
    const { events, input } = await collect('success');
    events.forEach((event, index) => { expect(mcpEventSchema.safeParse(event).success).toBe(true); expect(event.sequence).toBe(index + 1); });
    expect(events.filter(event => event.type === 'tool.started').map(event => event.payload.toolName)).toEqual(['analyze_geometry', 'resolve_material', 'slice_engine']);
    const state = reduceRun(input, events);
    expect(state.status).toBe('succeeded');
    expect(state.result).toMatchObject({ modelId: input.modelId, revision: 4, simulated: true, nozzleTemperatureC: 240 });
    expect(state.tools.every(tool => tool.status === 'succeeded')).toBe(true);
  });
  it.each(['material_error', 'slice_timeout'] as const)('при %s не создаёт доступный для очереди результат', async scenario => {
    const { events, input } = await collect(scenario);
    const state = reduceRun(input, events);
    expect(state.status).toBe('failed');
    expect(state.result).toBeNull();
    expect(events.some(event => event.type === 'artifact.created')).toBe(false);
    expect(state.tools.some(tool => tool.status === 'failed')).toBe(true);
  });
  it('отмена останавливает инструменты и не создаёт артефакт', async () => {
    const input = request();
    const controller = new AbortController();
    const events: McpEvent[] = [];
    for await (const event of new MockAdapter('success', 0).run(input, controller.signal)) {
      events.push(event);
      if (event.type === 'tool.started') controller.abort();
    }
    const state = reduceRun(input, events);
    expect(state.status).toBe('cancelled');
    expect(state.tools[0].status).toBe('cancelled');
    expect(state.result).toBeNull();
  });
  it('отмена прерывает уже начавшееся ожидание инструмента', async () => {
    const controller = new AbortController();
    const iterator = new MockAdapter('success', 60_000).run(request(), controller.signal)[Symbol.asyncIterator]();
    await iterator.next();
    await iterator.next();
    expect((await iterator.next()).value.type).toBe('tool.started');
    const pending = iterator.next();
    controller.abort();
    expect((await pending).value.type).toBe('run.cancelled');
    expect((await iterator.next()).done).toBe(true);
  });
  it('игнорирует дубли, события другого запуска и устаревшей ревизии', async () => {
    const { events, input } = await collect('success');
    const first = applyEvent({ ...initialRun(4), runId: input.runId, status: 'running' }, events[0]);
    expect(applyEvent(first, events[0])).toBe(first);
    expect(applyEvent(first, { ...events[1], revision: 3 })).toBe(first);
    expect(applyEvent(first, { ...events[1], runId: crypto.randomUUID() })).toBe(first);
    const cancelled = { ...first, status: 'cancelled' as const };
    expect(applyEvent(cancelled, events[1])).toBe(cancelled);
  });
  it('принимает C# golden fixtures и отклоняет неизвестные поля', () => {
    const fixtures = JSON.parse(readFileSync(new URL('../contracts/fixtures/events.json', import.meta.url), 'utf8')) as unknown[];
    expect(fixtures).toHaveLength(13);
    fixtures.forEach(value => expect(mcpEventSchema.safeParse(value).success).toBe(true));
    expect(runRequestSchema.safeParse({ ...request(), cliFlags: '--unsafe' }).success).toBe(false);
    expect(runRequestSchema.safeParse({ ...request(), revision: 0 }).success).toBe(false);
  });
  it('принимает ограниченный отчёт C# без обещания полной топологической проверки', () => {
    const report = geometry(crypto.randomUUID());
    expect(geometryReportSchema.parse(report)).toEqual(report);
    expect(geometryReportSchema.safeParse({ ...report, dimensionsMm: [Infinity, 20, 30] }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, triangleCount: 100001 }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, warnings: Array(13).fill('warning') }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, topology: { ...report.topology, boundaryEdgeCount: 300001 } }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, units: 'mm' }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, sha256: 'A'.repeat(64) }).success).toBe(false);
  });
  it('связывает геометрию с моделью и ревизией, сбрасывает при новом запуске', () => {
    const input = request();
    const state = { ...initialRun(input.revision, input.modelId), runId: input.runId, status: 'running' as const };
    const analyzed: McpEvent = { schemaVersion: 1, eventId: crypto.randomUUID(), runId: input.runId,
      sequence: 1, timestamp: new Date().toISOString(), revision: input.revision, type: 'geometry.analyzed', payload: geometry(input.modelId) };
    expect(applyEvent(state, { ...analyzed, revision: input.revision - 1 })).toBe(state);
    expect(applyEvent(state, { ...analyzed, payload: geometry(crypto.randomUUID()) })).toBe(state);
    const next = applyEvent(state, analyzed);
    expect(next.geometry).toEqual(analyzed.payload);
    expect(applyEvent(next, analyzed)).toBe(next);
    expect(initialRun(input.revision + 1, input.modelId).geometry).toBeNull();
  });
  it('отклоняет неподтверждённые обещания watertight и проверки самопересечений', () => {
    const report = geometry(crypto.randomUUID());
    expect(geometryReportSchema.safeParse({ ...report, watertight: true }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, hasSelfIntersections: false }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, hasSelfIntersections: true }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, watertight: false }).success).toBe(false);
  });
  it('отклоняет противоречивую топологию и проверяет бюджет рёбер', () => {
    const report = geometry(crypto.randomUUID());
    const open = { ...report, watertight: false, topology: { ...report.topology, boundaryEdgeCount: 3, closedEdgeManifold: false } };
    expect(geometryReportSchema.safeParse(open).success).toBe(true);
    expect(geometryReportSchema.safeParse({ ...open, watertight: null }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...open, topology: { ...open.topology, closedEdgeManifold: true } }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...report, topology: { ...report.topology, closedEdgeManifold: false } }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...open, topology: { ...open.topology, boundaryEdgeCount: 37 } }).success).toBe(false);
    expect(geometryReportSchema.safeParse({ ...open, topology: { ...open.topology, boundaryEdgeCount: 30, inconsistentWindingEdgeCount: 7 } }).success).toBe(false);
    const nonManifold = { ...report, watertight: false, topology: { ...report.topology, nonManifoldEdgeCount: 1, closedEdgeManifold: false } };
    expect(geometryReportSchema.safeParse(nonManifold).success).toBe(true);
  });
  it('принимает C# контракты реального артефакта и очереди', () => {
    const fixture = JSON.parse(readFileSync(new URL('../contracts/fixtures/production.json', import.meta.url), 'utf8'));
    expect(sliceArtifactSchema.safeParse(fixture.sliceArtifact).success).toBe(true);
    expect(enqueueRequestSchema.safeParse(fixture.enqueueRequest).success).toBe(true);
    expect(queueReceiptSchema.safeParse(fixture.queueReceipt).success).toBe(true);
    expect(catalogSnapshotSchema.safeParse(fixture.catalogSnapshot).success).toBe(true);
    expect(sliceArtifactSchema.safeParse({ ...fixture.sliceArtifact, sha256: 'not-a-hash' }).success).toBe(false);
  });
  it('сохраняет ограничение reference-only и обязательный хеш исходной модели', () => {
    const fixture = JSON.parse(readFileSync(new URL('../contracts/fixtures/production.json', import.meta.url), 'utf8')).sliceArtifact;
    expect(sliceArtifactSchema.safeParse({ ...fixture, purpose: 'production' }).success).toBe(false);
    expect(sliceArtifactSchema.safeParse({ ...fixture, modelSha256: undefined }).success).toBe(false);
    expect(sliceArtifactSchema.safeParse({ ...fixture, purpose: undefined }).success).toBe(false);
    expect(sliceArtifactSchema.safeParse({ ...fixture, internalPath: 'C:\\jobs\\result.gcode' }).success).toBe(false);
  });
});

describe('Предварительная проверка STL', () => {
  it('читает локальный бинарный STL', () => {
    const bytes = readFileSync(new URL('../public/demo/flange.stl', import.meta.url));
    expect(validateStl(bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength))).toBe(1728);
  });
  it('отклоняет усечённый файл и поддельный счётчик треугольников', () => {
    const buffer = new ArrayBuffer(84);
    new DataView(buffer).setUint32(80, 0xffffffff, true);
    expect(() => validateStl(buffer)).toThrow();
    expect(() => validateStl(new ArrayBuffer(0))).toThrow();
  });
  it('отклоняет NaN перед передачей в STLLoader', () => {
    const buffer = new ArrayBuffer(134);
    const view = new DataView(buffer);
    view.setUint32(80, 1, true);
    view.setFloat32(96, NaN, true);
    expect(() => validateStl(buffer)).toThrow(/Координаты/);
  });
  it('принимает строгий ASCII и отклоняет неполную грань', () => {
    const text = 'solid test\nfacet normal 0 0 1\nouter loop\nvertex 0 0 0\nvertex 1 0 0\nvertex 0 1 0\nendloop\nendfacet\nendsolid test';
    expect(validateStl(new TextEncoder().encode(text).buffer)).toBe(1);
    expect(() => validateStl(new TextEncoder().encode(text.replace('vertex 1 0 0', '')).buffer)).toThrow();
  });
});
