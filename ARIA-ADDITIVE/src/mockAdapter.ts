import { mcpEventSchema, profileResolutionSchema, runRequestSchema } from './contracts';
import type { AdditiveAdapter, McpEvent, MockScenario, ProfileResolution, RunRequest, ToolName } from './contracts';
import { assertProfileBinding, browserCatalog } from './catalog';

function delay(ms: number, signal: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    if (signal.aborted) { reject(new DOMException('Отменено', 'AbortError')); return; }
    const cancel = () => { clearTimeout(timer); reject(new DOMException('Отменено', 'AbortError')); };
    const timer = setTimeout(() => { signal.removeEventListener('abort', cancel); resolve(); }, ms);
    signal.addEventListener('abort', cancel, { once: true });
  });
}

export class MockAdapter implements AdditiveAdapter {
  readonly mode = 'mock' as const;

  constructor(private readonly scenario: MockScenario = 'success', private readonly stepMs = 420,
    private readonly model?: { sha256: string; dimensions: [number, number, number] }) {}

  async *run(input: RunRequest, signal: AbortSignal): AsyncIterable<McpEvent> {
    const request = runRequestSchema.parse(input);
    let sequence = 0;
    let profile: ProfileResolution | null = null;
    const emit = (type: McpEvent['type'], payload: unknown): McpEvent => mcpEventSchema.parse({
      schemaVersion: 1, eventId: crypto.randomUUID(), runId: request.runId,
      sequence: ++sequence, timestamp: new Date().toISOString(), revision: request.revision, type, payload,
    });
    const tools: { name: ToolName; progress: string; summary: string }[] = [
      { name: 'analyze_geometry', progress: 'Проверка демонстрационного сценария', summary: 'Сценарий проверки геометрии завершён. Производственная валидация требует бэкенда.' },
      { name: 'resolve_material', progress: 'Чтение локального демонстрационного профиля', summary: request.materialId === 'demo-petg' ? 'Выбран демонстрационный профиль PETG.' : 'Выбран демонстрационный профиль PLA.' },
      { name: 'slice_engine', progress: 'Симуляция этапа слайсинга', summary: 'Подготовлена карточка параметров. PrusaSlicer не запускался.' },
    ];
    try {
      if (signal.aborted) { yield emit('run.cancelled', {}); return; }
      yield emit('run.started', {});
      yield emit('message.delta', { text: 'Подготовлю демонстрационный маршрут: геометрия → материал → слайсинг. ' });
      for (const tool of tools) {
        const toolCallId = crypto.randomUUID();
        const identity = { toolCallId, toolName: tool.name };
        yield emit('tool.started', identity);
        for (const progress of [20, 55, 85]) {
          await delay(this.stepMs, signal);
          yield emit('tool.progress', { ...identity, progress, message: tool.progress });
        }
        if ((tool.name === 'resolve_material' && this.scenario === 'material_error') ||
            (tool.name === 'slice_engine' && this.scenario === 'slice_timeout')) {
          const code = tool.name === 'resolve_material' ? 'MATERIAL_UNAVAILABLE' : 'SLICE_TIMEOUT';
          const message = code === 'MATERIAL_UNAVAILABLE' ? 'Симуляция: профиль материала недоступен.' : 'Симуляция: превышено время слайсинга.';
          yield emit('tool.failed', { ...identity, code, message });
          yield emit('run.failed', { message });
          return;
        }
        if (tool.name === 'resolve_material') {
          const descriptor = browserCatalog.profiles.find(value => value.materialId === request.materialId && value.printerId === request.printerId);
          const printer = browserCatalog.printers.find(value => value.id === request.printerId);
          const volumeExceeded = printer && this.model?.dimensions.some((value, index) => value > printer.buildVolumeMm[index]);
          const rejection = !request.unitsConfirmed ? { code: 'UNITS_UNCONFIRMED', message: 'Подтвердите, что одна единица STL равна одному миллиметру.' } :
            !descriptor || !printer ? { code: 'PROFILE_REJECTED', message: 'В учебном каталоге нет профиля для выбранного оборудования и материала.' } :
              volumeExceeded ? { code: 'BUILD_VOLUME_EXCEEDED', message: 'Габариты модели превышают рабочую область. Автоматический поворот не выполняется.' } : null;
          if (rejection) {
            yield emit('tool.failed', { ...identity, ...rejection });
            yield emit('run.failed', { message: rejection.message });
            return;
          }
          const petg = request.materialId === 'demo-petg';
          profile = profileResolutionSchema.parse({
            modelId: request.modelId, modelSha256: this.model?.sha256 ?? '0'.repeat(64), profileId: descriptor!.id,
            profileVersion: descriptor!.version, profileSha256: descriptor!.sha256, catalogVersion: browserCatalog.version,
            printerId: request.printerId, materialId: request.materialId, simulated: true, source: descriptor!.source,
            unitsConfirmed: true, buildVolumeMm: printer!.buildVolumeMm, layerHeightMm: 0.2, infillPercent: 30,
            nozzleTemperatureC: petg ? 240 : 210, bedTemperatureC: petg ? 80 : 60,
            warnings: ['Браузерный mock: SHA-256 профиля синтетический, INI не проверялся. Серверная проверка геометрии и PrusaSlicer не запускались.'],
          });
          assertProfileBinding(request, profile, browserCatalog, profile.modelSha256);
          yield emit('profile.resolved', profile);
        }
        yield emit('tool.completed', { ...identity, summary: tool.summary });
      }
      if (!profile) throw new Error('Демонстрационный профиль не сформирован.');
      const petg = request.materialId === 'demo-petg';
      yield emit('artifact.created', {
        artifactId: crypto.randomUUID(), modelId: request.modelId, revision: request.revision,
        materialId: request.materialId, printerId: request.printerId, simulated: true,
        profileId: profile.profileId, profileSha256: profile.profileSha256,
        layerHeightMm: 0.2, infillPercent: 30, nozzleTemperatureC: petg ? 240 : 210,
        bedTemperatureC: petg ? 80 : 60,
        explanation: `Профиль ${petg ? 'PETG' : 'PLA'}: слой 0,20 мм и заполнение 30% иллюстрируют баланс детализации и расхода материала. Это фиксированные учебные значения, а не оптимизация требований или расчёт прочности. Прикреплённые фото в этом режиме не анализируются. Перед печатью нужны проверенный профиль оборудования, реальный слайсинг и решение технолога.`,
      });
      for (const text of ['Демонстрационный профиль готов. ', 'Параметры и объяснение доступны под просмотрщиком. ', 'Можно добавить задание в локальную демо-очередь.']) {
        await delay(this.stepMs / 2, signal);
        yield emit('message.delta', { text });
      }
      yield emit('run.completed', {});
    } catch (error) {
      if (signal.aborted) { yield emit('run.cancelled', {}); return; }
      throw error;
    }
  }
}
