using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using Serilog.Sinks.Async.Tests.Support;
using Xunit;

namespace Serilog.Sinks.Async.Tests;

public class BackgroundWorkerSinkSpec
{
    readonly Logger _logger;
    readonly MemorySink _innerSink;

    public BackgroundWorkerSinkSpec()
    {
        _innerSink = new MemorySink();
        _logger = new LoggerConfiguration().WriteTo.Sink(_innerSink).CreateLogger();
    }

    [Fact]
    public void WhenCtorWithNullSink_ThenThrows()
    {
        Assert.Throws<ArgumentNullException>(() => new BackgroundWorkerSink(null!, 10000, false, null));
    }

    [Fact]
    public void WhenEmitSingle_ThenRelaysToInnerSink()
    {
        using var sink = CreateSinkWithDefaultOptions();
        var logEvent = CreateEvent();

        sink.Emit(logEvent);

        Loop.WaitUntil(() => _innerSink.Events.Count >= 1);

        Assert.Single(_innerSink.Events);
    }

    [Fact]
    public void WhenInnerEmitThrows_ThenContinuesRelaysToInnerSink()
    {
        using var sink = CreateSinkWithDefaultOptions();
        _innerSink.ThrowAfterCollecting = true;

        var events = new List<LogEvent>
        {
            CreateEvent(),
            CreateEvent(),
            CreateEvent()
        };
        events.ForEach(e => sink.Emit(e));

        Loop.WaitUntil(() => _innerSink.Events.Count >= 3);

        Assert.Equal(3, _innerSink.Events.Count);
    }

    [Fact]
    public void WhenEmitMultipleTimes_ThenRelaysToInnerSink()
    {
        using var sink = CreateSinkWithDefaultOptions();
        var events = new List<LogEvent>
        {
            CreateEvent(),
            CreateEvent(),
            CreateEvent()
        };
        events.ForEach(e => { sink.Emit(e); });

        Loop.WaitUntil(() => _innerSink.Events.Count >= 3);

        Assert.Equal(3, _innerSink.Events.Count);
    }

    [Fact]
    public void GivenDefaultConfig_WhenRequestsExceedCapacity_DoesNotBlock()
    {
        var batchTiming = Stopwatch.StartNew();
        using (var sink = new BackgroundWorkerSink(_logger, 1, false, null))
        {
            // Cause a delay when emitting to the inner sink, allowing us to easily fill the queue to capacity
            // while the first event is being propagated
            var acceptInterval = TimeSpan.FromMilliseconds(500);
            _innerSink.DelayEmit = acceptInterval;
            var tenSecondsWorth = 10_000 / acceptInterval.TotalMilliseconds + 1;
            for (int i = 0; i < tenSecondsWorth; i++)
            {
                var emissionTiming = Stopwatch.StartNew();
                sink.Emit(CreateEvent());
                emissionTiming.Stop();

                // Should not block the caller when the queue is full
                Assert.InRange(emissionTiming.ElapsedMilliseconds, 0, 200);
            }

            // Drops are counted synchronously by `Emit()`
            Assert.NotEqual(0, ((IAsyncLogEventSinkInspector)sink).DroppedMessagesCount);
        }

        // Sanity check the overall timing
        batchTiming.Stop();
        Assert.InRange(batchTiming.ElapsedMilliseconds, 0, 5000);
    }

    [Fact]
    public async Task GivenDefaultConfig_WhenRequestsExceedCapacity_ThenDropsEventsAndRecovers()
    {
        using var sink = new BackgroundWorkerSink(_logger, 1, false, null);
        var acceptInterval = TimeSpan.FromMilliseconds(200);
        _innerSink.DelayEmit = acceptInterval;

        for (int i = 0; i < 2; i++)
        {
            sink.Emit(CreateEvent());
            sink.Emit(CreateEvent());
            await Task.Delay(acceptInterval);
            sink.Emit(CreateEvent());
        }

        // Wait for the buffer to drain, so that the final event can't be dropped
        // ReSharper disable once RedundantCast
        Loop.WaitUntil(() => ((IAsyncLogEventSinkInspector)sink).Count == 0);
        // Now verify things are back to normal; emit an event...
        var finalEvent = CreateEvent();
        sink.Emit(finalEvent);
        // ... and wait for it to percolate through
        Loop.WaitUntil(() => _innerSink.Events.Any(x => ReferenceEquals(finalEvent, x)));

        // At least one of the six preceding events should not have made it through
        var propagatedExcludingFinal =
            from e in _innerSink.Events
            where !ReferenceEquals(finalEvent, e)
            select e;
        Assert.InRange(propagatedExcludingFinal.Count(), 2, 5);
        // Final event should have made it through
        Assert.Contains(_innerSink.Events, x => ReferenceEquals(finalEvent, x));
        Assert.NotEqual(0, ((IAsyncLogEventSinkInspector)sink).DroppedMessagesCount);
    }

