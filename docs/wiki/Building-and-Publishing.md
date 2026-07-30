# Building & Publishing

```powershell
dotnet restore Dashboard.sln
dotnet build Dashboard.sln --configuration Debug
dotnet test tests/Dashboard.Tests --configuration Debug
dotnet publish src/Dashboard.Windows/Dashboard.Windows.csproj --configuration Release --runtime win-x64 --self-contained true --output publish/NovaControlCenter-win-x64
```

The output must include `NovaControlCenter.exe`, `NovaHardwareMonitor.exe`, the API assemblies, web assets, and configuration. Test a clean folder, service install, repair after moving the folder, Windows restart, non-admin Nova startup, and service removal before release.
