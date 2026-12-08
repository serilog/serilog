using Xunit;

namespace Serilog.Sinks.OpenTelemetry.Tests.Support;

/// <summary>
/// Marks unit tests with assertions dependent upon <see cref="Log.Logger"/>, <see cref="Serilog.Debugging.SelfLog"/>,
/// <see cref="System.Diagnostics.Activity"/> statics, and other shared static state.
/// </summary>
[CollectionDefinition(CollectionName, DisableParallelization = true)]
public static class SharedStaticStateTests
{
    public const string CollectionName = "Shared static state";
}
