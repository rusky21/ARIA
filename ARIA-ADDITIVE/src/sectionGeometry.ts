import { MAX_TRIANGLES } from './stlValidation';

export interface SectionResult {
  segments: Float32Array;
  closedContours: number;
  openEndpoints: number;
  branchVertices: number;
  coplanarTriangles: number;
  touchingTriangles: number;
  duplicateSegments: number;
  collapsedSegments: number;
  status: 'closed' | 'open' | 'ambiguous' | 'empty';
}
type Point = [number, number, number];
const key = (p: Point) => `${p[0]},${p[1]},${p[2]}`;

// Preview in normalized viewer coordinates only. No repair, filling, area, toolpath or print approval.
// Exact shared endpoints are joined; nearby but different vertices are deliberately NOT welded.
export function sectionAtZ(positions: Float32Array, z: number): SectionResult {
  if (!(positions instanceof Float32Array) || positions.length === 0 || positions.length % 9 ||
      positions.length > MAX_TRIANGLES * 9 || !Number.isFinite(z) || Math.abs(z) > 20_000)
    throw new Error('Сечение: недопустимые размеры входа или высота.');
  let minZ = Infinity, maxZ = -Infinity;
  for (let i = 0; i < positions.length; i++) {
    const value = positions[i];
    if (!Number.isFinite(value) || Math.abs(value) > 20_000) throw new Error('Сечение: недопустимые координаты.');
    if (i % 3 === 2) { minZ = Math.min(minZ, value); maxZ = Math.max(maxZ, value); }
  }
  const epsilon = Math.max(maxZ - minZ, 1) * 1e-7;
  const result: SectionResult = { segments: new Float32Array(), closedContours: 0, openEndpoints: 0,
    branchVertices: 0, coplanarTriangles: 0, touchingTriangles: 0, duplicateSegments: 0,
    collapsedSegments: 0, status: 'empty' };
  const output: number[] = [];
  const links = new Map<string, string[]>();
  const segmentKeys = new Set<string>();
  for (let offset = 0; offset < positions.length; offset += 9) {
    const points: Point[] = [0, 3, 6].map(i => [positions[offset + i], positions[offset + i + 1], positions[offset + i + 2]]);
    const signs = points.map(p => Math.abs(p[2] - z) <= epsilon ? 0 : Math.sign(p[2] - z));
    if (signs.every(s => s === 0)) { result.coplanarTriangles++; continue; }
    if (signs.includes(0)) result.touchingTriangles++;
    const hits = new Map<string, Point>();
    for (let edge = 0; edge < 3; edge++) {
      const next = (edge + 1) % 3;
      let a = points[edge], b = points[next];
      if (signs[edge] === 0) { const hit: Point = [a[0], a[1], z]; hits.set(key(hit), hit); }
      if (signs[edge] * signs[next] >= 0) continue;
      // Shared STL edges use identical arithmetic regardless of triangle winding.
      if (key(a) > key(b)) [a, b] = [b, a];
      const t = (z - a[2]) / (b[2] - a[2]);
      const hit: Point = [a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]), z];
      hits.set(key(hit), hit);
    }
    if (hits.size !== 2) continue;
    const [[ka, a], [kb, b]] = [...hits.entries()];
    const segmentKey = ka < kb ? `${ka}|${kb}` : `${kb}|${ka}`;
    if (segmentKeys.has(segmentKey)) { result.duplicateSegments++; continue; }
    segmentKeys.add(segmentKey);
    // Avoid presenting a zero-length Float32 GPU segment as a useful closed edge.
    if (Math.fround(a[0]) === Math.fround(b[0]) && Math.fround(a[1]) === Math.fround(b[1])) {
      result.collapsedSegments++; continue;
    }
    output.push(...a, ...b);
    for (const [from, to] of [[ka, kb], [kb, ka]]) {
      const neighbours = links.get(from);
      if (neighbours) neighbours.push(to); else links.set(from, [to]);
    }
  }
  const visited = new Set<string>();
  for (const [start, neighbours] of links) {
    if (neighbours.length === 1) result.openEndpoints++;
    if (neighbours.length > 2) result.branchVertices++;
    if (visited.has(start)) continue;
    let closed = true;
    const stack = [start]; visited.add(start);
    while (stack.length) {
      const current = stack.pop()!;
      const adjacent = links.get(current)!;
      if (adjacent.length !== 2) closed = false;
      for (const node of adjacent) if (!visited.has(node)) { visited.add(node); stack.push(node); }
    }
    if (closed) result.closedContours++;
  }
  result.segments = new Float32Array(output);
  result.status = result.coplanarTriangles || result.touchingTriangles || result.duplicateSegments || result.collapsedSegments || result.branchVertices
    ? 'ambiguous' : result.openEndpoints ? 'open' : output.length ? 'closed' : 'empty';
  return result;
}
