import { cpSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { resolve, join } from 'node:path';

// Preparation/build step only. The application never manufactures expected hashes at startup.
export function prepareDesktopReference(root, desktop, worker) {
  const bundle = resolve(root, 'vendor/prusaslicer-2.9.6/PrusaSlicer-2.9.6');
  if (!existsSync(join(bundle, 'prusa-slicer-console.exe'))) {
    console.log('Reference CLI unavailable: run npm run slicer:prepare before building.');
    return;
  }
  const manifest = readFileSync(resolve(root, 'reference/prusaslicer-2.9.6-files.json'));
  if (createHash('sha256').update(manifest).digest('hex') !== 'cc6c7dbde778c83babe27a261c23b6a0438e84a8473230f5f34299ce10aa92e0')
    throw new Error('Reference bundle manifest changed');
  const expected = JSON.parse(manifest);
  for (const [name, hash] of Object.entries(expected))
    if (createHash('sha256').update(readFileSync(join(bundle, name))).digest('hex') !== hash)
      throw new Error(`Reference bundle mismatch: ${name}`);
  cpSync(bundle, join(desktop, 'slicer/prusaslicer-2.9.6'), { recursive: true });
  cpSync(resolve(root, 'reference'), join(desktop, 'reference'), { recursive: true });
  cpSync(worker, join(desktop, 'worker'), { recursive: true });
  const gateNames = ['Aria.Additive.WorkerGate.exe', 'Aria.Additive.WorkerGate.dll', 'Aria.Additive.Core.dll',
    'Aria.Additive.Contracts.dll', 'Aria.Additive.WorkerGate.deps.json', 'Aria.Additive.WorkerGate.runtimeconfig.json'];
  const gateFiles = Object.fromEntries(gateNames.map(name => [name, createHash('sha256').update(readFileSync(join(worker, name))).digest('hex')]));
  mkdirSync(join(desktop, 'reference'), { recursive: true });
  writeFileSync(join(desktop, 'reference/gate-build-manifest.json'), JSON.stringify(gateFiles));
  console.log('Prepared desktop synthetic reference CLI bundle.');
}
