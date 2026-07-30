using System.Diagnostics;
using Microsoft.Extensions.Logging;
namespace NovaHardwareMonitor;
internal sealed class WddmGpuReader : IDisposable
{
    readonly ILogger<WddmGpuReader> log; readonly List<PerformanceCounter> engines=new(); readonly List<PerformanceCounter> dedicated=new(); readonly List<PerformanceCounter> shared=new(); bool primed;
    public bool Available { get; }
    public WddmGpuReader(ILogger<WddmGpuReader> log)
    {
        this.log=log;
        try
        {
            if(!PerformanceCounterCategory.Exists("GPU Engine"))return;
            foreach(var instance in new PerformanceCounterCategory("GPU Engine").GetInstanceNames())try{engines.Add(new("GPU Engine","Utilization Percentage",instance,true));}catch{}
            if(PerformanceCounterCategory.Exists("GPU Adapter Memory"))foreach(var instance in new PerformanceCounterCategory("GPU Adapter Memory").GetInstanceNames()){try{dedicated.Add(new("GPU Adapter Memory","Dedicated Usage",instance,true));}catch{}try{shared.Add(new("GPU Adapter Memory","Shared Usage",instance,true));}catch{}}
            Available=engines.Count>0||dedicated.Count>0||shared.Count>0;log.LogInformation("WDDM GPU counters initialized: engines={Engines}, memory={Memory}, available={Available}",engines.Count,dedicated.Count+shared.Count,Available);
        }catch(Exception ex){log.LogDebug(ex,"WDDM GPU counters unavailable");}
    }
    public (double Usage,double DedicatedBytes,double SharedBytes) Read(int physicalIndex=0){double max=0,d=0,s=0;foreach(var c in engines){if(!c.InstanceName.Contains($"phys_{physicalIndex}",StringComparison.OrdinalIgnoreCase))continue;try{max=Math.Max(max,c.NextValue());}catch{}}foreach(var c in dedicated)try{d+=Math.Max(0,c.NextValue());}catch{}foreach(var c in shared)try{s+=Math.Max(0,c.NextValue());}catch{}if(!primed){primed=true;return(0,0,0);}return(Math.Clamp(max,0,100),d,s);}
    public void Dispose(){foreach(var c in engines.Concat(dedicated).Concat(shared))c.Dispose();engines.Clear();dedicated.Clear();shared.Clear();}
}
