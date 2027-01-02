# NetReact DevRunner

[![.NET 10 and 11](https://img.shields.io/badge/.NET-10%20%7C%2011-512BD4?style=flat-square)](https://dotnet.microsoft.com/download) [![React](https://img.shields.io/badge/frontend-React-087EA4?style=flat-square)](https://react.dev/) [![Angular](https://img.shields.io/badge/frontend-Angular-DD0031?style=flat-square)](https://angular.dev/) [![MIT license](https://img.shields.io/badge/license-MIT-237A57?style=flat-square)](https://opensource.org/license/mit)

Start your ASP.NET Core API and React, Angular, or Expo dev server with one command. Each service has a scrollable log tab. Press **Ctrl+U** to see their listening addresses, or restart one service while the other keeps running.

## What’s new in 0.8.0

- **Independent restarts.** Restart the API while the frontend keeps running. On Windows, service controls target the selected process group. A manual stop cancels pending startup too.
- **Dashboard.** Drag to select text. Widen the terminal on Windows to see live CPU and RAM. HTTP readiness probes report startup latency percentiles.
- **Configuration.** Repeat project selection with `netreact init --force`, use YAML overlays with `--env`, and map locally stored secrets to service environment variables.
- **Recovery.** Gate startup on HTTP or TCP readiness, run setup and cleanup hooks, and configure restart delays or sustained CPU and memory limits.
- **Automation.** Run parallel or dependent tasks, schedule commands, save a configuration choice and load trusted CLI plugins on demand.
- **Networking and diagnostics.** Select available ports, test slow connections through a local proxy, stream JSON events, or export metrics and traces over OTLP.

[Website](https://lakshpandya27.github.io/net-react-promo-web/) · [Browser playground](https://lakshpandya27.github.io/net-react-promo-web/playground/) · [Full configuration examples](https://github.com/Tanish15-gif/netreact-devrunner#configuration-reference)

[Install](#install) · [Set up your app](#set-up-your-own-app) · [New controls](#try-the-new-controls) · [Angular](#angular-projects) · [Expo](#expo-projects) · [YAML reference](#configuration-reference) · [CLI walkthrough](#cli-walkthrough) · [Troubleshooting](#troubleshooting)

## Install

Install the .NET 10 or 11 SDK and the Node.js version your frontend requires. NetReact is a .NET tool. Install it once from your terminal.

```sh
dotnet tool install --global NetReact.DevRunner
netreact --version
```

Already installed? Close any active NetReact sessions and run `dotnet tool update --global NetReact.DevRunner`.

## Set up your own app

### 1. Open your application root

Open the folder containing your backend and frontend in VS Code, then open its terminal. For example, the following app has an API in `Backend` and an npm project in `frontend`:

```text
Portfolio/
  Backend/
    Portfolio.Api.csproj
  frontend/
    package.json
```

### 2. Generate and check the configuration

```sh
netreact init
```

NetReact looks up to three folder levels deep for ASP.NET Core and npm frontend projects. It detects a `dev` script or a `start` script in an Angular or Expo project. If several projects match, run `init` in an interactive terminal and choose the projects you want. If it prints **check this path**, set that service's `workingDirectory` yourself. To choose projects again and replace an existing configuration, run `netreact init --force`. Back up custom settings first. NetReact writes the new configuration to a temporary file before replacing the original. It does not merge custom services or workflows.

For this layout, the backend runs in `./Backend` and the frontend runs in `./frontend`. See the annotated [configuration reference](#configuration-reference) or copy the YAML shown below into your application as `devrunner.yaml`.

### 3. Install frontend dependencies and check both services

From your app root, use the frontend path you chose in step 2:

```sh
npm install --prefix ./frontend
netreact doctor
```

Look for `Service checks passed.` The doctor checks the configuration, service directories, executable availability, .NET SDK selection, and configured npm script.

### 4. Start your session

```sh
netreact start
```

This runs `dotnet run` for the sample backend and `npm run dev` for its frontend. To use .NET Hot Reload, start with `netreact start --watch`. To work on the backend alone, use `netreact start backend --watch`. A supported C# edit applies when you save.

### Angular projects

Run `netreact init` from your application root. NetReact detects Angular when a workspace contains `angular.json` and its `package.json` defines a `start` script. If that script runs `ng serve`, use this frontend entry under `services`:

```yaml
frontend:
  workingDirectory: ./frontend
  command: npm
  args: [start]
```

If your Angular workspace is in another folder, replace `./frontend` in both `workingDirectory` and the install command. Then run `npm install --prefix ./frontend`, `netreact doctor`, and `netreact start`. Open the **Angular** tab for frontend logs. The **Services** box shows the detected URL, which is usually `http://localhost:4200/`. Type `restart frontend` in the **NetReact** tab to restart Angular while the API keeps running.

### Expo projects

Run `netreact init` from a workspace with an Expo frontend. When its `package.json` declares `expo` and a `start` script, NetReact configures the frontend to run `npm start`. Install the frontend dependencies, then run `netreact start` and look for the Metro URL in **Services**.

## Configuration reference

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

| Setting            | Meaning                                                                                                                                    |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------ |
| `version`          | Required. Use `1` for the configuration schema.                                                                                            |
| `workingDirectory` | Required for each service. The CLI launches the executable in this folder. Relative paths start at the directory containing the YAML file. |
| `command`          | Required. The executable to launch, such as `dotnet` or `npm`.                                                                             |
| `args`             | Optional list of arguments in order. For a specific project, use `[run, --project, "Store API.csproj"]`. The file name is one argument.    |
| `readyUrl`         | Optional HTTP or HTTPS endpoint. The first 2xx response changes the service status to **Ready**.                                           |

**Choosing a working directory**

| Where the project lives                                                                                  | Value in YAML                       |
| -------------------------------------------------------------------------------------------------------- | ----------------------------------- |
| The web `.csproj` is next to `devrunner.yaml`                                                            | `workingDirectory: .`               |
| The web project is in `src/Store.Api/`                                                                   | `workingDirectory: ./src/Store.Api` |
| The frontend manifest is in `Client App/package.json`                                                    | `workingDirectory: "./Client App"`  |
| The frontend is in `frontend/` beside `devrunner.build.yaml` | `workingDirectory: ./frontend` |

Keep service folders inside the directory containing the YAML file. For sibling projects, put the file in their common parent. Paths such as `../frontend` are rejected. Match the capitalization on disk and review unfamiliar configurations before running them. Commands execute with your account's permissions.

## Try the new controls

Start your app with `netreact start`. From a second terminal in the same project folder, check the running services and restart the API.

```sh
netreact connect --command status
netreact connect --command "restart backend"
```

Check the first terminal for the new API process. The frontend stays running. To stop or start it independently, use `stop frontend` or `start frontend` with `--command`.

### Use a staging overlay

Keep your main `devrunner.yaml` and save the following as `devrunner.staging.yaml` next to it.

```yaml
services:
  frontend:
    env:
      VITE_API_URL: "https://staging.example.com"
```

```sh
netreact validate --env staging
netreact start --env staging
```

The frontend inherits its command and working directory from the base file. Vite exposes `VITE_*` values to the browser, so keep credentials out of them. Use the [service secrets guide](https://github.com/Tanish15-gif/netreact-devrunner#environments-and-secrets) for private backend values.

### Choose a log format

Use `netreact start --format json > session.jsonl` to save one event per line, including lifecycle hook output. Use `--plain` for readable logs or omit both options for the interactive dashboard.

For ready-to-adapt examples, see [workflows and schedules](https://github.com/Tanish15-gif/netreact-devrunner#workflows-and-schedules), [proxy and ports](https://github.com/Tanish15-gif/netreact-devrunner#local-proxy-and-ports) and [OpenTelemetry](https://github.com/Tanish15-gif/netreact-devrunner#export-json-or-opentelemetry).

## CLI walkthrough

Start with `netreact start` in an interactive terminal. Follow these four steps to check the API, open the frontend, and control both services. The ports in the example are from a Portfolio development session.

### .NET tab — read the backend log

Use **Left/Right** to select **.NET**. Look for `Now listening on` to find the API address. In this Portfolio session it is `http://localhost:5083`. Your app's launch settings determine its address.

```text
[.NET]  React  NetReact
Now listening on: http://localhost:5083
Application started. Press Ctrl+C to shut down.
```

If startup fails, scroll up to the first build error. Use **End** to return to new output. In watch mode, save a supported edit to apply Hot Reload. Press **Ctrl+R** on the .NET Watch tab when you need to restart the watcher.

### React tab — open the frontend

Switch to **React** and open Vite's **Local** URL in your browser. This session uses `http://localhost:5173/`. The tab also shows frontend build errors and reload messages while you work.

```text
.NET  [React]  NetReact
> frontend@0.0.0 dev
> vite
Local:   http://localhost:5173/
```

Press **Ctrl+D** here to stop only the frontend. Press it again to start it while your API keeps running.

### NetReact tab — manage the session

The **Services** box sits below **Session activity** and shows live service states and listening URLs. Press **Ctrl+U** from a service tab to return to **NetReact**. A service shows **Fetching URL…** for the first eight seconds of a launch while NetReact looks for a listening address. URLs that appear later show up automatically.

The **Services** panel counts recognized warnings and errors for each service. When space allows, **Services** also shows the latest relevant message. Counts reset when a service starts again.

Type `clear` or `cls` to clear the session activity while services keep running. Use `restart backend` to restart one service, `restart all` to restart every service, or `help` for all session commands. On a service tab, the footer shows **Ctrl+D** to stop or start that service.

Use `build backend`, `build frontend`, or `build all` in the **NetReact** tab. **Ctrl+B** builds the selected service, or all services from the NetReact tab. NetReact uses `dotnet build` for .NET and the `npm run build` script for React and Angular. If a build target is running, NetReact asks before stopping it. Build output appears in **Session activity**, and the stopped services can be started again with **Ctrl+D** on their tabs.

```text
Services
.NET              Running    http://localhost:5083
React             Running    http://localhost:5173/
```

To restart just the API, enter `restart backend` at this prompt. Then enter `status` to check the services. These commands run inside the session.

### Shortcuts — navigate, search, and stop

Press **?** to open the shortcuts for the current tab. Use an empty prompt on the NetReact tab. Press **Esc** to close the panel.

To find an earlier error, close the shortcuts panel, switch to the service tab, press **/**, and type part of the error message. Press **Esc** to resume live output. When you're done, **Ctrl+C** stops the session.

| Key                      | Action                                                                                                                                                |
| ------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------- |
| Left / Right             | Switch tabs.                                                                                                                                          |
| Drag                     | Select visible text. Use your terminal's copy shortcut. |
| `mouse`                  | Toggle mouse wheel scrolling in the active log tab. Enter it from the NetReact tab. Turn it off to select text by dragging. |
| `select`                 | Pause screen updates while selecting text. Enter it from the NetReact tab and press Esc to resume. |
| Up / Down or PgUp / PgDn | Scroll the current log by line or page.                                                                                                               |
| Home / End               | Jump to the oldest retained log or resume live output.                                                                                                |
| `/` then text            | Filter the current tab's logs. Esc clears the search.                                                                                                 |
| Ctrl+D                   | Stop the selected service. Press again to start it.                                                                                                   |
| Ctrl+B                   | Build the selected service, or all buildable services from the NetReact tab. Use `build` in the NetReact tab if the terminal intercepts the shortcut. |
| Ctrl+R                   | On a .NET Watch tab, restart that watcher. On other tabs, restart all services in the session.                                                        |
| Ctrl+U                   | Return to NetReact to see service states and URLs.                                                                                                    |
| Ctrl+C                   | Stop all services and exit.                                                                                                                           |

## Other ways to run

| Command or setting                            | When to use it                                                                                                    |
| --------------------------------------------- | ----------------------------------------------------------------------------------------------------------------- |
| `netreact validate`                           | Check YAML and service folders before launching processes.                                                        |
| `netreact start --config ./devrunner.build.yaml` | Use an alternate config. Service paths are relative to that file. `doctor` and `validate` also accept `--config`. |
| `netreact start --plain`                      | Keep labeled stdout and stderr in terminal scrollback. Redirected sessions default to this mode unless you request JSON.        |
| `netreact start --help`                       | See launch options and keyboard controls from the shell.                                                          |
| `netreact --info`                             | Show the tool version, runtime, OS, and default config path.                                                      |

**Exit behavior.** In the interactive CLI you can restart a service after it exits. In plain and JSON modes, an unexpected nonzero exit can trigger a configured retry. Otherwise the first service process to exit ends the session with its exit code and stops the remaining services. Ctrl+C requests shutdown and returns 130.

## Troubleshooting

| Symptom                                            | What to check                                                                                                                                             |
| -------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `devrunner.yaml` cannot be found                   | Run `netreact --info` to see the expected path. Open the app root or pass `--config` to `start`.                                                          |
| npm reports a missing `package.json` or npm script | Check the frontend's `workingDirectory` and the `dev` or `start` script in its manifest. Run `netreact doctor` after editing.                             |
| A service reports a port in use                    | Check its log for the requested port. Close the process using it or pick a different port in the service's launch arguments.                              |
| PowerShell blocks `npm.ps1`                        | Use `npm.cmd` in the terminal, for example `npm.cmd install --prefix ./frontend`. Keep `command: npm` for regular frontend services on Windows. |
| Services shows No URL detected                     | Read the service tab for startup errors or a custom address message. NetReact recognizes the usual ASP.NET Core, Angular, and Vite listening messages.    |
| Windows denies access during a tool update         | Exit running NetReact sessions with Ctrl+C, wait for the shell prompt, then retry the update.                          |
