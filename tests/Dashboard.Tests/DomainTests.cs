using Dashboard.Core;
using Xunit;
namespace Dashboard.Tests;
public class DomainTests
{
 [Fact] public void Memory_usage_is_percentage(){var m=new MemoryMetrics(4,8,4);Assert.Equal(50,m.Usage);}
 [Fact] public void Drive_usage_is_percentage(){var d=new DriveMetrics("C:",75,100,25,0,0,0);Assert.Equal(75,d.Usage);}
}
