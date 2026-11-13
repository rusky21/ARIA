import { useEffect, useRef, useState } from 'react';
import { Icon } from './Icon';
import { Viewer } from './Viewer';
import { loadStl } from './model';
import type { ModelData } from './model';
import { MockAdapter } from './mockAdapter';
import { mcpEventSchema } from './contracts';
import type { CatalogSnapshot, GeometryReport, MaterialId, RunScenario, PrinterId, ProfileResolution, ReferenceSliceResult, ReferenceStatus, RunResult, ToolName } from './contracts';
import { applyEvent, initialRun } from './state';
import { validatePhoto } from './photo';
import { desktopBridge, DesktopAdapter } from './desktopBridge';
import { browserCatalog, compatibleProfile } from './catalog';
import { OrientationPanel } from './OrientationPanel';
import { EquipmentPanel } from './EquipmentPanel';
import type { ModelPlacementAnalysis } from './placementContracts';

const defaultPrompt = 'Подготовь деталь к печати. Нужны стабильные размеры и аккуратная поверхность. Покажи параметры и объясни выбор.';
const toolLabels: Record<ToolName, string> = { analyze_geometry: 'Геометрия', resolve_material: 'Материал', slice_engine: 'Слайсинг' };
const tools: ToolName[] = ['analyze_geometry', 'resolve_material', 'slice_engine'];
type QueueItem = { id: string; name: string; result: RunResult };

function GeometrySummary({ report }: { report: GeometryReport }) {
  return <section className="geometry-summary" aria-label="Результат проверки геометрии в C#" data-geometry-report="true">
    <div className="geometry-summary-heading"><Icon name="check" size={14} /><strong>Геометрия модели</strong><span>{report.format.toUpperCase()}</span></div>
    <dl><div><dt>Треугольники</dt><dd>{report.triangleCount.toLocaleString('ru-RU')}</dd></div><div><dt>Габариты, мм</dt><dd>{report.dimensionsMm.map(value => value.toFixed(1)).join(' × ')}</dd></div><div><dt>Замкнутость по рёбрам</dt><dd>{report.topology.closedEdgeManifold ? 'Подтверждена' : 'Не подтверждена'}</dd></div><div><dt>Граничные / неманифолдные рёбра</dt><dd>{report.topology.boundaryEdgeCount} / {report.topology.nonManifoldEdgeCount}</dd></div><div><dt>Несогласованное направление граней</dt><dd>{report.topology.inconsistentWindingEdgeCount}</dd></div><div><dt>Самопересечения</dt><dd>Не проверялись</dd></div></dl>
    <p>Масштаб принят: 1 ед. STL = 1 мм. Проверка рёбер не подтверждает отсутствие самопересечений или пригодность к печати.</p>
    {report.warnings.length > 0 && <ul>{report.warnings.map((warning, index) => <li key={index}>{warning}</li>)}</ul>}
  </section>;
}

function ProfileSummary({ report }: { report: ProfileResolution }) {
  return <section className="geometry-summary profile-summary" aria-label="Подобранный учебный профиль" data-profile-report="true">
    <div className="geometry-summary-heading"><Icon name="settings" size={14} /><strong>{report.profileId === "reference-fff" ? "Учебный профиль · reference FFF" : "Учебный профиль · для демонстрации"}</strong></div>
    <dl><div><dt>Идентификатор</dt><dd>{report.profileId}</dd></div><div><dt>Версия профиля / каталога</dt><dd>{report.profileVersion} / {report.catalogVersion}</dd></div><div><dt>Источник</dt><dd>{report.source}</dd></div><div><dt>SHA-256 профиля</dt><dd title={report.profileSha256}><code>{report.profileSha256.slice(0, 12)}…</code></dd></div><div><dt>Рабочая область, мм</dt><dd>{report.buildVolumeMm.join(' × ')}</dd></div><div><dt>Слой / заполнение</dt><dd>{report.layerHeightMm.toFixed(2)} мм / {report.infillPercent}%</dd></div><div><dt>Сопло / стол</dt><dd>{report.nozzleTemperatureC} / {report.bedTemperatureC} °C</dd></div><div><dt>Единицы STL</dt><dd>1 ед. = 1 мм · подтверждено</dd></div></dl>
    <p>{report.profileId === 'reference-fff' ? 'Фиксированный стендовый профиль для настоящего CLI. Слайсинг выполняется отдельным этапом; физическая печать запрещена.' : 'Профиль учебный. Совместимость с реальным оборудованием не подтверждена; в demo PrusaSlicer не запускается.'}</p>
    {report.warnings.length > 0 && <ul>{report.warnings.map((warning, index) => <li key={index}>{warning}</li>)}</ul>}
  </section>;
}