    [Fact]
    public void GivenConfiguredToBlock_WhenQueueFilled_ThenBlocks()
    {
        using var sink = new BackgroundWorkerSink(_logger, 1, true, null);
        // Cause a delay when emitting to the inner sink, allowing us to fill the queue to capacity
        // after the first event is popped
        _innerSink.DelayEmit = TimeSpan.FromMilliseconds(300);

        var events = new List<LogEvent>
        {
            CreateEvent(),
            CreateEvent(),
            CreateEvent()
        };

        int i = 0;
        events.ForEach(e =>
        {
            var sw = Stopwatch.StartNew();
            sink.Emit(e);
            sw.Stop();

            // Emit should return immediately the first time, since the queue is not yet full. On
            // subsequent calls, the queue should be full, so we should be blocked
            if (i > 0)
            {
                Assert.True(sw.ElapsedMilliseconds > 200, "Should block the caller when the queue is full");
            }
        });

        Loop.WaitUntil(() => _innerSink.Events.Count >= 3);

        // No events should be dropped
        Assert.Equal(3, _innerSink.Events.Count);
        Assert.Equal(0, ((IAsyncLogEventSinkInspector)sink).DroppedMessagesCount);
    }

    [Fact]
    public void MonitorParameterAffordsSinkInspectorSuitableForHealthChecking()
    {
        using var holdup = new ManualResetEventSlim(false);
        var collector = new MemorySink { BlockEmit = holdup };
        var bufferSize = 2;
        var monitor = new DummyMonitor();
        const string droppedMessage = "Something that will definitely get dropped";
        using (var logger = new LoggerConfiguration()
                   .WriteTo.Async(w => w.Sink(collector), bufferSize: bufferSize, monitor: monitor)
                   .CreateLogger())
        {
            try
            {
                // Construction of BackgroundWorkerSink triggers StartMonitoring
                var inspector = monitor.Inspector!;
                Assert.Equal(bufferSize, inspector.BufferSize);
                Assert.Equal(0, inspector.Count);
                Assert.Equal(0, inspector.DroppedMessagesCount);
                logger.Information("Something to freeze the processing until the holdup is cleared");
                // Wait for the worker to take the event and block on the holdup; from here on, the buffer
                // can only fill
                Loop.WaitUntil(() => inspector.Count == 0);
                Assert.Equal(0, inspector.DroppedMessagesCount);
                logger.Information("Something that will sit in the queue");
                Assert.Equal(1, inspector.Count);
                logger.Information("Something that will also sit in the queue");
                Assert.Equal(2, inspector.Count);
                logger.Information("Something that will get dropped");
                logger.Information(droppedMessage);
                Assert.Equal(2, inspector.Count);
                Assert.Equal(2, inspector.DroppedMessagesCount);
                Assert.Equal(bufferSize, inspector.BufferSize);
                Assert.Empty(collector.Events);
            }
            finally
            {
                holdup.Set();
            }
        }

        // Dispose flushes the queue; only the events that were accepted should have made it through
        Assert.Equal(3, collector.Events.Count);
        Assert.DoesNotContain(collector.Events, x => x.MessageTemplate.Text == droppedMessage);

        // Dispose should trigger a StopMonitoring call
        Assert.Null(monitor.Inspector);
    }

    BackgroundWorkerSink CreateSinkWithDefaultOptions()
    {
        return new BackgroundWorkerSink(_logger, 10000, false, null);
    }

    static LogEvent CreateEvent()
    {
        return new LogEvent(DateTimeOffset.MaxValue, LogEventLevel.Error, null,
            new MessageTemplate("amessage", Enumerable.Empty<MessageTemplateToken>()),
            Enumerable.Empty<LogEventProperty>());
    }
}
