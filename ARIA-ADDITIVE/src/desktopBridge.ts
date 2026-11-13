import { z } from 'zod';
import { catalogSnapshotSchema, geometryReportSchema, mcpEventSchema, referenceStatusSchema, runRequestSchema } from './contracts';
import type { AdditiveAdapter, CatalogSnapshot, GeometryReport, McpEvent, RunScenario, ProfileResolution, RunRequest, ReferenceSliceResult, ReferenceStatus } from './contracts';
import { assertProfileBinding, referenceMatchesProfile, resultMatchesProfile } from './catalog';
import { sliceArtifactSchema } from './productionContracts';
import { modelPlacementAnalysisSchema, modelPlacementRequestSchema } from './placementContracts';
import type { ModelPlacementAnalysis, ModelPlacementRequest } from './placementContracts';
import { discoveryScopeSchema, discoveryStateSchema, discoveryReportSchema, discoveryScanRequestSchema, discoveryChangedNoticeSchema } from './discoveryContracts';
import type { DiscoveryScope } from './discoveryContracts';
import { mdnsStateSchema, mdnsScopeSchema, mdnsBrowseRequestSchema, mdnsReportSchema, mdnsAdoptRequestSchema } from './mdnsContracts';
import type { MdnsScope, MdnsReport } from './mdnsContracts';
import { equipmentPassportRequestSchema, equipmentPassportSchema, equipmentReviewRequestSchema } from './equipmentPassportContracts';
import type { EquipmentPassport } from './equipmentPassportContracts';
import {equipmentInspectRequestSchema,equipmentInspectCancelSchema,equipmentInspectReportSchema} from './equipmentInspectionContracts';

export interface NativeTransport {
  postMessage(value: unknown): void;
  addEventListener(type: 'message', listener: (event: MessageEvent<unknown>) => void): void;
  removeEventListener(type: 'message', listener: (event: MessageEvent<unknown>) => void): void;
}

declare global { interface Window { chrome?: { webview?: NativeTransport } } }

const replySchema = z.object({ version: z.literal(1), requestId: z.string().uuid(),
  kind: z.enum(['result', 'accepted', 'event', 'end', 'error']), payload: z.unknown(),
  error: z.object({ code: z.string().max(80), message: z.string().max(1000) }).strict().nullable().optional(),
}).strict();
const nativeModelSchema = z.object({ modelId: z.string().uuid(), name: z.string().max(180),
  sha256: z.string().regex(/^[a-f0-9]{64}$/), contentBase64: z.string().max(7 * 1024 * 1024),
  geometry: geometryReportSchema,
}).strict().superRefine((model, context) => {
  if (model.geometry.modelId !== model.modelId || model.geometry.sha256 !== model.sha256) {
    context.addIssue({ code: z.ZodIssueCode.custom, message: 'Отчёт геометрии не соответствует модели.' });
  }
});

export class DesktopBridge {
  private disposed = false;
  private snapshot: CatalogSnapshot | null = null;
  private referenceSnapshot: CatalogSnapshot | null = null;
  private referenceAvailable = false;
  private invalidation: Promise<void> | null = null;
  private latestRevision = 1;
  private readonly modelHashes = new Map<string, string>();
  private readonly pending = new Map<string, (reply: z.infer<typeof replySchema>) => void>();
  private readonly discoveryListeners = new Set<() => void>();
  private readonly receive = (event: MessageEvent<unknown>) => {
    if (discoveryChangedNoticeSchema.safeParse(event.data).success) { this.discoveryListeners.forEach(listener=>listener()); return; }
    const parsed = replySchema.safeParse(event.data);
    if (parsed.success) this.pending.get(parsed.data.requestId)?.(parsed.data);
  };

  constructor(private readonly transport: NativeTransport, private readonly timeoutMs = 120_000) {
    transport.addEventListener('message', this.receive);
  }

