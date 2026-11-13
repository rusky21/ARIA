import { describe, expect, it } from 'vitest';
import { assertProfileBinding, browserCatalog, compatibleProfile, resultMatchesProfile } from './catalog';
import { catalogSnapshotSchema, profileResolutionSchema, runRequestSchema } from './contracts';
import type { CatalogSnapshot, GeometryReport, ProfileResolution, RunRequest, RunResult } from './contracts';
import { MockAdapter } from './mockAdapter';
import { applyEvent, initialRun } from './state';

const request = (): RunRequest => ({ runId: crypto.randomUUID(), modelId: crypto.randomUUID(), revision: 2,
  requirements: 'Покажи профиль', printerId: 'demo-fdm-01', materialId: 'demo-petg', unitsConfirmed: true });
const profile = (input: RunRequest): ProfileResolution => {
  const descriptor = browserCatalog.profiles.find(value => value.printerId === input.printerId && value.materialId === input.materialId)!;
  const printer = browserCatalog.printers.find(value => value.id === input.printerId)!;
  return { modelId: input.modelId, modelSha256: 'a'.repeat(64), profileId: descriptor.id, profileVersion: descriptor.version,
    profileSha256: descriptor.sha256, catalogVersion: browserCatalog.version, printerId: input.printerId,
    materialId: input.materialId, simulated: true, source: descriptor.source, unitsConfirmed: true,
    buildVolumeMm: printer.buildVolumeMm, layerHeightMm: 0.2, infillPercent: 30,
    nozzleTemperatureC: 240, bedTemperatureC: 80, warnings: ['Учебные значения.'] };
};
const geometry = (input: RunRequest): GeometryReport => ({ modelId: input.modelId, sha256: 'a'.repeat(64), triangleCount: 12,
  dimensionsMm: [10, 20, 30], watertight: null, hasSelfIntersections: null, warnings: [], format: 'binary', units: 'assumed-mm',
  topology: { boundaryEdgeCount: 0, nonManifoldEdgeCount: 0, inconsistentWindingEdgeCount: 0, closedEdgeManifold: true } });
const result = (input: RunRequest, selected: ProfileResolution): RunResult => ({ artifactId: crypto.randomUUID(),
  modelId: input.modelId, revision: input.revision, materialId: input.materialId, printerId: input.printerId,
  simulated: true, profileId: selected.profileId, profileSha256: selected.profileSha256,
  layerHeightMm: selected.layerHeightMm, infillPercent: selected.infillPercent,
  nozzleTemperatureC: selected.nozzleTemperatureC, bedTemperatureC: selected.bedTemperatureC, explanation: 'Учебный результат.' });

describe('Строгий учебный каталог', () => {
  it('принимает три согласованных профиля и единственное сочетание для малого принтера', () => {
    expect(catalogSnapshotSchema.parse(browserCatalog)).toEqual(browserCatalog);
    expect(compatibleProfile(browserCatalog, 'demo-fdm-02', 'demo-pla')).toBe(true);
    expect(compatibleProfile(browserCatalog, 'demo-fdm-02', 'demo-petg')).toBe(false);
    expect(browserCatalog.printers[1].buildVolumeMm).toEqual([120, 120, 120]);
  });
  const corruptions: [string, (catalog: CatalogSnapshot) => void][] = [
    ['дубликат принтера', value => { value.printers.push(value.printers[0]); }],
    ['дубликат материала', value => { value.materials.push(value.materials[0]); }],
    ['дубликат профиля', value => { value.profiles.push(value.profiles[0]); }],
    ['повторное сочетание', value => { value.profiles.push({ ...value.profiles[0], id: 'another-profile' }); }],
    ['неизвестный материал принтера', value => { value.printers[0].materialIds.push('unknown'); }],
    ['повторный материал принтера', value => { value.printers[0].materialIds.push(value.printers[0].materialIds[0]); }],
    ['неизвестный принтер профиля', value => { value.profiles[0].printerId = 'unknown'; }],
    ['несовместимый материал', value => { value.profiles[1].printerId = 'demo-fdm-02'; }],
    ['отсутствующий профиль', value => { value.profiles.pop(); }],
    ['обратный диапазон температур', value => { value.materials[0].minimumNozzleTemperatureC = 300; }],
    ['нечисловой габарит', value => { value.printers[0].buildVolumeMm[0] = Infinity; }],
    ['пустой каталог', value => { value.printers = []; }],
    ['превышение числа профилей', value => { value.profiles = Array.from({ length: 129 }, (_, index) => ({ ...value.profiles[0], id: `p-${index}` })); }],
    ['путь вместо id', value => { value.profiles[0].id = '../profile'; }],
    ['длинный id', value => { value.materials[0].id = 'a'.repeat(81); }],
    ['неучебное оборудование', value => { Object.assign(value.printers[0], { simulated: false }); }],
    ['внутренний путь профиля', value => { Object.assign(value.profiles[0], { fileName: 'profiles/a.ini' }); }],
  ];
  it.each(corruptions)('отклоняет %s', (_label, corrupt) => {
    const value = structuredClone(browserCatalog);
    corrupt(value);
    expect(catalogSnapshotSchema.safeParse(value).success).toBe(false);
  });
  it('требует явное поле подтверждения единиц и не принимает неподтверждённый resolution', () => {
    const input = request();
    const { unitsConfirmed: _units, ...missing } = input;
    expect(runRequestSchema.safeParse(missing).success).toBe(false);
    expect(runRequestSchema.safeParse({ ...input, unitsConfirmed: false }).success).toBe(true);
    expect(profileResolutionSchema.safeParse({ ...profile(input), unitsConfirmed: false }).success).toBe(false);
  });
});

