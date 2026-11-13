import { axisPlacementCandidateSchema } from './placementContracts';
import type { AxisPlacementCandidate } from './placementContracts';

// Viewer input is centered in XY and grounded in Z. Return a Three.js column-major matrix,
// re-centered after the rotation; the host's bed translation is deliberately not a machine origin.
export function placementPreviewMatrix(dimensions: readonly number[], input: AxisPlacementCandidate): number[] {
  const candidate = axisPlacementCandidateSchema.parse(input);
  if (dimensions.length !== 3 || dimensions.some(x => !Number.isFinite(x) || x < 0 || x > 20_000)) throw new Error('Неверные размеры preview.');
  const r = candidate.rotationRowMajor;
  const outputSize = [0,1,2].map(row => [0,1,2].reduce((sum, col) => sum + Math.abs(r[row*3+col])*dimensions[col], 0));
  const sourceShift = [dimensions[0]/2, dimensions[1]/2, 0];
  const matrix = new Array<number>(16).fill(0); matrix[15] = 1;
  for (let row=0; row<3; row++) {
    let offset = 0;
    for (let col=0; col<3; col++) {
      matrix[col*4+row] = r[row*3+col];
      offset += r[row*3+col]*sourceShift[col];
      if (r[row*3+col] < 0) offset += dimensions[col];
    }
    matrix[12+row] = offset - (row < 2 ? outputSize[row]/2 : 0);
  }
  return matrix;
}
