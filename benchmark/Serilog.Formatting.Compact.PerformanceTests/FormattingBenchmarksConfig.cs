using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;

namespace Serilog.Formatting.Compact.PerformanceTests
{
    public class FormattingBenchmarksConfig : ManualConfig
    {
        public FormattingBenchmarksConfig()
        {
            AddJob(Job.Default.WithIterationCount(10));
        }
    }
}