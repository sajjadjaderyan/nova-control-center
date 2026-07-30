# Hardware Monitoring Service

`NovaControlCenter.HardwareMonitor` is the only privileged telemetry process.

## Responsibilities

It reads and caches CPU, GPU, memory, storage, network, system, and dynamically available fan sensors. It uses LibreHardwareMonitor plus Windows APIs/WMI inside the service process.

## IPC

- Pipe: `NovaControlCenter.HardwareMonitor.v2`
- Protocol: Hardware API v2
- Transport: framed JSON over Named Pipes
- No HTTP/TCP service port
- ACL: authenticated interactive users can communicate; LocalSystem retains full control

OpenHardwareMonitorLib is the default provider. Set `Hardware:Provider` to `LibreHardwareMonitor` to select the retained LHM backend.

Operations include `snapshot` and health/status handshakes. The backend returns HTTP 503 for hardware-dependent routes when no valid service state exists.

## Fan support

Fans are enumerated dynamically. CPU, GPU, chassis, pump, and other fan headers appear when Windows or the provider exposes them. Zero RPM is valid. Laptop embedded-controller fans, including some ThinkPad models, may not be exposed through public Windows APIs; Nova does not fabricate readings.

## Lifecycle

The service is registered with automatic startup and failure recovery. Closing Nova does not stop it. Repair is required after moving the portable folder.