function ReferenceSummary({ result }: { result: ReferenceSliceResult }) {
  const artifact = result.artifact;
  return <section className="geometry-summary" aria-label="Настоящий reference G-код" data-reference-artifact="true" data-sha256={artifact.sha256}>
    <div className="geometry-summary-heading"><Icon name="check" size={14} /><strong>Настоящий G-код · reference-only</strong></div>
    <dl><div><dt>Слайсер</dt><dd>PrusaSlicer {artifact.slicerVersion}</dd></div><div><dt>Размер / время engine</dt><dd>{(artifact.byteLength / 1024 / 1024).toFixed(2)} МиБ / {(result.elapsedMilliseconds / 1000).toFixed(2)} с</dd></div>
      <div><dt>SHA-256 G-кода</dt><dd><code title={artifact.sha256}>{artifact.sha256.slice(0, 16)}…</code></dd></div><div><dt>Модель / профиль</dt><dd><code title={artifact.modelSha256}>{artifact.modelSha256.slice(0, 10)}…</code> / <code title={artifact.profileSha256}>{artifact.profileSha256.slice(0, 10)}…</code></dd></div></dl>
    <p>Проверен ограниченный reference-диалект. Артефакт хранится в RAM; временные файлы были на диске. Экспорт — учебный, без допуска к физической печати.</p>
  </section>;
}

