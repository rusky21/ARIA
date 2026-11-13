import { describe, expect, it } from 'vitest';
import fixture from '../contracts/fixtures/placement.json';
import { axisPlacementCandidateSchema, axisPlacementReportSchema } from './placementContracts';

describe('C# / TypeScript: ограниченный поиск ориентаций', () => {
  it('принимает сериализованный C# fixture без разрешения запуска', () => {
    const report = axisPlacementReportSchema.parse(fixture);
    expect(report.canStartPrint).toBe(false); expect(report.observationGeneration).toBe(7);
    expect(report.scope).toBe('axis-aligned-24-normalized-bounds');
  });
  it('принимает поворот по осям и отклоняет зеркалирование', () => {
    const candidate = fixture.candidates[0];
    expect(axisPlacementCandidateSchema.safeParse({ ...candidate, rotationRowMajor: [0,1,0,-1,0,0,0,0,1] }).success).toBe(true);
    expect(axisPlacementCandidateSchema.safeParse({ ...candidate, rotationRowMajor: [-1,0,0,0,1,0,0,0,1] }).success).toBe(false);
  });
  it.each([[1,0,0,1,0,0,0,0,1], [1,0,0,0,1,0,0,0,2], [.5,.5,0,-.5,.5,0,0,0,1], [1,0,0]].map(rotationRowMajor => ({ rotationRowMajor })))('отклоняет неверную матрицу $rotationRowMajor', ({ rotationRowMajor }) => {
    expect(axisPlacementCandidateSchema.safeParse({ ...fixture.candidates[0], rotationRowMajor }).success).toBe(false);
  });
  it('отклоняет лишние поля путей/команд и разрешение старта', () => {
    for (const extra of [{ path: 'C:/private' }, { command: 'G28' }, { canStartPrint: true }])
      expect(axisPlacementReportSchema.safeParse({ ...fixture, ...extra }).success).toBe(false);
  });
  it('решение обязано соответствовать числу кандидатов и области поиска', () => {
    for (const change of [{ candidates: [] }, { decision: 'no-axis-aligned-fit' }, { examinedOrientations: 0 }, { configurationFingerprint: null }, { reasons: ['AXIS_ALIGNED_CANDIDATE_FOUND'] }])
      expect(axisPlacementReportSchema.safeParse({ ...fixture, ...change }).success).toBe(false);
  });
  it('недостаток данных и отсутствие axis-fit различаются', () => {
    const missing = { ...fixture, candidates: [], examinedOrientations: 0, decision: 'insufficient-data', reasons: ['UNITS_UNCONFIRMED'] };
    expect(axisPlacementReportSchema.parse(missing).decision).toBe('insufficient-data');
    const noFit = { ...fixture, candidates: [], decision: 'no-axis-aligned-fit', reasons: ['NO_AXIS_ALIGNED_FIT', 'PROCESS_AND_COLLISIONS_NOT_QUALIFIED'] };
    expect(axisPlacementReportSchema.parse(noFit).decision).toBe('no-axis-aligned-fit');
  });
  it('отклоняет повторные ID и одинаковые матрицы под разными ID', () => {
    const candidate = fixture.candidates[0];
    expect(axisPlacementReportSchema.safeParse({ ...fixture, candidates: [candidate, candidate] }).success).toBe(false);
    expect(axisPlacementReportSchema.safeParse({ ...fixture, candidates: [candidate, { ...candidate, orientationId: 'axis-01' }] }).success).toBe(false);
  });
  it('ограничивает диапазоны, конечность и точное представление generation', () => {
    for (const change of [{ observationGeneration: Number.MAX_SAFE_INTEGER + 1 }, { clearanceMm: -1 }, { clearanceMm: 21 }, { schemaVersion: 2 }])
      expect(axisPlacementReportSchema.safeParse({ ...fixture, ...change }).success).toBe(false);
    for (const change of [{ dimensionsMm: [0,1,1] }, { translationMm: [NaN,1,1] }, { translationMm: [-1,1,1] }, { orientationId: 'axis-24' }])
      expect(axisPlacementCandidateSchema.safeParse({ ...fixture.candidates[0], ...change }).success).toBe(false);
  });
});
