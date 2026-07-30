using Microsoft.Win32;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Dashboard.Infrastructure.Data;

public sealed record StartupState(bool Enabled,bool Supported,string? Detail=null);
public interface IStartupService { Task<StartupState> GetAsync(CancellationToken ct); Task<StartupState> SetAsync(bool enabled,CancellationToken ct); }

public sealed class WindowsStartupService(NovaDbContext db,ILogger<WindowsStartupService> log) : IStartupService
{
    const string Key="NovaControl";
    const string RunPath="Software\\Microsoft\\Windows\\CurrentVersion\\Run";

    public async Task<StartupState> GetAsync(CancellationToken ct)
    {
        var saved=await db.ApplicationSettings.FirstOrDefaultAsync(x=>x.Key=="startup.enabled",ct);
        if(!OperatingSystem.IsWindows())return new(saved?.Value=="true",false,"Windows startup integration is available on Windows.");
        try
        {
            using var run=Registry.CurrentUser.OpenSubKey(RunPath,false);
            var value=run?.GetValue(Key) as string;
            return new(!string.IsNullOrWhiteSpace(value),true,value??"Current-user startup entry is not configured.");
        }
        catch(Exception ex){log.LogWarning(ex,"Unable to read Windows startup registration");return new(false,false,ex.Message);}
    }

    public async Task<StartupState> SetAsync(bool enabled,CancellationToken ct)
    {
        var setting=await db.ApplicationSettings.FirstOrDefaultAsync(x=>x.Key=="startup.enabled",ct);
        if(setting is null){setting=new ApplicationSettingEntity{Key="startup.enabled"};db.ApplicationSettings.Add(setting);}
        setting.Value=enabled?"true":"false";setting.UpdatedAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync(ct);
        if(!OperatingSystem.IsWindows())return new(enabled,false,"Windows startup integration is available on Windows.");
        try
        {
            using var run=Registry.CurrentUser.CreateSubKey(RunPath,true);
            if(run is null)return new(false,false,"Windows could not open the current-user startup registry.");
            if(enabled)
            {
                var host=ResolveHostExecutable();
                if(host is null)return new(false,false,"NovaControlCenter.exe was not found beside the published application.");
                run.SetValue(Key,$"\"{host}\"",RegistryValueKind.String);
                return new(true,true,$"Registered {host} to start with Windows.");
            }
            run.DeleteValue(Key,false);
            return new(false,true,"Nova was removed from Windows startup.");
        }
        catch(Exception ex){log.LogWarning(ex,"Unable to update Windows startup");return new(false,false,ex.Message);}
    }

    static string? ResolveHostExecutable()
    {
        var configured=Environment.GetEnvironmentVariable("NOVA_WINDOWS_HOST_PATH");
        if(!string.IsNullOrWhiteSpace(configured)&&File.Exists(configured))return Path.GetFullPath(configured);
        var beside=Path.Combine(AppContext.BaseDirectory,"NovaControlCenter.exe");
        return File.Exists(beside)?Path.GetFullPath(beside):null;
    }
}
