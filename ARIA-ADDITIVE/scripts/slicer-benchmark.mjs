import { createHash } from 'node:crypto';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const root = fileURLToPath(new URL('../', import.meta.url));
const home = resolve(root, '.dotnet-home');
mkdirSync(resolve(home, 'appdata'), { recursive: true });
mkdirSync(resolve(root, '.vendor-cache'), { recursive: true });
const env = { ...process.env, DOTNET_CLI_HOME: home, APPDATA: resolve(home, 'appdata'),
  NUGET_PACKAGES: resolve(root, '.nuget-packages'), DOTNET_CLI_TELEMETRY_OPTOUT: '1',
  DOTNET_GENERATE_ASPNET_CERTIFICATE: 'false', DOTNET_ADD_GLOBAL_TOOLS_TO_PATH: 'false' };
function dotnet(args) {
  const result = spawnSync('dotnet', args, { cwd: root, env, stdio: 'inherit', windowsHide: true, shell: false });
  if (result.error) throw result.error;
  if (result.status !== 0) process.exit(result.status ?? 1);
}
for (const project of ['native/WorkerGate/Aria.Additive.WorkerGate.csproj', 'native/SlicerProbe/Aria.Additive.SlicerProbe.csproj']) {
  dotnet(['restore', project, '--configfile', resolve(root, 'native/NuGet.Config'), '--locked-mode']);
  dotnet(['build', project, '--no-restore', '-c', 'Release']);
}
const gate = resolve(root, 'native/WorkerGate/bin/Release/net10.0');
const hashes = {};
for (const name of readdirSync(gate, { withFileTypes: true }))
  if (name.isFile()) hashes[name.name] = createHash('sha256').update(readFileSync(join(gate, name.name))).digest('hex');
writeFileSync(resolve(root, '.vendor-cache/gate-build-manifest.json'), JSON.stringify(hashes));
dotnet(['run', '--no-build', '--no-restore', '-c', 'Release', '--project', 'native/SlicerProbe', '--', root]);