  async connect(signal: AbortSignal): Promise<void> {
    z.object({ desktop: z.literal(true), mode: z.literal('host-catalog-demo'), bridgeVersion: z.literal(1) }).strict()
      .parse(await this.request('session.info', {}, signal));
  }

  async discoveryState(signal: AbortSignal) { return discoveryStateSchema.parse(await this.request('discovery.state',{},signal)); }
  async equipmentPassport(input:DiscoveryScope,targetId:string,signal:AbortSignal) {
    const scope=discoveryScopeSchema.parse(input),request=equipmentPassportRequestSchema.parse({scopeId:scope.scopeId,targetId});
    if(!scope.targets.some(t=>t.targetId===targetId))throw new Error('Кандидат отсутствует в области.');
    const passport=equipmentPassportSchema.parse(await this.request('equipment.passport',request,signal));
    this.assertPassport(scope,targetId,passport);
    return passport;
  }
  async reviewEquipment(input:DiscoveryScope,value:EquipmentPassport,signal:AbortSignal){
    const scope=discoveryScopeSchema.parse(input),base=equipmentPassportSchema.parse(value);
    this.assertPassport(scope,base.targetId,base);
    const request=equipmentReviewRequestSchema.parse({scopeId:scope.scopeId,targetId:base.targetId,expectedGeneration:base.generation});
    const passport=equipmentPassportSchema.nullable().parse(await this.request('equipment.review',request,signal));
    if(passport){this.assertPassport(scope,base.targetId,passport);if(passport.generation<=base.generation||Date.parse(passport.evaluatedAt)<Date.parse(base.evaluatedAt))
      throw new Error('Уточнение не соответствует открытой версии паспорта.');}
    return passport;
  }
  private assertPassport(scope:DiscoveryScope,targetId:string,passport:EquipmentPassport){
    if(!scope.targets.some(t=>t.targetId===targetId)||passport.targetId!==targetId||Date.parse(passport.evaluatedAt)<Date.parse(scope.createdAt)||Date.parse(passport.evaluatedAt)>=Date.parse(scope.expiresAt)||
      passport.facts.some(f=>f.evidence.some(e=>Date.parse(e.observedAt)<Date.parse(scope.createdAt))))
      throw new Error('Паспорт относится к другой области.');
  }
  async cancelInspection(inspectionId:string){const request=equipmentInspectCancelSchema.parse({inspectionId});return z.object({cancelled:z.boolean()}).strict().parse(await this.request('equipment.inspect.cancel',request));}
  async inspectEquipment(input:DiscoveryScope,value:EquipmentPassport,inspectionId:string,signal:AbortSignal){
    const scope=discoveryScopeSchema.parse(input),base=equipmentPassportSchema.parse(value);this.assertPassport(scope,base.targetId,base);
    if(scope.targets.find(t=>t.targetId===base.targetId)?.protocol!=='moonraker')throw new Error('Чтение параметров доступно для Moonraker/Klipper.');
    const request=equipmentInspectRequestSchema.parse({scopeId:scope.scopeId,targetId:base.targetId,expectedGeneration:base.generation,inspectionId});
    if(signal.aborted)throw new DOMException('Отменено','AbortError');const cancel=()=>{void this.cancelInspection(inspectionId).catch(()=>{});};signal.addEventListener('abort',cancel,{once:true});
    try{const report=equipmentInspectReportSchema.parse(await this.request('equipment.inspect',request,signal));
      if(report.scopeId!==scope.scopeId||report.targetId!==base.targetId||report.inspectionId!==inspectionId||Date.parse(report.startedAt)<Date.parse(scope.createdAt)||
        report.status!=='scope-changed'&&Date.parse(report.completedAt)>=Date.parse(scope.expiresAt))throw new Error('Ответ чтения относится к другой области.');
      if(report.passport){this.assertPassport(scope,base.targetId,report.passport);if(report.passport.generation<base.generation||report.status==='completed'&&report.passport.generation<=base.generation)
        throw new Error('Версия паспорта не соответствует чтению.');}return report;
    }finally{signal.removeEventListener('abort',cancel);}
  }
  async mdnsState(signal:AbortSignal){return mdnsStateSchema.parse(await this.request('mdns.state',{},signal));}
  async configureMdns(signal:AbortSignal){return mdnsScopeSchema.nullable().parse(await this.request('mdns.configure',{},signal));}
  async cancelMdns(browseId:string){mdnsBrowseRequestSchema.shape.browseId.parse(browseId);return z.object({cancelled:z.boolean()}).strict().parse(await this.request('mdns.cancel',{browseId}));}
  async browseMdns(input:MdnsScope,browseId:string,signal:AbortSignal){
    const scope=mdnsScopeSchema.parse(input),request=mdnsBrowseRequestSchema.parse({scopeId:scope.scopeId,browseId});
    if(signal.aborted)throw new DOMException('Отменено','AbortError');const cancel=()=>{void this.cancelMdns(browseId).catch(()=>{});};signal.addEventListener('abort',cancel,{once:true});
    try{const report=mdnsReportSchema.parse(await this.request('mdns.browse',request,signal));
      if(signal.aborted)throw new DOMException('Отменено','AbortError');
      if(report.scopeId!==scope.scopeId||report.browseId!==browseId||report.fixture!==scope.fixture||Date.parse(report.startedAt)<Date.parse(scope.createdAt)||
        report.status==='completed'&&Date.parse(report.completedAt)>=Date.parse(scope.expiresAt))throw new Error('Поиск mDNS относится к другой области.');return report;
    }finally{signal.removeEventListener('abort',cancel);}
  }
  async adoptMdns(input:MdnsScope,value:MdnsReport,candidateId:string,signal:AbortSignal){
    const scope=mdnsScopeSchema.parse(input),report=mdnsReportSchema.parse(value),request=mdnsAdoptRequestSchema.parse({scopeId:scope.scopeId,browseId:report.browseId,candidateId});
    const candidate=report.candidates.find(x=>x.candidateId===candidateId);
    if(report.scopeId!==scope.scopeId||report.fixture!==scope.fixture||report.status!=='completed'||!candidate)throw new Error('Выберите актуальный mDNS-кандидат.');
    const target=discoveryScopeSchema.parse(await this.request('mdns.adopt',request,signal));
    if(target.fixture!==scope.fixture||target.targets.length!==1||target.targets[0].address!==candidate.address||target.targets[0].port!==candidate.port||
      target.targets[0].protocol!==candidate.protocol||target.targets[0].useTls)throw new Error('Адрес проверки не соответствует выбранному объявлению.');return target;
  }
  watchDiscovery(listener: () => void) { this.discoveryListeners.add(listener); return () => { this.discoveryListeners.delete(listener); }; }
  async configureDiscovery(signal: AbortSignal) { return discoveryScopeSchema.nullable().parse(await this.request('discovery.configure',{},signal)); }
  async cancelDiscovery(scanId: string) {
    discoveryScanRequestSchema.shape.scanId.parse(scanId);
    return z.object({cancelled:z.boolean()}).strict().parse(await this.request('discovery.cancel',{scanId}));
  }
  async scanDiscovery(input: DiscoveryScope, scanId: string, signal: AbortSignal) {
    const scope = discoveryScopeSchema.parse(input), request = discoveryScanRequestSchema.parse({scopeId:scope.scopeId,scanId});
    if (signal.aborted) throw new DOMException('Отменено','AbortError');
    const cancel = () => { void this.cancelDiscovery(scanId).catch(()=>{}); };
    signal.addEventListener('abort',cancel,{once:true});
    try {
      const report = discoveryReportSchema.parse(await this.request('discovery.scan',request,signal));
      if (signal.aborted) throw new DOMException('Отменено','AbortError');
      if (report.scopeId!==scope.scopeId || report.scanId!==scanId || report.fixture!==scope.fixture ||
        Date.parse(report.startedAt)<Date.parse(scope.createdAt) || report.status==='completed' && (Date.parse(report.completedAt)>=Date.parse(scope.expiresAt) || report.results.length!==scope.targets.length) ||
        report.results.some(p=>!scope.targets.some(t=>t.targetId===p.targetId && t.protocol===p.protocol))) throw new Error('Ответ опроса относится к другой области.');
      return report;
    } finally { signal.removeEventListener('abort',cancel); }
  }

