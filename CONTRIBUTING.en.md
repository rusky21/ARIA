# Contributing to ARIA

[Русский](CONTRIBUTING.md) · **English** · [Project overview](README.en.md)

Start with the [open issues](https://github.com/rusky21/ARIA/issues). For bug reports, include the application, operating system, tag or commit, steps to reproduce, and expected and actual behavior. For ARIA Additive, specify whether you used the browser demo or the Windows desktop app.

## Set up your workspace

1. [Fork ARIA](https://github.com/rusky21/ARIA/fork), clone your fork, and open the repository root.
2. Create a branch from an up-to-date `main` with `git switch -c fix/short-description`. Choose a name that describes your change.
3. Install the tools for the component you plan to change. For documentation alone, Git and a Markdown editor are enough.

| Component | Prerequisites | Getting started |
| --- | --- | --- |
| AI Supporter server | .NET 10 SDK | [Server configuration](AI-SUPPORTER-BACKEND/README.md) |
| AI Supporter web client | Node.js 20+ and npm | [Client setup and connection settings](AI-SUPPORTER-FRONTEND/README.md) |
| ARIA Additive browser demo | Node.js 20+ and npm | [Run the demo](README.en.md#try-the-browser-demo) |
| ARIA Additive for Windows x64 | Node.js, npm, .NET 10 SDK, and WebView2 Runtime | [Desktop build and checks](ARIA-ADDITIVE/README.md#настольное-приложение) |

## Check your changes

Start each command block at the repository root. Run the checks for the components you changed. When fixing a bug, add a test that reproduces it before the fix.

### AI Supporter

Keep business logic on the server. The client handles input and presentation. When changing events, check both the SSE and WebSocket connection handlers in [AppHost.cs](AI-SUPPORTER-BACKEND/Host/AppHost.cs). Update [PROJECT_SUMMARY.md](AI-SUPPORTER-BACKEND/PROJECT_SUMMARY.md) when the architecture changes.

Follow the [server](AI-SUPPORTER-BACKEND/AGENTS.md) and [client](AI-SUPPORTER-FRONTEND/AGENTS.md) conventions. Keep user-facing text in Russian. Run both sets of checks when you change the protocol.

```powershell
cd AI-SUPPORTER-BACKEND
dotnet build AI_Supporter.sln
dotnet test AI_Supporter.sln --no-build
```

```powershell
cd AI-SUPPORTER-FRONTEND
npm ci
npm run typecheck
npm test
npm run build
```

For manual testing, [start the server and client](README.en.md#run-locally) in separate terminals. If type checking already fails on `main`, compare its output with your branch and explain the differences in your pull request.

### ARIA Additive

```powershell
cd ARIA-ADDITIVE
npm ci
npm test
npm run build
npm run dev
```

Open the [demo](http://127.0.0.1:5174/). Check that the sample bushing loads, enable the Z section, confirm the scale, prepare the profile, and add the job to the demo queue. Stop the server with `Ctrl+C`.

- For event format changes, update the [contracts and fixtures](ARIA-ADDITIVE/contracts/) and run `npm run verify:contracts` from `ARIA-ADDITIVE` with the .NET 10 SDK installed.
- For equipment catalog changes, run `npm run equipment:verify` and `npm run equipment:test` from the same directory.
- For desktop changes, follow the [build instructions](ARIA-ADDITIVE/README.md#настольное-приложение), including PrusaSlicer and MCP setup. Use sample data and keep physical printing disabled.

## Open a pull request

- Describe the problem, your approach, verification steps, and results. List any skipped checks or known failures. Include screenshots for visual changes.
- Use synthetic data. Remove API keys, passwords, real device addresses, and camera images from examples and logs. Review local configuration and profile changes.
- Keep the [Russian](README.md) and [English](README.en.md) READMEs in sync. Check relative links and preview the Markdown.
- Stage only relevant files with `git add`. Review `git diff --cached`, run `git diff --cached --check`, commit with `git commit`, and push to your fork with `git push -u origin HEAD`.
- [Open a pull request](https://github.com/rusky21/ARIA/compare) targeting `main` in `rusky21/ARIA`. Select your fork and branch as the source, then link the related issue if one exists.
