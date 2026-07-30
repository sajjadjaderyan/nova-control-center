using System.Runtime.InteropServices;
using Dashboard.Core;
using Microsoft.Extensions.Logging;
namespace Dashboard.Infrastructure;
/// <summary>Lightweight playback-only controller. Metadata is intentionally not collected.</summary>
public sealed class WindowsMediaController(ILogger<WindowsMediaController> log) : IMediaController
{
 public Task<MediaState> GetAsync(CancellationToken ct)=>Task.FromResult(new MediaState(OperatingSystem.IsWindows(),"Ready",OperatingSystem.IsWindows()?null:"Media controls require Windows."));
 public Task<MediaState> ControlAsync(string action,CancellationToken ct){try{if(!OperatingSystem.IsWindows())return GetAsync(ct);var key=action.ToLowerInvariant() switch{"play" or "pause"=>0xB3,"next"=>0xB0,"previous"=>0xB1,_=>throw new ArgumentException("Unsupported media action.")};keybd_event((byte)key,0,0,UIntPtr.Zero);keybd_event((byte)key,0,2,UIntPtr.Zero);return GetAsync(ct);}catch(Exception ex){log.LogWarning(ex,"Media control failed");return Task.FromResult(new MediaState(false,"Unavailable",ex.Message));}}
 [DllImport("user32.dll",SetLastError=true)]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
}