describe('Привязка профиля к входным данным', () => {
  it('проверяет модель, каталог, рабочую область, параметры и результат', () => {
    const input = request(); const selected = profile(input);
    expect(() => assertProfileBinding(input, selected, browserCatalog, 'a'.repeat(64), geometry(input))).not.toThrow();
    expect(resultMatchesProfile(input, result(input, selected), selected)).toBe(true);
  });
  it.each(['modelId', 'modelSha256', 'profileId', 'profileVersion', 'profileSha256', 'catalogVersion', 'printerId', 'materialId', 'source'] as const)
    ('отклоняет подмену %s', field => {
      const input = request(); const selected = profile(input);
      const forged = { ...selected, [field]: field.endsWith('Sha256') ? 'f'.repeat(64) : 'foreign' };
      expect(() => assertProfileBinding(input, forged, browserCatalog, 'a'.repeat(64), geometry(input))).toThrow('контракт');
    });
  it('отклоняет неподтверждённые единицы, отсутствие импортированного хеша и подмену объёма', () => {
    const input = request(); const selected = profile(input);
    expect(() => assertProfileBinding({ ...input, unitsConfirmed: false }, selected, browserCatalog, selected.modelSha256)).toThrow();
    expect(() => assertProfileBinding(input, selected, browserCatalog, undefined)).toThrow();
    expect(() => assertProfileBinding(input, { ...selected, buildVolumeMm: [999, 999, 999] }, browserCatalog, selected.modelSha256)).toThrow();
  });
  it('отклоняет выход за диапазон материала и геометрию вне рабочего объёма', () => {
    const input = request(); const selected = profile(input);
    for (const value of [{ ...selected, nozzleTemperatureC: 300 }, { ...selected, bedTemperatureC: 100 }]) {
      expect(() => assertProfileBinding(input, value, browserCatalog, selected.modelSha256)).toThrow();
    }
    expect(() => assertProfileBinding(input, selected, browserCatalog, selected.modelSha256,
      { ...geometry(input), dimensionsMm: [221, 20, 30] })).toThrow();
    expect(() => assertProfileBinding(input, selected, browserCatalog, selected.modelSha256,
      { ...geometry(input), topology: { ...geometry(input).topology, inconsistentWindingEdgeCount: 1 } })).toThrow();
  });
  it('отклоняет артефакт другого профиля, модели, ревизии или параметров', () => {
    const input = request(); const selected = profile(input); const artifact = result(input, selected);
    for (const forged of [{ ...artifact, profileSha256: 'f'.repeat(64) }, { ...artifact, profileId: 'foreign' },
      { ...artifact, modelId: crypto.randomUUID() }, { ...artifact, revision: 1 }, { ...artifact, infillPercent: 80 }]) {
      expect(resultMatchesProfile(input, forged, selected)).toBe(false);
    }
    expect(resultMatchesProfile(input, artifact, null)).toBe(false);
  });
  it('сохраняет profile.resolved только для текущей модели и ревизии и очищает при новом запуске', () => {
    const input = request(); const selected = profile(input);
    const event = { schemaVersion: 1 as const, eventId: crypto.randomUUID(), runId: input.runId, sequence: 1,
      timestamp: new Date().toISOString(), revision: input.revision, type: 'profile.resolved' as const, payload: selected };
    const state = { ...initialRun(input.revision, input.modelId), runId: input.runId, status: 'running' as const, geometry: geometry(input) };
    expect(applyEvent(state, event).profile).toEqual(selected);
    expect(applyEvent(state, { ...event, revision: 1 })).toBe(state);
    expect(applyEvent(state, { ...event, payload: { ...selected, modelId: crypto.randomUUID() } })).toBe(state);
    expect(applyEvent(state, { ...event, payload: { ...selected, modelSha256: 'f'.repeat(64) } })).toBe(state);
    expect(initialRun(input.revision + 1, input.modelId).profile).toBeNull();
  });
  it.each(['units', 'incompatible', 'volume'] as const)('браузерный mock останавливает маршрут: %s', async kind => {
    const input = request();
    if (kind === 'units') input.unitsConfirmed = false;
    if (kind === 'incompatible') input.printerId = 'demo-fdm-02';
    const events = [];
    for await (const event of new MockAdapter('success', 0, { sha256: 'a'.repeat(64), dimensions: kind === 'volume' ? [300, 20, 30] : [10, 20, 30] }).run(input, new AbortController().signal)) events.push(event);
    expect(events.some(event => event.type === 'profile.resolved')).toBe(false);
    expect(events.some(event => event.type === 'artifact.created')).toBe(false);
    expect(events.at(-1)?.type).toBe('run.failed');
    expect(events.find(event => event.type === 'tool.failed')?.payload).toMatchObject({
      code: kind === 'units' ? 'UNITS_UNCONFIRMED' : kind === 'incompatible' ? 'PROFILE_REJECTED' : 'BUILD_VOLUME_EXCEEDED',
    });
  });
});
