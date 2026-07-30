# Nova Control Center Wiki

Nova Control Center is a Windows-first local dashboard for telemetry and PC control.

## Start here

- [Installation](Installation.md)
- [Getting Started](Getting-Started.md)
- [Dashboard Guide](Dashboard-Guide.md)
- [Hardware Monitoring Service](Hardware-Monitoring-Service.md)
- [Troubleshooting](Troubleshooting.md)

## For developers

- [Project Architecture](Project-Architecture.md)
- [Development Guide](Development-Guide.md)
- [Building & Publishing](Building-and-Publishing.md)
- [API and Integrations](API-and-Integrations.md)

Nova runs normally as a standard user. Privileged sensor access belongs exclusively to `NovaControlCenter.HardwareMonitor`, a separate Windows Service communicating over secure local Named Pipes.
