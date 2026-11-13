import { MAX_STL_BYTES } from './stlValidation';

export interface ModelData {
  id: string;
  name: string;
  bytes: number;
  positions: Float32Array;
  normals: Float32Array;
  dimensions: [number, number, number];
  triangleCount: number;
  sha256: string;
}

export async function loadStl(file: File, signal: AbortSignal): Promise<ModelData> {
  if (!/\.stl$/i.test(file.name)) throw new Error('Выберите файл с расширением .stl.');
  if (!file.size || file.size > MAX_STL_BYTES) throw new Error('Лимит STL: 5 МиБ.');
  const buffer = await file.arrayBuffer();
  const sha256 = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', buffer)))
    .map(value => value.toString(16).padStart(2, '0')).join('');
  if (signal.aborted) throw new DOMException('Отменено', 'AbortError');
  return new Promise((resolve, reject) => {
    const worker = new Worker(new URL('./stl.worker.ts', import.meta.url), { type: 'module' });
    const finish = () => { clearTimeout(timer); signal.removeEventListener('abort', cancel); worker.terminate(); };
    const cancel = () => { finish(); reject(new DOMException('Отменено', 'AbortError')); };
    const timer = setTimeout(() => { finish(); reject(new Error('Время чтения STL превышено: 5 секунд.')); }, 5000);
    signal.addEventListener('abort', cancel, { once: true });
    worker.onerror = () => { finish(); reject(new Error('Ошибка изолированного просмотрщика STL.')); };
    worker.onmessage = (event: MessageEvent<{ ok: boolean; error?: string } & Omit<ModelData, 'id' | 'name' | 'bytes' | 'sha256'>>) => {
      finish();
      if (!event.data.ok) { reject(new Error(event.data.error)); return; }
      resolve({ id: crypto.randomUUID(), name: file.name, bytes: file.size, sha256, positions: event.data.positions, normals: event.data.normals, dimensions: event.data.dimensions, triangleCount: event.data.triangleCount });
    };
    worker.postMessage(buffer, [buffer]);
  });
}
