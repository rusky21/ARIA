import { sectionAtZ } from './sectionGeometry';

self.onmessage = (event: MessageEvent<{ positions: Float32Array; z: number }>) => {
  try {
    const result = sectionAtZ(event.data.positions, event.data.z);
    self.postMessage({ ok: true, result }, { transfer: [result.segments.buffer] });
  } catch {
    self.postMessage({ ok: false, error: 'Не удалось рассчитать сечение в заданных пределах.' });
  }
};
