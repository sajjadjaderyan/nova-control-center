using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;
using System.Runtime.InteropServices;
using Dashboard.Core;
using Microsoft.Extensions.Logging;
namespace Dashboard.Infrastructure;
public sealed class JellyfinController(ILogger<JellyfinController> log) : IServiceController
{
 const string Name="jellyfin";
 public Task<ServiceStatus> GetStatusAsync(CancellationToken ct) { if (!OperatingSystem.IsWindows()) return Task.FromResult(new ServiceStatus(Name,"Jellyfin","Unavailable",false,"Windows Service control is available on Windows.")); try { using var s=new ServiceController(Name); var state=s.Status.ToString(); return Task.FromResult(new ServiceStatus(Name,"Jellyfin",state,true)); } catch(Exception ex) { return Task.FromResult(new ServiceStatus(Name,"Jellyfin","Not installed",false,ex.Message)); } }
 public async Task<ServiceStatus> ExecuteAsync(string action,CancellationToken ct) { var current=await GetStatusAsync(ct); if(!current.IsInstalled) return current; try { using var s=new ServiceController(Name); switch(action.ToLowerInvariant()){case "start": s.Start(); break; case "stop": s.Stop(); break; case "restart": s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(20)); s.Start(); break; default: throw new ArgumentException("Unsupported service action.");} s.Refresh(); return await WaitAndRead(s,ct); } catch(Exception ex){log.LogWarning(ex,"Jellyfin action failed"); return current with {Detail=ex.Message};} }
 static async Task<ServiceStatus> WaitAndRead(ServiceController s,CancellationToken ct){ await Task.Delay(400,ct); s.Refresh(); return new ServiceStatus(Name,"Jellyfin",s.Status.ToString(),true); }
}
public sealed class WindowsPowerController(ILogger<WindowsPowerController> log) : IPowerController
{
 public Task ExecuteAsync(string action,CancellationToken ct)
 {
  if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Power controls require Windows.");
  switch(action.ToLowerInvariant())
  {
   case "lock": if(!LockWorkStation())throw new Win32Exception(Marshal.GetLastWin32Error(),"Windows could not lock the workstation."); break;
   case "sleep": if(!SetSuspendState(false,false,false))throw new Win32Exception(Marshal.GetLastWin32Error(),"Windows could not enter sleep mode. Check power policy."); break;
   case "shutdown": StartShutdown("/s /t 5"); break;
   case "restart": StartShutdown("/r /t 5"); break;
   case "hibernate": StartShutdown("/h"); break;
   default: throw new ArgumentException($"Unsupported power action: {action}");
  }
  log.LogInformation("Power action requested: {Action}",action);return Task.CompletedTask;
 }
 void StartShutdown(string args){Process.Start(new ProcessStartInfo("shutdown.exe",args){UseShellExecute=false,CreateNoWindow=true});}
 [DllImport("user32.dll",SetLastError=true)]static extern bool LockWorkStation();
 [DllImport("PowrProf.dll",SetLastError=true)]static extern bool SetSuspendState(bool hibernate,bool forceCritical,bool disableWakeEvent);
}
