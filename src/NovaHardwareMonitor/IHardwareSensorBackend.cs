using Dashboard.Core;
namespace NovaHardwareMonitor;

internal interface IHardwareSensorBackend : IDisposable
{
    string Id { get; }
    bool IsReady { get; }
    int HardwareCount { get; }
    int SensorCount { get; }
    bool TryInitialize();
    SensorSnapshot Read();
}
