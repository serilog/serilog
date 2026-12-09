using System.Runtime.InteropServices;
using Xunit;

namespace Serilog.Sinks.EventLog.Tests.Support;

/// <summary>
/// Marks xUnit tests that run on a Windows only. The tests will be skipped on other platforms.
/// </summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            Skip = "Requires Windows.";
    }
}
