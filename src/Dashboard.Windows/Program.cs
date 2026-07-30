using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using Microsoft.Win32;
using Dashboard.Hardware;

namespace Dashboard.Windows;

internal static class Program
{
    [STAThread]
    private static async Task Main(string[] args)
    {
        if (args.Length > 0 && await HandleHardwareServiceCommandAsync(args[0])) return;
        using var mutex = new Mutex(true, "Nova.Dashboard.Windows.SingleInstance", out var ownsMutex);
        if (!ownsMutex) return;
        NovaLog.Write("Nova Control Center starting...");
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
        using var context = new NovaTrayContext();
        System.Windows.Forms.Application.Run(context);
    }

    static async Task<bool> HandleHardwareServiceCommandAsync(string command)
    {
        var action = command.ToLowerInvariant() switch { "--install-hardware-service" => "install", "--repair-hardware-service" => "repair", "--remove-hardware-service" => "remove", "--hardware-service-status" => "status", _ => null };
        if (action is null) return false;
        var registration = new HardwareServiceRegistration();
        var status = action == "status" ? await registration.GetStatusAsync(CancellationToken.None) : action == "remove" ? await registration.RemoveAsync(CancellationToken.None) : await registration.InstallOrRepairAsync(CancellationToken.None);
        MessageBox.Show($"{status.DisplayName}\n\nStatus: {status.State}\n{status.Detail}", "Nova Control Center", MessageBoxButtons.OK, status.IsInstalled && status.State == "Running" ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        return true;
    }
}

internal static class NovaLog
{
    static readonly object Gate = new();
    static string FilePath => Path.Combine(AppContext.BaseDirectory, "logs", "dashboard-windows.log");
    public static void Write(string message) { lock (Gate) { try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}"); } catch { } if (Environment.GetEnvironmentVariable("NOVA_WINDOWS_CONSOLE") == "1") Console.WriteLine(message); } }
}

internal sealed class NovaTrayContext : ApplicationContext
{
    readonly NotifyIcon tray;
    readonly ToolStripMenuItem startItem;
    readonly ToolStripMenuItem stopItem;
    readonly ContextMenuStrip menu;
    Process? apiProcess;
    bool exiting;
    string DashboardUrl => ResolveDashboardUrl();

    public NovaTrayContext()
    {
        startItem = MenuItem("Start Server", (_, _) => StartServer());
        stopItem = MenuItem("Stop Server", (_, _) => StopServer());
        menu = new ContextMenuStrip { Renderer = new NovaMenuRenderer(), ShowImageMargin = true, ShowCheckMargin = false, AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Regular), Padding = new Padding(7) };
        var header = new ToolStripMenuItem("NOVA CONTROL CENTER") { Enabled = false, Font = new Font("Segoe UI", 9, FontStyle.Bold), ForeColor = Color.FromArgb(120, 140, 160), Padding = new Padding(7, 5, 7, 5) };
        menu.Items.Add(header); 
        menu.Items.Add(MenuItem("Open Dashboard", (_, _) => OpenDashboard())); menu.Items.Add(startItem); menu.Items.Add(stopItem);
         menu.Items.Add(MenuItem("Exit", (_, _) => ExitHost()));
        tray = new NotifyIcon { Icon = LoadIcon(), Text = "Nova Control Center", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => OpenDashboard(); tray.BalloonTipTitle = "Nova Control Center"; tray.BalloonTipText = "Nova Control Center is running in the system tray. The local server may take a few moments to finish starting."; tray.ShowBalloonTip(2500);
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        ApplyMenuTheme();
        NovaLog.Write("Tray initialized.");
        _ = InitializeAsync();
    }

    async Task InitializeAsync()
    {
        if (await EnsureHardwareMonitoringServiceAsync()) StartServer();
        else { tray.ShowBalloonTip(5000, "Hardware Monitor Offline", "Nova cannot start the dashboard until the Hardware Monitoring Service is installed and running.", ToolTipIcon.Error); UpdateMenu(); }
    }

