# ARIA

[Русский](README.md) · **English** · [Contributing](CONTRIBUTING.en.md) · [Releases](https://github.com/rusky21/ARIA/releases) · [MIT](LICENSE)

**ARIA** brings together two independent applications. **AI Supporter** lets you monitor a local network and manage devices through a web dashboard, chat, or voice commands. **ARIA Additive** lets you inspect a 3D model, check its geometry, and try a 3D printing workflow. Both applications have Russian-language interfaces.

| Component | What it does | Technologies |
| --- | --- | --- |
| [AI Supporter server](AI-SUPPORTER-BACKEND/README.md) | Collects metrics and network traffic, communicates with devices, and runs speech and language services | C#, .NET 10, ASP.NET Core, SQLite |
| [AI Supporter web client](AI-SUPPORTER-FRONTEND/README.md) | Provides chat, voice controls, traffic reports, and scheduled tasks | React 18, TypeScript, Vite |
| [ARIA Additive](ARIA-ADDITIVE/README.md) | Provides an STL viewer in the browser and a desktop application for Windows | Three.js, React, .NET 10, WPF, WebView2 |

## AI Supporter

Ask the assistant which devices are offline, then check the answer in **Устройства** (Devices). If a camera has stopped responding, you can filter traffic by its IP address in **Сетевой радар** (Network Radar) to see its most recent packets.

![AI Supporter answering a question in chat and showing the offline camera in the device list](docs/demos/ai-supporter.gif)

*Recorded in the web client with a simulated device list and a scripted chat response from a test server.*

- **Network and devices.** View live traffic, read daily and weekly reports, and work with IP cameras, Art-Net, and OSC.
- **AI and voice.** Use a local model through Ollama or a hosted model through an OpenAI-compatible API. Whisper and Piper provide local speech recognition and synthesis.
- **Automation.** Enable or disable background tasks, check their schedules, and review errors from recent runs.

The server collects data and executes commands. The web client receives updates over WebSocket and Server-Sent Events (SSE) and uses the REST API for authentication. See the [architecture overview](AI-SUPPORTER-BACKEND/PROJECT_SUMMARY.md) for details.

### Run locally

Install the .NET 10 SDK and Node.js 20+ with npm. Capturing network traffic on Windows requires administrator privileges. Open two terminals at the repository root.

**Start the server in the first terminal.** It listens on port `5000` on all network interfaces by default. Use a trusted network for initial setup.

```powershell
cd AI-SUPPORTER-BACKEND
dotnet run --project AI_Supporter.csproj
```

**Start the web client in the second terminal.**

```powershell
cd AI-SUPPORTER-FRONTEND
npm ci
npm run dev
```

Open [localhost:5173](http://localhost:5173) or the URL printed by Vite. On first launch, sign in with `admin` as both the username and password. The app will prompt you to change the password.

For local chat, start Ollama and run `ollama pull qwen2.5:7b`. See [server configuration](AI-SUPPORTER-BACKEND/README.md) for hosted models and port settings.

## ARIA Additive

Rotate the sample flanged bushing or open your own STL file. Switch between surface, wireframe, and vertex views, then move the Z section plane to inspect cavities and wall thickness.

![ARIA Additive showing the mesh and cross section of a bushing, preparing a profile, and adding a job to the demo queue](docs/demos/aria-additive.gif)

*Recorded in the browser demo. The viewer renders the STL geometry and simulates slicing. [View a still image of the profile settings](ARIA-Additive-Case/Screenshots/05-demo-result.png).*

### Try the browser demo

The demo needs only Node.js 20+ and npm. It runs independently of the AI Supporter server, language models, and printer hardware. Start it from the repository root.

```powershell
cd ARIA-ADDITIVE
npm ci
npm run dev
```

1. Open [127.0.0.1:5174](http://127.0.0.1:5174/). The [sample model](ARIA-ADDITIVE/public/demo/flange.stl) loads automatically.
2. Enable **Сечение Z** (Z section) to see the bore. Select **1 единица STL = 1 мм** to confirm that one STL unit represents one millimeter.
3. Click **Подготовить** (Prepare) and review **Параметры профиля** (Profile settings). Choose **В демо-очередь** (Add to demo queue) to keep the job in memory until you reload the page.

### Windows desktop application

The desktop prototype also checks the STL mesh, compares [24 model orientations](ARIA-ADDITIVE/docs/MODEL-ORIENTATION.md), and can read [Klipper settings through Moonraker](ARIA-ADDITIVE/docs/EQUIPMENT-INSPECTION.md).

G-code export is available only for the sample bushing. The desktop app runs PrusaSlicer through MCP with a fixed training profile. **The exported G-code is for demonstration only. Sending jobs to a physical printer is disabled.**

[Desktop build instructions](ARIA-ADDITIVE/README.md#настольное-приложение) · [MCP tools](ARIA-ADDITIVE/docs/MCP.md) · [Screenshots](ARIA-Additive-Case/README.md)

## License

Original ARIA code and documentation are available under the [MIT License](LICENSE). Third-party software and data retain their own licenses. The [OrcaSlicer research snapshot](ARIA-ADDITIVE/research/equipment/orca-2026-10-24/manifest.json) includes a copy of the upstream [AGPL-3.0 license](ARIA-ADDITIVE/research/equipment/orca-2026-10-24/raw/LICENSE.txt).
