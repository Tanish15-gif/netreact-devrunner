<h1 align="center">
  <a href="https://lakshpandya27.github.io/net-react-promo-web/">
    <img src="docs/netreact-devrunner.png" alt="NetReact DevRunner" width="800">
  </a>
</h1>

<p align="center"><strong>Your full stack. One terminal.</strong></p>

<p align="center">
  <a href="https://lakshpandya27.github.io/net-react-promo-web/">Website</a> ·
  <a href="https://lakshpandya27.github.io/net-react-promo-web/playground/"><strong>Try the Playground</strong></a> ·
  <a href="https://lakshpandya27.github.io/net-react-promo-web/docs/">Documentation</a> ·
  <a href="https://lakshpandya27.github.io/net-react-promo-web/docs/release/">Version history</a> ·
  <a href="https://www.nuget.org/packages/NetReact.DevRunner">NuGet</a>
</p>

[![NuGet version](https://img.shields.io/nuget/v/NetReact.DevRunner?style=flat-square)](https://www.nuget.org/packages/NetReact.DevRunner)
[![NuGet downloads](https://img.shields.io/nuget/dt/NetReact.DevRunner?style=flat-square)](https://www.nuget.org/packages/NetReact.DevRunner)
[![.NET 10 and 11](https://img.shields.io/badge/.NET-10%20%7C%2011-512BD4?style=flat-square)](https://dotnet.microsoft.com/download)
[![License: MIT](https://img.shields.io/badge/license-MIT-237A57?style=flat-square)](LICENSE)

NetReact is an open-source .NET CLI that runs your **ASP.NET Core API** alongside **React, Angular, or React Native with Expo**. Start both with `netreact start`, switch between logs, and restart one service while the other keeps running.

**Try it in your browser.** Open the [Playground](https://lakshpandya27.github.io/net-react-promo-web/playground/), choose a frontend, and run `netreact init`. Pick an API, then run `netreact start`. The Playground simulates a session without installing anything or accessing your files.

[Install](#install-netreact) · [Quick start](#set-up-your-own-app) · [Frameworks](#framework-guides) · [YAML](#configuration-reference) · [Secrets](#environments-and-secrets) · [Recovery](#startup-and-recovery) · [Workflows](#workflows-and-schedules) · [Proxy](#local-proxy-and-ports) · [Dashboard](#interactive-cli) · [Troubleshooting](#troubleshooting)

## What’s new in 0.8.0

| When you want to… | Use |
| --- | --- |
| Switch to a different API in the same repository | Run `netreact init --force` to repeat project selection. Back up custom YAML first. |
| Control a session from another terminal | Run `netreact connect --command "restart backend"` to restart the API while the frontend stays up. |
| Inspect service performance | Check CPU and RAM on Windows and the p95/p99 timings for HTTP readiness probes. Drag to select visible log text. |
| Run the same app with different settings | Use `--env staging` for configuration overrides and `secrets` for values stored under your user account. |
| Coordinate startup and recovery | Wait for HTTP or TCP readiness, run lifecycle hooks, and configure retries or resource-based restarts. |
| Test a slow or unreliable connection | Route requests through the local proxy with optional HTTPS, delay and simulated failures. |
| Automate repeated work | Define parallel builds, ordered tasks or schedules. Save a configuration choice or opt into trusted CLI plugins. |
| Collect diagnostics | Stream one JSON event per line or export metrics and service lifecycle traces over OTLP. |

**Fixed in this version.** On Windows, restarting one service leaves the runner and its other services running. A manual stop also cancels a pending start. Hook output follows the selected log format, and normal exits produce a single `Stopped` event.

## Install NetReact

You need the [.NET 10 or 11 SDK](https://dotnet.microsoft.com/download) for NetReact, a compatible SDK and runtime for your API, and Node.js and npm for your frontend.

```sh
dotnet tool install --global NetReact.DevRunner
netreact --version
```

This installs the latest published package. If `netreact --version` reports an earlier version, you can try 0.8.0 locally. From the repository root, use the .NET 11 SDK to pack and install an isolated copy.

```sh
dotnet pack src/NetReact.DevRunner.Cli -c Release -o ./artifacts/nuget
dotnet tool install NetReact.DevRunner --version 0.8.0 --source ./artifacts/nuget --tool-path ./artifacts/tools
./artifacts/tools/netreact --version
```

Use the full path to that local `netreact` executable in your app folder. This keeps your global installation unchanged.

Already installed globally? Close active NetReact sessions and run `dotnet tool update --global NetReact.DevRunner`.

## Set up your own app

Open a terminal in the folder that contains both projects. This example uses an existing API and a Vite frontend.

```text
Portfolio/
  Backend/
    Portfolio.Api.csproj
  frontend/
    package.json
```

### 1. Find your projects

```sh
netreact init
```

NetReact searches the current folder and up to three levels below it. It looks for web projects using `Microsoft.NET.Sdk.Web` and frontends with a supported npm script.

- If NetReact finds **one API and one frontend**, it selects both automatically.
- If it finds **multiple APIs or frontends**, choose one of each in an interactive terminal. NetReact saves the selected `.csproj` and frontend command in `devrunner.yaml`.
- **Missing project?** If you see `check this path`, edit the service's `workingDirectory` and check its arguments before starting.

If `devrunner.yaml` already exists, review it and skip `init`. To choose projects again and replace the entire configuration, run `netreact init --force`. Back up custom settings first. NetReact writes the new configuration to a temporary file before replacing the original. It does not merge custom services or workflows. [Learn more about project detection](https://lakshpandya27.github.io/net-react-promo-web/docs/detection/).

### 2. Check the setup and start both services

Run these commands from `Portfolio/`. Replace `./frontend` with your frontend folder. Skip the first line if its dependencies are already installed.

```sh
npm install --prefix ./frontend
netreact doctor
netreact start
```

Look for `Service checks passed.` before starting. The doctor checks your configuration, service folders, executables, .NET SDK selection, and npm scripts.

### 3. Try a restart

Press **Ctrl+U** to open the **NetReact** tab and see both service URLs. Type `restart backend` and press Enter. Watch the API start again while your frontend stays open. You can also [control a running session](#control-a-running-session) from a second terminal. Press **Ctrl+C** to end the session.

On your next visit, just run `netreact start`. For .NET Hot Reload, use `netreact start --watch` or run only the API with `netreact start backend --watch`.

[Explore the workflow diagram](https://lakshpandya27.github.io/net-react-promo-web/docs/internals/#architecture) · [CLI reference](https://lakshpandya27.github.io/net-react-promo-web/docs/cli/)

## Framework guides

| Frontend | What NetReact detects | Command | YAML arguments |
| --- | --- | --- | --- |
| [React with Vite](https://lakshpandya27.github.io/net-react-promo-web/docs/react/) | A `dev` script in `package.json` | `npm run dev` | `[run, dev]` |
| [Angular](https://lakshpandya27.github.io/net-react-promo-web/docs/angular/) | `angular.json` and a `start` script | `npm start` | `[start]` |
| [React Native with Expo](https://lakshpandya27.github.io/net-react-promo-web/docs/expo/) | `expo` in dependencies or devDependencies and a `start` script | `npm start` | `[start]` |

### Angular projects

Open the **Angular** tab for build output. Check **Services** for the URL, usually `http://localhost:4200/`. To use a different port with Angular CLI, set `args: [start, --, --port, "4300"]` under `frontend`.

### Expo projects

Open the **Expo** tab for Metro logs and check **Services** for the detected URL. To change the Metro port, set `args: [start, --, --port, "8082"]` under `frontend`.

## Configuration reference

Start with the file generated by `netreact init` or copy the [example configuration](devrunner.example.yaml) to `devrunner.yaml` in your app root.

Each key under `services` is a name you choose. For example, `backend` is the name used in `netreact start backend --watch` and in the interactive command `restart backend`.

```yaml
# Place this file beside your backend and frontend folders as devrunner.yaml.
version: 1
services:
  backend:
    workingDirectory: ./Backend       # Folder containing the web .csproj
    command: dotnet
    args: [run, --project, "Portfolio.Api.csproj"]
    # If your API serves this endpoint, uncomment it to enable a readiness check.
    # readyUrl: http://localhost:5083/health

  frontend:
    workingDirectory: ./frontend      # Folder containing package.json
    command: npm
    args: [run, dev]
```

| Setting | Meaning |
| --- | --- |
| `version` | Required. Use `1` for the configuration schema. |
| `workingDirectory` | Required for each service. The CLI launches the executable in this folder. Relative paths start at the directory containing the YAML file. |
| `command` | Required. The executable to launch, such as `dotnet` or `npm`. |
| `args` | Optional list of arguments in order. For a specific project, use `[run, --project, "Store API.csproj"]`. The file name is one argument. |
| `readyUrl` | Optional HTTP or HTTPS endpoint. The first 2xx response changes the service status to **Ready**. |
| `env` / `secrets` | Set [environment variables and secret mappings](#environments-and-secrets) for the service. |
| `allowedRoles` | Restrict service access to specific [local roles](#limit-service-actions). |
| `dependsOn` / `preStart` / `postStop` | [Wait for dependencies and run lifecycle hooks](#startup-and-recovery). |
| `restartPolicy` / `stopSignal` / `stopTimeout` | Configure crash retries, the shutdown signal and the grace period in milliseconds. |
| `cpuThresholdPercent` / `memoryThresholdBytes` | [Alert or restart on sustained resource use](#monitor-resource-use-and-startup-latency). |
| `traceHeader` / `otlpEndpoint` / `otlpProtocol` | Correlate probes and [export metrics and traces](#export-json-or-opentelemetry). |
| `proxyUrl` / `portBindings` | [Route requests and select available ports](#local-proxy-and-ports). |

**Choosing a working directory**

| Where the project lives | Value in YAML |
| --- | --- |
| The web `.csproj` is next to `devrunner.yaml` | `workingDirectory: .` |
| The web project is in `src/Store.Api/` | `workingDirectory: ./src/Store.Api` |
| The frontend manifest is in `Client App/package.json` | `workingDirectory: "./Client App"` |
| The frontend is in `frontend/` beside `devrunner.build.yaml` | `workingDirectory: ./frontend` |

Keep service folders inside the directory containing the YAML file. For sibling projects, put the file in their common parent. Paths such as `../frontend` are rejected. Match the capitalization on disk and review unfamiliar configurations before running them. Commands execute with your account's permissions.

## Environments and secrets

### Change settings without editing the base file

Keep shared settings in `devrunner.yaml`. To give the frontend a different API address for staging, save this **separate file** as `devrunner.staging.yaml` beside it.

```yaml
services:
  frontend:
    env:
      VITE_API_URL: "https://staging.example.com"
```

```sh
netreact validate --env staging
netreact doctor --env staging
netreact start --env staging
```

NetReact merges service settings by name and `env` entries by key. The frontend still runs the command from the base file. Your Vite code can read `import.meta.env.VITE_API_URL`. Keep private values out of `VITE_*` variables because Vite exposes them to the browser.

`--env` selects a YAML overlay. Your framework still handles its own `.env` files. With `--config devrunner.build.yaml --env staging`, NetReact looks for `devrunner.build.staging.yaml`. A missing overlay is an error.

### Pass a secret to the API

The `secret set` and `secret get` commands require `NETREACT_USER_ROLE=admin`. Try a dummy value in a temporary PowerShell session.

```powershell
$env:NETREACT_USER_ROLE = "admin"
netreact secret set portfolio-api-key demo-only
netreact secret get portfolio-api-key
```

Add this mapping under the existing `services.backend` entry.

```yaml
secrets:
  Payments__ApiKey: portfolio-api-key
```

On startup, NetReact looks up `portfolio-api-key` and passes its value to the backend as `Payments__ApiKey`. ASP.NET Core reads it as `Payments:ApiKey`. A missing key produces a log message and the service can still start, so validate required settings in your API.

NetReact uses Windows DPAPI or AES-GCM on Linux and macOS for local storage. It masks mapped values and recognized token patterns in service output. **Keep real values out of screenshots and shared logs.** Shell history can retain arguments passed to `set`, and `get` prints the value in full.

### Limit service actions

Set `allowedRoles: [developer, operator]` on a service to limit who can run it. Set `NETREACT_USER_ROLE` in the shell that starts NetReact. For local control permissions, inspect the current rules before changing them.

```sh
netreact policy list
netreact policy grant operator restart
netreact policy check operator restart
netreact policy deny operator restart
```

While rules exist, the runner checks requested service actions against the granted permissions. `deny` removes a grant. These local controls depend on a user-set environment variable, so use OS permissions for access control between users.

## Startup and recovery

For an API that serves `GET /health` on port 5083, merge these fields into the services from the [base configuration](#configuration-reference). Keep their existing `workingDirectory`, `command` and `args`.

```yaml
services:
  backend:
    readyUrl: http://localhost:5083/health
    restartPolicy: true
    restartInitialDelayMs: 1000
    restartMaxDelayMs: 30000
    restartJitterRatio: 0.2
    stopTimeout: 5000
  frontend:
    dependsOn:
      backend: healthy
```

- `netreact start frontend` also starts its declared backend dependency. The frontend waits for the first successful HTTP response (2xx). Without a `readyUrl`, `healthy` checks whether the process is running.
- For a TCP check, replace `backend: healthy` with `backend: "tcp://localhost:5083"`. This checks whether the port accepts connections. Validation rejects dependency cycles.
- If the API exits with a nonzero code, NetReact retries with increasing delays and a small random variation. A deliberate stop keeps it stopped. A running frontend stays up during an API restart.
- To run setup and cleanup executables, set `preStart` and `postStop` to file paths relative to the service folder. A failing setup prevents launch. A failing cleanup appears in the log.
- On shutdown, the example allows five seconds before forced cleanup. Unix supports `SIGTERM` (default), `SIGINT` and `SIGHUP`. Windows sends Ctrl+Break to the selected process group.

### Monitor resource use and startup latency

On Windows, widen the **Services** panel to see per-service CPU and RAM. For an optional memory limit, add these settings under `services.backend`.

```yaml
memoryThresholdBytes: 1073741824
thresholdWindowSeconds: 30
thresholdMinSamples: 5
autoRestartOnThreshold: true
```

The example restarts the backend when the last 30 seconds contain at least five samples and every retained sample exceeds 1 GiB. Set `autoRestartOnThreshold: false` for alerts only. Use `cpuThresholdPercent` for a CPU limit.

When `readyUrl` is set, NetReact measures HTTP requests until the first successful response. **p95** and **p99** describe the slow end of those startup probe timings. Probing stops once the service is ready. Each probe includes `X-Trace-Id` by default. Set `traceHeader` to rename it or `NETREACT_TRACE_ID` to reuse a known ID.

### Export JSON or OpenTelemetry

```sh
netreact start --format json > session.jsonl
```

Each line on standard output is a JSON object with `timestamp`, `service`, `kind` and `message`. Metrics and probe events can also include `cpuPercent`, `memoryBytes`, `latencyMs` and `traceId`. This mode skips the interactive dashboard and wraps hook output in events.

For OpenTelemetry, configure one collector for the session under a service such as `services.backend`.

```yaml
otlpEndpoint: http://127.0.0.1:4318
otlpProtocol: http/protobuf
```

The HTTP example sends metrics to `/v1/metrics` and service start/stop traces to `/v1/traces`. For gRPC use `otlpProtocol: grpc` with your gRPC endpoint, typically `http://127.0.0.1:4317`. Export is off until you configure an endpoint.

## Workflows and schedules

`netreact init` creates service definitions. Add `workflows` yourself at the top level of `devrunner.yaml` when you need a repeatable task. The Portfolio example builds the API and frontend together, then checks that Vite produced `dist/index.html`. It assumes the frontend has a `build` script.

On **Windows**, use `cmd.exe` to run `npm.cmd` in workflow and scheduled tasks. On **macOS and Linux**, use `command: npm` with `args: [run, build]` or `args: [run, lint]` in those tasks. Regular frontend services use `command: npm` on all three platforms.

```yaml
workflows:
  build-app:
    tasks:
      build-api:
        workingDirectory: ./Backend
        command: dotnet
        args: [build, Portfolio.Api.csproj]
      build-web:
        workingDirectory: ./frontend
        command: cmd.exe
        args: [/d, /c, npm.cmd, run, build]
      check-output:
        workingDirectory: ./frontend
        command: node
        args: [-e, "require('node:fs').accessSync('dist/index.html')"]
        dependsOn: [build-api, build-web]
```

```sh
netreact run workflow build-app
```

The first two tasks run in parallel. If either fails, the workflow returns a nonzero exit code and skips `check-output`. This command finishes after the build and checks. Use `netreact start` to run the development servers.

To run the frontend's lint script every 15 minutes while a session is active, add a top-level `schedule`. The five cron fields use local time. This example requires a `lint` script in `frontend/package.json`.

```yaml
schedule:
  lint-web:
    cron: "*/15 * * * *"
    workingDirectory: ./frontend
    command: cmd.exe
    args: [/d, /c, npm.cmd, run, lint]
```

## Local proxy and ports

Merge the backend field into `services` and add `proxy` at the top level. Replace port 5083 with your API's actual address.

```yaml
services:
  backend:
    proxyUrl: http://127.0.0.1:5083
proxy:
  listenUrl: http://127.0.0.1:8080
  routes:
    /api:
      service: backend
      latencyMs: 250
      packetLossPercent: 0
```

Start the API, then run `netreact proxy` in a second terminal. A request to `http://127.0.0.1:8080/api/health` reaches `/health` on the API after a 250 ms delay. The root path `/` has no route here and returns 404. Set `packetLossPercent: 10` to simulate failures by returning HTTP 503 for roughly one in ten requests.

For HTTPS, `netreact cert` creates and trusts a localhost development certificate. Then set `https: true` and an HTTPS `listenUrl` under `proxy`.

### Pick a free port

For an API that reads `ASPNETCORE_URLS`, add these fields to `services.backend`. Use `args: [run, --no-launch-profile]` if a .NET launch profile overrides the URL.

```yaml
portBindings:
  APP_PORT: 5083
env:
  ASPNETCORE_URLS: "http://127.0.0.1:${backend.APP_PORT}"
```

NetReact tries 5083 first and picks an available port if necessary. Other services can reference the selected port in their `env` entries once the backend has started. Fixed `readyUrl` and `proxyUrl` values still need to match the address your app uses.

## Control a running session

With `netreact start` running, open another terminal in the same configuration directory under the same user account.

```sh
netreact connect --command status
netreact connect --command "restart backend"
netreact connect --command "stop frontend"
netreact connect --command "start frontend"
```

`Request queued.` means the runner received the request. Check the dashboard for the result. Run `netreact connect` without `--command` for a prompt, or pass `--config` to target another configuration directory.

### Resume a configuration

```sh
netreact state save --config devrunner.yaml --env staging
netreact state restore
```

The first command saves the configuration path and environment name. Run the second later to launch a fresh session with those choices. The saved state excludes running processes and decrypted secrets.

### Add a CLI plugin

Use `netreact plugin list` to inspect the DLL paths in the top-level `plugins` list. Keep the DLLs inside the configuration directory and use relative paths. Plugins are disabled by default. Use `netreact --enable-plugins <command>` only for assemblies you trust because they execute with your account’s permissions.

## Interactive CLI

### Service status and diagnostics

The interactive CLI uses color and text to show each service's state. If a service fails, its failure message appears beneath its row when space allows.

The **Services** panel also shows warning and error counts. It counts recognized diagnostics from service output and in-session builds. A wider terminal shows labels such as **1 warn** and **2 err**, and a compact terminal uses **1W** and **2E**. When space allows, the row beneath each service shows the latest error, a failure message, or the latest warning in that order. Starting a service again clears its counts. Open the service tab or **Session activity** for the full log.

[Keyboard shortcuts](https://lakshpandya27.github.io/net-react-promo-web/docs/shortcuts/) · [Running services](https://lakshpandya27.github.io/net-react-promo-web/docs/launch/)

### .NET tab — read the backend log

Use **Left/Right** to select **.NET**. Look for `Now listening on` to find the API address. In this Portfolio session it is `http://localhost:5083`. Your app's launch settings determine its address.

![.NET tab showing ASP.NET Core startup and a listening address on localhost port 5083](docs/screenshots/dotnet-tab.png)

### React tab — open the frontend

Switch to **React** and open Vite's **Local** URL in your browser. This session uses `http://localhost:5173/`. The tab also shows frontend build errors and reload messages while you work.

![React tab showing the npm dev script and Vite's local URL on port 5173](docs/screenshots/react-tab.png)

### NetReact tab — manage the session

The **Services** box sits below **Session activity** and shows live service states and listening URLs. Press **Ctrl+U** from a service tab to return to **NetReact**. A service shows **Fetching URL…** for the first eight seconds of a launch while NetReact looks for a listening address. URLs that appear later show up automatically.

Type `clear` or `cls` to clear the session activity while services keep running. Use `restart backend` to restart one service, `restart all` to restart every service, or `help` for all session commands. On a service tab, the footer shows **Ctrl+D** to stop or start that service.

Use `build backend`, `build frontend`, or `build all` in the **NetReact** tab. **Ctrl+B** builds the selected service, or all services from the NetReact tab. NetReact uses `dotnet build` for .NET and the `npm run build` script for React and Angular. If a build target is running, NetReact asks before stopping it. Build output appears in **Session activity**, and the stopped services can be started again with **Ctrl+D** on their tabs.

```text
Services
.NET              Running    http://localhost:5083
React             Running    http://localhost:5173/
```

### Shortcuts — navigate, search, and stop

Press **?** to open the shortcuts for the current tab. Use an empty prompt on the NetReact tab. Press **Esc** to close the panel.

![Shortcuts panel showing tab navigation, log search, scrolling, and service controls](docs/screenshots/shortcuts.png)

| Key | Action |
| --- | --- |
| Left / Right | Switch tabs. |
| Drag | Select visible text. Use your terminal's copy shortcut. |
| `mouse` | Toggle mouse wheel scrolling in the active log tab. Enter it from the NetReact tab. Turn it off to select text by dragging. |
| `select` | Pause screen updates while selecting text. Enter it from the NetReact tab and press Esc to resume. |
| Up / Down or PgUp / PgDn | Scroll the current log by line or page. |
| Home / End | Jump to the oldest retained log or resume live output. |
| `/` then text | Filter the current tab's logs. Esc clears the search. |
| Ctrl+D | Stop the selected service. Press again to start it. |
| Ctrl+B | Build the selected service, or all buildable services from the NetReact tab. Use `build` in the NetReact tab if the terminal intercepts the shortcut. |
| Ctrl+R | On a .NET Watch tab, restart that watcher. On other tabs, restart all services in the session. |
| Ctrl+U | Return to NetReact to see service states and URLs. |
| Ctrl+C | Stop all services and exit. |

## Other ways to run

| Command or setting | When to use it |
| --- | --- |
| `netreact validate` | Check YAML and service folders before launching processes. |
| `netreact start --config ./devrunner.build.yaml` | Use an alternate config. Service paths are relative to that file. `doctor` and `validate` also accept `--config`. |
| `netreact start --plain` | Keep labeled stdout and stderr in terminal scrollback. Redirected sessions default to this mode unless you request JSON. |
| `netreact start --help` | See launch options and keyboard controls from the shell. |
| `netreact --info` | Show the tool version, runtime, OS, and default config path. |

**Exit behavior.** In the interactive CLI you can restart a service after it exits. In plain and JSON modes, an unexpected nonzero exit can trigger a configured retry. Otherwise the first service process to exit ends the session with its exit code and stops the remaining services. Ctrl+C requests shutdown and returns 130.

## Troubleshooting

Check your installed versions with `dotnet --list-sdks`, `node --version`, and `npm --version`. See the [troubleshooting guide](https://lakshpandya27.github.io/net-react-promo-web/docs/troubleshooting/) for more examples.

| Symptom | What to check |
| --- | --- |
| `devrunner.yaml` cannot be found | Run `netreact --info` to see the expected path. Open the app root or pass `--config` to `start`. |
| npm reports a missing `package.json` or npm script | Check the frontend's `workingDirectory` and the `dev` or `start` script in its manifest. Run `netreact doctor` after editing. |
| A service reports a port in use | Check its log for the requested port. Close the process using it or pick a different port in the service's launch arguments. |
| PowerShell blocks `npm.ps1` | Use `npm.cmd` in the terminal, for example `npm.cmd install --prefix ./frontend`. Keep `command: npm` for regular frontend services on Windows. |
| Services shows No URL detected | Read the service tab for startup errors or a custom address message. NetReact recognizes the usual ASP.NET Core, Angular, and Vite listening messages. |
| Windows denies access during a tool update | Exit running NetReact sessions with Ctrl+C, wait for the shell prompt, then retry the update. |

## Supported Technologies

[![.NET documentation](https://img.shields.io/badge/.NET-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/) [![React documentation](https://img.shields.io/badge/React-20232A?style=for-the-badge&logo=react&logoColor=61DAFB)](https://react.dev/learn) [![Angular documentation](https://img.shields.io/badge/Angular-DD0031?style=for-the-badge&logo=angular&logoColor=white)](https://angular.dev/overview) [![Expo documentation](https://img.shields.io/badge/Expo-000020?style=for-the-badge&logo=expo&logoColor=white)](https://docs.expo.dev/)

## Contributing and license

[Follow the contribution walkthrough](https://lakshpandya27.github.io/net-react-promo-web/docs/contribute/) to fork the repository and open your first pull request. Building both targets from source requires the .NET 11 SDK.

When you [report a bug](https://github.com/Tanish15-gif/netreact-devrunner/issues), include your OS, terminal, `netreact --info` output, and a minimal configuration. For build and verification instructions, see [Contributing](CONTRIBUTING.md). Project discussions follow the [code of conduct](CODE_OF_CONDUCT.md). Report security concerns through the [private reporting guide](SECURITY.md).

NetReact DevRunner was created by [Tanish Gupta](https://github.com/Tanish15-gif). [Lakshmana Pandian](https://github.com/lakshpandya27) contributed backend selection, Expo support, terminal improvements, service lifecycle controls, observability, networking, workflows, and the website’s 3D visualization.

NetReact DevRunner uses the [MIT license](LICENSE). The package includes [notices for its bundled libraries](THIRD-PARTY-NOTICES.md).
