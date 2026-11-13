import type { GeometryReport, McpEvent, ProfileResolution, ReferenceSliceResult, RunResult, ToolName } from './contracts';
import { referenceMatchesProfile, resultMatchesProfile } from './catalog';

export type RunStatus = 'idle' | 'running' | 'succeeded' | 'failed' | 'cancelled';
export type ToolState = { name: ToolName; callId: string; status: 'running' | 'succeeded' | 'failed' | 'cancelled'; progress: number; message: string };
export interface RunState {
  runId: string | null;
  modelId: string | null;
  revision: number;
  lastSequence: number;
  status: RunStatus;
  message: string;
  error: string | null;
  tools: ToolState[];
  result: RunResult | null;
  reference: ReferenceSliceResult | null;
  mode: 'demo' | 'reference';
  geometry: GeometryReport | null;
  profile: ProfileResolution | null;
  events: McpEvent[];
}
export const initialRun = (revision: number, modelId: string | null = null): RunState => ({
  runId: null, modelId, revision, lastSequence: 0, status: 'idle', message: '', error: null,
  tools: [], result: null, reference: null, mode: 'demo', geometry: null, profile: null, events: [],
});

export function applyEvent(state: RunState, event: McpEvent): RunState {
  if (event.runId !== state.runId || event.revision !== state.revision ||
      event.sequence <= state.lastSequence || state.status !== 'running') return state;
  if (event.type === 'geometry.analyzed' && event.payload.modelId !== state.modelId) return state;
  if (event.type === 'profile.resolved' && (event.payload.modelId !== state.modelId ||
      (state.geometry && event.payload.modelSha256 !== state.geometry.sha256))) return state;
  const next = { ...state, lastSequence: event.sequence, events: [...state.events, event].slice(-120) };
  switch (event.type) {
    case 'geometry.analyzed': return { ...next, geometry: event.payload };
    case 'profile.resolved': return { ...next, profile: event.payload };
    case 'message.delta': return { ...next, message: (state.message + event.payload.text).slice(-12000) };
    case 'tool.started': return { ...next, tools: [...state.tools, { name: event.payload.toolName, callId: event.payload.toolCallId, status: 'running', progress: 0, message: 'Запуск инструмента' }] };
    case 'tool.progress':
    case 'tool.completed':
    case 'tool.failed': return { ...next, tools: state.tools.map(tool => tool.callId !== event.payload.toolCallId ? tool : {
      ...tool,
      status: event.type === 'tool.completed' ? 'succeeded' : event.type === 'tool.failed' ? 'failed' : 'running',
      progress: event.type === 'tool.completed' ? 100 : event.type === 'tool.progress' ? event.payload.progress : tool.progress,
      message: event.type === 'tool.completed' ? event.payload.summary : event.payload.message,
    }) };
    case 'artifact.created': return state.mode === 'demo' && state.profile && resultMatchesProfile({
      modelId: state.modelId ?? '', revision: state.revision,
      materialId: state.profile.materialId, printerId: state.profile.printerId },
      event.payload, state.profile) ? { ...next, result: event.payload } : next;
    case 'slice.created': return state.mode === 'reference' && state.profile && referenceMatchesProfile({
      runId: state.runId ?? '', modelId: state.modelId ?? '', revision: state.revision,
      materialId: state.profile.materialId, printerId: state.profile.printerId }, event.payload, state.profile) ? { ...next, reference: event.payload } : next;
    case 'run.completed': return { ...next, status: 'succeeded' };
    case 'run.failed': return { ...next, status: 'failed', error: event.payload.message, result: null, reference: null, tools: state.tools.map(tool => tool.status === 'running' ? { ...tool, status: 'failed' } : tool) };
    case 'run.cancelled': return { ...next, status: 'cancelled', result: null, reference: null, tools: state.tools.map(tool => tool.status === 'running' ? { ...tool, status: 'cancelled' } : tool) };
    default: return next;
  }
}
