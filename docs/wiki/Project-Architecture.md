# Project Architecture

```mermaid
flowchart LR
  Sensors --> Service[NovaHardwareMonitor]
  Service --> Pipe[Named Pipe v2]
  Pipe --> Client[HardwareMonitorClient]
  Client --> Interface[IHardwareMonitorService]
  Interface --> Registry[MetricRegistry]
  Registry --> REST[REST + SignalR]
  REST --> Widgets
  Api[Dashboard.Api] --> SQLite
```

See [`docs/architecture.md`](../architecture.md) for project boundaries, startup flow, DI, and data flow. The backend is unprivileged; the service owns polling and hardware libraries.

Hosted services include metric history, sensor broadcasting, clipboard monitoring, and other application adapters. Authentication uses cookies; settings are cached and persisted in SQLite. Remote Desktop uses guarded capture endpoints. Widget configuration and themes are persisted per user/browser according to the feature.
