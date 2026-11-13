import { describe, expect, it } from 'vitest';
import { Matrix4, Vector3 } from 'three';
import { placementPreviewMatrix } from './placementPreview';
import type { AxisPlacementCandidate } from './placementContracts';

function candidates(): AxisPlacementCandidate[] {
  const result: AxisPlacementCandidate[] = [];
  for (const axes of [[0,1,2],[0,2,1],[1,0,2],[1,2,0],[2,0,1],[2,1,0]])
    for (const x of [-1,1]) for (const y of [-1,1]) for (const z of [-1,1]) {
      const m = new Array<number>(9).fill(0); [x,y,z].forEach((sign,row) => { m[row*3+axes[row]] = sign; });
      if (new Matrix4().set(m[0],m[1],m[2],0,m[3],m[4],m[5],0,m[6],m[7],m[8],0,0,0,0,1).determinant() !== 1) continue;
      result.push({ orientationId: `axis-${String(result.length).padStart(2,'0')}`, rotationRowMajor: m,
        dimensionsMm: axes.map(axis => [72,30,10][axis]) as [number,number,number], translationMm: [0,0,0] });
    }
  return result;
}

describe('orientation preview in the viewer coordinate system', () => {
  it('grounds and centers every corner after all 24 proper rotations', () => {
    const variants = candidates(); expect(variants).toHaveLength(24);
    for (const candidate of variants) {
      const transform = new Matrix4().fromArray(placementPreviewMatrix([72,30,10], candidate));
      const points: Vector3[] = [];
      for (const x of [-36,36]) for (const y of [-15,15]) for (const z of [0,10]) points.push(new Vector3(x,y,z).applyMatrix4(transform));
      for (let axis=0; axis<3; axis++) {
        const values = points.map(p => p.getComponent(axis));
        expect(Math.min(...values)).toBe(axis < 2 ? -candidate.dimensionsMm[axis]/2 : 0);
        expect(Math.max(...values)).toBe(axis < 2 ? candidate.dimensionsMm[axis]/2 : candidate.dimensionsMm[axis]);
      }
      expect(transform.determinant()).toBe(1);
      expect(points[0].distanceTo(points[7])).toBeCloseTo(Math.hypot(72,30,10), 12);
    }
  });
  it('does not apply bed coordinates, scale or mutate its input', () => {
    const candidate = candidates()[0], dimensions = [72.001,30.002,10.003];
    const original = structuredClone(candidate), originalDimensions = [...dimensions];
    const a = placementPreviewMatrix(dimensions, candidate);
    const b = placementPreviewMatrix(dimensions, { ...candidate, translationMm: [999,999,999] });
    expect(a).toEqual(b); expect(candidate).toEqual(original); expect(dimensions).toEqual(originalDimensions);
    expect(new Matrix4().fromArray(a).getMaxScaleOnAxis()).toBe(1);
  });
  it('rejects mirrors, nonfinite or oversized dimensions', () => {
    const candidate = candidates()[0];
    for (const dimensions of [[NaN,1,1],[-1,1,1],[20001,1,1],[1,1]]) expect(() => placementPreviewMatrix(dimensions,candidate)).toThrow();
    expect(() => placementPreviewMatrix([1,1,1], { ...candidate, rotationRowMajor: [-1,0,0,0,1,0,0,0,1] })).toThrow();
  });
});