    async Task<bool> EnsureHardwareMonitoringServiceAsync()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var registration = new HardwareServiceRegistration();
            var status = await registration.GetStatusAsync(CancellationToken.None);
            if (status.IsInstalled && string.Equals(status.State, "Running", StringComparison.OrdinalIgnoreCase)) return true;

            // A normal stopped service is recoverable without asking the user to repair it.
            // The service is deliberately independent of the dashboard process.
            if (status.IsInstalled && !string.Equals(status.State, "Path mismatch", StringComparison.OrdinalIgnoreCase))
            {
                var started = await registration.StartIfStoppedAsync(CancellationToken.None);
                NovaLog.Write($"Hardware service automatic start result: {started.State} ({started.Detail})");
                if (started.IsInstalled && string.Equals(started.State, "Running", StringComparison.OrdinalIgnoreCase)) return true;
                MessageBox.Show($"The installed Hardware Monitoring Service could not be started.\n\n{started.Detail}", "Hardware Monitor Offline", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            var detail = status.IsInstalled
                ? $"The Hardware Monitoring Service is installed but not healthy ({status.State})."
                : "The Nova Hardware Monitoring Service is not installed.";
            var answer = MessageBox.Show(
                $"{detail}\n\nNova requires this elevated service to report CPU and GPU temperatures. Install or repair it now?",
                "Hardware Monitoring Service Required",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                NovaLog.Write("Hardware Monitoring Service installation was declined.");
                MessageBox.Show("Hardware monitoring is offline. The dashboard will not start until the service is installed.", "Hardware Monitor Offline", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            var repaired = await registration.InstallOrRepairAsync(CancellationToken.None);
            NovaLog.Write($"Hardware service installation result: {repaired.State} ({repaired.Detail})");
            if (!repaired.IsInstalled || !string.Equals(repaired.State, "Running", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show($"Hardware Monitoring Service could not be started.\n\n{repaired.Detail}\n\nUse --repair-hardware-service from an elevated prompt after verifying the published service executable is present.", "Hardware Monitor Offline", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            NovaLog.Write("Hardware service check failed: " + ex);
            MessageBox.Show($"Hardware Monitoring Service could not be checked.\n\n{ex.Message}", "Hardware Monitor Offline", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    ToolStripMenuItem MenuItem(string text, EventHandler action) { return new ToolStripMenuItem(text, null, action) { Padding = new Padding(7, 4, 7, 4), AutoSize = true }; }
    Icon LoadIcon() { try { var path = Path.Combine(AppContext.BaseDirectory, "nova.ico"); if (File.Exists(path)) return new Icon(path); } catch { } throw new FileNotFoundException("Nova application icon was not found."); }
    string ResolveDashboardUrl() { var configured = Environment.GetEnvironmentVariable("NOVA_DASHBOARD_URL"); if (!string.IsNullOrWhiteSpace(configured)) return configured; return "http://localhost:5000"; }
    string? FindApi() { var root = AppContext.BaseDirectory; var candidates = new List<string>(); for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent) { candidates.Add(Path.Combine(directory.FullName, "src", "Dashboard.Api", "bin", "Debug", "net8.0", "Dashboard.Api.dll")); candidates.Add(Path.Combine(directory.FullName, "src", "Dashboard.Api", "bin", "Release", "net8.0", "Dashboard.Api.dll")); } candidates.Add(Path.Combine(root, "Dashboard.Api.dll")); return candidates.Select(Path.GetFullPath).FirstOrDefault(File.Exists); }
    static string GetApiWorkingDirectory(string dll)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(dll)!);
        if (Directory.Exists(Path.Combine(directory.FullName, "wwwroot"))) return directory.FullName;
        for (var current = directory; current is not null; current = current.Parent)
            if (Directory.Exists(Path.Combine(current.FullName, "wwwroot"))) return current.FullName;
        return directory.FullName;
    }
    void StartServer() { if (apiProcess is { HasExited: false }) return; var dll = FindApi(); if (dll is null) { NovaLog.Write("Dashboard.Api.dll not found."); tray.ShowBalloonTip(3000, "Nova server unavailable", "Dashboard.Api.dll was not found.", ToolTipIcon.Error); UpdateMenu(); return; } try { var info = new ProcessStartInfo("dotnet.exe", $"\"{dll}\"") { WorkingDirectory = GetApiWorkingDirectory(dll), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }; info.Environment["NOVA_WINDOWS_HOST_PATH"] = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "NovaControlCenter.exe"); apiProcess = Process.Start(info) ?? throw new InvalidOperationException("Process could not start."); apiProcess.EnableRaisingEvents = true; apiProcess.OutputDataReceived += (_, e) => { if (e.Data is not null) NovaLog.Write(e.Data); }; apiProcess.ErrorDataReceived += (_, e) => { if (e.Data is not null) NovaLog.Write("ERROR: " + e.Data); }; apiProcess.BeginOutputReadLine(); apiProcess.BeginErrorReadLine(); apiProcess.Exited += (_, _) => { NovaLog.Write("ASP.NET Core host stopped."); UpdateMenu(); }; NovaLog.Write($"ASP.NET Core host started: {dll}"); UpdateMenu(); } catch (Exception ex) { NovaLog.Write("Server start failed: " + ex); tray.ShowBalloonTip(3000, "Nova server error", ex.Message, ToolTipIcon.Error); UpdateMenu(); } }
    void StopServer() { try { if (apiProcess is { HasExited: false }) { NovaLog.Write("Stopping ASP.NET Core host..."); apiProcess.Kill(true); apiProcess.WaitForExit(4000); } } catch (Exception ex) { NovaLog.Write("Server stop failed: " + ex); } finally { apiProcess = null; UpdateMenu(); } }
    void OpenDashboard() { try { Process.Start(new ProcessStartInfo(DashboardUrl) { UseShellExecute = true }); NovaLog.Write("Dashboard opened: " + DashboardUrl); } catch (Exception ex) { NovaLog.Write("Browser launch failed: " + ex); tray.ShowBalloonTip(2500, "Nova", "Unable to open the dashboard.", ToolTipIcon.Error); } }
    void UpdateMenu() { var running = apiProcess is { HasExited: false }; startItem.Enabled = !running; stopItem.Enabled = running; tray.Text = running ? "Nova Control Center · Running" : "Nova Control Center · Stopped"; }
    void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) => ApplyMenuTheme();
    void ApplyMenuTheme() { if (menu.Renderer is NovaMenuRenderer renderer) renderer.Apply(menu); }
    void ExitHost() { if (exiting) return; exiting = true; NovaLog.Write("Windows host exiting."); StopServer(); SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; tray.Visible = false; tray.Dispose(); System.Windows.Forms.Application.ExitThread(); }
    protected override void Dispose(bool disposing) { if (disposing && !exiting) ExitHost(); base.Dispose(disposing); }
}

internal sealed class NovaMenuRenderer : ToolStripProfessionalRenderer
{
    bool light;
    public void Apply(ToolStrip menu) { light = IsLightMode(); menu.BackColor = light ? Color.FromArgb(250, 250, 252) : Color.FromArgb(24, 26, 32); menu.ForeColor = light ? Color.FromArgb(17, 24, 39) : Color.FromArgb(240, 244, 248); menu.Font = new Font("Segoe UI", 10); }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { var color = e.Item.Selected ? (light ? Color.FromArgb(232, 238, 246) : Color.FromArgb(43, 57, 73)) : (light ? Color.FromArgb(250, 250, 252) : Color.FromArgb(24, 26, 32)); using var brush = new SolidBrush(color); e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size)); }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using var pen = new Pen(light ? Color.FromArgb(22, 0, 0, 0) : Color.FromArgb(22, 255, 255, 255)); e.Graphics.DrawLine(pen, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2); }
    static bool IsLightMode() { try { using var key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"); return Convert.ToInt32(key?.GetValue("AppsUseLightTheme", 0)) != 0; } catch { return false; } }
}
