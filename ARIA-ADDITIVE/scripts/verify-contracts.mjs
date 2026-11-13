import { mkdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';
import { spawnSync } from 'node:child_process';

const root = fileURLToPath(new URL('../', import.meta.url));
const home = resolve(root, '.dotnet-home');
const appdata = resolve(home, 'appdata');
mkdirSync(appdata, { recursive: true });
const env = {
  ...process.env,
  DOTNET_CLI_HOME: home,
  DOTNET_CLI_TELEMETRY_OPTOUT: '1',
  DOTNET_GENERATE_ASPNET_CERTIFICATE: 'false',
  DOTNET_ADD_GLOBAL_TOOLS_TO_PATH: 'false',
  ...(process.platform === 'win32' ? { APPDATA: appdata } : {}),
};
for (const args of [
  ['restore', 'contracts/ContractProbe/ContractProbe.csproj', '--configfile', resolve(root, 'contracts/NuGet.Config'), '-p:NuGetAudit=false'],
  ['run', '--no-restore', '--project', 'contracts/ContractProbe', '--', 'contracts/fixtures/events.json'],
]) {
  const result = spawnSync('dotnet', args, { cwd: root, env, stdio: 'inherit', shell: false, windowsHide: true });
  if (result.error) { console.error(result.error.message); process.exit(1); }
  if (result.status !== 0) process.exit(result.status ?? 1);
}
