import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import { catalogSnapshotSchema, mcpEventSchema, referenceSliceResultSchema } from './contracts';
import type { CatalogSnapshot, GeometryReport, McpEvent, ProfileResolution, ReferenceSliceResult, RunRequest } from './contracts';
import { referenceMatchesProfile } from './catalog';
import { DesktopBridge } from './desktopBridge';
import type { NativeTransport } from './desktopBridge';
import { applyEvent, initialRun } from './state';

type Packet = { requestId: string; command: string; payload: Record<string, unknown> };
class Transport implements NativeTransport {
  listeners = new Set<(event: MessageEvent<unknown>) => void>();
  packets: Packet[] = [];
  onSend: (packet: Packet) => void = () => {};
  postMessage(value: unknown) { const packet = value as Packet; this.packets.push(packet); this.onSend(packet); }
  addEventListener(_type: 'message', listener: (event: MessageEvent<unknown>) => void) { this.listeners.add(listener); }
  removeEventListener(_type: 'message', listener: (event: MessageEvent<unknown>) => void) { this.listeners.delete(listener); }
  reply(id: string, kind: string, payload: unknown) { this.listeners.forEach(listener => listener({ data: { version: 1, requestId: id, kind, payload, error: null } } as MessageEvent<unknown>)); }
}

const request = (): RunRequest => ({ runId: crypto.randomUUID(), modelId: crypto.randomUUID(), revision: 1,
  requirements: 'Reference fixture', printerId: 'reference-fff', materialId: 'reference-pla', unitsConfirmed: true });
const catalog: CatalogSnapshot = catalogSnapshotSchema.parse({ schemaVersion: 1, catalogId: 'reference', version: '1.0.0', simulated: true,
  printers: [{ id: 'reference-fff', name: 'Reference', buildVolumeMm: [220, 220, 250], materialIds: ['reference-pla'], simulated: true }],
  materials: [{ id: 'reference-pla', name: 'Reference PLA', minimumNozzleTemperatureC: 210, maximumNozzleTemperatureC: 210, minimumBedTemperatureC: 60, maximumBedTemperatureC: 60, simulated: true }],
  profiles: [{ id: 'reference-fff', version: '1.0.0', sha256: 'b'.repeat(64), printerId: 'reference-fff', materialId: 'reference-pla', simulated: true, source: 'Component fixture' }],
});
const geometry = (input: RunRequest, sha256 = 'a'.repeat(64)): GeometryReport => ({ modelId: input.modelId, sha256,
  triangleCount: 1728, dimensionsMm: [72, 72, 30], watertight: null, hasSelfIntersections: null, format: 'binary', units: 'assumed-mm', warnings: [],
  topology: { boundaryEdgeCount: 0, nonManifoldEdgeCount: 0, inconsistentWindingEdgeCount: 0, closedEdgeManifold: true } });
const profile = (input: RunRequest, sha256 = 'a'.repeat(64)): ProfileResolution => ({ modelId: input.modelId, modelSha256: sha256,
  profileId: 'reference-fff', profileSha256: 'b'.repeat(64), profileVersion: '1.0.0', catalogVersion: '1.0.0', printerId: input.printerId, materialId: input.materialId,
  simulated: true, source: 'Component fixture', unitsConfirmed: true, buildVolumeMm: [220, 220, 250], layerHeightMm: .2, infillPercent: 30, nozzleTemperatureC: 210, bedTemperatureC: 60, warnings: [] });
const result = (input: RunRequest, selected = profile(input)): ReferenceSliceResult => ({ artifact: { artifactId: crypto.randomUUID(), modelId: input.modelId,
  runId: input.runId, modelSha256: selected.modelSha256, profileSha256: selected.profileSha256, sha256: 'c'.repeat(64), purpose: 'reference-only', slicerVersion: '2.9.6', byteLength: 2_600_000 },
  revision: input.revision, printerId: input.printerId, materialId: input.materialId, profileId: selected.profileId, layerHeightMm: .2, infillPercent: 30,
  nozzleTemperatureC: 210, bedTemperatureC: 60, elapsedMilliseconds: 3500, explanation: 'Fixed synthetic reference fixture, no actual CLI' });
const event = (input: RunRequest, sequence: number, type: string, payload: unknown = {}): McpEvent => mcpEventSchema.parse({
  schemaVersion: 1, eventId: crypto.randomUUID(), runId: input.runId, revision: input.revision, sequence, type, payload, timestamp: new Date().toISOString(),
});

