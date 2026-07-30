using Dashboard.Core;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
namespace Dashboard.Infrastructure;
public sealed class WindowsAudioController(ILogger<WindowsAudioController> log) : IAudioController
{
 public Task<AudioState> GetAsync(CancellationToken ct) => Task.FromResult(Read());
 public Task<AudioState> SetVolumeAsync(int volume,CancellationToken ct){try{using var device=Default();if(device is null)return Task.FromResult(Read());device.AudioEndpointVolume.MasterVolumeLevelScalar=Math.Clamp(volume,0,100)/100f;return Task.FromResult(Read(device));}catch(Exception ex){log.LogWarning(ex,"Unable to set system volume");return Task.FromResult(new AudioState(0,false,"Unavailable",false,ex.Message));}}
 public Task<AudioState> SetMuteAsync(bool muted,CancellationToken ct){try{using var device=Default();if(device is null)return Task.FromResult(Read());device.AudioEndpointVolume.Mute=muted;return Task.FromResult(Read(device));}catch(Exception ex){log.LogWarning(ex,"Unable to set system mute");return Task.FromResult(new AudioState(0,false,"Unavailable",false,ex.Message));}}
 static MMDevice? Default(){if(!OperatingSystem.IsWindows())return null;using var e=new MMDeviceEnumerator();return e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);}
 static AudioState Read(MMDevice? device=null){if(!OperatingSystem.IsWindows())return new AudioState(0,false,"Unavailable",false,"Audio control is available on Windows.");var own=device??Default();if(own is null)return new AudioState(0,false,"Unavailable",false);using(own){return new AudioState((int)Math.Round(own.AudioEndpointVolume.MasterVolumeLevelScalar*100),own.AudioEndpointVolume.Mute,own.FriendlyName,true);}}
}
