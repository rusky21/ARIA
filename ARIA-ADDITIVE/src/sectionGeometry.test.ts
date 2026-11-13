import { describe, expect, it } from 'vitest';
import { BoxGeometry } from 'three';
import { sectionAtZ } from './sectionGeometry';
import { viewerFrame } from './viewerFrame';
import { readFileSync } from 'node:fs';
import { STLLoader } from 'three/examples/jsm/loaders/STLLoader.js';

function box(x = 2, y = 2, z = 2, dx = 0): Float32Array {
  const indexed = new BoxGeometry(x, y, z);
  const geometry = indexed.toNonIndexed(); geometry.translate(dx, 0, z / 2);
  const positions = new Float32Array(geometry.getAttribute('position').array);
  geometry.dispose(); indexed.dispose(); return positions;
}
const triangle = (...values: number[]) => new Float32Array(values);
describe('Изолированная геометрия сечения', () => {
  it('реальная demo STL имеет два контура на средней высоте', () => {
    const bytes = readFileSync(new URL('../public/demo/flange.stl', import.meta.url));
    const geometry = new STLLoader().parse(bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer);
    geometry.computeBoundingBox(); const bounds = geometry.boundingBox!;
    geometry.translate(-(bounds.min.x+bounds.max.x)/2, -(bounds.min.y+bounds.max.y)/2, -bounds.min.z);
    const result = sectionAtZ(new Float32Array(geometry.getAttribute('position').array), 15);
    geometry.dispose(); expect(result.status).toBe('closed'); expect(result.closedContours).toBe(2);
  });
  it('сечение куба даёт один замкнутый контур на точной высоте', () => {
    const result = sectionAtZ(box(), 1);
    expect(result.status).toBe('closed'); expect(result.closedContours).toBe(1);
    expect(result.segments.length / 6).toBe(8);
    for (let i = 2; i < result.segments.length; i += 3) expect(result.segments[i]).toBe(1);
  });
  it('сохраняет геометрию и результат воспроизводим', () => {
    const input = box(), before = input.slice();
    const first = sectionAtZ(input, 0.731);
    expect(input).toEqual(before); expect(sectionAtZ(input, 0.731)).toEqual(first);
  });
  it('обратный winding не разрывает общие рёбра', () => {
    const input = box();
    for (let i = 0; i < input.length; i += 9) for (let axis = 0; axis < 3; axis++)
      [input[i + 3 + axis], input[i + 6 + axis]] = [input[i + 6 + axis], input[i + 3 + axis]];
    expect(sectionAtZ(input, .731).status).toBe('closed');
  });
  it('раздельные оболочки остаются двумя контурами', () => {
    const result = sectionAtZ(new Float32Array([...box(), ...box(2, 2, 2, 5)]), 1);
    expect(result.status).toBe('closed'); expect(result.closedContours).toBe(2);
  });
  it('вложенные контуры не объявляются площадью заполнения', () => {
    const result = sectionAtZ(new Float32Array([...box(4, 4, 4), ...box()]), 1);
    expect(result.closedContours).toBe(2); expect(result).not.toHaveProperty('area');
  });
  it('за пределами модели пересечений нет', () => {
    expect(sectionAtZ(box(), 3).status).toBe('empty'); expect(sectionAtZ(box(), -1).segments.length).toBe(0);
  });
  it('плоскость на грани явно неоднозначна', () => {
    const result = sectionAtZ(box(), 0);
    expect(result.status).toBe('ambiguous'); expect(result.coplanarTriangles).toBe(2);
    expect(result.touchingTriangles).toBeGreaterThan(0);
  });
  it('касание вершины не дорисовывает ложный контур', () => {
    const result = sectionAtZ(triangle(0, 0, 0, 1, 0, 1, 0, 1, 1), 0);
    expect(result.status).toBe('ambiguous'); expect(result.segments.length).toBe(0);
  });
  it('открытый треугольник имеет два свободных конца', () => {
    const result = sectionAtZ(triangle(0, 0, 0, 2, 0, 2, 0, 2, 2), 1);
    expect(result.status).toBe('open'); expect(result.openEndpoints).toBe(2);
  });
  it('дубликаты сегментов не маскируются под правильное сечение', () => {
    const result = sectionAtZ(new Float32Array([...box(), ...box()]), 1);
    expect(result.status).toBe('ambiguous'); expect(result.duplicateSegments).toBe(8);
  });
  it('близкие раздельные оболочки не свариваются эвристикой', () => {
    const result = sectionAtZ(new Float32Array([...box(), ...box(2, 2, 2, 2.00001)]), 1);
    expect(result.closedContours).toBe(2); expect(result.branchVertices).toBe(0);
  });
  it('ветвление пересечения диагностируется', () => {
    const result = sectionAtZ(triangle(0,0,0, 0,0,2, 2,0,2, 0,0,0, 0,0,2, 0,2,2, 0,0,0, 0,0,2, -2,0,2), 1);
    expect(result.branchVertices).toBe(1); expect(result.status).toBe('ambiguous');
  });
  it('не делает вывод о самопересечениях по замкнутости', () => {
    const result = sectionAtZ(new Float32Array([...box(4,2,2), ...box(2,4,2)]), .7);
    expect(result.status).toBe('closed'); expect(result).not.toHaveProperty('printable');
  });
  it.each([NaN, Infinity, 20_001])('отклоняет высоту %s', z => expect(() => sectionAtZ(box(), z)).toThrow());
  it('отклоняет malformed, nonfinite и oversized массивы до обработки', () => {
    for (const input of [new Float32Array(), new Float32Array(8), new Float32Array(900_009), triangle(NaN,0,0, 1,0,1, 0,1,1), triangle(20_001,0,0, 1,0,1, 0,1,1)])
      expect(() => sectionAtZ(input, 1)).toThrow();
  });
  it('принимает предельные 100 000 граней без потери независимых сегментов', () => {
    const input = new Float32Array(900_000);
    for (let i=0; i<100_000; i++) {
      const x=(i%400)*3, y=Math.floor(i/400)*3;
      input.set([x,y,0, x+1,y,2, x,y+1,2], i*9);
    }
    const result=sectionAtZ(input, 1);
    expect(result.status).toBe('open'); expect(result.segments.length).toBe(600_000);
    expect(result.openEndpoints).toBe(200_000); expect(result.branchVertices).toBe(0);
  });
});
describe('Камера с учётом формы окна', () => {
  it('узкое окно требует большего отступа', () => expect(viewerFrame([72,72,30], .5).distance).toBeGreaterThan(viewerFrame([72,72,30], 2).distance));
  it('сфера модели помещается в вертикальный и горизонтальный угол обзора', () => {
    for (const aspect of [.25, .5, 1, 2, 4]) {
      const fit = viewerFrame([100, 2, 30], aspect);
      const angle = Math.asin(fit.radius / fit.distance);
      expect(angle).toBeLessThan(35 * Math.PI / 360);
      expect(angle).toBeLessThan(Math.atan(Math.tan(35 * Math.PI / 360) * aspect));
      expect(fit.near).toBeLessThan(fit.distance - fit.radius);
      expect(fit.far).toBeGreaterThan(fit.distance + fit.radius);
    }
  });
  it('масштаб камеры соответствует маленькой модели', () => expect(viewerFrame([.1,.1,.1], 1).distance).toBeLessThan(1));
  it('отклоняет неверные размеры и аспект', () => {
    expect(() => viewerFrame([1,NaN,1], 1)).toThrow(); expect(() => viewerFrame([1,1,1], 0)).toThrow();
  });
});
