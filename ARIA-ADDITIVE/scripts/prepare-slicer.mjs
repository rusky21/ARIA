import { createHash, randomUUID } from 'node:crypto';
import { createWriteStream, existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { pipeline } from 'node:stream/promises';
import { Readable, Transform } from 'node:stream';
import { resolve, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const root = fileURLToPath(new URL('../', import.meta.url));
const version = '2.9.6';
const url = 'https://github.com/prusa3d/PrusaSlicer/releases/download/version_2.9.6/PrusaSlicer-2.9.6.zip';
const expectedHash = '5aaf22e42f95accecfa122d23a835911f289ecc2ff606db3e83d637ddcc0a209';
const expectedLength = 106598059;
const cache = resolve(root, '.vendor-cache');
const destination = resolve(root, 'vendor', `prusaslicer-${version}`);
mkdirSync(cache, { recursive: true });
const archive = join(cache, `PrusaSlicer-${version}.zip`);
if (!existsSync(archive)) {
  const response = await fetch(url, { signal: AbortSignal.timeout(180000) });
  if (!response.ok || !response.body) throw new Error(`Slicer archive HTTP ${response.status}`);
  let bytes = 0;
  const budget = new Transform({ transform(chunk, _encoding, callback) {
    bytes += chunk.length;
    callback(bytes > expectedLength ? new Error('Archive byte limit exceeded') : null, chunk);
  } });
  console.log(`Downloading official PrusaSlicer ${version} (${expectedLength} bytes)`);
  await pipeline(Readable.fromWeb(response.body), budget, createWriteStream(archive, { flags: 'wx' }));
}
const bytes = readFileSync(archive);
if (bytes.length !== expectedLength || createHash('sha256').update(bytes).digest('hex') !== expectedHash)
  throw new Error('Official archive size/SHA-256 mismatch. Preserve the rejected archive for inspection.');
console.log('Official archive SHA-256 verified.');
if (!existsSync(destination)) {
  mkdirSync(resolve(root, 'vendor'), { recursive: true });
  const stage = resolve(root, 'vendor', `.stage-${randomUUID()}`);
  const quote = value => `'${value.replaceAll("'", "''")}'`;
  const command = `Add-Type -AssemblyName System.IO.Compression.FileSystem
$archivePath = ${quote(archive)}
$stagePath = ${quote(stage)}
$destinationPath = ${quote(destination)}
$zip = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
try {
  if ($zip.Entries.Count -gt 10000) { throw 'Archive entry limit' }
  [long]$total = 0
  foreach ($entry in $zip.Entries) {
    $entryPath = $entry.FullName.Replace('/', '\\')
    if ([System.IO.Path]::IsPathRooted($entryPath) -or $entryPath.Contains(':') -or $entryPath.Split('\\').Contains('..')) { throw 'Archive path rejected' }
    $targetPath = [System.IO.Path]::GetFullPath((Join-Path $stagePath $entryPath))
    if (-not $targetPath.StartsWith($stagePath + '\\', [System.StringComparison]::OrdinalIgnoreCase)) { throw 'Archive path boundary rejected' }
    $total += $entry.Length
    if ($total -gt 1073741824 -or $entry.Length -gt 268435456) { throw 'Archive expanded byte limit' }
  }
} finally { $zip.Dispose() }
[System.IO.Compression.ZipFile]::ExtractToDirectory($archivePath, $stagePath)
if (-not $stagePath.StartsWith(${quote(resolve(root, 'vendor') + '\\')}, [System.StringComparison]::OrdinalIgnoreCase) -or
    -not $destinationPath.StartsWith(${quote(resolve(root, 'vendor') + '\\')}, [System.StringComparison]::OrdinalIgnoreCase)) { throw 'Vendor move boundary rejected' }
Move-Item -LiteralPath $stagePath -Destination $destinationPath`;
  const result = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', command], { cwd: root, stdio: 'inherit', windowsHide: true, shell: false });
  if (result.error || result.status !== 0) throw result.error ?? new Error(`Archive extraction failed: ${result.status}`);
}
const executables = [];
const pinnedManifest = readFileSync(resolve(root, 'reference/prusaslicer-2.9.6-files.json'));
if (createHash('sha256').update(pinnedManifest).digest('hex') !== 'cc6c7dbde778c83babe27a261c23b6a0438e84a8473230f5f34299ce10aa92e0')
  throw new Error('Pinned bundle manifest changed');
const expectedFiles = JSON.parse(pinnedManifest.toString('utf8'));
const bundleRoot = resolve(destination, 'PrusaSlicer-2.9.6');
const found = new Set();
function scan(folder) {
  for (const entry of readdirSync(folder, { withFileTypes: true })) {
    const path = join(folder, entry.name);
    if (entry.isDirectory()) scan(path);
    else if (entry.isFile()) {
      const name = relative(bundleRoot, path).replaceAll('\\', '/');
      if (!expectedFiles[name] || createHash('sha256').update(readFileSync(path)).digest('hex') !== expectedFiles[name])
        throw new Error(`Bundle integrity mismatch: ${name}`);
      found.add(name);
      if (/prusa-slicer.*\.exe$/i.test(entry.name)) executables.push(relative(destination, path));
    } else throw new Error('Non-regular bundle entry');
  }
}
scan(bundleRoot);
if (found.size !== Object.keys(expectedFiles).length) throw new Error('Incomplete slicer bundle');
writeFileSync(join(cache, 'source.json'), JSON.stringify({ version, url, sha256: expectedHash, bytes: expectedLength,
  source: 'https://api.github.com/repos/prusa3d/PrusaSlicer/releases/tags/version_2.9.6', executables }, null, 2));
console.log(JSON.stringify({ directory: destination, executables }, null, 2));