  async catalog(signal: AbortSignal): Promise<CatalogSnapshot> {
    const snapshot = catalogSnapshotSchema.parse(await this.request('catalog.list', {}, signal));
    if (signal.aborted) throw new DOMException('Отменено', 'AbortError');
    this.snapshot = structuredClone(snapshot);
    return snapshot;
  }

  async referenceStatus(signal: AbortSignal): Promise<ReferenceStatus> {
    const status = referenceStatusSchema.parse(await this.request('reference.status', {}, signal));
    if (signal.aborted) throw new DOMException('Отменено', 'AbortError');
    this.referenceSnapshot = structuredClone(status.catalog);
    this.referenceAvailable = status.available;
    return status;
  }

  invalidate(revision: number): Promise<void> {
    this.latestRevision = Math.max(this.latestRevision, revision);
    if (this.invalidation) return this.invalidation;
    this.invalidation = (async () => {
      let acknowledged = 0;
      while (acknowledged < this.latestRevision) {
        const target = this.latestRevision;
        const result = z.object({ revision: z.number().int().positive() }).strict().parse(await this.request('run.invalidate', { revision: target }));
        if (result.revision < target) throw new Error('Host не подтвердил ревизию.');
        acknowledged = result.revision;
      }
    })().finally(() => { this.invalidation = null; });
    return this.invalidation;
  }

