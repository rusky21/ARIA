import { z } from 'zod';

const sha256 = z.string().regex(/^[a-f0-9]{64}$/);
export const sliceArtifactSchema = z.object({
  artifactId: z.string().uuid(),
  modelId: z.string().uuid(),
  runId: z.string().uuid(),
  sha256,
  byteLength: z.number().int().positive().max(16 * 1024 * 1024),
  slicerVersion: z.string().min(1).max(100),
  profileSha256: sha256,
  modelSha256: sha256,
  purpose: z.literal('reference-only'),
}).strict();

export const enqueueRequestSchema = z.object({
  artifactId: z.string().uuid(),
  artifactSha256: sha256,
  printerId: z.string().min(1).max(80),
  idempotencyKey: z.string().uuid(),
  approvalId: z.string().uuid(),
}).strict();

export const queueReceiptSchema = z.object({
  jobId: z.string().uuid(),
  state: z.literal('queued'),
}).strict();

export type SliceArtifact = z.infer<typeof sliceArtifactSchema>;
export type EnqueueRequest = z.infer<typeof enqueueRequestSchema>;
export type QueueReceipt = z.infer<typeof queueReceiptSchema>;
