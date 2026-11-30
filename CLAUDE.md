# CLAUDE.md — Personal Finance Command Center

Claude Code reads this file at the start of every session. Follow it strictly.

## What we are building
A private, offline Windows desktop app (C# / Avalonia UI / .NET 10 LTS; WPF was replaced by Avalonia, see D35). It imports the user's monthly Excel workbooks into an encrypted local history database and shows an interactive financial dashboard.
- Requirements: `docs/SPEC.md` (Master Build Prompt V3).
- Decisions that **override** the spec: `docs/DECISIONS.md`. Read both before starting any phase.

## Privacy rules (non-negotiable)
1. **Never read, open, list, copy or search real financial data.** It lives in `C:\FinanceData\` and `%LOCALAPPDATA%\PersonalFinanceCommandCenter\`. Do not try to reach those folders by any route, including scripts, PowerShell or Python.
2. Use only **synthetic** test workbooks that you generate yourself, in `tests/Fixtures/`. Never ask the user to paste real numbers into the chat.
3. The app must make **no network requests**: no HttpClient, no telemetry, no update checks, no online fonts or CDNs. Keep an automated test that fails if any app assembly references `System.Net.Http`, `System.Net.Sockets` or `System.Net.WebClient`.
4. Never write financial data to logs, temp files or crash dumps in plain text.

## How to work with the user
- The user is a **beginner**. Explain each step in plain language and avoid complicated command-line steps. When the user must do something, give numbered steps.
- **Every question must be multiple choice.** Use the AskUserQuestion tool (clickable options) for every question or checklist, never plain-text question lists. Don't repeat questions already answered in `docs/DECISIONS.md`.
- When a financial interpretation is uncertain, show the evidence and ask for confirmation. Make small assumptions configurable and keep working on unrelated parts.
- Record every new decision in `docs/DECISIONS.md`.

## Engineering rules
- Money uses `decimal` only, never `double` or `float`. Document every formula in `docs/FORMULAS.md`.
- Keep the solution buildable at all times. Run `dotnet build` and `dotnet test` after each change.
- **Never claim something works unless a test or a run has shown it.** Report test results honestly.
- Commit with git before and after every significant change, with clear messages. Never rewrite history.
- Keep `docs/CHANGELOG.md`, `docs/ROADMAP.md` and `docs/ARCHITECTURE.md` up to date.
- Structure: `src/FinanceCommandCenter.Core` (domain, calculations, import engine, no UI), `src/FinanceCommandCenter.Data` (encrypted SQLite), `src/FinanceCommandCenter.Presentation` (UI-free ViewModels + demo store), `src/FinanceCommandCenter.App` (shared Avalonia views), `src/FinanceCommandCenter.Desktop` (the Windows app), `src/FinanceCommandCenter.Browser` (online demo), `tests/...` (xUnit v3).

## Where the code is built (see D23)
- Development happens in **Claude Code online (cloud, Linux)** on the private GitHub repo `finance-command-center`.
- Every project targets `net10.0`, so everything builds and tests on Linux, including the screens (Avalonia headless tests in `tests/FinanceCommandCenter.App.Tests` can save screenshots when `PFCC_SCREENSHOT_DIR` is set). Keep ViewModels free of UI.
- The cloud needs the .NET 10 SDK (`apt-get install dotnet-sdk-10.0`) and the `wasm-tools` workload (`dotnet workload install wasm-tools`) for the browser project.
- **Online demo (D35):** the user tests the app as a browser demo (`FinanceCommandCenter.Browser`, published as a private claude.ai Artifact) that uses `DemoVault` and **made-up data only**. At each milestone, republish the demo to https://claude.ai/artifact/31h9by3iuTC1CyJq1Fgc8B (steps in `docs/ARCHITECTURE.md`) and send the link. The user installs the Windows app at the end; the installer is still built by CI every time.
- `.github/workflows/windows-build.yml` builds, tests and creates the installer on Windows. Keep it passing. The Inno Setup script goes in `installer/FinanceCommandCenter.iss` and writes to `installer/Output/`.
- At each milestone, give the user the updated online demo link and collect feedback with multiple-choice questions. When they want to install, tell them how to download the installer from GitHub (Actions → latest run → Artifacts).
- If `dotnet` isn't installed in the cloud session, install the .NET 10 SDK using Microsoft's official dotnet-install script. If the network blocks it, tell the user which network-access setting to change.
- Never commit real data. Fixtures must be generated synthetically by code.

## Phase order
Follow the phases in SPEC §24 (Phase 0 → 10). Phase 0 is done (see `docs/DECISIONS.md`), so start at Phase 1 and confirm the technology versions currently available on NuGet.
