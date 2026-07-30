# Development Guide

Install the .NET 8 SDK and restore with `dotnet restore Dashboard.sln`. Build with `dotnet build Dashboard.sln`; test with `dotnet test tests/Dashboard.Tests`.

Debug runs must not modify Windows Service registration. The API can run with `dotnet run --project src/Dashboard.Api`; the tray host can run from `src/Dashboard.Windows`. An already installed service may be used, but installation is explicit.

Keep privileged sensor access inside `NovaHardwareMonitor`. Preserve Core contracts, add tests, update API/wiki documentation, and document Windows manual testing in pull requests.
