using System.Runtime.InteropServices;
using Xunit;

namespace Serilog.Sinks.EventLog.Tests.Support;

/// <summary>
/// These tests run on Windows only, and are disabled in GitHub actions because event log manipulation is not
/// permitted there.
/// </summary>
public sealed class EventLogFactAttribute : FactAttribute
{
    public EventLogFactAttribute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            Skip = "Requires Windows.";

        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")))
            Skip = "Cannot run in GitHub Actions.";
    }
}
