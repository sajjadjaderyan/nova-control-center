# Nova Control Center Architecture

```mermaid
flowchart TB
  Tray[NovaControlCenter.exe<br/>WinForms tray host] --> Api[Dashboard.Api<br/>ASP.NET Core]
  Api --> App[Dashboard.Application]
  App --> Core[Dashboard.Core contracts]
  Api --> Infra[Dashboard.Infrastructure]
  Api --> Pipe[HardwareMonitorClient]
  Pipe --> Service[NovaControlCenter.HardwareMonitor<br/>Windows Service]
  Service --> Sensors[OpenHardwareMonitorLib default<br/>LibreHardwareMonitor alternate<br/>Windows APIs + WMI]
  Api --> Browser[REST + SignalR widgets]
  Infra --> SQLite[(SQLite)]
```

## Boundaries

- **Dashboard.Core** contains domain records, metric contracts, and service interfaces.
- **Dashboard.Application** owns the metric registry, metric history, and SignalR sensor broadcast.
- **Dashboard.Hardware** contains the unprivileged Named Pipe client and metric adapter. It must not reference hardware access libraries.
- **NovaHardwareMonitor** is the only project that reads privileged sensor data. It polls and caches all hardware telemetry.
- **Dashboard.Infrastructure** contains persistence, authentication, settings, weather, media, power, audio, input, desktop, and Windows service adapters.
- **Dashboard.Api** exposes REST and SignalR endpoints and serves the web UI.
- **Dashboard.Windows** starts/stops the backend and owns the system tray, but never owns the hardware service process.

## Hardware flow

`Sensors → NovaHardwareMonitor → secure Named Pipe → HardwareMonitorClient → IHardwareMonitorService → IMetricRegistry/SensorBroadcaster → widgets`

The hardware service uses a versioned framed JSON protocol. OpenHardwareMonitorLib is the default backend, while LibreHardwareMonitor remains selectable through `Hardware:Provider=LibreHardwareMonitor`. A failed sensor is unavailable; it is not converted to a fake zero value. The `/compare` diagnostic page can compare the active provider with OpenHardwareMonitorLib. See [Hardware Monitoring Service](wiki/Hardware-Monitoring-Service.md).
