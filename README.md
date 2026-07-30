# Nova Control Center

Nova Control Center is a Windows-first, self-hosted dashboard for live system telemetry and local PC control. It provides a responsive web interface for desktop, tablet, and touch displays, hosted by an ASP.NET Core backend and launched by a Windows system-tray host.

> Nova is an active open-source project. Review the release notes and security guidance before using it on an unattended or remotely accessible machine.

[![.NET](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4?logo=windows)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

## Contents

- [Features](#features)
- [Architecture](#architecture)
- [Technology stack](#technology-stack)
- [Project structure](#project-structure)
- [Requirements](#requirements)
- [Download releases](#download-releases)
- [Build from source](#build-from-source)
- [Publish](#publish)
- [First run](#first-run)
- [Hardware Monitoring Service](#hardware-monitoring-service)
- [Development](#development)
- [Configuration](#configuration)
- [Troubleshooting](#troubleshooting)
- [Development](#development)
- [FAQ](#faq)
- [Contributing](#contributing)
- [License](#license)

## Features

- Live CPU, GPU, memory, storage, network, system, and fan telemetry.
- Universal Metric Widget with dynamically discovered hardware metrics.
- Dedicated CPU, GPU, Memory, Storage, Network, System Information, and Volume widgets.
- CPU/GPU temperature, load, frequency, power, VRAM, memory, drive, and fan data where supported by the hardware.
- Secure local Named Pipe communication with the elevated Hardware Monitoring Windows Service.
- Responsive dashboard with Grid and Masonry layouts.
- Multiple dashboard pages, widget ordering, sizing, labels, and per-user persistence.
- Digital, Analog, Word Clock, and Segmented Clock modes.
- Themes, custom colors, transparency, shadows, radii, spacing, and animated backgrounds.
- Quiet Hours, Idle, Ambient, and Stealth display-state controls.
- Weather, forecast, AQI, charts, sunrise/sunset, and multiple providers.
- Notes and clipboard history.
- Jellyfin Windows Service status/control.
- Desktop View, virtual touchpad, virtual keyboard, media controls, audio controls, and power actions.
- Cookie authentication, registration controls, admin users, roles, application settings, diagnostics, and feature switches.
- LAN access through the local ASP.NET Core server.

## Screenshots

| Dashboard | Settings | Admin Panel |
|---|---|---|
| ![Nova dashboard](docs/assets/dashboard.jpg) | ![Nova settings](docs/assets/settings.jpg) | ![Nova Admin Panel](docs/assets/admin-panel.jpg) |

Screenshots show the current dashboard, preferences, and administration experience. They contain no credentials or private configuration.

## Architecture

```mermaid
flowchart LR
    Tray[NovaControlCenter.exe<br/>system tray host] --> Backend[Dashboard.Api<br/>ASP.NET Core]
    Backend --> Registry[Metric Registry]
    Backend --> SignalR[SignalR SensorHub]
    Backend --> Browser[Dashboard Widgets]
    Backend --> IPC[Secure Named Pipe IPC]
    IPC --> Service[NovaControlCenter.HardwareMonitor<br/>Windows Service]
    Service --> Sensors[OpenHardwareMonitorLib default<br/>LibreHardwareMonitor alternate<br/>Windows APIs and WMI]
    Backend --> DB[(SQLite)]
```

The Hardware Monitoring Service is the only process that accesses privileged hardware telemetry. The normal Nova application remains an unprivileged user application. Existing widget contracts (`HardwareState`, `SensorSnapshot`, metric definitions, and metric values) are retained so widgets do not depend on the transport mechanism.

## Technology stack

- .NET 8 and C#.
- ASP.NET Core Minimal APIs and Kestrel.
- SignalR for live sensor broadcasts.
- WinForms system-tray host.
- Windows Worker Service hosting.
- Named Pipes with an explicit Windows ACL.
- OpenHardwareMonitorLib as the default sensor backend.
- LibreHardwareMonitorLib as a selectable alternate backend.
- Windows WDDM performance counters for optional GPU utilization/memory diagnostics.
- NVIDIA NVML when `nvml.dll` is available.
- WMI and Windows APIs in the hardware service where required.
- Entity Framework Core with SQLite.
- Vanilla JavaScript, HTML, CSS, Lucide, Coloris, and Meteocons assets.
- xUnit for tests.

## Project structure

```text
Dashboard/
├── Dashboard.sln
├── README.md
├── LICENSE
├── docs/
│   ├── architecture.md
│   └── wiki/
├── src/
│   ├── Dashboard.Api/              ASP.NET Core API, SignalR, web assets
│   ├── Dashboard.Application/     Metric registry, history, broadcasting
│   ├── Dashboard.Core/             Domain records and interfaces
│   ├── Dashboard.Hardware/         Unprivileged hardware IPC client and metric adapter
│   ├── Dashboard.Infrastructure/  SQLite, authentication, settings, Windows adapters
│   ├── Dashboard.Web/              Web project support
│   ├── Dashboard.Windows/          WinForms tray host
│   └── NovaHardwareMonitor/        Elevated Windows Service and sensor provider
└── tests/
    └── Dashboard.Tests/
```

## Requirements

### Runtime

- Windows 10 or Windows 11.
- x64 Windows is the supported release target.
- A writable application data directory.
- Administrator approval once to register or repair the Hardware Monitoring Service.

### Build

- .NET 8 SDK.
- Windows Desktop targeting support.
- PowerShell 5.1 or later.
- Git.
- Visual Studio 2022 with ASP.NET and .NET desktop workloads is optional.

Hardware availability depends on the firmware, drivers, Windows permissions, and sensor support of the machine. Laptop embedded-controller fans are not guaranteed to be exposed through public Windows sensor APIs.

## Download releases

Download portable binaries and source archives from **[GitHub Releases](../../releases)**. Releases are the recommended way to run Nova without installing the SDK. Extract the release folder and run `NovaControlCenter.exe`.

The repository itself contains the source code and build instructions. Do not download or execute binaries from untrusted mirrors.

## Build from source

```powershell
git clone https://github.com/<OWNER>/<REPOSITORY>.git
cd Dashboard
dotnet restore Dashboard.sln
dotnet build Dashboard.sln --configuration Debug
dotnet test tests/Dashboard.Tests --configuration Debug
```

Run the API directly:

```powershell
dotnet run --project src/Dashboard.Api
```

Run the tray host during development:

```powershell
dotnet run --project src/Dashboard.Windows
```

Development runs do not automatically install or repair Windows Services. An already-installed service may be used; otherwise hardware telemetry is reported as unavailable. Use an explicit published command when you intentionally want to install the service.

## Publish

Self-contained x64 Windows publish:

```powershell
dotnet publish src/Dashboard.Windows/Dashboard.Windows.csproj `
  --configuration Release `
  --runtime win-x64 `
  --self-contained true `
  --output publish/NovaControlCenter-win-x64
```

A published folder contains the tray host, backend assemblies, web assets, and `NovaHardwareMonitor.exe`.

```text
publish/NovaControlCenter-win-x64/
├── NovaControlCenter.exe
├── NovaHardwareMonitor.exe
├── Dashboard.Api.dll
├── appsettings.json
├── wwwroot/
├── data/                  created at runtime
└── logs/                  created at runtime
```

After moving the folder, repair the service so its registered executable path is updated.

## First run

1. Extract the release folder to a permanent location.
2. Run `NovaControlCenter.exe` normally; do not use “Run as administrator”.
3. Nova checks the Hardware Monitoring Service.
4. If missing or pointing to another folder, Nova offers installation or repair and requests UAC elevation.
5. Once installed, the service runs independently under Windows.
6. Nova starts the backend and opens `http://localhost:5000`.
7. Use the tray menu or the displayed access URL to open the dashboard.

If the service is installed but stopped, Nova attempts to start it automatically. A repair prompt is reserved for a missing, invalid, incompatible, or broken registration.

## Hardware Monitoring Service

Service name:

```text
NovaControlCenter.HardwareMonitor
```

The service owns sensor polling and caches a `HardwareState`. The backend connects through the local Named Pipe protocol and never loads the hardware provider libraries.

The service exposes no HTTP or TCP port. IPC requests are versioned and framed, and the pipe ACL permits the interactive authenticated user while retaining LocalSystem control.

Supported commands:

```powershell
NovaControlCenter.exe --install-hardware-service
NovaControlCenter.exe --repair-hardware-service
NovaControlCenter.exe --remove-hardware-service
NovaControlCenter.exe --hardware-service-status
```

PowerShell verification:

```powershell
Get-Service NovaControlCenter.HardwareMonitor
sc.exe qc NovaControlCenter.HardwareMonitor
sc.exe qfailure NovaControlCenter.HardwareMonitor
```

The service is configured for automatic Windows startup and failure recovery. Closing Nova must not stop the service; the service is intended to continue running when no dashboard window is open.

Fan sensors are dynamically enumerated. Some ThinkPad and other laptop fans are controlled through an embedded controller and are not exposed to standard Windows sensor APIs. Nova does not fabricate fan readings when the firmware does not expose them.

## Configuration

Default configuration is in `src/Dashboard.Api/appsettings.json` and is copied to published output. Runtime application settings are persisted in SQLite.

Common settings include:

- `Hardware:Provider` — `OpenHardwareMonitor` by default; set to `LibreHardwareMonitor` to select the retained LHM backend.
- `Hardware:RefreshIntervalMs` — service polling interval where supported.
- `Database:SeedDevelopmentUsers` — development seed behavior.
- `NOVA_DASHBOARD_URL` — URL opened by the tray host.
- `NOVA_WINDOWS_CONSOLE=1` — echo tray logs to the console.

Configure application settings, startup, authentication, integrations, feature switches, themes, layouts, Quiet Hours, and widgets through the dashboard or Admin Panel. Never commit secrets or production databases.

## API and diagnostics

Useful endpoints:

- `GET /api/health` — backend health.
- `GET /api/hardware/ping` — confirms backend routing only.
- `GET /api/hardware/status` — service registration, IPC health, API compatibility, and a sample.
- `GET /api/hardware/compare` — diagnostic comparison between the active provider and OpenHardwareMonitorLib.
- `GET /compare` — live two-column provider comparison page, refreshed every second.
- `GET /api/sensors` — current sensor snapshot.
- `GET /api/metrics/definitions` — available metrics.
- `GET /api/metrics/values` — current metric values.
- `GET /api/metrics/{metricId}/history` — metric history.

See the [API and Integrations wiki page](docs/wiki/API-and-Integrations.md) for request and response details.

## Troubleshooting

### The service is missing

Run `NovaControlCenter.exe --install-hardware-service` and approve UAC. Confirm `NovaHardwareMonitor.exe` exists beside `NovaControlCenter.exe`.

### The service points to an old folder

Run `--repair-hardware-service`. Verify `sc.exe qc NovaControlCenter.HardwareMonitor` and check `BINARY_PATH_NAME`.

### Hardware Monitor is offline

Check:

```powershell
curl.exe http://127.0.0.1:5000/api/hardware/status
curl.exe http://127.0.0.1:5000/api/sensors
```

The response distinguishes service stopped, invalid path, API mismatch, IPC timeout, access denied, and sensor initialization failure.

### No fan sensor appears

Many laptops do not expose embedded-controller fan RPM through LibreHardwareMonitor or `Win32_Fan`. Check the service status and metric definitions. No fake fan metric is created when the firmware exposes no readable sensor.

### The dashboard is blank

Use `Ctrl+F5`, confirm `/api/health` responds, and inspect the browser console. Confirm the backend is reachable before investigating widgets.

### Port 5000 is already in use

Stop the conflicting process or configure the host URL for development. Do not expose control endpoints to the public internet without an authentication and network-security design.

### Hardware metrics show zero or empty values

A missing value must be treated as unavailable. Check `/api/hardware/status` and the service log/Event Viewer rather than running Nova as Administrator.

## Development

Built with Arena.ai and proudly vibe coded. 🤖

The project was developed through AI-assisted coding, experimentation, and hands-on testing.

## FAQ

### Does Nova need Administrator privileges?

No. Only service registration or repair requires UAC. Nova itself runs as a normal user application.

### Does closing Nova stop hardware monitoring?

No. The Windows Service is independent and continues running.

### Does the service expose a network port?

No. It uses secure local Named Pipe IPC.

### Can I move the portable folder?

Yes. Run the repair command after moving it so the Windows Service path is updated.

### Are all laptop fans supported?

No. Fan visibility depends on firmware and Windows sensor support. Embedded-controller fans may not be exposed by public APIs.

### Is the Network widget replaced by Universal Metrics?

No. Network telemetry belongs in the dedicated Network widget. The Universal Metric Widget focuses on discoverable metrics such as CPU, memory, GPU, storage, and fans.

## Contributing

Read the [Development Guide](docs/wiki/Development-Guide.md), [Project Architecture](docs/wiki/Project-Architecture.md), and [Building & Publishing](docs/wiki/Building-and-Publishing.md) before making changes.

1. Create a focused branch.
2. Preserve existing contracts unless a migration is documented.
3. Do not add privileged hardware access to the backend.
4. Add tests and update documentation.
5. Run `dotnet build` and `dotnet test`.
6. Describe Windows-specific manual testing in the pull request.

Hardware providers must implement `IHardwareSensorBackend`, preserve metric IDs and units, treat nullable sensor values correctly, and keep all privileged access inside `NovaHardwareMonitor`. Do not add sensor libraries to the unprivileged backend. Update credits and documentation when changing OpenHardwareMonitorLib, LibreHardwareMonitorLib, WDDM, NVML, native vendor APIs, assets, or external services.

## License

Nova Control Center is released under the [MIT License](LICENSE). Third-party libraries, icons, APIs, fonts, and services retain their own licenses and terms. See [Credits and Third-Party Resources](docs/wiki/Credits-and-Third-Party-Resources.md).
