using Serilog.Debugging;
using Xunit;

namespace Serilog.Extensions.Logging.Tests.Support;

/// <summary>
/// Marks unit tests with assertions dependent upon <see cref="Log.Logger"/>, <see cref="SelfLog"/>,
/// and other shared static state.
/// </summary>
[CollectionDefinition(CollectionName, DisableParallelization = true)]
public static class SharedStaticStateTests
{
    public const string CollectionName = "Shared static state";
}
