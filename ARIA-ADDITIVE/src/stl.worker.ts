import { STLLoader } from 'three/examples/jsm/loaders/STLLoader.js';
import { validateStl } from './stlValidation';

self.onmessage = (event: MessageEvent<ArrayBuffer>) => {
  try {
    const triangleCount = validateStl(event.data);
    const geometry = new STLLoader().parse(event.data);
    geometry.computeBoundingBox();
    const box = geometry.boundingBox!;
    const dimensions = [box.max.x - box.min.x, box.max.y - box.min.y, box.max.z - box.min.z];
    if (dimensions.some(value => !Number.isFinite(value)) || dimensions.every(value => value < 0.001)) {
      geometry.dispose();
      throw new Error('Геометрия пуста или имеет недопустимые размеры.');
    }
    geometry.translate(-(box.min.x + box.max.x) / 2, -(box.min.y + box.max.y) / 2, -box.min.z);
    const positions = new Float32Array(geometry.getAttribute('position').array);
    const normals = new Float32Array(geometry.getAttribute('normal').array);
    geometry.dispose();
    self.postMessage({ ok: true, positions, normals, dimensions, triangleCount }, { transfer: [positions.buffer, normals.buffer] });
  } catch (error) {
    self.postMessage({ ok: false, error: error instanceof Error ? error.message : 'Не удалось прочитать STL.' });
  }
};
