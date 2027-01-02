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

**New in 0.8.0.** Drag across dashboard text to select it directly. On Windows, the interactive Services panel shows live CPU and RAM for each service when the terminal is wide enough. Use `netreact init --force` to regenerate an existing configuration.

**Try it in your browser.** Open the [Playground](https://lakshpandya27.github.io/net-react-promo-web/playground/), choose a frontend, and run `netreact init`. Pick an API, then run `netreact start`. The Playground simulates a session without installing anything or accessing your files.

[Install](#install-netreact) · [Quick start](#set-up-your-own-app) · [Framework guides](#framework-guides) · [Configuration](#configuration-reference) · [Interactive CLI](#interactive-cli) · [Troubleshooting](#troubleshooting)

## Install NetReact

You need the [.NET 10 or 11 SDK](https://dotnet.microsoft.com/download) for NetReact, a compatible SDK and runtime for your API, and Node.js and npm for your frontend.

```sh
dotnet tool install --global NetReact.DevRunner
netreact --version
```

Already installed? Close active NetReact sessions and run `dotnet tool update --global NetReact.DevRunner`.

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

If `devrunner.yaml` already exists, review it and skip `init`. To choose projects again and replace the entire configuration, run `netreact init --force`. Save any custom settings you want to keep first. [Learn more about project detection](https://lakshpandya27.github.io/net-react-promo-web/docs/detection/).

### 2. Check the setup and start both services

Run these commands from `Portfolio/`. Replace `./frontend` with your frontend folder. Skip the first line if its dependencies are already installed.

```sh
npm install --prefix ./frontend
netreact doctor
netreact start
```

Look for `Service checks passed.` before starting. The doctor checks your configuration, service folders, executables, .NET SDK selection, and npm scripts.

### 3. Try a restart

Press **Ctrl+U** to open the **NetReact** tab and see both service URLs. Type `restart frontend` and press Enter. The frontend restarts while your API stays up. Press **Ctrl+C** to end the session.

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
| `dependsOn` | Optional map of upstream services and health conditions, for example `{database: healthy}`. |
| `preStart` / `postStop` | Optional lifecycle command files run before startup and after shutdown. |
| `stopSignal` / `stopTimeout` | Optional graceful signal (`SIGINT`, `SIGTERM`, or `SIGHUP`) and timeout in milliseconds. |
| `restartPolicy` / backoff fields | Enables restart on crash; tune `restartInitialDelayMs`, `restartMaxDelayMs`, and `restartJitterRatio`. |
| `cpuThresholdPercent` / `memoryThresholdBytes` | Optional alert thresholds; set `autoRestartOnThreshold: true` to restart after an alert. |
| `thresholdWindowSeconds` / `thresholdMinSamples` | Sliding-window settings used before an automatic threshold restart. |
| `traceHeader` | Optional probe correlation header name; defaults to `X-Trace-Id`. Set `NETREACT_TRACE_ID` to inherit a trace ID. |
| `otlpEndpoint` / `otlpProtocol` | Send telemetry to the configured OTLP endpoint using `grpc` or `http/protobuf`. Export is off by default. |
| `proxyUrl` | Optional upstream URL used by the local reverse proxy for this service. |
| `portBindings` | Optional preferred ports keyed by environment variable; if busy, a free port is selected and exported to the service. |

Dependency conditions support `healthy` for HTTP-ready services and `tcp://host:port` for TCP startup gates:

```yaml
services:
  api:
    dependsOn:
      database: tcp://localhost:5432
```

Policy commands:

```sh
netreact policy list
netreact policy grant operator restart
netreact policy deny operator stop
netreact policy check operator restart
```

**Choosing a working directory**

| Where the project lives | Value in YAML |
| --- | --- |
| The web `.csproj` is next to `devrunner.yaml` | `workingDirectory: .` |
| The web project is in `src/Store.Api/` | `workingDirectory: ./src/Store.Api` |
| The frontend manifest is in `Client App/package.json` | `workingDirectory: "./Client App"` |
| The config is in `config/dev.yaml` and the frontend is its sibling directory `frontend/` at the app root | `workingDirectory: ../frontend` |

Match the capitalization on disk so the same file works across platforms. When using `netreact start --config ./config/dev.yaml`, the CLI still resolves service paths from `config/`. Review configurations before running them because each command runs with your account's permissions.

### Proxy, workflows, schedules, and local control

The local reverse proxy routes path prefixes to service `proxyUrl` destinations. A matching prefix is removed before the request is forwarded:

```yaml
services:
  backend:
    proxyUrl: http://127.0.0.1:5080
proxy:
  listenUrl: http://127.0.0.1:8080
  routes:
    /api:
      service: backend
```

Run `netreact proxy --config devrunner.yaml` to start it. For HTTPS, run `netreact cert` once to create and trust a localhost development certificate, then set `https: true` and an `https://` `listenUrl` under `proxy`. `latencyMs` and `packetLossPercent` can be set on an individual route to simulate slow or unreliable requests. Reverse proxying is local-only; public tunnel integrations are not included.

`portBindings` uses a preferred port and falls back when that port is occupied. DevRunner puts the chosen port in the named service environment variable. Other service environment values can refer to it with `${serviceName.VARIABLE}`:

```yaml
services:
  backend:
    portBindings:
      APP_PORT: 5080
    env:
      ASPNETCORE_URLS: "http://127.0.0.1:${backend.APP_PORT}"
```

Named workflows are dependency graphs. Independent tasks run concurrently; a task starts only when its `dependsOn` tasks succeed:

```yaml
workflows:
  verify:
    tasks:
      build:
        command: dotnet
        args: [build]
      test:
        command: dotnet
        args: [test]
        dependsOn: [build]
```

Run a workflow with `netreact run workflow verify`. A top-level `schedule` map accepts five-field cron expressions and runs those commands in the machine's local timezone while `netreact start` is active.

`netreact connect --config devrunner.yaml` opens a local control prompt; `netreact connect --config devrunner.yaml --command status` sends one command. The named-pipe endpoint is scoped to the current user and configuration directory. `netreact state save --config devrunner.yaml --env staging` saves only the config path and environment selection; `netreact state restore` restarts services from that selection, without persisting process handles or decrypted secrets.

External CLI DLL plugins are disabled by default. Configure DLL paths relative to the YAML file, keep them inside that config directory, and explicitly opt in with `netreact --enable-plugins ...`. Only load assemblies you trust; a plugin runs with the CLI user's permissions. Use `netreact plugin list` to inspect configured plugin paths.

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
| `netreact start --config ./configs/demo.yaml` | Use an alternate config. Service paths are relative to that file. `doctor` and `validate` also accept `--config`. |
| `netreact start --plain` | Keep labeled stdout and stderr in terminal scrollback. Redirecting input or output also selects this mode. |
| `netreact start --help` | See launch options and keyboard controls from the shell. |
| `netreact --info` | Show the tool version, runtime, OS, and default config path. |

**Exit behavior.** In the interactive CLI you can restart a service after it exits. In plain mode the first observed service exit stops the remaining services and supplies the session exit code. Ctrl+C requests shutdown and returns 130.

## Troubleshooting

Check your installed versions with `dotnet --list-sdks`, `node --version`, and `npm --version`. See the [troubleshooting guide](https://lakshpandya27.github.io/net-react-promo-web/docs/troubleshooting/) for more examples.

| Symptom | What to check |
| --- | --- |
| `devrunner.yaml` cannot be found | Run `netreact --info` to see the expected path. Open the app root or pass `--config` to `start`. |
| npm reports a missing `package.json` or npm script | Check the frontend's `workingDirectory` and the `dev` or `start` script in its manifest. Run `netreact doctor` after editing. |
| A service reports a port in use | Check its log for the requested port. Close the process using it or pick a different port in the service's launch arguments. |
| PowerShell blocks `npm.ps1` | Use `npm.cmd` in the terminal, for example `npm.cmd install --prefix ./frontend`. Keep `command: npm` in YAML for the standard Windows Node installation. |
| Services shows No URL detected | Read the service tab for startup errors or a custom address message. NetReact recognizes the usual ASP.NET Core, Angular, and Vite listening messages. |
| Windows denies access during a tool update | Exit running NetReact sessions with Ctrl+C, wait for the shell prompt, then retry the update. |

## Supported Technologies

[![.NET documentation](https://img.shields.io/badge/.NET-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/) [![React documentation](https://img.shields.io/badge/React-20232A?style=for-the-badge&logo=react&logoColor=61DAFB)](https://react.dev/learn) [![Angular documentation](https://img.shields.io/badge/Angular-DD0031?style=for-the-badge&logo=angular&logoColor=white)](https://angular.dev/overview) [![Expo documentation](https://img.shields.io/badge/Expo-000020?style=for-the-badge&logo=expo&logoColor=white)](https://docs.expo.dev/)

## Contributing and license

[Follow the contribution walkthrough](https://lakshpandya27.github.io/net-react-promo-web/docs/contribute/) to fork the repository and open your first pull request. Building both targets from source requires the .NET 11 SDK.

When you [report a bug](https://github.com/Tanish15-gif/netreact-devrunner/issues), include your OS, terminal, `netreact --info` output, and a minimal configuration. For build and verification instructions, see [Contributing](CONTRIBUTING.md). Project discussions follow the [code of conduct](CODE_OF_CONDUCT.md). Report security concerns through the [private reporting guide](SECURITY.md).

NetReact DevRunner was created by [Tanish Gupta](https://github.com/Tanish15-gif). [Lakshmana Pandian](https://github.com/lakshpandya27) contributed backend selection, Expo support, terminal improvements, and the website’s 3D visualization.

NetReact DevRunner uses the [MIT license](LICENSE). The package includes [notices for its bundled libraries](THIRD-PARTY-NOTICES.md).
