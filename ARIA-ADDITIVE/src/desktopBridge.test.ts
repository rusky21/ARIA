import { describe, expect, it, vi } from 'vitest';
import { DesktopBridge } from './desktopBridge';
import type { NativeTransport } from './desktopBridge';
import type { GeometryReport, ProfileResolution, RunRequest } from './contracts';
import { browserCatalog } from './catalog';
import type { ModelPlacementAnalysis } from './placementContracts';

type Packet = { requestId: string; command: string; payload: unknown };
class FakeTransport implements NativeTransport {
  listeners = new Set<(event: MessageEvent<unknown>) => void>();
  sent: Packet[] = [];
  onSend?: (packet: Packet) => void;
  postMessage(value: unknown) { const packet = value as Packet; this.sent.push(packet); this.onSend?.(packet); }
  addEventListener(_type: 'message', listener: (event: MessageEvent<unknown>) => void) { this.listeners.add(listener); }
  removeEventListener(_type: 'message', listener: (event: MessageEvent<unknown>) => void) { this.listeners.delete(listener); }
  reply(requestId: string, kind: string, payload: unknown, error: unknown = null) {
    this.listeners.forEach(listener => listener({ data: { version: 1, requestId, kind, payload, error } } as MessageEvent<unknown>));
  }
}
const request = (): RunRequest => ({ runId: crypto.randomUUID(), modelId: crypto.randomUUID(), revision: 1,
  requirements: 'Параметры', materialId: 'demo-petg', printerId: 'demo-fdm-01', unitsConfirmed: true });
const event = (input: RunRequest, sequence: number, type: string, payload: unknown = {}) => ({
  schemaVersion: 1, eventId: crypto.randomUUID(), runId: input.runId, revision: input.revision,
  sequence, timestamp: new Date().toISOString(), type, payload,
});
const geometry = (modelId: string, sha256 = 'a'.repeat(64)): GeometryReport => ({ modelId, sha256, triangleCount: 12,
  dimensionsMm: [10, 20, 30], watertight: null, hasSelfIntersections: null, warnings: [], format: 'binary', units: 'assumed-mm',
  topology: { boundaryEdgeCount: 0, nonManifoldEdgeCount: 0, inconsistentWindingEdgeCount: 0, closedEdgeManifold: true } });

async function prepareProfile(transport: FakeTransport, bridge: DesktopBridge, input: RunRequest): Promise<ProfileResolution> {
  const bytes = new Uint8Array([1, 2, 3]);
  const sha256 = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))).map(value => value.toString(16).padStart(2, '0')).join('');
  transport.onSend = packet => {
    if (packet.command === 'catalog.list') transport.reply(packet.requestId, 'result', browserCatalog);
    if (packet.command === 'model.demo') transport.reply(packet.requestId, 'result', { modelId: input.modelId,
      name: 'test.stl', sha256, contentBase64: btoa(String.fromCharCode(...bytes)), geometry: geometry(input.modelId, sha256) });
  };
  await bridge.catalog(new AbortController().signal);
  await bridge.model('model.demo', new AbortController().signal);
  const descriptor = browserCatalog.profiles[1];
  return { modelId: input.modelId, modelSha256: sha256, profileId: descriptor.id, profileVersion: descriptor.version,
    profileSha256: descriptor.sha256, catalogVersion: browserCatalog.version, printerId: input.printerId, materialId: input.materialId,
    simulated: true, source: descriptor.source, unitsConfirmed: true, buildVolumeMm: [220, 220, 250], layerHeightMm: 0.2,
    infillPercent: 30, nozzleTemperatureC: 240, bedTemperatureC: 80, warnings: [] };
}