async function setup() {
  const transport = new Transport(); const bridge = new DesktopBridge(transport); const input = request();
  const bytes = new Uint8Array([1, 2, 3]);
  const hash = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))).map(value => value.toString(16).padStart(2, '0')).join('');
  transport.onSend = packet => {
    if (packet.command === 'catalog.list') transport.reply(packet.requestId, 'result', catalog);
    if (packet.command === 'reference.status') transport.reply(packet.requestId, 'result', { available: true, message: 'Fixture', catalog, modelSha256: hash });
    if (packet.command === 'model.demo') transport.reply(packet.requestId, 'result', { modelId: input.modelId, name: 'fixture.stl', sha256: hash,
      contentBase64: btoa(String.fromCharCode(...bytes)), geometry: geometry(input, hash) });
  };
  const signal = new AbortController().signal;
  await bridge.catalog(signal); await bridge.referenceStatus(signal); await bridge.model('model.demo', signal);
  const selected = profile(input, hash); const sliced = result(input, selected);
  return { transport, bridge, input, selected, sliced, hash };
}

describe('Reference artifact contract and state', () => {
  it('accepts the thirteenth C# event and rejects fake cloud/production/path attributes', () => {
    const fixtures = JSON.parse(readFileSync(new URL('../contracts/fixtures/events.json', import.meta.url), 'utf8')) as McpEvent[];
    const sliced = fixtures.find(value => value.type === 'slice.created');
    expect(sliced?.type).toBe('slice.created');
    const value = result(request());
    expect(referenceSliceResultSchema.safeParse(value).success).toBe(true);
    expect(referenceSliceResultSchema.safeParse({ ...value, artifact: { ...value.artifact, purpose: 'production' } }).success).toBe(false);
    expect(referenceSliceResultSchema.safeParse({ ...value, artifact: { ...value.artifact, internalPath: 'C:\\result.gcode' } }).success).toBe(false);
    expect(referenceSliceResultSchema.safeParse({ ...value, simulated: false }).success).toBe(false);
    expect(referenceSliceResultSchema.safeParse({ ...value, artifact: { ...value.artifact, byteLength: 16 * 1024 * 1024 + 1 } }).success).toBe(false);
  });
  it.each(['run', 'model', 'modelHash', 'profileHash', 'version', 'revision', 'material', 'printer', 'layer', 'temperature'] as const)
    ('rejects a mismatched reference binding: %s', kind => {
      const input = request(); const selected = profile(input); const sliced = result(input, selected);
      if (kind === 'run') sliced.artifact.runId = crypto.randomUUID();
      if (kind === 'model') sliced.artifact.modelId = crypto.randomUUID();
      if (kind === 'modelHash') sliced.artifact.modelSha256 = 'f'.repeat(64);
      if (kind === 'profileHash') sliced.artifact.profileSha256 = 'f'.repeat(64);
      if (kind === 'version') sliced.artifact.slicerVersion = 'unknown';
      if (kind === 'revision') sliced.revision++;
      if (kind === 'material') sliced.materialId = 'other';
      if (kind === 'printer') sliced.printerId = 'other';
      if (kind === 'layer') sliced.layerHeightMm = .3;
      if (kind === 'temperature') sliced.nozzleTemperatureC = 220;
      expect(referenceMatchesProfile(input, sliced, selected)).toBe(false);
    });
  it('keeps real and demo results distinct and clears candidate on failure or cancellation', () => {
    const input = request(); const selected = profile(input); const sliced = result(input, selected);
    const state = { ...initialRun(input.revision, input.modelId), runId: input.runId, status: 'running' as const, mode: 'reference' as const, profile: selected };
    const accepted = applyEvent(state, event(input, 1, 'slice.created', sliced));
    expect(accepted.reference).toEqual(sliced); expect(accepted.result).toBeNull();
    expect(applyEvent(accepted, event(input, 2, 'run.cancelled')).reference).toBeNull();
    expect(applyEvent(accepted, event(input, 2, 'run.failed', { message: 'failed' })).reference).toBeNull();
    expect(applyEvent({ ...state, mode: 'demo' }, event(input, 1, 'slice.created', sliced)).reference).toBeNull();
    expect(applyEvent({ ...state, revision: 2 }, event(input, 1, 'slice.created', sliced))).toMatchObject({ reference: null, lastSequence: 0 });
  });
});

