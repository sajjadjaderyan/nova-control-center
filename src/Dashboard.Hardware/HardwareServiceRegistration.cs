using System.ComponentModel;
using System.Diagnostics;
using Dashboard.Core;

namespace Dashboard.Hardware;

public sealed class HardwareServiceRegistration
{
    public async Task<ServiceStatus> GetStatusAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return new(HardwareMonitoringProtocol.ServiceName, HardwareMonitoringProtocol.ServiceDisplayName, "Unsupported", false, "Hardware monitoring service requires Windows.");
        var query = await RunScAsync($"query \"{HardwareMonitoringProtocol.ServiceName}\"", ct);
        if (query.ExitCode != 0 || query.Output.Contains("1060", StringComparison.OrdinalIgnoreCase) || query.Output.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
            return new(HardwareMonitoringProtocol.ServiceName, HardwareMonitoringProtocol.ServiceDisplayName, "Not installed", false, "The service is not registered.");
        var state = query.Output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase) ? "Running" : query.Output.Contains("STOPPED", StringComparison.OrdinalIgnoreCase) ? "Stopped" : "Start pending";
        var qc = await RunScAsync($"qc \"{HardwareMonitoringProtocol.ServiceName}\"", ct);
        var expected = Path.Combine(AppContext.BaseDirectory, "NovaHardwareMonitor.exe");
        var pathValid = qc.Output.Contains(expected, StringComparison.OrdinalIgnoreCase);
        var detail = pathValid ? null : $"The registered executable path does not match the current deployment. Expected: {expected}";
        if (!pathValid) state = "Path mismatch";
        return new(HardwareMonitoringProtocol.ServiceName, HardwareMonitoringProtocol.ServiceDisplayName, state, true, detail);
    }

    public Task<ServiceStatus> InstallOrRepairAsync(CancellationToken ct) => RunElevatedAsync("install", ct);
    public Task<ServiceStatus> RemoveAsync(CancellationToken ct) => RunElevatedAsync("remove", ct);

    public async Task<ServiceStatus> StartIfStoppedAsync(CancellationToken ct)
    {
        var current = await GetStatusAsync(ct);
        if (!current.IsInstalled || string.Equals(current.State, "Running", StringComparison.OrdinalIgnoreCase)) return current;
        var result = await RunScAsync($"start \"{HardwareMonitoringProtocol.ServiceName}\"", ct);
        if (result.ExitCode != 0)
            return current with { State = "Start failed", Detail = $"Windows could not start the installed service. {result.Output.Trim()}" };
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(250, ct);
            var status = await GetStatusAsync(ct);
            if (string.Equals(status.State, "Running", StringComparison.OrdinalIgnoreCase)) return status;
        }
        return current with { State = "Start timeout", Detail = "The service start command succeeded, but the service did not reach Running state." };
    }

    async Task<ServiceStatus> RunElevatedAsync(string action, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return await GetStatusAsync(ct);
        var exe = Path.Combine(AppContext.BaseDirectory, "NovaHardwareMonitor.exe");
        if (action != "remove" && !File.Exists(exe)) return new(HardwareMonitoringProtocol.ServiceName, HardwareMonitoringProtocol.ServiceDisplayName, "Broken", false, $"Service executable not found: {exe}");
        var command = action == "remove"
            ? $"sc.exe stop \"{HardwareMonitoringProtocol.ServiceName}\" >nul 2>&1 & sc.exe delete \"{HardwareMonitoringProtocol.ServiceName}\""
            : $"sc.exe stop \"{HardwareMonitoringProtocol.ServiceName}\" >nul 2>&1 & sc.exe delete \"{HardwareMonitoringProtocol.ServiceName}\" >nul 2>&1 & timeout /t 1 /nobreak >nul & sc.exe create \"{HardwareMonitoringProtocol.ServiceName}\" binPath= \"{exe}\" start= auto DisplayName= \"{HardwareMonitoringProtocol.ServiceDisplayName}\" & sc.exe failure \"{HardwareMonitoringProtocol.ServiceName}\" reset= 86400 actions= restart/5000/restart/15000/restart/60000 & sc.exe failureflag \"{HardwareMonitoringProtocol.ServiceName}\" 1 & sc.exe start \"{HardwareMonitoringProtocol.ServiceName}\"";
        var psi = new ProcessStartInfo("cmd.exe", $"/d /c {command}") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        try
        {
            using var process = Process.Start(psi) ?? throw new InvalidOperationException("UAC elevation was not started.");
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) return new(HardwareMonitoringProtocol.ServiceName, HardwareMonitoringProtocol.ServiceDisplayName, "Repair failed", false, $"Elevated service command exited with code {process.ExitCode}. Check Event Viewer and sc.exe query output.");
            await Task.Delay(500, ct);
            return await GetStatusAsync(ct);
        }
        catch (Win32Exception ex) { return new(HardwareMonitoringProtocol.ServiceName, HardwareMonitoringProtocol.ServiceDisplayName, "Elevation cancelled", false, ex.Message); }
        catch (Exception ex) { return new(HardwareMonitoringProtocol.ServiceName, HardwareMonitoringProtocol.ServiceDisplayName, "Repair failed", false, ex.Message); }
    }

    static async Task<(int ExitCode, string Output)> RunScAsync(string arguments, CancellationToken ct)
    {
        try
        {
            using var process = new Process { StartInfo = new ProcessStartInfo("sc.exe", arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
            if (!process.Start()) return (-1, "sc.exe could not start");
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            return (process.ExitCode, (await stdout) + "\n" + (await stderr));
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }
}
