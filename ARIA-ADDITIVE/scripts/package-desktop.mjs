import { cpSync, existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { join, resolve, relative } from 'node:path';

const root = fileURLToPath(new URL('../', import.meta.url));
const source = resolve(root, 'native/Desktop/bin/Release/net10.0-windows');
const worker = resolve(root, 'native/WorkerGate/bin/Release/net10.0');
if (!existsSync(join(source, 'Aria.Additive.Desktop.exe')) || !existsSync(join(source, 'ui/index.html'))) throw new Error('Run npm run desktop:build first');
const name = process.argv[2] ?? 'ARIA-Additive';
if (!/^ARIA-Additive(?:-[A-Za-z0-9-]+)?$/.test(name)) throw new Error('Invalid release directory name');
const destination = resolve(root, 'release', name);
if (existsSync(destination)) throw new Error('Release directory already exists. Preserve or rename the previous build before packaging.');
mkdirSync(destination, { recursive: true });
cpSync(source, destination, { recursive: true, errorOnExist: true, force: false });
cpSync(worker, join(destination, 'worker'), { recursive: true });
writeFileSync(join(destination, 'README.txt'),
  'ARIA Additive — desktop + synthetic reference CLI\r\n\r\nStart Aria.Additive.Desktop.exe. Keep this entire directory.\r\nRequires installed .NET 10 Desktop Runtime x64 and WebView2 Runtime; these runtimes are not included.\r\nThe canvas shows the selected STL. Section Z clips the view and computes diagnostic contours in a separate worker. Closed contours are not proof of printability; heights use STL units until millimetres are confirmed.\r\nOpen Equipment in the rail: Find in network requests bounded one-shot IPv4 mDNS for OctoPrint/Moonraker on a native-approved interface. Select an announcement to probe its host-owned address over HTTP; announcements do not prove printer identity. Explicit IP scopes remain available. No subnet sweep, USB or physical start is implemented. Service responses remain untrusted candidates; network changes revoke the scope.\r\nIn a demo profile, confirm millimetres and open Orientation: calculate 24 axis rotations, preview a candidate, then apply it to a separately validated STL copy. The old result is revoked; repeat preparation. Bounds fit is not a printability check. Rotated files cannot use the pinned reference CLI.\r\nChoose the preparation route in the right inspector. Demo simulates slicing. Reference uses bundled PrusaSlicer 2.9.6 only with the built-in flange.\r\nReference is available when the prepared slicer/reference/worker directories are present; no automatic runtime download occurs.\r\nConfirm millimetres in the model card, run preparation, then use Save G-code in the bottom panel to export host-owned bytes via a native dialog. Bottom tabs show profile parameters, G-code metadata and the demo queue.\r\nEducational profiles are not approved for physical printing, 5D or real equipment. Physical start is disabled and reference artifacts cannot enter the demo queue.\r\nEmbedded MCP uses private bounded streams inside the host; there is no external HTTP/stdio endpoint. LLM and production queue/driver are not implemented. Requirements do not optimize the fixed reference profile.\r\nCandidate passports show per-fact provenance, conflicts and a two-minute lifetime. Moonraker printer/info reports Klipper host software only; hardware firmware, model, nozzle and loaded material stay unknown. Passport reads use scope/target IDs and no extra HTTP. Refine details opens a native form for explicitly selected nozzle/material confirmations or withdrawal of your own evidence. No values, acknowledgement or trust assertions are accepted from renderer JSON. Confirmations expire, do not establish physical identity and do not enable printing. For Moonraker candidates, Read Klipper parameters requests native permission and one bounded GET of configfile/settings, active extruder and primary mcu version. Configured nozzle is shown separately from the installed nozzle; differences prompt a check and never enable printing. Raw configuration/macros are not published or executed. Passport v2 adds two fields; older v1 assets are not mixed with this build. Optional Moonraker API key entry is native-only and used for a single parameter read, with HTTPS and normal certificate validation required outside the explicit loopback test harness. The key is not sent in bridge JSON or retained for retries/scans. Unencrypted HTTP has no key entry. API headers still require a managed string: this is not a zero-memory-residue guarantee. No JWT login, credential vault or equipment-qualified slicing route is implemented. Legacy whole-snapshot registry remains separate. Research catalogs are not packaged.\r\nSTL/INI/G-code stage and WebView2 profile use the disk. Job Object and ACL are not a complete OS sandbox or proof of air-gap.\r\nPrusaSlicer official source/release: https://github.com/prusa3d/PrusaSlicer/releases/tag/version_2.9.6\r\nIncluded resources retain their vendor notices. SHA256.json checks integrity only; this development build is not digitally signed.\r\n');
const hashes = {};
function scan(folder) {
  for (const entry of readdirSync(folder, { withFileTypes: true })) {
    const path = join(folder, entry.name);
    if (entry.isDirectory()) scan(path);
    else if (entry.isFile()) hashes[relative(destination, path).replaceAll('\\', '/')] = createHash('sha256').update(readFileSync(path)).digest('hex');
    else throw new Error('Unexpected non-regular release entry');
  }
}
scan(destination);
writeFileSync(join(destination, 'SHA256.json'), JSON.stringify(hashes, null, 2));
console.log(destination);