describe('Reference desktop transport', () => {
  it('receives genuine-artifact metadata only in reference mode', async () => {
    const { transport, bridge, input, selected, sliced, hash } = await setup();
    transport.onSend = packet => {
      transport.reply(packet.requestId, 'accepted', {});
      const stream = [event(input, 1, 'geometry.analyzed', geometry(input, hash)), event(input, 2, 'profile.resolved', selected),
        event(input, 3, 'slice.created', sliced), event(input, 4, 'run.completed')];
      stream.forEach(value => transport.reply(packet.requestId, 'event', value)); transport.reply(packet.requestId, 'end', {});
    };
    const values = []; for await (const value of bridge.run(input, 'reference', new AbortController().signal)) values.push(value.type);
    expect(values).toContain('slice.created'); expect(values.at(-1)).toBe('run.completed'); bridge.dispose();
  });
  it.each(['missing', 'duplicate', 'wrongRun', 'wrongHash', 'demoMode'] as const)('rejects malformed reference stream: %s', async kind => {
    const { transport, bridge, input, selected, sliced, hash } = await setup();
    transport.onSend = packet => {
      if (packet.command === 'run.cancel') { transport.reply(packet.requestId, 'result', { cancelled: true }); return; }
      transport.reply(packet.requestId, 'accepted', {});
      transport.reply(packet.requestId, 'event', event(input, 1, 'geometry.analyzed', geometry(input, hash)));
      transport.reply(packet.requestId, 'event', event(input, 2, 'profile.resolved', selected));
      if (kind === 'wrongRun') sliced.artifact.runId = crypto.randomUUID();
      if (kind === 'wrongHash') sliced.artifact.modelSha256 = 'f'.repeat(64);
      let sequence = 3;
      if (kind !== 'missing') transport.reply(packet.requestId, 'event', event(input, sequence++, 'slice.created', sliced));
      if (kind === 'duplicate') transport.reply(packet.requestId, 'event', event(input, sequence++, 'slice.created', sliced));
      transport.reply(packet.requestId, 'event', event(input, sequence, 'run.completed')); transport.reply(packet.requestId, 'end', {});
    };
    const collect = async () => { for await (const _ of bridge.run(input, kind === 'demoMode' ? 'success' : 'reference', new AbortController().signal)) { /* consume */ } };
    await expect(collect()).rejects.toThrow(); bridge.dispose();
  });
  it('denies reference when no capability has been confirmed', async () => {
    const transport = new Transport(); const bridge = new DesktopBridge(transport);
    const collect = async () => { for await (const _ of bridge.run(request(), 'reference', new AbortController().signal)) { /* consume */ } };
    await expect(collect()).rejects.toThrow('недоступен'); expect(transport.packets).toHaveLength(0); bridge.dispose();
  });
  it('coalesces rapid revision invalidations and denies a stale run', async () => {
    const transport = new Transport(); const bridge = new DesktopBridge(transport);
    const first = bridge.invalidate(2); const second = bridge.invalidate(3); const third = bridge.invalidate(4);
    expect(transport.packets).toHaveLength(1);
    transport.reply(transport.packets[0].requestId, 'result', { revision: 2 });
    await Promise.resolve(); await Promise.resolve();
    expect(transport.packets).toHaveLength(2); expect(transport.packets[1].payload).toEqual({ revision: 4 });
    transport.reply(transport.packets[1].requestId, 'result', { revision: 4 });
    await Promise.all([first, second, third]);
    const collect = async () => { for await (const _ of bridge.run(request(), 'success', new AbortController().signal)) { /* consume */ } };
    await expect(collect()).rejects.toThrow('устарел'); bridge.dispose();
  });
  it('exports by IDs and revision without sending renderer G-code or file paths', async () => {
    const { transport, bridge, sliced } = await setup();
    transport.onSend = packet => transport.reply(packet.requestId, 'result', { saved: true, artifact: sliced.artifact });
    expect(await bridge.saveArtifact(sliced)).toBe(true);
    const packet = transport.packets.at(-1)!;
    expect(packet.command).toBe('artifact.save'); expect(Object.keys(packet.payload).sort()).toEqual(['artifactId', 'modelId', 'revision', 'runId']);
    transport.onSend = packet => transport.reply(packet.requestId, 'result', { saved: true, artifact: { ...sliced.artifact, sha256: 'f'.repeat(64) } });
    await expect(bridge.saveArtifact(sliced)).rejects.toThrow('другой привязкой');
    transport.onSend = packet => transport.reply(packet.requestId, 'result', { saved: false, artifact: null });
    expect(await bridge.saveArtifact(sliced)).toBe(false); bridge.dispose();
  });
});
