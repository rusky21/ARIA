import { readFileSync, writeFileSync, existsSync, mkdirSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const manifest = JSON.parse(readFileSync(resolve(root, 'reference/mcp-packages.json'), 'utf8'));
const feed = resolve(root, '.nuget-feed');
mkdirSync(feed, { recursive: true });
for (const item of manifest.packages) {
  const filename = `${item.id}.${item.version}.nupkg`;
  const target = join(feed, filename);
  let bytes;
  if (existsSync(target)) bytes = readFileSync(target);
  else {
    const response = await fetch(`https://api.nuget.org/v3-flatcontainer/${item.id}/${item.version}/${filename}`);
    if (!response.ok) throw new Error(`MCP package unavailable: ${item.id}`);
    bytes = Buffer.from(await response.arrayBuffer());
  }
  if (createHash('sha512').update(bytes).digest('base64') !== item.sha512) throw new Error(`MCP package hash mismatch: ${item.id}`);
  if (!existsSync(target)) writeFileSync(target, bytes, { flag: 'wx' });
}
console.log(`Prepared ${manifest.packages.length} pinned MCP packages. Runtime never downloads them.`);
