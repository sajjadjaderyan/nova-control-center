# Troubleshooting

## Backend unreachable

```powershell
curl.exe http://127.0.0.1:5000/api/health
curl.exe http://127.0.0.1:5000/api/hardware/ping
```

## Hardware service

```powershell
Get-Service NovaControlCenter.HardwareMonitor
sc.exe qc NovaControlCenter.HardwareMonitor
sc.exe qfailure NovaControlCenter.HardwareMonitor
curl.exe http://127.0.0.1:5000/api/hardware/status
curl.exe http://127.0.0.1:5000/api/sensors
```

Repair after a folder move. Inspect Windows Event Viewer and the service log for startup failures. `Hardware Monitor: Offline` includes the service, IPC, API, or sensor reason; zero values are not valid failure reporting.

## No fans

Laptop EC/ACPI fans may not be exposed by Windows providers. Confirm the service is healthy and inspect metric definitions. No motherboard-specific fake fan is created.

## Quiet Hours

Save schedule changes. Check for a pause or “End for Today” override.

## Browser/UI

Use Ctrl+F5, inspect the browser console, and verify `/api/health` before debugging widget state.
