import { mkdirSync, writeFileSync, readFileSync, existsSync, realpathSync, rmSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import { prepareDesktopReference } from './prepare-desktop-reference.mjs';

const root = fileURLToPath(new URL('../', import.meta.url));
const home = resolve(root, '.dotnet-home');
mkdirSync(resolve(home, 'appdata'), { recursive: true });
const env = { ...process.env, DOTNET_CLI_HOME: home, APPDATA: resolve(home, 'appdata'),
  ARIA_RUNTIME_ROOT: resolve(root, '.desktop-runtime'),
  NUGET_PACKAGES: resolve(root, '.nuget-packages'), DOTNET_CLI_TELEMETRY_OPTOUT: '1',
  DOTNET_GENERATE_ASPNET_CERTIFICATE: 'false', DOTNET_ADD_GLOBAL_TOOLS_TO_PATH: 'false' };
const command = process.argv[2] ?? 'build';
const version = '1.0.4258.31';
const feed = resolve(root, '.nuget-feed');
mkdirSync(feed, { recursive: true });
if (!existsSync(resolve(feed, `microsoft.web.webview2.${version}.nupkg`))) {
  const base = `https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/${version}/microsoft.web.webview2.${version}.nupkg`;
  const response = await fetch(base);
  if (!response.ok) throw new Error(`WebView2 package HTTP ${response.status}`);
  const bytes = Buffer.from(await response.arrayBuffer());
  const registrationResponse = await fetch(`https://api.nuget.org/v3/registration5-gz-semver2/microsoft.web.webview2/${version}.json`);
  if (!registrationResponse.ok) throw new Error('Package registration unavailable');
  const registration = await registrationResponse.json();
  if (!registration.catalogEntry.startsWith('https://api.nuget.org/v3/catalog0/')) throw new Error('Invalid catalog source');
  const catalogResponse = await fetch(registration.catalogEntry);
  if (!catalogResponse.ok) throw new Error('Package checksum unavailable');
  const catalog = await catalogResponse.json();
  if (catalog.packageHashAlgorithm !== 'SHA512') throw new Error('Unsupported package checksum');
  const expected = catalog.packageHash;
  if (createHash('sha512').update(bytes).digest('base64') !== expected) throw new Error('Package checksum mismatch');
  writeFileSync(resolve(feed, `microsoft.web.webview2.${version}.nupkg`), bytes);
}
function dotnet(args) {
  const result = spawnSync('dotnet', args, { cwd: root, env, stdio: 'inherit', windowsHide: true, shell: false });
  if (result.error) throw result.error;
  if (result.status !== 0) process.exit(result.status ?? 1);
}
const config = resolve(root, 'native/NuGet.Config');
// MSBuild copies current assets but leaves obsolete hashed bundles in the output.
const uiOutput = resolve(root, 'native/Desktop/bin/Release/net10.0-windows/ui');
if (existsSync(uiOutput)) {
  const actualUi = realpathSync(uiOutput);
  if (actualUi.toLowerCase() !== uiOutput.toLowerCase() || !actualUi.toLowerCase().startsWith(root.toLowerCase()))
    throw new Error('Refusing to clean UI outside the expected build output');
  rmSync(actualUi, { recursive: true, force: false });
}
for (const project of ['native/Desktop/Aria.Additive.Desktop.csproj', 'native/WorkerGate/Aria.Additive.WorkerGate.csproj', 'native/Core.Tests/Aria.Additive.Core.Tests.csproj', 'native/Mcp.Tests/Aria.Additive.Mcp.Tests.csproj']) {
  dotnet(['restore', project, '--configfile', config, '--locked-mode']);
  dotnet(['build', project, '--no-restore', '-c', 'Release']);
}
prepareDesktopReference(root, resolve(root, 'native/Desktop/bin/Release/net10.0-windows'), resolve(root, 'native/WorkerGate/bin/Release/net10.0'));
const index = resolve(root, 'native/Desktop/bin/Release/net10.0-windows/ui/index.html');
const csp = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; worker-src 'self' blob:; connect-src 'self'; img-src 'self' blob: data:; font-src 'self'; object-src 'none'; base-uri 'none'; frame-src 'none'; form-action 'none'";
const html = readFileSync(index, 'utf8');
if (!html.includes('Content-Security-Policy')) writeFileSync(index, html.replace('<head>', `<head><meta http-equiv="Content-Security-Policy" content="${csp}">`));
if (command === 'test') {
  dotnet(['run', '--no-restore', '--no-build', '-c', 'Release', '--project', 'native/Core.Tests']);
  dotnet(['run', '--no-restore', '--no-build', '-c', 'Release', '--project', 'native/Mcp.Tests']);
}
else if (command === 'smoke') dotnet(['run', '--no-restore', '--no-build', '-c', 'Release', '--project', 'native/Desktop', '--', '--smoke-test', resolve(root, 'artifacts/desktop-smoke.json')]);
else if (command !== 'build') throw new Error('Supported commands: build, test, smoke');
