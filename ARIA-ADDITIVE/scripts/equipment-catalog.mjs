import { createHash } from 'node:crypto';
import { closeSync, existsSync, mkdirSync, openSync, readSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

export const source = Object.freeze({
  repository: 'OrcaSlicer/OrcaSlicer',
  commit: 'a26501c0ed65b3a6546228ce5ab46cf962da00e9',
  license: 'AGPL-3.0',
});
const root = fileURLToPath(new URL('../', import.meta.url));
const directory = resolve(root, 'research/equipment/orca-2026-10-24');
const lockPath = resolve(root, 'reference/equipment-research-lock.json');
const maximumFile = 512 * 1024;
const maximumTotal = 8 * 1024 * 1024;
const digest = bytes => createHash('sha256').update(bytes).digest('hex');
const compare = (a, b) => a < b ? -1 : a > b ? 1 : 0;
function readBounded(path, maximum) {
  const file = openSync(path, 'r');
  try {
    const buffer = Buffer.alloc(maximum + 1); let length = 0;
    while (length <= maximum) {
      const read = readSync(file, buffer, length, buffer.length - length, null);
      if (!read) break;
      length += read;
    }
    if (length > maximum) throw new Error('CATALOG_FILE_LIMIT');
    return Buffer.from(buffer.subarray(0, length));
  } finally { closeSync(file); }
}
function parseJson(bytes) {
  const value = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(bytes));
  function depth(item, level) {
    if (level > 16) throw new Error('CATALOG_JSON_DEPTH');
    if (item && typeof item === 'object') for (const child of Object.values(item)) depth(child, level + 1);
  }
  depth(value, 0); return value;
}
function requireValue(value, condition) { if (!condition(value)) throw new Error('CATALOG_SOURCE_REJECTED'); return value; }
export function text(value, maximum = 240) {
  return requireValue(value, item => typeof item === 'string' && item.trim().length > 0 && item.length <= maximum && !/[\p{Cc}\p{Cf}]/u.test(item));
}
export function relativePath(value) {
  text(value, 300);
  if (value.includes('\\') || value.includes(':') || value.includes('%') || value.split('/').some(part => !part || part === '.' || part === '..'))
    throw new Error('CATALOG_PATH_REJECTED');
  return value;
}
function list(value) {
  requireValue(value, item => Array.isArray(item) && item.length <= 10000);
  return value.map(item => ({ name: text(item?.name), subPath: relativePath(item?.sub_path) }));
}
export function normalizeVendor(fileName, raw) {
  text(fileName, 100);
  if (!fileName.endsWith('.json') || fileName.includes('/') || fileName.includes('\\') || fileName === '..') throw new Error('CATALOG_PATH_REJECTED');
  requireValue(raw, item => item && typeof item === 'object' && !Array.isArray(item));
  if (!Object.hasOwn(raw, 'machine_model_list')) return null;
  const vendor = text(raw.name, 100);
  const version = text(raw.version, 80);
  const models = list(raw.machine_model_list);
  const unique = new Set();
  for (const item of models) {
    if (unique.has(item.name)) throw new Error('CATALOG_DUPLICATE_MODEL');
    unique.add(item.name);
    if (!item.subPath.startsWith('machine/') || !item.subPath.endsWith('.json')) throw new Error('CATALOG_PATH_REJECTED');
  }
  const count = key => Object.hasOwn(raw, key) ? list(raw[key]).length : 0;
  return { fileName, vendor, version, models, references: {
    machine: count('machine_list'), process: count('process_list'), filament: count('filament_list'),
  } };
}
export function buildCatalog(files) {
  if (!Array.isArray(files) || files.length > 256) throw new Error('CATALOG_LIST_LIMIT');
  const paths = new Set(); let total = 0;
  const entries = []; const vendors = []; const omitted = [];
  for (const file of [...files].sort((a, b) => compare(a.path, b.path))) {
    const path = relativePath(file.path);
    if (path.includes('/') || paths.has(path)) throw new Error('CATALOG_DUPLICATE_SOURCE');
    paths.add(path);
    if (!Buffer.isBuffer(file.bytes) || file.bytes.length > maximumFile || (total += file.bytes.length) > maximumTotal) throw new Error('CATALOG_FILE_LIMIT');
    if (!file.path.endsWith('.json')) continue;
    const vendor = normalizeVendor(file.path, parseJson(file.bytes));
    if (!vendor) { omitted.push({ path: file.path, reason: 'no-machine-model-list' }); continue; }
    vendors.push({ sourceIndex: file.path, name: vendor.vendor, version: vendor.version, modelCount: vendor.models.length, references: vendor.references });
    for (const model of vendor.models) entries.push({
      id: 'orca-' + digest(Buffer.from(file.path + '\0' + model.name)),
      sourceId: 'orca-index', vendor: vendor.vendor, name: model.name,
      technology: 'unknown', qualification: 'metadata-only',
      sourceIndex: file.path, sourceIndexSha256: digest(file.bytes),
      modelPath: relativePath(file.path.slice(0, -5) + '/' + model.subPath),
    });
  }
  if (entries.length > 10000 || new Set(entries.map(item => item.id)).size !== entries.length) throw new Error('CATALOG_DUPLICATE_MODEL');
  return { schemaVersion: 1, purpose: 'research-metadata-only', source: {
    id: 'orca-index', repository: source.repository, commit: source.commit, license: source.license,
    licensePath: 'LICENSE.txt',
  }, vendors, models: entries, omitted };
}
async function download(url, maximum) {
  const parsed = new URL(url);
  if (parsed.protocol !== 'https:' || !['api.github.com', 'raw.githubusercontent.com'].includes(parsed.hostname)) throw new Error('CATALOG_HOST_REJECTED');
  const response = await fetch(url, { redirect: 'error', signal: AbortSignal.timeout(20000), headers: {
    'User-Agent': 'ARIA-Additive-research', Accept: 'application/vnd.github+json',
  } });
  if (!response.ok || !response.body) throw new Error('CATALOG_HTTP_' + response.status);
  const chunks = []; let length = 0;
  for await (const chunk of response.body) {
    length += chunk.length;
    if (length > maximum) { await response.body.cancel().catch(() => {}); throw new Error('CATALOG_DOWNLOAD_LIMIT'); }
    chunks.push(chunk);
  }
  return Buffer.concat(chunks);
}
async function capture() {
  if (existsSync(directory)) throw new Error('Research snapshot already exists; verify it or select a new pinned snapshot in source.');
  const base = `https://raw.githubusercontent.com/${source.repository}/${source.commit}/`;
  const listing = parseJson(await download(`https://api.github.com/repos/${source.repository}/contents/resources/profiles?ref=${source.commit}`, maximumFile));
  if (!Array.isArray(listing) || listing.length > 256) throw new Error('CATALOG_LIST_LIMIT');
  const names = listing.filter(item => item.type === 'file' && item.name.endsWith('.json')).map(item => text(item.name, 100)).sort(compare);
  if (new Set(names).size !== names.length || names.some(name => relativePath(name).includes('/'))) throw new Error('CATALOG_PATH_REJECTED');
  const files = []; let total = 0; let next = 0;
  await Promise.all(Array.from({ length: 4 }, async () => {
    while (next < names.length) {
      const name = names[next++];
      const bytes = await download(base + 'resources/profiles/' + encodeURIComponent(name), maximumFile);
      total += bytes.length; if (total > maximumTotal) throw new Error('CATALOG_TOTAL_LIMIT');
      files.push({ path: name, bytes });
    }
  }));
  const license = await download(base + 'LICENSE.txt', maximumFile);
  files.push({ path: 'LICENSE.txt', bytes: license });
  const catalog = buildCatalog(files);
  const manifest = { schemaVersion: 1, ...source, files: files.sort((a,b) => compare(a.path,b.path)).map(file => ({ path: file.path, bytes: file.bytes.length, sha256: digest(file.bytes) })) };
  mkdirSync(resolve(directory, 'raw'), { recursive: true });
  for (const file of files) writeFileSync(resolve(directory, 'raw', file.path), file.bytes, { flag: 'wx' });
  const manifestBytes = Buffer.from(JSON.stringify(manifest, null, 2) + '\n');
  const catalogBytes = Buffer.from(JSON.stringify(catalog, null, 2) + '\n');
  writeFileSync(resolve(directory, 'manifest.json'), manifestBytes, { flag: 'wx' });
  writeFileSync(resolve(directory, 'catalog.json'), catalogBytes, { flag: 'wx' });
  writeFileSync(lockPath, JSON.stringify({ schemaVersion: 1, ...source, manifestSha256: digest(manifestBytes), catalogSha256: digest(catalogBytes) }, null, 2) + '\n', { flag: 'wx' });
  console.log(JSON.stringify({ mode: 'capture', models: catalog.models.length, vendors: catalog.vendors.length, files: files.length, bytes: total + license.length, catalogSha256: digest(catalogBytes) }));
}
export function verify() {
  const lock = parseJson(readBounded(lockPath, 4096));
  const manifestBytes = readBounded(resolve(directory, 'manifest.json'), 64 * 1024);
  if (lock.schemaVersion !== 1 || lock.repository !== source.repository || lock.commit !== source.commit || lock.license !== source.license ||
      !/^[a-f0-9]{64}$/.test(lock.manifestSha256) || !/^[a-f0-9]{64}$/.test(lock.catalogSha256) || digest(manifestBytes) !== lock.manifestSha256)
    throw new Error('CATALOG_LOCK_REJECTED');
  const manifest = parseJson(manifestBytes);
  if (manifest.schemaVersion !== 1 || manifest.repository !== source.repository || manifest.commit !== source.commit || manifest.license !== source.license || !Array.isArray(manifest.files) || manifest.files.length > 256)
    throw new Error('CATALOG_MANIFEST_REJECTED');
  const unique = new Set(); let total = 0;
  const files = manifest.files.map(item => {
    const path = relativePath(item.path);
    if (path.includes('/') || unique.has(path)) throw new Error('CATALOG_MANIFEST_REJECTED');
    unique.add(path);
    const bytes = readBounded(resolve(directory, 'raw', path), maximumFile);
    total += bytes.length;
    if (bytes.length > maximumFile || total > maximumTotal || bytes.length !== item.bytes || digest(bytes) !== item.sha256) throw new Error('CATALOG_HASH_MISMATCH');
    return { path, bytes };
  });
  if (!unique.has('LICENSE.txt')) throw new Error('CATALOG_LICENSE_MISSING');
  const catalog = buildCatalog(files);
  const serialized = JSON.stringify(catalog, null, 2) + '\n';
  const catalogBytes = readBounded(resolve(directory, 'catalog.json'), maximumTotal);
  if (digest(catalogBytes) !== lock.catalogSha256 || !catalogBytes.equals(Buffer.from(serialized))) throw new Error('CATALOG_REPRODUCIBILITY');
  return { mode: 'offline-verify', models: catalog.models.length, vendors: catalog.vendors.length, sourceFiles: files.length, catalogSha256: digest(Buffer.from(serialized)) };
}
if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  if (process.argv[2] === '--capture') await capture();
  else if (!process.argv[2] || process.argv[2] === '--verify') console.log(JSON.stringify(verify()));
  else throw new Error('Use --verify (offline) or --capture (developer preparation only).');
}
