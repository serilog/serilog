using BenchmarkDotNet.Running;
using Xunit;

namespace Serilog.Formatting.Compact.PerformanceTests;

public class Harness
{
    [Fact]
    public void FormattingBenchmarks()
    {
        BenchmarkRunner.Run<FormattingBenchmarks>();
    }
}