describe('Desktop bridge', () => {
  async function placementFixture() {
    const transport = new FakeTransport(), bridge = new DesktopBridge(transport), input = request();
    const profile = await prepareProfile(transport, bridge, input);
    const analysis: ModelPlacementAnalysis = { analysisId: crypto.randomUUID(), modelId: input.modelId, modelSha256: profile.modelSha256,
      revision: 1, printerId: input.printerId, catalogVersion: browserCatalog.version, simulated: true,
      scope: 'educational-profile-bounds', buildVolumeMm: [220,220,250], clearanceMm: 2, decision: 'candidate-found', examinedOrientations: 24,
      candidates: [{ orientationId: 'axis-01', rotationRowMajor: [1,0,0,0,-1,0,0,0,-1], dimensionsMm: [10,20,30], translationMm: [105,120,32] }], canStartPrint: false };
    return { transport, bridge, input, analysis };
  }
  it.each(['modelId','modelSha256','revision','printerId','catalogVersion','buildVolumeMm','clearanceMm'] as const)
    ('rejects a placement receipt with a foreign %s', async field => {
      const {transport,bridge,input,analysis} = await placementFixture();
      const forged = {...analysis, [field]: field === 'modelId' ? crypto.randomUUID() : field === 'modelSha256' ? 'f'.repeat(64) :
        field === 'revision' ? 2 : field === 'buildVolumeMm' ? [300,300,300] : field === 'clearanceMm' ? 3 : 'foreign'};
      transport.onSend = p => transport.reply(p.requestId,'result',forged);
      await expect(bridge.analyzePlacement({modelId:input.modelId,revision:1,printerId:input.printerId,unitsConfirmed:true,clearanceMm:2},new AbortController().signal)).rejects.toThrow();
      bridge.dispose();
    });
  it('sends only receipt IDs and verifies returned source, target revision and model bytes', async () => {
    const {transport,bridge,analysis} = await placementFixture();
    const bytes = new Uint8Array([4,5,6]), id = crypto.randomUUID();
    const sha256 = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes))).map(v=>v.toString(16).padStart(2,'0')).join('');
    transport.onSend = p => transport.reply(p.requestId,'result',{analysisId:analysis.analysisId,sourceModelId:analysis.modelId,
      sourceModelSha256:analysis.modelSha256,orientationId:'axis-01',revision:2,model:{modelId:id,name:'rotated.stl',sha256,
        contentBase64:btoa(String.fromCharCode(...bytes)),geometry:geometry(id,sha256)}});
    const result = await bridge.applyPlacement(analysis,'axis-01',new AbortController().signal);
    expect(result.id).toBe(id); expect(result.revision).toBe(2);
    expect(transport.sent.at(-1)).toMatchObject({command:'model.rotate',payload:{analysisId:analysis.analysisId,orientationId:'axis-01',revision:1}});
    expect(Object.keys(transport.sent.at(-1)!.payload as object).sort()).toEqual(['analysisId','orientationId','revision']);
    const sent = transport.sent.length;
    await expect(bridge.applyPlacement(analysis,'axis-01',new AbortController().signal)).rejects.toThrow('актуальную');
    expect(transport.sent).toHaveLength(sent); bridge.dispose();
  });
  it.each(['source','revision','identity','digest','geometry'] as const)('rejects a forged rotation reply: %s', async kind => {
    const {transport,bridge,analysis} = await placementFixture(); const id = kind === 'identity' ? analysis.modelId : crypto.randomUUID();
    const bytes = new Uint8Array([4,5,6]);
    const sha256 = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes))).map(v=>v.toString(16).padStart(2,'0')).join('');
    transport.onSend = p => transport.reply(p.requestId,'result',{analysisId:analysis.analysisId,sourceModelId:kind === 'source' ? crypto.randomUUID() : analysis.modelId,
      sourceModelSha256:analysis.modelSha256,orientationId:'axis-01',revision:kind === 'revision' ? 3 : 2,
      model:{modelId:id,name:'rotated.stl',sha256:kind === 'digest' ? 'f'.repeat(64) : sha256,contentBase64:btoa(String.fromCharCode(...bytes)),
        geometry:geometry(kind === 'geometry' ? crypto.randomUUID() : id,kind === 'digest' ? 'f'.repeat(64) : sha256)}});
    await expect(bridge.applyPlacement(analysis,'axis-01',new AbortController().signal)).rejects.toThrow(); bridge.dispose();
  });
  it('does not dispatch pre-cancelled or invalid orientation selection', async () => {
    const {transport,bridge,analysis} = await placementFixture(); const sent = transport.sent.length;
    const controller = new AbortController(); controller.abort();
    await expect(bridge.applyPlacement(analysis,'axis-01',controller.signal)).rejects.toThrow();
    await expect(bridge.applyPlacement(analysis,'axis-24',new AbortController().signal)).rejects.toThrow();
    expect(transport.sent).toHaveLength(sent); bridge.dispose();
  });
  it('rejects a malformed catalog and keeps its own copy of a validated snapshot', async () => {
    const transport = new FakeTransport(); const bridge = new DesktopBridge(transport);
    const invalid = structuredClone(browserCatalog); invalid.profiles[0].printerId = 'unknown';
    transport.onSend = packet => transport.reply(packet.requestId, 'result', invalid);
    await expect(bridge.catalog(new AbortController().signal)).rejects.toThrow();
    const input = request(); const selected = await prepareProfile(transport, bridge, input);
    transport.onSend = packet => transport.reply(packet.requestId, 'result', browserCatalog);
    const snapshot = await bridge.catalog(new AbortController().signal);
    snapshot.profiles[1].sha256 = 'f'.repeat(64);
    transport.onSend = packet => {
      transport.reply(packet.requestId, 'accepted', {});
      transport.reply(packet.requestId, 'event', event(input, 1, 'geometry.analyzed', geometry(input.modelId, selected.modelSha256)));
      transport.reply(packet.requestId, 'event', event(input, 2, 'profile.resolved', selected));
      transport.reply(packet.requestId, 'event', event(input, 3, 'run.cancelled'));
      transport.reply(packet.requestId, 'end', {});
    };
    const types = [];
    for await (const value of bridge.run(input, 'success', new AbortController().signal)) types.push(value.type);
    expect(types).toContain('profile.resolved');
    bridge.dispose();
  });
  it.each(['model', 'hash', 'profile', 'catalog', 'source', 'version', 'printer', 'material', 'temperature', 'volume', 'units'] as const)
    ('rejects a forged profile event: %s', async kind => {
      const transport = new FakeTransport(); const bridge = new DesktopBridge(transport); const input = request();
      const selected = await prepareProfile(transport, bridge, input);
      const forged = { ...selected };
      if (kind === 'model') forged.modelId = crypto.randomUUID();
      if (kind === 'hash') forged.modelSha256 = 'f'.repeat(64);
      if (kind === 'profile') forged.profileSha256 = 'f'.repeat(64);
      if (kind === 'catalog') forged.catalogVersion = 'foreign';
      if (kind === 'source') forged.source = 'foreign';
      if (kind === 'version') forged.profileVersion = 'foreign';
      if (kind === 'printer') forged.printerId = 'demo-fdm-02';
      if (kind === 'material') forged.materialId = 'demo-pla';
      if (kind === 'temperature') forged.nozzleTemperatureC = 300;
      if (kind === 'volume') forged.buildVolumeMm = [999, 999, 999];
      if (kind === 'units') input.unitsConfirmed = false;
      transport.onSend = packet => {
        if (packet.command === 'run.cancel') { transport.reply(packet.requestId, 'result', {}); return; }
        transport.reply(packet.requestId, 'accepted', {});
        transport.reply(packet.requestId, 'event', event(input, 1, 'geometry.analyzed', geometry(input.modelId, selected.modelSha256)));
        transport.reply(packet.requestId, 'event', event(input, 2, 'profile.resolved', forged));
      };
      const collect = async () => { for await (const value of bridge.run(input, 'success', new AbortController().signal)) void value; };
      await expect(collect()).rejects.toThrow('контракт');
      expect(transport.sent.some(packet => packet.command === 'run.cancel')).toBe(true);
      bridge.dispose();
    });
  it('rejects an artifact that is not bound to the resolved profile', async () => {
    const transport = new FakeTransport(); const bridge = new DesktopBridge(transport); const input = request();
    const selected = await prepareProfile(transport, bridge, input);
    transport.onSend = packet => {
      if (packet.command === 'run.cancel') { transport.reply(packet.requestId, 'result', {}); return; }
      transport.reply(packet.requestId, 'accepted', {});
      transport.reply(packet.requestId, 'event', event(input, 1, 'geometry.analyzed', geometry(input.modelId, selected.modelSha256)));
      transport.reply(packet.requestId, 'event', event(input, 2, 'profile.resolved', selected));
      transport.reply(packet.requestId, 'event', event(input, 3, 'artifact.created', { artifactId: crypto.randomUUID(),
        modelId: input.modelId, revision: input.revision, materialId: input.materialId, printerId: input.printerId, simulated: true,
        profileId: selected.profileId, profileSha256: 'f'.repeat(64), layerHeightMm: 0.2, infillPercent: 30,
        nozzleTemperatureC: 240, bedTemperatureC: 80, explanation: 'Учебный результат.' }));
    };
    const collect = async () => { for await (const value of bridge.run(input, 'success', new AbortController().signal)) void value; };
    await expect(collect()).rejects.toThrow('контракт результата');
    bridge.dispose();
  });
  it('requires host geometry-validation capability in the session handshake', async () => {
    for (const mode of ['host-catalog-demo', 'host-mock']) {
      const transport = new FakeTransport();
      const bridge = new DesktopBridge(transport);
      transport.onSend = packet => transport.reply(packet.requestId, 'result', { desktop: true, mode, bridgeVersion: 1 });
      const connected = bridge.connect(new AbortController().signal);
      if (mode === 'host-catalog-demo') await expect(connected).resolves.toBeUndefined();
      else await expect(connected).rejects.toThrow();
      bridge.dispose();
    }
  });
  it('checks imported geometry identity and SHA-256 against native model bytes', async () => {
    const bytes = new Uint8Array([1, 2, 3]);
    const sha256 = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))).map(value => value.toString(16).padStart(2, '0')).join('');
    const modelId = crypto.randomUUID();
    for (const mismatch of ['none', 'model', 'hash', 'bytes']) {
      const transport = new FakeTransport();
      const bridge = new DesktopBridge(transport);
      const digest = mismatch === 'bytes' ? 'a'.repeat(64) : sha256;
      const report = geometry(mismatch === 'model' ? crypto.randomUUID() : modelId, mismatch === 'hash' ? 'b'.repeat(64) : digest);
      transport.onSend = packet => transport.reply(packet.requestId, 'result', { modelId, name: 'test.stl', sha256: digest, contentBase64: btoa(String.fromCharCode(...bytes)), geometry: report });
      const pending = bridge.model('model.demo', new AbortController().signal);
      if (mismatch === 'none') await expect(pending).resolves.toMatchObject({ id: modelId, geometry: report });
      else await expect(pending).rejects.toThrow();
      bridge.dispose();
    }
  });
  it('accepts geometry events only for the requested model', async () => {
    for (const foreign of [false, true]) {
      const transport = new FakeTransport();
      const bridge = new DesktopBridge(transport);
      const input = request();
      transport.onSend = packet => {
        if (packet.command === 'run.cancel') { transport.reply(packet.requestId, 'result', {}); return; }
        transport.reply(packet.requestId, 'accepted', {});
        transport.reply(packet.requestId, 'event', event(input, 1, 'geometry.analyzed', geometry(foreign ? crypto.randomUUID() : input.modelId)));
        transport.reply(packet.requestId, 'event', event(input, 2, 'run.completed'));
        transport.reply(packet.requestId, 'end', {});
      };
      const collect = async () => { const values = []; for await (const value of bridge.run(input, 'success', new AbortController().signal)) values.push(value.type); return values; };
      if (foreign) await expect(collect()).rejects.toThrow('контракт');
      else await expect(collect()).resolves.toEqual(['geometry.analyzed', 'run.completed']);
      bridge.dispose();
    }
  });
  it('rejects a geometry stream whose digest differs from the imported model', async () => {
    const bytes = new Uint8Array([1, 2, 3]);
    const sha256 = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))).map(value => value.toString(16).padStart(2, '0')).join('');
    for (const wrongHash of [false, true]) {
      const transport = new FakeTransport();
      const bridge = new DesktopBridge(transport);
      const input = request();
      transport.onSend = packet => {
        if (packet.command === 'model.demo') {
          transport.reply(packet.requestId, 'result', { modelId: input.modelId, name: 'test.stl', sha256,
            contentBase64: btoa(String.fromCharCode(...bytes)), geometry: geometry(input.modelId, sha256) });
          return;
        }
        if (packet.command === 'run.cancel') { transport.reply(packet.requestId, 'result', {}); return; }
        transport.reply(packet.requestId, 'accepted', {});
        transport.reply(packet.requestId, 'event', event(input, 1, 'geometry.analyzed', geometry(input.modelId, wrongHash ? 'b'.repeat(64) : sha256)));
        transport.reply(packet.requestId, 'event', event(input, 2, 'run.completed'));
        transport.reply(packet.requestId, 'end', {});
      };
      await bridge.model('model.demo', new AbortController().signal);
      const collect = async () => { const values = []; for await (const value of bridge.run(input, 'success', new AbortController().signal)) values.push(value.type); return values; };
      if (wrongHash) await expect(collect()).rejects.toThrow('контракт');
      else await expect(collect()).resolves.toEqual(['geometry.analyzed', 'run.completed']);
      bridge.dispose();
    }
  });
  it('correlates native replies and releases subscriptions', async () => {
    const transport = new FakeTransport();
    const bridge = new DesktopBridge(transport, 1000);
    const pending = bridge.request('session.info', {});
    transport.reply(crypto.randomUUID(), 'result', { wrong: true });
    transport.reply(transport.sent[0].requestId, 'result', { desktop: true });
    expect(await pending).toEqual({ desktop: true });
    bridge.dispose();
    expect(transport.listeners.size).toBe(0);
    await expect(bridge.request('session.info', {})).rejects.toThrow('закрыто');
  });
  it('rejects oversized outgoing requests before native transport', async () => {
    const transport = new FakeTransport();
    const bridge = new DesktopBridge(transport);
    await expect(bridge.request('report.save', { report: 'x'.repeat(140_000) })).rejects.toThrow('большое');
    expect(transport.sent).toHaveLength(0);
    bridge.dispose();
  });
  it('surfaces errors and closes pending promises on disposal', async () => {
    const transport = new FakeTransport();
    const bridge = new DesktopBridge(transport);
    const pending = bridge.request('model.demo', {});
    transport.reply(transport.sent[0].requestId, 'error', null, { code: 'MODEL_REJECTED', message: 'Отклонено' });
    await expect(pending).rejects.toThrow('Отклонено');
    const waiting = bridge.request('session.info', {});
    bridge.dispose();
    await expect(waiting).rejects.toThrow('закрыто');
  });
  it('reads stream with terminal event and ignores duplicate sequence', async () => {
    const transport = new FakeTransport();
    const bridge = new DesktopBridge(transport);
    const input = request();
    transport.onSend = packet => {
      transport.reply(packet.requestId, 'accepted', {});
      transport.reply(packet.requestId, 'event', event(input, 1, 'run.started'));
      transport.reply(packet.requestId, 'event', event(input, 1, 'run.started'));
      transport.reply(packet.requestId, 'event', event(input, 2, 'run.completed'));
      transport.reply(packet.requestId, 'end', {});
    };
    const values = [];
    for await (const value of bridge.run(input, 'success', new AbortController().signal)) values.push(value.type);
    expect(values).toEqual(['run.started', 'run.completed']);
    bridge.dispose();
  });
  it('rejects wrong model run identity and gaps', async () => {
    for (const wrong of ['run', 'gap']) {
      const transport = new FakeTransport();
      const bridge = new DesktopBridge(transport);
      const input = request();
      transport.onSend = packet => {
        if (packet.command === 'run.cancel') { transport.reply(packet.requestId, 'result', { cancelled: true }); return; }
        transport.reply(packet.requestId, 'accepted', {});
        transport.reply(packet.requestId, 'event', wrong === 'run' ? event(request(), 1, 'run.started') : event(input, 2, 'run.started'));
      };
      const iterate = async () => { for await (const value of bridge.run(input, 'success', new AbortController().signal)) void value; };
      await expect(iterate()).rejects.toThrow(wrong === 'run' ? 'контракт' : 'порядок');
      expect(transport.sent.some(packet => packet.command === 'run.cancel')).toBe(true);
      bridge.dispose();
    }
  });
  it('requires terminal event and bounds stream queue', async () => {
    for (const flood of [false, true]) {
      const transport = new FakeTransport();
      const bridge = new DesktopBridge(transport);
      const input = request();
      transport.onSend = packet => {
        if (packet.command === 'run.cancel') { transport.reply(packet.requestId, 'result', {}); return; }
        transport.reply(packet.requestId, 'accepted', {});
        if (flood) for (let sequence = 1; sequence <= 65; sequence++) transport.reply(packet.requestId, 'event', event(input, sequence, 'message.delta', { text: 'x' }));
        else transport.reply(packet.requestId, 'end', {});
      };
      const iterate = async () => { for await (const value of bridge.run(input, 'success', new AbortController().signal)) void value; };
      await expect(iterate()).rejects.toThrow(flood ? 'буфер' : 'итогового');
      bridge.dispose();
    }
  });
  it('waits for native acceptance before sending cancellation', async () => {
    const transport = new FakeTransport();
    const bridge = new DesktopBridge(transport);
    const input = request();
    const stop = new AbortController();
    const iterator = bridge.run(input, 'success', stop.signal)[Symbol.asyncIterator]();
    const next = iterator.next();
    stop.abort();
    expect(transport.sent).toHaveLength(1);
    transport.onSend = packet => { if (packet.command === 'run.cancel') transport.reply(packet.requestId, 'result', { cancelled: true }); };
    const runId = transport.sent[0].requestId;
    transport.reply(runId, 'accepted', {});
    expect(transport.sent[1].command).toBe('run.cancel');
    transport.reply(runId, 'event', event(input, 1, 'run.cancelled'));
    transport.reply(runId, 'end', {});
    expect((await next).value?.type).toBe('run.cancelled');
    expect((await iterator.next()).done).toBe(true);
    bridge.dispose();
  });
  it('cancels exactly once after delayed acceptance following a client timeout', async () => {
    vi.useFakeTimers();
    const transport = new FakeTransport(); const bridge = new DesktopBridge(transport, 100);
    try {
      const input = request();
      const iterator = bridge.run(input, 'success', new AbortController().signal)[Symbol.asyncIterator]();
      const rejected = expect(iterator.next()).rejects.toThrow('вовремя');
      const requestId = transport.sent[0].requestId;
      await vi.advanceTimersByTimeAsync(100);
      await rejected;
      expect(transport.sent.filter(packet => packet.command === 'run.cancel')).toHaveLength(0);
      expect(vi.getTimerCount()).toBe(1);
      transport.onSend = packet => { if (packet.command === 'run.cancel') transport.reply(packet.requestId, 'result', {}); };
      transport.reply(requestId, 'accepted', {});
      transport.reply(requestId, 'accepted', {});
      transport.reply(requestId, 'event', event(input, 1, 'run.completed'));
      expect(transport.sent.filter(packet => packet.command === 'run.cancel')).toHaveLength(1);
      expect(vi.getTimerCount()).toBe(0);
      expect((await iterator.next()).done).toBe(true);
    } finally { bridge.dispose(); vi.useRealTimers(); }
    expect(transport.listeners.size).toBe(0);
  });
  it('keeps bounded cancellation observation when a consumer returns before acceptance', async () => {
    vi.useFakeTimers();
    const transport = new FakeTransport(); const bridge = new DesktopBridge(transport, 100);
    try {
      const input = request();
      transport.onSend = packet => {
        if (packet.command === 'run.start') transport.reply(packet.requestId, 'event', event(input, 1, 'run.started'));
        if (packet.command === 'run.cancel') transport.reply(packet.requestId, 'result', {});
      };
      const iterator = bridge.run(input, 'success', new AbortController().signal)[Symbol.asyncIterator]();
      expect((await iterator.next()).value?.type).toBe('run.started');
      await iterator.return?.();
      expect(transport.sent.filter(packet => packet.command === 'run.cancel')).toHaveLength(0);
      expect(vi.getTimerCount()).toBe(1);
      const requestId = transport.sent[0].requestId;
      transport.reply(requestId, 'accepted', {});
      transport.reply(requestId, 'accepted', {});
      expect(transport.sent.filter(packet => packet.command === 'run.cancel')).toHaveLength(1);
      expect(vi.getTimerCount()).toBe(0);
    } finally { bridge.dispose(); vi.useRealTimers(); }
  });
  it.each(['ttl', 'terminal', 'dispose'] as const)('releases late-acceptance observers on %s', async cleanup => {
    vi.useFakeTimers();
    const transport = new FakeTransport(); const bridge = new DesktopBridge(transport, 100);
    try {
      const input = request();
      const iterator = bridge.run(input, 'success', new AbortController().signal)[Symbol.asyncIterator]();
      const rejected = expect(iterator.next()).rejects.toThrow('вовремя');
      const requestId = transport.sent[0].requestId;
      await vi.advanceTimersByTimeAsync(100); await rejected;
      expect(vi.getTimerCount()).toBe(1);
      if (cleanup === 'ttl') await vi.advanceTimersByTimeAsync(100);
      if (cleanup === 'terminal') transport.reply(requestId, 'event', event(input, 1, 'run.cancelled'));
      if (cleanup === 'dispose') bridge.dispose();
      expect(vi.getTimerCount()).toBe(0);
      transport.reply(requestId, 'accepted', {});
      expect(transport.sent.filter(packet => packet.command === 'run.cancel')).toHaveLength(0);
    } finally { bridge.dispose(); vi.useRealTimers(); }
  });
  it('counts late-acceptance observers against the sixteen-request capacity', async () => {
    vi.useFakeTimers();
    const transport = new FakeTransport(); const bridge = new DesktopBridge(transport, 100);
    try {
      const iterator = bridge.run(request(), 'success', new AbortController().signal)[Symbol.asyncIterator]();
      const rejected = expect(iterator.next()).rejects.toThrow('вовремя');
      await vi.advanceTimersByTimeAsync(100); await rejected;
      const requests = Array.from({ length: 15 }, () => bridge.request('session.info', {}).catch(error => error));
      await expect(bridge.request('session.info', {})).rejects.toThrow('Слишком много');
      expect(transport.sent).toHaveLength(16);
      bridge.dispose(); await Promise.all(requests);
      expect(vi.getTimerCount()).toBe(0);
    } finally { bridge.dispose(); vi.useRealTimers(); }
  });
  it('cleans up a broken or unresponsive native connection', async () => {
    const transport = new FakeTransport();
    const bridge = new DesktopBridge(transport, 10);
    await expect(bridge.request('session.info', {})).rejects.toThrow('вовремя');
    const run = async () => { for await (const value of bridge.run(request(), 'success', new AbortController().signal)) void value; };
    await expect(run()).rejects.toThrow('вовремя');
    bridge.dispose();
  });
});
