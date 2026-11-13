import { describe, expect, it } from 'vitest';
import fixture from '../contracts/fixtures/model-placement.json';
import { modelPlacementAnalysisSchema, modelPlacementRequestSchema } from './placementContracts';

describe('C# / TypeScript educational orientation contract', () => {
  it('accepts the C# receipt and keeps physical printing unavailable', () => {
    expect(modelPlacementRequestSchema.parse(fixture.request).revision).toBe(4);
    const a = modelPlacementAnalysisSchema.parse(fixture.analysis);
    expect(a.simulated).toBe(true); expect(a.canStartPrint).toBe(false); expect(fixture.apply.analysisId).toBe(a.analysisId);
  });
  it.each([{simulated:false},{scope:'physical-printer'},{canStartPrint:true},{path:'C:/private'},
    {candidates:[]},{examinedOrientations:0},{buildVolumeMm:[75,75,33]}, {clearanceMm:NaN}])('rejects invalid or misleading analysis %j', change => {
    expect(modelPlacementAnalysisSchema.safeParse({...fixture.analysis,...change}).success).toBe(false);
  });
  it('distinguishes insufficient dimensions from no tested axis fit', () => {
    expect(modelPlacementAnalysisSchema.parse({...fixture.analysis,decision:'insufficient-data',candidates:[],examinedOrientations:0}).decision).toBe('insufficient-data');
    expect(modelPlacementAnalysisSchema.parse({...fixture.analysis,decision:'no-axis-aligned-fit',candidates:[]}).examinedOrientations).toBe(24);
  });
  it('rejects renderer supplied matrices and unconfirmed units in the request', () => {
    for (const change of [{unitsConfirmed:false},{revision:2147483647},{clearanceMm:-1},{rotationRowMajor:[1,0,0,0,1,0,0,0,1]}])
      expect(modelPlacementRequestSchema.safeParse({...fixture.request,...change}).success).toBe(false);
  });
});
