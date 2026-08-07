# Deployment on WSL

This page covers running the Electricity Trading Platform inside **Windows
Subsystem for Linux (WSL)** — the environment the facilitator and participants
are expected to use.

## System requirements

### WSL itself

- **Windows 10/11** with WSL2 (recommended) enabled.
- A Linux distribution installed (Ubuntu 22.04/24.04 recommended).
- Verify WSL is available:
  ```powershell
  wsl --status
  ```

### Inside WSL — required packages

- **.NET 10 SDK** and the **ASP.NET Core 10 runtime**. The project targets
  `net10.0`, so a .NET 10 SDK is mandatory; the ASP.NET Core 10 shared
  framework is required to run the web app.
- `bash`, `curl`, and (for the load test) `python3` (optional, used only for
  high-resolution timing in `load-test.sh`).

### Recommended specs

- **2+ CPU cores**, **4+ GB RAM** (the load test spawns many concurrent
  requests; more cores make the concurrency effect clearer).
- Disk space for the SDK (~1–2 GB) plus the project.

## Installing .NET 10 in WSL

The official install script for Linux (works in WSL):

```bash
curl -sSL https://dot.net/v1/dotnet-install.sh | bash --channel 10.0
```

This installs to `~/.dotnet` by default. To use it in the current shell:

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
```

Add those two lines to your `~/.bashrc` so they persist across shells.

> The provided `run.sh` already sets `DOTNET_ROOT`/`PATH` to `~/.dotnet` if it
> exists, and then runs the app with it.

### Verify the installation

```bash
dotnet --version            # e.g. 10.0.x
dotnet --list-runtimes      # should include Microsoft.AspNetCore.App 10.0.x
```

## Build & run

```bash
cd ElectricityTradingPlatform
./run.sh
```

The app starts on `http://localhost:5000` by default. On first start it creates
the `trading.db` SQLite file and seeds sample data automatically.

### Choosing the port

Override with `ASPNETCORE_URLS`:

```bash
ASPNETCORE_URLS=http://localhost:5099 ./run.sh
```

## Accessing the app

- **From WSL:** open `http://localhost:5000` in a Linux browser.
- **From Windows:** WSL2 forwards ports to localhost automatically, so open
  `http://localhost:5000` in the Windows browser too.

> If `localhost` does not resolve from Windows, use the WSL IP:
> `ip addr show eth0 | grep inet` and browse to that address.

## Health check

```bash
curl http://localhost:5000/health
# {"status":"healthy","backingStore":"sqlite"}
```

`/health` returns `200 healthy` when the SQLite store is reachable, and
`503 degraded` otherwise.

## Stopping the app

Stop the running process with `Ctrl+C` (if in the foreground) or:

```bash
pkill -f ElectricityTradingPlatform.dll
```

## Running the load test

```bash
./load-test.sh http://localhost:5000
```

It hammers `/Reports/Daily` with concurrent requests while measuring
order-submission latency, and prints the baseline vs. under-load medians.

## Publish (for a plain host)

The deployment story is a plain publish — no containers:

```bash
dotnet publish -c Release -o ./publish
```

Then run the published app with the ASP.NET Core 10 runtime present on the
host:

```bash
ASPNETCORE_URLS=http://0.0.0.0:5000 ./publish/ElectricityTradingPlatform
```

## Notes

- The SQLite file (`trading.db`) is created inside the project directory at
  runtime. Deleting it resets the app to a freshly seeded state on next start.
- Logs are structured via `ILogger` and go to the console; set
  `Logging:LogLevel` in `appsettings*.json` to adjust verbosity.