  async saveArtifact(result: ReferenceSliceResult, signal?: AbortSignal): Promise<boolean> {
    if (this.invalidation) await this.invalidation;
    if (result.revision < this.latestRevision) throw new Error('Результат устарел.');
    const artifact = result.artifact;
    const response = z.object({ saved: z.boolean(), artifact: sliceArtifactSchema.nullable() }).strict().parse(await this.request('artifact.save', {
      artifactId: artifact.artifactId, runId: artifact.runId, modelId: artifact.modelId, revision: result.revision,
    }, signal));
    if (response.saved && (!response.artifact || (Object.keys(artifact) as (keyof typeof artifact)[]).some(key => response.artifact![key] !== artifact[key])))
      throw new Error('Приложение сохранило артефакт с другой привязкой.');
    return response.saved;
  }

  dispose() {
    this.disposed = true;
    for (const [requestId, handler] of this.pending) handler({ version: 1, requestId, kind: 'error', payload: null,
      error: { code: 'BRIDGE_CLOSED', message: 'Соединение с приложением закрыто.' } });
    this.pending.clear();
    this.modelHashes.clear();
    this.discoveryListeners.clear();
    this.snapshot = null;
    this.referenceSnapshot = null;
    this.referenceAvailable = false;
    this.transport.removeEventListener('message', this.receive);
  }

  request(command: string, payload: unknown, signal?: AbortSignal): Promise<unknown> {
    if (this.disposed) return Promise.reject(new Error('Соединение с приложением закрыто.'));
    if (signal?.aborted) return Promise.reject(new DOMException('Отменено', 'AbortError'));
    if (this.pending.size >= 16) return Promise.reject(new Error('Слишком много запросов к приложению.'));
    return new Promise((resolve, reject) => {
      const requestId = crypto.randomUUID();
      const cleanup = () => { clearTimeout(timer); this.pending.delete(requestId); signal?.removeEventListener('abort', abort); };
      const abort = () => { cleanup(); reject(new DOMException('Отменено', 'AbortError')); };
      const timer = setTimeout(() => { cleanup(); reject(new Error('Приложение не ответило вовремя.')); }, this.timeoutMs);
      signal?.addEventListener('abort', abort, { once: true });
      this.pending.set(requestId, reply => {
        if (reply.kind === 'result') { cleanup(); resolve(reply.payload); }
        else if (reply.kind === 'error') { cleanup(); reject(new Error(reply.error?.message ?? 'Ошибка приложения.')); }
      });
      try {
        const packet = { version: 1, requestId, command, payload };
        if (new TextEncoder().encode(JSON.stringify(packet)).length > 128 * 1024) throw new Error('Сообщение слишком большое.');
        this.transport.postMessage(packet);
      }
      catch (error) { cleanup(); reject(error); }
    });
  }

