import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { calculateSection } from './sectionClient';

class FakeWorker {
  static instances: FakeWorker[] = [];
  onmessage: ((event: { data: unknown }) => void) | null = null;
  onerror: (() => void) | null = null;
  terminate = vi.fn();
  postMessage = vi.fn();
  constructor() { FakeWorker.instances.push(this); }
}
describe('Жизненный цикл расчёта сечения', () => {
  beforeEach(() => { vi.useFakeTimers(); FakeWorker.instances = []; vi.stubGlobal('Worker', FakeWorker); });
  afterEach(() => { vi.useRealTimers(); vi.unstubAllGlobals(); });
  it('предварительная отмена не создаёт worker', async () => {
    const controller = new AbortController(); controller.abort();
    await expect(calculateSection(new Float32Array(9), 0, controller.signal)).rejects.toMatchObject({ name: 'AbortError' });
    expect(FakeWorker.instances).toHaveLength(0);
  });
  it('передаёт копию и не отсоединяет буфер видимой модели', async () => {
    const input = new Float32Array([0,0,0,1,0,1,0,1,1]); const controller = new AbortController();
    const pending = calculateSection(input, .5, controller.signal); const worker = FakeWorker.instances[0];
    const [message, transfer] = worker.postMessage.mock.calls[0] as unknown as [{ positions: Float32Array }, ArrayBuffer[]];
    expect(message.positions).not.toBe(input); expect(message.positions).toEqual(input); expect(transfer[0]).not.toBe(input.buffer);
    controller.abort(); await expect(pending).rejects.toMatchObject({ name: 'AbortError' });
    expect(input.length).toBe(9); expect(worker.terminate).toHaveBeenCalledTimes(1);
  });
  it('по deadline уничтожает worker и игнорирует поздний ответ', async () => {
    const pending = calculateSection(new Float32Array(9), 0, new AbortController().signal);
    const rejection = expect(pending).rejects.toThrow('3 с');
    await vi.advanceTimersByTimeAsync(3000); await rejection;
    const worker = FakeWorker.instances[0]; worker.onmessage?.({ data: { ok: true, result: {} } });
    expect(worker.terminate).toHaveBeenCalledTimes(1);
  });
  it('успешный ответ освобождает worker и таймер', async () => {
    const pending = calculateSection(new Float32Array(9), 0, new AbortController().signal);
    const worker = FakeWorker.instances[0]; const result = { segments: new Float32Array(), status: 'empty' };
    worker.onmessage?.({ data: { ok: true, result } }); expect(await pending).toBe(result);
    expect(worker.terminate).toHaveBeenCalledTimes(1); expect(vi.getTimerCount()).toBe(0);
  });
  it('ошибка worker не оставляет активный расчёт', async () => {
    const pending = calculateSection(new Float32Array(9), 0, new AbortController().signal);
    FakeWorker.instances[0].onerror?.(); await expect(pending).rejects.toThrow('Ошибка потока');
    expect(FakeWorker.instances[0].terminate).toHaveBeenCalledOnce(); expect(vi.getTimerCount()).toBe(0);
  });
  it('отмена предыдущего расчёта не затрагивает следующий', async () => {
    const first = new AbortController(), second = new AbortController();
    const a = calculateSection(new Float32Array(9), 0, first.signal);
    const b = calculateSection(new Float32Array(9), 1, second.signal);
    first.abort(); await expect(a).rejects.toMatchObject({ name: 'AbortError' });
    expect(FakeWorker.instances[1].terminate).not.toHaveBeenCalled();
    second.abort(); await expect(b).rejects.toMatchObject({ name: 'AbortError' });
  });
});
