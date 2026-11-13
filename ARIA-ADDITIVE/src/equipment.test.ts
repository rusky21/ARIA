import { describe, expect, it } from 'vitest';
import fixtures from '../contracts/fixtures/equipment.json';
import { equipmentCompatibilityReportSchema, equipmentPrintIntentSchema, preparationRouteSchema, printerObservationSchema } from './equipmentContracts';

describe('equipment C# / TypeScript boundary', () => {
  it('rejects unpaired UTF16 without rejecting valid supplementary Unicode', () => {
    for (const firmwareVersion of ['fw-\ud800', 'fw-\udc00'])
      expect(printerObservationSchema.safeParse({ ...fixtures.observation, firmwareVersion }).success).toBe(false);
    expect(printerObservationSchema.safeParse({ ...fixtures.observation, firmwareVersion: 'fw-\u{1F527}' }).success).toBe(true);
  });
  it('accepts the actual serialized C# request, observation and route', () => {
    expect(equipmentPrintIntentSchema.parse(fixtures.intent).materialId).toBe('pla');
    expect(printerObservationSchema.parse(fixtures.observation).identityState).toBe('confirmed');
    expect(preparationRouteSchema.parse(fixtures.route).qualification).toBe('bench-tested');
  });
  it.each(fixtures.reports)('accepts serialized $decision without authorizing print', report => {
    expect(equipmentCompatibilityReportSchema.parse(report).canStartPrint).toBe(false);
  });
  it('preserves unknown material/nozzle/state rather than inventing defaults', () => {
    const value = printerObservationSchema.parse({ ...fixtures.observation, loadedMaterialId: null, nozzleDiameterMm: null, ready: null, allowedMaterialIds: null });
    expect(value.loadedMaterialId).toBeNull(); expect(value.nozzleDiameterMm).toBeNull(); expect(value.ready).toBeNull();
  });
  it.each(['path', 'command', 'apiKey'])('rejects extra %s fields', field => {
    expect(printerObservationSchema.safeParse({ ...fixtures.observation, [field]: 'not allowed' }).success).toBe(false);
  });
  it('rejects missing facts instead of treating absent fields as confirmed', () => {
    const { ready: _removed, ...missing } = fixtures.observation;
    expect(printerObservationSchema.safeParse(missing).success).toBe(false);
  });
  it.each([0, -1, Number.NaN, Number.POSITIVE_INFINITY, 100001])('rejects invalid dimensions %s', number => {
    expect(equipmentPrintIntentSchema.safeParse({ ...fixtures.intent, dimensionsMm: [number, 72, 30] }).success).toBe(false);
  });
  it('rejects duplicate materials, oversized text, default UUID and bad fingerprints', () => {
    for (const change of [{ allowedMaterialIds: ['pla', 'pla'] }, { modelKey: 'x'.repeat(161) }, { modelKey: 'bad\nname' }, { modelKey: '../private' }, { loadedMaterialId: 'C:\\private' }, { instanceId: '00000000-0000-0000-0000-000000000000' }, { configurationFingerprint: 'f'.repeat(63) }])
      expect(printerObservationSchema.safeParse({ ...fixtures.observation, ...change }).success).toBe(false);
  });
  it('cannot turn a compatible report into physical-start permission', () => {
    expect(equipmentCompatibilityReportSchema.safeParse({ ...fixtures.reports[0], canStartPrint: true }).success).toBe(false);
  });
  it('rejects a forged compatible decision which contradicts failure reasons', () => {
    expect(equipmentCompatibilityReportSchema.safeParse({ ...fixtures.reports[1], decision: 'compatible' }).success).toBe(false);
  });
  it('requires bound route and configuration for a positive preflight', () => {
    expect(equipmentCompatibilityReportSchema.safeParse({ ...fixtures.reports[0], routeId: null }).success).toBe(false);
    expect(equipmentCompatibilityReportSchema.safeParse({ ...fixtures.reports[0], configurationFingerprint: null }).success).toBe(false);
  });
  it('requires profile hash and engine version for a positive preflight', () => {
    expect(equipmentCompatibilityReportSchema.safeParse({ ...fixtures.reports[0], profileSha256: null }).success).toBe(false);
    expect(equipmentCompatibilityReportSchema.safeParse({ ...fixtures.reports[0], engineVersion: null }).success).toBe(false);
  });
  it('rejects preparation routes carrying an unbound profile or missing engine version', () => {
    expect(preparationRouteSchema.safeParse({ ...fixtures.route, profileSha256: 'bad' }).success).toBe(false);
    expect(preparationRouteSchema.safeParse({ ...fixtures.route, engineVersion: '' }).success).toBe(false);
  });
});