  async model(command: 'model.pick' | 'model.demo', signal: AbortSignal): Promise<{ id: string; file: File; geometry: GeometryReport } | null> {
    const payload = await this.request(command, {}, signal);
    if (payload === null) return null;
    return this.decodeModel(payload, signal);
  }

  private async decodeModel(payload: unknown, signal: AbortSignal): Promise<{ id: string; file: File; geometry: GeometryReport }> {
    const model = nativeModelSchema.parse(payload);
    const decoded = atob(model.contentBase64);
    const bytes = Uint8Array.from(decoded, value => value.charCodeAt(0));
    if (!bytes.length || bytes.length > 5 * 1024 * 1024) throw new Error('Модель превышает допустимый размер.');
    const hash = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))).map(value => value.toString(16).padStart(2, '0')).join('');
    if (hash !== model.sha256) throw new Error('Нарушена целостность модели при передаче.');
    if (signal.aborted) throw new DOMException('Отменено', 'AbortError');
    if (this.modelHashes.has(model.modelId) && this.modelHashes.get(model.modelId) !== hash) throw new Error('Host изменил содержимое существующей модели.');
    if (!this.modelHashes.has(model.modelId) && this.modelHashes.size >= 8) throw new Error('Достигнут лимит моделей сеанса.');
    this.modelHashes.set(model.modelId, hash);
    return { id: model.modelId, file: new File([bytes], model.name), geometry: model.geometry };
  }

  async analyzePlacement(input: ModelPlacementRequest, signal: AbortSignal): Promise<ModelPlacementAnalysis> {
    const request = modelPlacementRequestSchema.parse(input);
    if (this.invalidation) await this.invalidation;
    const report = modelPlacementAnalysisSchema.parse(await this.request('model.placement', request, signal));
    const printer = this.snapshot?.printers.find(value => value.id === request.printerId);
    if (!printer?.simulated || !this.snapshot || report.modelId !== request.modelId || report.modelSha256 !== this.modelHashes.get(request.modelId) ||
        report.revision !== request.revision || report.printerId !== request.printerId || report.clearanceMm !== request.clearanceMm ||
        report.catalogVersion !== this.snapshot.version || report.buildVolumeMm.some((v, i) => v !== printer.buildVolumeMm[i]) ||
        report.revision < this.latestRevision) throw new Error('Расчёт ориентации относится к другим данным.');
    return report;
  }

  async applyPlacement(input: ModelPlacementAnalysis, orientationId: string, signal: AbortSignal) {
    const analysis = modelPlacementAnalysisSchema.parse(input);
    if (this.invalidation) await this.invalidation;
    if (analysis.revision < this.latestRevision || this.modelHashes.get(analysis.modelId) !== analysis.modelSha256 ||
        !analysis.candidates.some(c => c.orientationId === orientationId) || orientationId === 'axis-00') throw new Error('Выберите актуальную ориентацию.');
    const result = z.object({ analysisId: z.string().uuid(), sourceModelId: z.string().uuid(), sourceModelSha256: z.string(),
      orientationId: z.string(), revision: z.number().int().positive(), model: nativeModelSchema }).strict()
      .parse(await this.request('model.rotate', { analysisId: analysis.analysisId, orientationId, revision: analysis.revision }, signal));
    if (result.analysisId !== analysis.analysisId || result.sourceModelId !== analysis.modelId || result.sourceModelSha256 !== analysis.modelSha256 ||
        result.orientationId !== orientationId || result.revision !== analysis.revision + 1 || result.revision < this.latestRevision ||
        result.model.modelId === analysis.modelId) throw new Error('Host вернул поворот с другой привязкой.');
    const model = await this.decodeModel(result.model, signal);
    this.latestRevision = Math.max(this.latestRevision, result.revision);
    return { ...model, revision: result.revision };
  }

  private observeLateAcceptance(requestId: string, request: RunRequest, accepted: () => void): () => void {
    const release = () => {
      clearTimeout(timer);
      if (this.pending.get(requestId) === observe) this.pending.delete(requestId);
    };
    const observe = (reply: z.infer<typeof replySchema>) => {
      if (reply.kind === 'accepted') { release(); accepted(); }
      else if (reply.kind === 'error' || reply.kind === 'end') release();
      else if (reply.kind === 'event') {
        const parsed = mcpEventSchema.safeParse(reply.payload);
        if (parsed.success && parsed.data.runId === request.runId && parsed.data.revision === request.revision &&
            ['run.completed', 'run.failed', 'run.cancelled'].includes(parsed.data.type)) release();
      }
    };
    const timer = setTimeout(release, Math.min(this.timeoutMs, 30_000));
    this.pending.set(requestId, observe);
    return release;
  }

  async *run(request: RunRequest, scenario: RunScenario, signal: AbortSignal): AsyncIterable<McpEvent> {
    request = runRequestSchema.parse(request);
    if (this.disposed) throw new Error('Соединение с приложением закрыто.');
    if (signal.aborted) throw new DOMException('Отменено', 'AbortError');
    if (this.invalidation) await this.invalidation;
    if (signal.aborted) throw new DOMException('Отменено', 'AbortError');
    if (request.revision < this.latestRevision) throw new Error('Результат устарел.');
    if (scenario === 'reference' && !this.referenceAvailable) throw new Error('Комплект настоящего CLI недоступен.');
    if (this.pending.size >= 16) throw new Error('Слишком много запросов к приложению.');
    const requestId = crypto.randomUUID();
    const queue: McpEvent[] = [];
    let wake: (() => void) | undefined;
    let done = false;
    let terminal = false;
    let hostEnded = false;
    let accepted = false;
    let sent = false;
    let cancelRequested = false;
    let cancelSent = false;
    let lastSequence = 0;
    let failure: Error | null = null;
    let geometry: GeometryReport | undefined;
    let profile: ProfileResolution | null = null;
    let referenceArtifactReceived = false;
    let releaseObserver: (() => void) | undefined;
    const notify = () => { wake?.(); wake = undefined; };
    const cancel = () => {
      cancelRequested = true;
      if (!accepted || cancelSent) return;
      cancelSent = true;
      void this.request('run.cancel', { runId: request.runId }).catch(() => {
        failure = new Error('Приложение не подтвердило отмену.'); done = true; notify();
      });
    };
    const observeCancellation = () => {
      if (!sent || accepted || terminal || hostEnded || this.disposed || releaseObserver) return;
      releaseObserver = this.observeLateAcceptance(requestId, request, () => { accepted = true; cancel(); });
    };
    const timer = setTimeout(() => {
      failure = new Error('Приложение не завершило подготовку вовремя.'); done = true;
      if (accepted) this.pending.delete(requestId);
      cancel(); observeCancellation(); notify();
    }, this.timeoutMs);
    this.pending.set(requestId, reply => {
      if (reply.kind === 'accepted') { accepted = true; if (cancelRequested) cancel(); return; }
      if (done) return;
      if (reply.kind === 'error') { failure = new Error(reply.error?.message ?? 'Ошибка приложения.'); done = true; hostEnded = true; }
      else if (reply.kind === 'end') { done = true; hostEnded = true; if (!terminal) failure = new Error('Поток завершён без итогового события.'); }
      else if (reply.kind === 'event') {
        const parsed = mcpEventSchema.safeParse(reply.payload);
        if (!parsed.success || parsed.data.runId !== request.runId || parsed.data.revision !== request.revision ||
            (parsed.data.type === 'geometry.analyzed' && (parsed.data.payload.modelId !== request.modelId ||
              (this.modelHashes.has(request.modelId) && parsed.data.payload.sha256 !== this.modelHashes.get(request.modelId))))) {
          failure = new Error('Нарушен контракт событий приложения.'); done = true; cancel();
        } else if (parsed.data.sequence <= lastSequence) return;
        else if (terminal || parsed.data.sequence !== lastSequence + 1) { failure = new Error('Нарушен порядок событий приложения.'); done = true; cancel(); }
        else if (queue.length >= 64) { failure = new Error('Переполнен буфер событий.'); done = true; cancel(); }
        else {
          try {
            if (parsed.data.type === 'geometry.analyzed') geometry = parsed.data.payload;
            else if (parsed.data.type === 'profile.resolved') {
              const catalog = scenario === 'reference' ? this.referenceSnapshot : this.snapshot;
              if (profile || !catalog || !geometry) throw new Error('Нарушен контракт порядка выбора профиля.');
              assertProfileBinding(request, parsed.data.payload, catalog, this.modelHashes.get(request.modelId), geometry);
              profile = parsed.data.payload;
            } else if (parsed.data.type === 'artifact.created' && (scenario === 'reference' || !resultMatchesProfile(request, parsed.data.payload, profile))) {
              throw new Error('Нарушен контракт результата: профиль или модель не совпадают.');
            } else if (parsed.data.type === 'slice.created' && (scenario !== 'reference' || !referenceMatchesProfile(request, parsed.data.payload, profile))) {
              throw new Error('Нарушен контракт настоящего G-кода.');
            }
            if (parsed.data.type === 'slice.created') {
              if (referenceArtifactReceived) throw new Error('Повтор настоящего артефакта.');
              referenceArtifactReceived = true;
            }
            if (parsed.data.type === 'run.completed' && scenario === 'reference' && !referenceArtifactReceived)
              throw new Error('Настоящий запуск завершён без артефакта.');
          } catch (error) {
            failure = error instanceof Error ? error : new Error('Нарушен контракт профиля.'); done = true; cancel(); notify(); return;
          }
          lastSequence = parsed.data.sequence;
          queue.push(parsed.data);
          if (['run.completed', 'run.failed', 'run.cancelled'].includes(parsed.data.type)) terminal = true;
        }
      }
      notify();
    });
    signal.addEventListener('abort', cancel, { once: true });
    try {
      sent = true;
      this.transport.postMessage({ version: 1, requestId, command: 'run.start', payload: { request, scenario } });
      while (!done || queue.length) {
        if (failure) throw failure;
        const next = queue.shift();
        if (next) {
          if (signal.aborted && next.type !== 'run.cancelled') {
            if (next.type === 'run.completed' || next.type === 'run.failed') throw new DOMException('Отменено', 'AbortError');
            continue;
          }
          yield next; continue;
        }
        if (!done) await new Promise<void>(resolve => { wake = resolve; });
      }
      if (failure) throw failure;
    } finally {
      clearTimeout(timer);
      signal.removeEventListener('abort', cancel);
      if (!done) { if (accepted) this.pending.delete(requestId); cancel(); }
      if (cancelRequested && !accepted && !terminal && !hostEnded && !this.disposed) observeCancellation();
      else { releaseObserver?.(); this.pending.delete(requestId); }
    }
  }
}

export class DesktopAdapter implements AdditiveAdapter {
  readonly mode = 'local' as const;
  constructor(private readonly bridge: DesktopBridge, private readonly scenario: RunScenario) {}
  run(request: RunRequest, signal: AbortSignal) { return this.bridge.run(request, this.scenario, signal); }
}

let singleton: DesktopBridge | null = null;
export function desktopBridge(): DesktopBridge | null {
  if (typeof window === 'undefined' || !window.chrome?.webview) return null;
  singleton ??= new DesktopBridge(window.chrome.webview);
  return singleton;
}
