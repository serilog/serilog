using Serilog.Events;
using Serilog.Core;
using System.Collections.Concurrent;

namespace Serilog.Sinks.Async.Tests.Support;

public class MemorySink : ILogEventSink
{
    public ConcurrentBag<LogEvent> Events { get; } = new ConcurrentBag<LogEvent>();
    public bool ThrowAfterCollecting { get; set; }
    public TimeSpan? DelayEmit { get; set; }
    public ManualResetEventSlim? BlockEmit { get; set; }

    public void Emit(LogEvent logEvent)
    {
        BlockEmit?.Wait();

        if (DelayEmit.HasValue)
            Task.Delay(DelayEmit.Value).Wait();

        Events.Add(logEvent);

        if (ThrowAfterCollecting)
            throw new Exception($"Exception requested through {nameof(ThrowAfterCollecting)}.");
    }
}
