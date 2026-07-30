# Installation

## Release installation

Download a Windows release from [GitHub Releases](../../releases), extract the folder, and run `NovaControlCenter.exe`.

Do not run Nova as Administrator. UAC is used only when registering or repairing the Hardware Monitoring Service.

## Service installation

On first run Nova checks the stable service name:

```text
NovaControlCenter.HardwareMonitor
```

If it is missing or points to another folder, choose Install/Repair and approve UAC. Manual commands are available:

```powershell
NovaControlCenter.exe --install-hardware-service
NovaControlCenter.exe --repair-hardware-service
NovaControlCenter.exe --hardware-service-status
NovaControlCenter.exe --remove-hardware-service
```

## Move the portable folder

After moving the application, run `--repair-hardware-service`. Repair updates the Windows service path and starts the current executable.
