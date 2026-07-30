using System.Reflection;
using Dashboard.Core;
namespace NovaHardwareMonitor;
internal sealed class OpenHardwareMonitorReader : IDisposable
{
    readonly object? computer; readonly PropertyInfo? hardwareProperty; readonly MethodInfo? closeMethod; public string? Error { get; private set; } public IReadOnlyDictionary<string,double?> Metrics { get; private set; } = new Dictionary<string,double?>();
    public OpenHardwareMonitorReader()
    {
        try
        {
            var asm=Assembly.Load("OpenHardwareMonitorLib"); var type=asm.GetType("OpenHardwareMonitor.Hardware.Computer")??throw new InvalidOperationException("OpenHardwareMonitorLib Computer type not found."); computer=Activator.CreateInstance(type); foreach(var names in new[]{new[]{"IsCpuEnabled","CPUEnabled"},new[]{"IsGpuEnabled","GPUEnabled"},new[]{"IsMemoryEnabled","RAMEnabled"},new[]{"IsMotherboardEnabled","MainboardEnabled"},new[]{"IsControllerEnabled","FanControllerEnabled"},new[]{"IsStorageEnabled","HDDEnabled"}}){var property=names.Select(type.GetProperty).FirstOrDefault(x=>x is not null);property?.SetValue(computer,true);} hardwareProperty=type.GetProperty("Hardware"); var open=type.GetMethods().FirstOrDefault(x=>x.Name=="Open"&&x.GetParameters().Length==1&&x.GetParameters()[0].ParameterType==typeof(bool))??type.GetMethods().FirstOrDefault(x=>x.Name=="Open"&&x.GetParameters().Length==0)??throw new MissingMethodException("OpenHardwareMonitorLib Computer.Open was not found."); open.Invoke(computer,open.GetParameters().Length==1?new object[]{false}:null); closeMethod=type.GetMethod("Close");
        }catch(Exception ex){Error=ex.GetBaseException().Message;}
    }
    public HardwareComparison Compare(HardwareSensorProviderSnapshot current)
    {
        double? cpuTemp=null,cpuPower=null,gpuUsage=null,gpuTemp=null,gpuPower=null;
        try
        {
            if(computer is null||hardwareProperty is null)throw new InvalidOperationException(Error??"OpenHardwareMonitor is unavailable.");
            var metrics=new Dictionary<string,double?>(StringComparer.OrdinalIgnoreCase); Metrics=metrics;
            foreach(var hw in (System.Collections.IEnumerable)(hardwareProperty.GetValue(computer)??Array.Empty<object>())) Visit(hw,ref cpuTemp,ref cpuPower,ref gpuUsage,ref gpuTemp,ref gpuPower,metrics);
            return new(current.CpuTemperature,cpuTemp,current.CpuPower,cpuPower,current.GpuUsage,gpuUsage,current.GpuTemperature,gpuTemp,current.GpuPower,gpuPower,DateTimeOffset.UtcNow,Error) { OpenHardwareMonitorMetrics = metrics };
        }catch(Exception ex){return new(current.CpuTemperature,null,current.CpuPower,null,current.GpuUsage,null,current.GpuTemperature,null,current.GpuPower,null,DateTimeOffset.UtcNow,ex.GetBaseException().Message);}
    }
    void Visit(object hw,ref double? ct,ref double? cp,ref double? gu,ref double? gt,ref double? gp,Dictionary<string,double?> metrics)
    {
        var type=hw.GetType(); type.GetMethod("Update")?.Invoke(hw,null); var kind=type.GetProperty("HardwareType")?.GetValue(hw)?.ToString()??""; var sensors=type.GetProperty("Sensors")?.GetValue(hw) as System.Collections.IEnumerable;
        if(sensors is not null)foreach(var sensor in sensors){var st=sensor.GetType();var value=st.GetProperty("Value")?.GetValue(sensor);if(value is null)continue;var v=Convert.ToDouble(value);var sensorType=st.GetProperty("SensorType")?.GetValue(sensor)?.ToString()??"";var rawName=st.GetProperty("Name")?.GetValue(sensor)?.ToString()??"";var name=rawName.ToLowerInvariant();metrics[$"{kind}.{rawName}"]=v;if(kind.Contains("Cpu",StringComparison.OrdinalIgnoreCase)){if(sensorType=="Temperature")ct=Math.Max(ct??double.MinValue,v);if(sensorType=="Power")cp=Math.Max(cp??double.MinValue,v);}if(kind.Contains("Gpu",StringComparison.OrdinalIgnoreCase)){if(sensorType=="Load"&&name.Contains("core"))gu=v;if(sensorType=="Temperature")gt=Math.Max(gt??double.MinValue,v);if(sensorType=="Power")gp=Math.Max(gp??double.MinValue,v);}}
        var children=type.GetProperty("SubHardware")?.GetValue(hw) as System.Collections.IEnumerable;if(children is not null)foreach(var child in children)Visit(child,ref ct,ref cp,ref gu,ref gt,ref gp,metrics);
    }
    public void Dispose(){try{closeMethod?.Invoke(computer,null);}catch{}}
}
internal readonly record struct HardwareSensorProviderSnapshot(double? CpuTemperature,double? CpuPower,double? GpuUsage,double? GpuTemperature,double? GpuPower);