export function App() {
  const [native] = useState(desktopBridge);
  const [desktopReady, setDesktopReady] = useState(!native);
  const [demoCatalog, setDemoCatalog] = useState<CatalogSnapshot | null>(() => native ? null : structuredClone(browserCatalog));
  const [referenceStatus, setReferenceStatus] = useState<ReferenceStatus | null>(null);
  const [catalogError, setCatalogError] = useState('');
  const [model, setModel] = useState<ModelData | null>(null);
  const [modelLoading, setModelLoading] = useState(false);
  const [fileError, setFileError] = useState('');
  const [material, setMaterial] = useState<MaterialId>('demo-petg');
  const [printer, setPrinter] = useState<PrinterId>('demo-fdm-01');
  const [unitsConfirmed, setUnitsConfirmed] = useState(false);
  const [requirements, setRequirements] = useState(defaultPrompt);
  const [submittedPrompt, setSubmittedPrompt] = useState('');
  const [scenario, setScenario] = useState<RunScenario>('success');
  const [run, setRun] = useState(() => initialRun(1));
  const [queue, setQueue] = useState<QueueItem[]>([]);
  const [photo, setPhoto] = useState<{ name: string; url: string } | null>(null);
  const [showEvents, setShowEvents] = useState(false);
  const [showEquipment, setShowEquipment] = useState(false);
  const [showExplanation, setShowExplanation] = useState(false);
  const [dockTab, setDockTab] = useState<'parameters' | 'gcode' | 'queue'>('parameters');
  const [toast, setToast] = useState('');
  const [placement, setPlacement] = useState<ModelPlacementAnalysis | null>(null);
  const [orientationId, setOrientationId] = useState('');
  const [placementPending, setPlacementPending] = useState(false);
  const [placementError, setPlacementError] = useState('');
  const placementAbort = useRef<AbortController | null>(null);
  const placementApplying = useRef(false);
  const revision = useRef(1);
  const runAbort = useRef<AbortController | null>(null);
  const modelAbort = useRef<AbortController | null>(null);
  const runLock = useRef(false);
  const photoGeneration = useRef(0);
  const stlInput = useRef<HTMLInputElement>(null);
  const photoInput = useRef<HTMLInputElement>(null);
  const chatScroll = useRef<HTMLDivElement>(null);
  const queuePanel = useRef<HTMLElement>(null);
  const composer = useRef<HTMLTextAreaElement>(null);
  const busy = run.status === 'running';
  const parameters = run.reference ?? run.result;
  const stale = !!parameters && parameters.revision !== run.revision;
  const resultReady = run.status === 'succeeded' && !!parameters && !stale;
  const referenceMode = scenario === 'reference';
  const catalog = referenceMode ? referenceStatus?.catalog ?? null : demoCatalog;
  const selectedPrinter = catalog?.printers.find(value => value.id === printer);
  const referenceModelEligible = !!model && model.sha256 === referenceStatus?.modelSha256;
  const alreadyQueued = !!run.result && queue.some(item => item.result.artifactId === run.result!.artifactId);
  const compatible = !!catalog && compatibleProfile(catalog, printer, material);
  const materialLabel = (id: MaterialId) => catalog?.materials.find(value => value.id === id)?.name ?? id;
  const printerLabel = (id: PrinterId) => catalog?.printers.find(value => value.id === id)?.name ?? id;

  function invalidate() {
    clearPlacement();
    revision.current++;
    runAbort.current?.abort();
    setRun(previous => ({ ...initialRun(revision.current), mode: previous.mode, result: previous.result, reference: previous.reference }));
    if (native) void native.invalidate(revision.current).catch(error => setToast(error instanceof Error ? error.message : 'Не удалось подтвердить изменение задания.'));
  }

  function clearPlacement() {
    placementAbort.current?.abort(); placementAbort.current = null;
    if (placementApplying.current) { placementApplying.current = false; setModelLoading(false); }
    setPlacement(null); setOrientationId(''); setPlacementPending(false); setPlacementError('');
  }

  async function analyzePlacement() {
    if (!native || !model || !unitsConfirmed || busy || modelLoading || referenceMode) return;
    clearPlacement(); const controller = new AbortController(); placementAbort.current = controller;
    const expectedRevision = revision.current;
    setPlacementPending(true);
    try {
      const report = await native.analyzePlacement({ modelId: model.id, revision: expectedRevision, printerId: printer, unitsConfirmed: true, clearanceMm: 2 }, controller.signal);
      if (!controller.signal.aborted && revision.current === expectedRevision) setPlacement(report);
    } catch (error) { if (!controller.signal.aborted) setPlacementError(error instanceof Error ? error.message : 'Не удалось рассчитать ориентации.'); }
    finally { if (placementAbort.current === controller) { placementAbort.current = null; setPlacementPending(false); } }
  }

  async function applyPlacement() {
    if (!native || !model || !placement || !orientationId || orientationId === 'axis-00' || busy || modelLoading || placement.revision !== revision.current) return;
    const analysis = placement, selected = orientationId, expectedRevision = analysis.revision + 1;
    const controller = new AbortController(); placementAbort.current?.abort(); placementAbort.current = controller;
    placementApplying.current = true;
    revision.current = expectedRevision;
    runAbort.current?.abort(); setRun(previous => ({ ...initialRun(expectedRevision), result: previous.result, reference: previous.reference, mode: previous.mode }));
    setPlacement(null); setOrientationId(''); setPlacementPending(true); setPlacementError(''); setModelLoading(true);
    try {
      const result = await native.applyPlacement(analysis, selected, controller.signal);
      const loaded = await loadStl(result.file, controller.signal);
      if (!controller.signal.aborted && revision.current === expectedRevision && result.revision === expectedRevision) {
        setModel({ ...loaded, id: result.id }); setUnitsConfirmed(true);
        setToast('Поворот применён к новой копии STL. Выполните подготовку заново.');
      }
    } catch (error) { if (!controller.signal.aborted) {
      setPlacementError(error instanceof Error ? error.message : 'Не удалось применить поворот.');
      // A rejected selection may precede the host's revision increment; synchronize both outcomes.
      void native.invalidate(revision.current).catch(() => setToast('Не удалось подтвердить ревизию. Повторите изменение параметров.'));
    } }
    finally { if (placementAbort.current === controller) { placementAbort.current = null; placementApplying.current = false; setPlacementPending(false); setModelLoading(false); } }
  }

  async function importModel(file?: File, modelId?: string) {
    if (!file) return;
    if (native && !modelId) { setToast('Выберите STL через диалог приложения.'); return; }
    modelAbort.current?.abort();
    const controller = new AbortController();
    modelAbort.current = controller;
    invalidate();
    setUnitsConfirmed(false);
    setModel(null);
    setModelLoading(true);
    setFileError('');
    try { const loaded = await loadStl(file, controller.signal); setModel(modelId ? { ...loaded, id: modelId } : loaded); }
    catch (error) { if (!controller.signal.aborted) setFileError(error instanceof Error ? error.message : 'Ошибка чтения модели.'); }
    finally { if (!controller.signal.aborted) setModelLoading(false); }
  }

  async function importNativeModel(command: 'model.pick' | 'model.demo') {
    if (!native) return;
    modelAbort.current?.abort();
    const controller = new AbortController();
    modelAbort.current = controller;
    setModelLoading(true);
    setFileError('');
    try {
      const selected = await native.model(command, controller.signal);
      if (selected && !controller.signal.aborted) await importModel(selected.file, selected.id);
    } catch (error) { if (!controller.signal.aborted) setFileError(error instanceof Error ? error.message : 'Ошибка импорта.'); }
    finally { if (!controller.signal.aborted) setModelLoading(false); }
  }

  async function loadDemo() {
    if (native) { await importNativeModel('model.demo'); return; }
    modelAbort.current?.abort();
    const controller = new AbortController();
    modelAbort.current = controller;
    invalidate();
    setUnitsConfirmed(false);
    setModel(null);
    setModelLoading(true);
    setFileError('');
    try {
      const response = await fetch('/demo/flange.stl', { signal: controller.signal });
      if (!response.ok) throw new Error('Локальная демо-модель не найдена.');
      const file = new File([await response.arrayBuffer()], 'Втулка_с_фланцем.stl');
      setModel(await loadStl(file, controller.signal));
    } catch (error) { if (!controller.signal.aborted) setFileError(error instanceof Error ? error.message : 'Не удалось открыть демо.'); }
    finally { if (!controller.signal.aborted) setModelLoading(false); }
  }

  useEffect(() => {
    void loadDemo();
    return () => { modelAbort.current?.abort(); runAbort.current?.abort(); placementAbort.current?.abort(); photoGeneration.current++; };
  }, []);
  useEffect(() => {
    if (!native) return;
    const controller = new AbortController();
    void native.connect(controller.signal).then(() => Promise.all([native.catalog(controller.signal), native.referenceStatus(controller.signal)])).then(([snapshot, status]) => {
      if (controller.signal.aborted) return;
      setDemoCatalog(snapshot); setReferenceStatus(status);
      const preferred = snapshot.profiles.find(value => value.printerId === 'demo-fdm-01' && value.materialId === 'demo-petg') ?? snapshot.profiles[0];
      setPrinter(preferred.printerId); setMaterial(preferred.materialId);
      setDesktopReady(true);
    }).catch(error => { if (!controller.signal.aborted) {
      setDesktopReady(false); setDemoCatalog(null);
      setCatalogError(error instanceof Error ? error.message : 'Каталог приложения недоступен.');
    } });
    return () => controller.abort();
  }, [native]);
  useEffect(() => () => { if (photo) URL.revokeObjectURL(photo.url); }, [photo]);
  useEffect(() => { if (chatScroll.current && run.runId) chatScroll.current.scrollTop = chatScroll.current.scrollHeight; }, [run.message, run.tools.length, run.status, run.geometry, run.profile, run.reference]);
  useEffect(() => { if (dockTab === 'queue') queuePanel.current?.scrollIntoView({ block: 'nearest' }); }, [dockTab]);
  useEffect(() => { if (!toast) return; const timer = setTimeout(() => setToast(''), 3500); return () => clearTimeout(timer); }, [toast]);

  async function attachPhoto(file?: File) {
    if (!file) return;
    const generation = ++photoGeneration.current;
    try {
      await validatePhoto(file);
      if (generation !== photoGeneration.current) return;
      setPhoto({ name: file.name, url: URL.createObjectURL(file) });
      invalidate();
    } catch (error) { if (generation === photoGeneration.current) setToast(error instanceof Error ? error.message : 'Ошибка фото.'); }
  }

  async function startRun() {
    if (!model || modelLoading || runLock.current || !requirements.trim() || !desktopReady || !unitsConfirmed || !compatible || (referenceMode && !referenceModelEligible)) return;
    clearPlacement(); runLock.current = true;
    const controller = new AbortController();
    runAbort.current = controller;
    const runId = crypto.randomUUID();
    const request = { runId, modelId: model.id, revision: revision.current, requirements: requirements.trim(), materialId: material, printerId: printer, unitsConfirmed };
    setSubmittedPrompt(request.requirements);
    setDockTab('parameters');
    setRun({ ...initialRun(request.revision, request.modelId), runId, status: 'running', mode: referenceMode ? 'reference' : 'demo' });
    try {
      const adapter = native ? new DesktopAdapter(native, scenario) : new MockAdapter(scenario === 'reference' ? 'success' : scenario, 420, model);
      for await (const raw of adapter.run(request, controller.signal)) {
        const event = mcpEventSchema.parse(raw);
        setRun(previous => applyEvent(previous, event));
      }
    } catch (error) {
      setRun(previous => previous.runId === runId ? { ...previous, status: controller.signal.aborted ? 'cancelled' : 'failed',
        error: controller.signal.aborted ? null : error instanceof Error ? error.message : 'Приложение не завершило подготовку. Запустите сценарий заново.', result: null, reference: null,
        tools: previous.tools.map(tool => tool.status === 'running' ? { ...tool, status: controller.signal.aborted ? 'cancelled' : 'failed' } : tool) } : previous);
    } finally {
      runLock.current = false;
      if (runAbort.current === controller) runAbort.current = null;
    }
  }

  function enqueue() {
    if (!resultReady || !run.result || !model || alreadyQueued) return;
    const item = { id: crypto.randomUUID(), name: model.name, result: run.result };
    setQueue(previous => previous.some(row => row.result.artifactId === item.result.artifactId) ? previous : [...previous, item].slice(-20));
    setDockTab('queue');
    setToast('Задание добавлено в демонстрационную очередь.');
  }

  async function downloadReport() {
    if (!resultReady || !parameters || !model) return;
    const report = { product: 'ARIA Additive', mode: run.reference ? 'reference-only' : native ? 'host-catalog-demo' : 'mock', notice: run.reference ? 'Настоящий reference G-код, не для физической печати. JSON сформирован renderer и не является host-аудитом.' : 'Демонстрационный отчёт. G-код не создан; для печати не предназначен.', model: { modelId: model.id, sha256: model.sha256, name: model.name, dimensionsMm: model.dimensions, triangleCount: model.triangleCount }, unitsConfirmed, geometry: run.geometry, profile: run.profile, requirements, result: parameters };
    if (native) {
      try { await native.request('report.save', { report }); }
      catch (error) { setToast(error instanceof Error ? error.message : 'Не удалось сохранить отчёт.'); }
      return;
    }
    const url = URL.createObjectURL(new Blob([JSON.stringify(report, null, 2)], { type: 'application/json' }));
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = 'aria-demo-report.json';
    anchor.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  async function saveGcode() {
    if (!native || !resultReady || !run.reference) return;
    try { if (await native.saveArtifact(run.reference)) setToast('Учебный G-код сохранён. Физическая печать не разрешена.'); }
    catch (error) { setToast(error instanceof Error ? error.message : 'Не удалось сохранить G-код.'); }
  }

  function selectScenario(value: RunScenario) {
    if (value === 'reference' && (!native || !referenceStatus?.available)) return;
    setScenario(value);
    const snapshot = value === 'reference' ? referenceStatus?.catalog : demoCatalog;
    if (snapshot) { const preferred = snapshot.profiles.find(profile => profile.materialId === 'demo-petg') ?? snapshot.profiles[0]; setPrinter(preferred.printerId); setMaterial(preferred.materialId); }
    invalidate();
  }

  function resetTask() {
    modelAbort.current?.abort();
    photoGeneration.current++;
    invalidate();
    setModel(null);
    setUnitsConfirmed(false);
    setModelLoading(false);
    setPhoto(null);
    setFileError('');
    setRequirements(defaultPrompt);
    setSubmittedPrompt('');
    setRun(initialRun(revision.current));
    setDockTab('parameters');
    setToast('Новое задание создано. Демо-очередь сохранена в памяти.');
  }

  return <div className="app-shell" data-desktop-ready={native && desktopReady ? 'true' : 'false'}>
    <aside className="rail" aria-label="Навигация">
      <div className="brand-mark" aria-label="ARIA"><Icon name="layers" size={25} /></div>
      <button className="rail-button active" aria-label="Подготовка детали" title="Подготовка детали" onClick={() => composer.current?.focus()}><Icon name="cube" size={22} /></button>
      <button className="rail-button" aria-label="Подключение оборудования" title="Подключение оборудования" onClick={() => setShowEquipment(true)}><Icon name="network" size={21} /></button>
      <button className="rail-button" aria-label="Очередь заданий" title="Очередь заданий" onClick={() => setDockTab('queue')}><Icon name="printer" size={21} />{queue.length > 0 && <b>{queue.length}</b>}</button>
      <button className={showEvents ? 'rail-button active' : 'rail-button'} aria-label="Журнал событий" title="Журнал событий" aria-pressed={showEvents} onClick={() => setShowEvents(value => !value)}><Icon name="layers" size={21} /></button>
      <div className="rail-bottom"><span className="rail-status" title="Учебный контур · без физической печати"><Icon name="shield" size={20} /></span><span className="avatar">Т</span></div>
    </aside>
    <div className="workspace">
      <header className="topbar">
        <div className="brand-name">ARIA <span>Additive</span></div>
        <nav className="topbar-nav" aria-label="Рабочие области"><button className="current" onClick={() => composer.current?.focus()}>Подготовка</button><button onClick={() => setDockTab('queue')}>Демо-очередь <span>{queue.length.toString().padStart(2, '0')}</span></button></nav>
        <div className="topbar-right"><span className="local-badge"><span className="dot" />{native ? referenceMode ? 'Локально · CLI' : 'Локально · демо' : 'Демо-просмотр'}</span><button className="button secondary compact" onClick={resetTask}><span className="plus">+</span> Новое задание</button></div>
      </header>
      <main>
        <div className="workbench">
          <section className="model-panel" aria-label="Рабочее поле модели">
            <div className="model-panel-heading"><div><h1>Подготовка модели</h1><span>{model ? 'Осмотрите деталь и проверьте масштаб' : 'Откройте STL, чтобы начать работу'}</span></div><span className="file-type">STL</span></div>
            <Viewer model={model} loading={modelLoading} unitsConfirmed={unitsConfirmed} orientation={placement?.candidates.find(c => c.orientationId === orientationId) ?? null} />
              <section className="inputs-panel model-selection" aria-label="Выбранная модель" data-model-id={model?.id} data-model-sha256={model?.sha256}>
                <div className="model-file-row"><span className="model-file-icon"><Icon name="file" size={21} /></span><div className="model-file-info"><h2 className="model-name" title={model?.name}>{model?.name ?? 'Модель не выбрана'}</h2>
                <dl className="selection-stats"><div><dt className="sr-only">Габариты</dt><dd>{model ? `${model.dimensions.map(value => value.toFixed(1)).join(' × ')} ${unitsConfirmed ? 'мм' : 'ед. STL'}` : '—'}</dd></div><div><dt className="sr-only">Треугольники</dt><dd>{model ? `${model.triangleCount.toLocaleString('ru-RU')} граней` : '—'}</dd></div><div><dt className="sr-only">Размер STL</dt><dd>{model ? `${(model.bytes / 1024).toFixed(1)} КиБ` : '—'}</dd></div></dl></div>
                <input ref={stlInput} type="file" accept=".stl" className="sr-only" aria-label="Загрузить STL" onChange={event => { void importModel(event.target.files?.[0]); event.target.value = ''; }} />
                <div className="model-import-actions"><button className="button secondary" disabled={modelLoading} onClick={() => native ? void importNativeModel('model.pick') : stlInput.current?.click()}><Icon name="upload" size={15} /> Открыть STL</button><button className="text-link" disabled={modelLoading} onClick={() => void loadDemo()}>Демо</button></div></div>
                <div className="model-file-options">
                <label className="units-confirmation"><input type="checkbox" aria-label="Подтвердить миллиметры" checked={unitsConfirmed} disabled={!model || modelLoading} onChange={event => { setUnitsConfirmed(event.target.checked); invalidate(); }} /><span>1 единица STL = 1 мм</span></label>
                <details className="model-details"><summary>Файл и фото {photo && <span className="dot" />}</summary><p className="field-note">STL не хранит единицы. Подтвердите миллиметры для каждой модели. Лимит: 5 МиБ / 100 000 треугольников.</p>
                  <input ref={photoInput} type="file" accept=".png,.jpg,.jpeg" className="sr-only" aria-label="Прикрепить фото" onChange={event => { void attachPhoto(event.target.files?.[0]); event.target.value = ''; }} />
                  {photo ? <div className="photo-preview"><img src={photo.url} alt="Приложенное фото детали" onError={() => { setPhoto(null); invalidate(); setToast('Не удалось декодировать изображение.'); }} /><span title={photo.name}>{photo.name}</span><button className="icon-button" aria-label="Удалить фото" onClick={() => { photoGeneration.current++; setPhoto(null); invalidate(); }}><Icon name="close" size={15} /></button></div> : <button className="photo-upload" onClick={() => photoInput.current?.click()}><Icon name="image" size={16} /> Приложить PNG / JPEG <span>+</span></button>}
                  <p className="field-note">Фото — только предпросмотр в памяти. Анализ дефектов пока недоступен.</p>
                </details></div>
                {fileError && <p className="inline-error" role="alert">{fileError}</p>}
              </section>
          </section>

          <section className="panel chat-panel" aria-label="Инспектор задания">
            <div className="panel-heading"><h2>Параметры задания</h2><span className="mock-badge">{referenceMode ? 'CLI' : 'Демо'}</span></div>
            <div className="inspector-scroll">
              <div className="inputs-content">
                <label className="section-label" htmlFor="scenario">Сценарий</label><select id="scenario" value={scenario} disabled={busy} onChange={event => selectScenario(event.target.value as RunScenario)}><option value="success">Демо: успешная подготовка</option>{native && <option value="reference" disabled={!referenceStatus?.available}>MCP → CLI · учебная деталь</option>}<option value="material_error">Ошибка материала</option><option value="slice_timeout">Таймаут слайсинга</option></select>
                <div className="profile-fields"><div><label className="section-label" htmlFor="material">Материал</label><select id="material" value={catalog ? material : ''} disabled={!desktopReady || !catalog} onChange={event => { setMaterial(event.target.value as MaterialId); invalidate(); }}>{catalog ? catalog.materials.map(value => <option value={value.id} key={value.id}>{value.name}</option>) : <option value="">Загрузка…</option>}</select></div><div><label className="section-label" htmlFor="printer">Принтер</label><select id="printer" aria-describedby="printer-volume" title={selectedPrinter?.name} value={catalog ? printer : ''} disabled={!desktopReady || !catalog} onChange={event => { setPrinter(event.target.value as PrinterId); invalidate(); }}>{catalog ? catalog.printers.map(value => <option value={value.id} key={value.id} title={value.name + ' / ' + value.buildVolumeMm.join(' × ')} disabled={!compatibleProfile(catalog, value.id, material)}>{value.name.split(' · ')[0].replace(/^Учебный /, '')}{compatibleProfile(catalog, value.id, material) ? '' : ' · нет профиля'}</option>) : <option value="">Загрузка…</option>}</select></div></div>
                <p id="printer-volume" className="field-note">Рабочая область: {selectedPrinter ? `${selectedPrinter.buildVolumeMm.join(' × ')} мм` : '—'}</p>
                {catalogError && <p className="inline-error" role="alert">Каталог не загружен. {catalogError}</p>}
                {catalog && !compatible && <p className="inline-error" role="status">Для {materialLabel(material)} и {printerLabel(printer)} нет учебного профиля. Выберите совместимое сочетание.</p>}
                {referenceMode && !referenceModelEligible && <p className="inline-error">Для настоящего CLI откройте встроенную демо-деталь.</p>}
              </div>
              <OrientationPanel analysis={placement} selectedId={orientationId} pending={placementPending} error={placementError}
                disabled={busy || modelLoading} available={!!native && !!model && unitsConfirmed && !referenceMode}
                onAnalyze={() => void analyzePlacement()} onSelect={setOrientationId} onApply={() => void applyPlacement()} />
              <form className="composer" onSubmit={event => { event.preventDefault(); if (busy) runAbort.current?.abort(); else void startRun(); }}>
                <div className="composer-label"><label htmlFor="requirements">Требования технолога</label><span>{requirements.length}/4000</span></div><textarea ref={composer} id="requirements" value={requirements} maxLength={4000} onChange={event => { setRequirements(event.target.value); invalidate(); }} placeholder="Материал, нагрузка, качество поверхности…" rows={3} />
                <div className="composer-bottom"><span>{!desktopReady ? 'Ожидаем каталог' : !model ? 'Откройте модель' : !unitsConfirmed ? 'Подтвердите миллиметры' : !compatible ? 'Выберите совместимый профиль' : referenceMode ? 'Фиксированный reference-профиль' : 'Учебный профиль'}</span><button className={busy ? 'send-button cancel' : 'send-button'} type="submit" disabled={!busy && (!model || modelLoading || !requirements.trim() || !desktopReady || !unitsConfirmed || !compatible || (referenceMode && !referenceModelEligible))} aria-label={busy ? 'Отменить выполнение' : 'Подготовить печать'}><span>{busy ? 'Отменить' : 'Подготовить'}</span><Icon name={busy ? 'stop' : 'arrow'} size={16} /></button></div>
              </form>
              <div ref={chatScroll} className="chat-scroll" aria-live="polite" aria-relevant="additions text">
                <div className="assistant-intro"><h3>Ход подготовки</h3></div>
                <div className="chat-context"><span className="dot" />{native ? referenceMode ? 'Локальные MCP-инструменты · без AI' : 'Демо-подготовка · без AI' : 'Браузерный mock · без AI-сервера'}</div>
                <div className="tool-list">{tools.map((name, index) => { const tool = run.tools.find(item => item.name === name); return <div key={name} className={`tool-card ${tool?.status ?? 'pending'}`}><div className="tool-card-top"><span><span className="tool-number">{tool?.status === 'running' ? <span className="spinner small" /> : tool?.status === 'succeeded' ? <Icon name="check" size={13} /> : tool?.status === 'failed' || tool?.status === 'cancelled' ? <Icon name="close" size={13} /> : `0${index + 1}`}</span><strong>{toolLabels[name]}</strong></span><span className="tool-status">{tool?.status === 'running' ? referenceMode ? 'В работе' : `${tool.progress}%` : tool?.status === 'succeeded' ? 'Готово' : tool?.status === 'failed' ? 'Ошибка' : tool?.status === 'cancelled' ? 'Отменено' : 'Ожидание'}</span></div>{tool && <><div className="tool-progress" aria-hidden="true"><i style={{ width: `${tool.progress}%` }} /></div><p>{tool.message}</p></>}</div>; })}</div>
                {submittedPrompt && <details className="prompt-disclosure"><summary>Отправленные требования</summary><p>{submittedPrompt}</p></details>}
                {run.message && <div className="assistant-message"><span className="message-label">ОТВЕТ ARIA</span><p>{run.message}{busy && <span className="typing-caret" />}</p></div>}
                {(run.geometry || run.profile) && <details className="report-disclosure"><summary>Отчёты проверки <Icon name="file" size={13} /></summary>{run.geometry && <GeometrySummary report={run.geometry} />}{run.profile && <ProfileSummary report={run.profile} />}</details>}
                {run.error && <div className="inline-error" role="alert">{run.error}<button className="text-link" onClick={() => void startRun()}>Повторить сценарий <Icon name="rotate" size={14} /></button></div>}
                {run.status === 'cancelled' && <p className="field-note" role="status">Выполнение отменено. Можно запустить заново.</p>}
              </div>
              <details className="runtime-disclosure"><summary>О маршруте и ограничениях</summary><p className="field-note">{native ? referenceMode ? 'Настоящий PrusaSlicer создаёт G-код только для встроенной учебной детали. Требования и фото не меняют фиксированный профиль.' : 'Геометрия и учебный профиль проверяются в C#. Слайсинг имитируется.' : 'Маршрут в браузере полностью имитируется.'}</p><p className="field-note">Учебный каталог {catalog?.version ?? 'загружается'}. Совместимость с реальным оборудованием не подтверждена. Физический запуск отключён.</p>{native && <p className="field-note" data-reference-status="true">{referenceStatus?.message ?? 'Проверяем комплект CLI…'}</p>}</details>
            </div>
          </section>
        </div>

        <section className="panel result-panel" aria-label="Результат подготовки">
          <div className="dock-heading"><div className="dock-tabs" role="tablist" aria-label="Результаты задания" onKeyDown={event => {
            const tabs = ['parameters', 'gcode', 'queue'] as const;
            let next = tabs.indexOf(dockTab);
            if (event.key === 'ArrowRight') next = (next + 1) % tabs.length;
            else if (event.key === 'ArrowLeft') next = (next + tabs.length - 1) % tabs.length;
            else if (event.key === 'Home') next = 0;
            else if (event.key === 'End') next = tabs.length - 1;
            else return;
            event.preventDefault(); setDockTab(tabs[next]); document.getElementById(`tab-${tabs[next]}`)?.focus();
          }}>{([{ id: 'parameters', label: 'Параметры профиля' }, { id: 'gcode', label: 'G-код' }, { id: 'queue', label: `Демо-очередь · ${queue.length.toString().padStart(2, '0')}` }] as const).map(tab => <button key={tab.id} type="button" id={`tab-${tab.id}`} role="tab" aria-selected={dockTab === tab.id} aria-controls={`dock-${tab.id}`} tabIndex={dockTab === tab.id ? 0 : -1} onClick={() => setDockTab(tab.id)}>{tab.label}</button>)}</div><span className={stale ? 'stale-badge' : 'tiny-label'}>{stale ? 'РЕЗУЛЬТАТ УСТАРЕЛ' : busy ? 'ВЫПОЛНЕНИЕ' : run.reference ? 'REFERENCE-ONLY' : run.result ? 'ДЕМОНСТРАЦИЯ' : 'ОЖИДАНИЕ'}</span></div>
          <div id="dock-parameters" role="tabpanel" aria-labelledby="tab-parameters" hidden={dockTab !== 'parameters'} className="result-body">
            <div className={`parameter-grid ${stale ? 'is-stale' : ''}`}><div><span>Высота слоя</span><strong>{parameters ? parameters.layerHeightMm.toFixed(2).replace('.', ',') : '—'}<small> мм</small></strong></div><div><span>Заполнение</span><strong>{parameters?.infillPercent ?? '—'}<small> %</small></strong><div className="segmented-meter" aria-hidden="true">{Array.from({ length: 20 }, (_, index) => <i key={index} className={parameters && index < parameters.infillPercent / 5 ? 'filled' : ''} />)}</div></div><div><span>Температура сопла</span><strong>{parameters?.nozzleTemperatureC ?? '—'}<small> °C</small></strong></div><div><span>Температура стола</span><strong>{parameters?.bedTemperatureC ?? '—'}<small> °C</small></strong></div></div>
            <button className="explanation-toggle" onClick={() => setShowExplanation(value => !value)} aria-expanded={showExplanation}>Обоснование профиля <span>{showExplanation ? '−' : '+'}</span></button>{showExplanation && <p className="explanation">{parameters?.explanation ?? 'Обоснование появится после подготовки. Профили учебные; параметры реального оборудования должен подтвердить технолог.'}</p>}
          </div>
          <div id="dock-gcode" role="tabpanel" aria-labelledby="tab-gcode" hidden={dockTab !== 'gcode'} className="gcode-body">{run.reference ? <ReferenceSummary result={run.reference} /> : <div className="dock-empty"><Icon name="file" size={22} /><div><strong>{run.result ? 'Демо не создаёт G-код' : 'G-код ещё не создан'}</strong><p>{native ? 'Выберите маршрут «Настоящий CLI» и встроенную учебную деталь.' : 'Настоящий CLI доступен в настольном приложении.'}</p></div></div>}</div>
          <section ref={queuePanel} id="dock-queue" role="tabpanel" aria-labelledby="tab-queue" hidden={dockTab !== 'queue'} className="queue-panel"><div className="queue-body">{queue.length ? queue.map(item => <div className="queue-item" key={item.id}><span className="queue-item-icon"><Icon name="cube" size={18} /></span><div><strong title={item.name}>{item.name}</strong><span>{demoCatalog?.printers.find(value => value.id === item.result.printerId)?.name ?? item.result.printerId} · {demoCatalog?.materials.find(value => value.id === item.result.materialId)?.name ?? item.result.materialId} · демо</span></div><button className="icon-button" aria-label={`Удалить задание ${item.name}`} title="Удалить из демо-очереди" onClick={() => setQueue(previous => previous.filter(row => row.id !== item.id))}><Icon name="close" size={16} /></button></div>) : <div className="dock-empty"><Icon name="printer" size={23} /><div><strong>Демонстрационная очередь пуста</strong><p>Задания хранятся в памяти. Физический запуск отключён.</p></div></div>}</div></section>
          {stale && <p className="inline-error stale-notice" role="status">Входные данные изменились. Выполните подготовку заново.</p>}
          <div className="result-actions"><span><Icon name="file" size={14} />{run.reference ? `${(run.reference.artifact.byteLength / 1024 / 1024).toFixed(2)} МиБ · ${(run.reference.elapsedMilliseconds / 1000).toFixed(2)} с расчёта · reference-only` : 'Учебный контур · физическая печать отключена'}</span><button className="button secondary compact" disabled={!resultReady} onClick={downloadReport}><Icon name="download" size={14} /> Отчёт JSON</button><button className="button secondary compact" data-gcode-save="true" disabled={!native || !resultReady || !run.reference} onClick={() => void saveGcode()}><Icon name="download" size={14} /> Сохранить G-код</button><button className="button primary compact" disabled={!resultReady || !run.result || alreadyQueued} onClick={enqueue}>{alreadyQueued ? <><Icon name="check" size={14} /> В очереди</> : <>В демо-очередь <Icon name="arrow" size={14} /></>}</button></div>
        </section>
        <footer className="workspace-footer"><span>ARIA Additive <i>·</i> Подготовка 3D-печати</span><div><span>{referenceMode ? 'Reference FFF · физическая печать отключена' : 'Демонстрационный режим'}</span><button onClick={() => setShowEvents(value => !value)} aria-expanded={showEvents}>События <span>{run.events.length.toString().padStart(2, '0')}</span></button></div></footer>
        {showEvents && <section className="panel events-panel"><div className="panel-heading"><h2><Icon name="layers" size={15} /> События адаптера</h2><span className="tiny-label">ПОСЛЕДНИЕ 120 · RAM</span></div><div className="events-list">{run.events.length ? run.events.map(event => <div key={event.eventId}><span>{event.sequence.toString().padStart(2, '0')}</span><time>{new Date(event.timestamp).toLocaleTimeString('ru-RU')}</time><code>{event.type}</code><span>{'toolName' in event.payload ? event.payload.toolName : `Ревизия ${event.revision}`}</span></div>) : <p className="field-note">События появятся после запуска подготовки.</p>}</div></section>}
      </main>
    </div>
    {showEquipment && <EquipmentPanel native={native} onClose={() => setShowEquipment(false)} />}
    {toast && <div role="status" className="toast"><Icon name="shield" size={17} />{toast}<button className="icon-button" aria-label="Закрыть уведомление" onClick={() => setToast('')}><Icon name="close" size={16} /></button></div>}
  </div>;
}
