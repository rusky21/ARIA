import type { SectionResult } from './sectionGeometry';
import { MAX_TRIANGLES } from './stlValidation';

// Each request has its own worker: superseded work is actually terminated, not just hidden.
export function calculateSection(positions: Float32Array, z: number, signal: AbortSignal): Promise<SectionResult> {
  if (signal.aborted) return Promise.reject(new DOMException('Отменено', 'AbortError'));
  if (positions.length > MAX_TRIANGLES * 9) return Promise.reject(new Error('Превышен лимит геометрии.'));
  return new Promise((resolve, reject) => {
    const worker = new Worker(new URL('./section.worker.ts', import.meta.url), { type: 'module' });
    let settled = false;
    const finish = (error?: Error, result?: SectionResult) => {
      if (settled) return;
      settled = true; clearTimeout(timer); signal.removeEventListener('abort', cancel); worker.terminate();
      if (error) reject(error); else resolve(result!);
    };
    const cancel = () => finish(new DOMException('Отменено', 'AbortError'));
    const timer = setTimeout(() => finish(new Error('Сечение: превышено время расчёта (3 с).')), 3000);
    signal.addEventListener('abort', cancel, { once: true });
    worker.onerror = () => finish(new Error('Ошибка потока расчёта сечения.'));
    worker.onmessage = (event: MessageEvent<{ ok: boolean; result?: SectionResult; error?: string }>) => {
      if (!event.data.ok || !event.data.result) finish(new Error(event.data.error ?? 'Ошибка сечения.'));
      else finish(undefined, event.data.result);
    };
    try {
      const copy = positions.slice(); // Never transfer/detach geometry owned by the visible model.
      worker.postMessage({ positions: copy, z }, [copy.buffer]);
    } catch { finish(new Error('Не удалось запустить расчёт сечения.')); }
  });
}
