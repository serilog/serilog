using Serilog.Core.Sinks.Batching;

namespace Serilog.Core.Tests;

public class BatchingSinkTests
{
    static readonly TimeSpan TinyWait = TimeSpan.FromMilliseconds(500);
    static readonly TimeSpan MicroWait = TimeSpan.FromMilliseconds(1);

    [Fact]
    public void WhenAnEventIsEnqueuedItIsWrittenToABatchOnDispose()
    {
        var bs = new InMemoryBatchedSink(TimeSpan.Zero);
        var pbs = new BatchingSink(bs, new() { BatchSizeLimit = 2, BufferingTimeLimit = TinyWait, EagerlyEmitFirstEvent = true });
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        pbs.Dispose();
        var batch = Assert.Single(bs.Batches);
        var actual = Assert.Single(batch);
        Assert.Same(evt, actual);
        Assert.True(bs.IsDisposed);
        Assert.False(bs.WasCalledAfterDisposal);
    }

#if FEATURE_ASYNCDISPOSABLE
        [Fact]
        public async Task WhenAnEventIsEnqueuedItIsWrittenToABatchOnDisposeAsync()
        {
            var bs = new InMemoryBatchedSink(TimeSpan.Zero);
            var pbs = new BatchingSink(
                bs, new()
                {
                    BatchSizeLimit = 2, BufferingTimeLimit = TinyWait, EagerlyEmitFirstEvent = true
                });
            var evt = Some.InformationEvent();
            pbs.Emit(evt);
            await pbs.DisposeAsync();
            var batch = Assert.Single(bs.Batches);
            var actual = Assert.Single(batch);
            Assert.Same(evt, actual);
            Assert.True(bs.IsDisposed);
            Assert.True(bs.IsDisposedAsync);
            Assert.False(bs.WasCalledAfterDisposal);
        }
#endif

    [Fact]
    public void WhenAnEventIsEnqueuedItIsWrittenToABatchOnTimer()
    {
        var bs = new InMemoryBatchedSink(TimeSpan.Zero);
        var pbs = new BatchingSink(
            bs,
            new()
            {
                BatchSizeLimit = 2, BufferingTimeLimit = TinyWait, EagerlyEmitFirstEvent = true
            });
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        Thread.Sleep(TinyWait + TinyWait);
        bs.Stop();
        pbs.Dispose();
        Assert.Single(bs.Batches);
        Assert.True(bs.IsDisposed);
        Assert.False(bs.WasCalledAfterDisposal);
    }

    [Fact]
    public void WhenAnEventIsEnqueuedItIsWrittenToABatchOnDisposeWhileRunning()
    {
        var bs = new InMemoryBatchedSink(TinyWait + TinyWait);
        var pbs = new BatchingSink(bs, new() { BatchSizeLimit = 2, BufferingTimeLimit = MicroWait, EagerlyEmitFirstEvent = true });
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        Thread.Sleep(TinyWait);
        pbs.Dispose();
        Assert.Single(bs.Batches);
        Assert.True(bs.IsDisposed);
        Assert.False(bs.WasCalledAfterDisposal);
    }

    [Fact]
    public void ExecutionContextDoesNotFlowToBatchedSink()
    {
        var local = new AsyncLocal<int>
        {
            Value = 5
        };

        var observed = 17;
        var bs = new CallbackBatchedSink(_ =>
        {
            observed = local.Value;
            return Task.CompletedTask;
        });

        var pbs = new BatchingSink(bs, new());
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        pbs.Dispose();

        Assert.Equal(default, observed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EagerlyEmitFirstEventCausesQuickInitialBatch(bool eagerlyEmit)
    {
        long emitted = 0;
        var bs = new CallbackBatchedSink(_ =>
        {
            // ReSharper disable once AccessToModifiedClosure
            Interlocked.Increment(ref emitted);
            return Task.CompletedTask;
        });

        var options = new BatchingOptions
        {
            BufferingTimeLimit = TimeSpan.FromSeconds(3),
            EagerlyEmitFirstEvent = eagerlyEmit,
            BatchSizeLimit = 10,
            QueueLimit = 1000
        };

        var pbs = new BatchingSink(bs, options);

        var evt = Some.InformationEvent();
        pbs.Emit(evt);

        await Task.Delay(1900);
        Assert.Equal(eagerlyEmit, Interlocked.Read(ref emitted) == 1);

#if FEATURE_ASYNCDISPOSABLE
        await pbs.DisposeAsync();
#else
        pbs.Dispose();
#endif

        Assert.Equal(1, Interlocked.Read(ref emitted));
    }

    sealed class DrainShutdownListener(Action<IReadOnlyCollection<LogEvent>?> onFailed) : ILoggingFailureListener
    {
        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
        {
            onFailed(events);
        }
    }

    static async Task<(BatchingSink Sink, TaskCompletionSource<bool> ReleaseFirstBatch, List<LogEvent> Emitted, LogEvent FirstEvent)> StartPausedSinkAsync()
    {
        var firstBatchEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstBatch = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var emitted = new List<LogEvent>();
        var emittedLock = new object();

        var bs = new CallbackBatchedSink(async batch =>
        {
            bool enterFirst;
            lock (emittedLock)
            {
                enterFirst = emitted.Count == 0;
                emitted.AddRange(batch);
            }

            if (enterFirst)
            {
                firstBatchEntered.TrySetResult(true);
                await releaseFirstBatch.Task;
            }
        });

        var sink = new BatchingSink(bs, new()
        {
            BatchSizeLimit = 10,
            BufferingTimeLimit = MicroWait,
            EagerlyEmitFirstEvent = true
        });

        var firstEvent = Some.InformationEvent();
        sink.Emit(firstEvent);
        using var timeoutCts = new CancellationTokenSource();
        var completed = await Task.WhenAny(firstBatchEntered.Task, Task.Delay(TimeSpan.FromSeconds(5), timeoutCts.Token));
        timeoutCts.Cancel();
        if (completed != firstBatchEntered.Task)
        {
            releaseFirstBatch.TrySetResult(true);
            sink.Dispose();
            Assert.Fail("Timed out waiting for the first batch to be emitted.");
        }

        return (sink, releaseFirstBatch, emitted, firstEvent);
    }

    [Fact]
    public async Task DrainOnFailureDoesNotDropEventWhenShutdownIsSignalled()
    {
        var (sink, releaseFirstBatch, emitted, firstEvent) = await StartPausedSinkAsync();

        var reported = new List<LogEvent>();
        var reportedLock = new object();
        sink.SetFailureListener(new DrainShutdownListener(events =>
        {
            if (events == null) return;
            lock (reportedLock)
            {
                reported.AddRange(events);
            }
            if (events.Count == 1024)
            {
                sink.SignalShutdown();
            }
        }));

        const int queuedCount = 1025;
        var queuedEvents = Enumerable.Range(0, queuedCount).Select(_ => Some.InformationEvent()).ToArray();
        foreach (var evt in queuedEvents)
        {
            sink.Emit(evt);
        }

        sink.DrainOnFailure(LoggingFailureKind.Permanent, "dropping all queued events", null);

        releaseFirstBatch.SetResult(true);
        sink.Dispose();

        Assert.Equal(1024, reported.Count);
        Assert.Equal(2, emitted.Count);
        Assert.Same(firstEvent, emitted[0]);
        Assert.Same(queuedEvents[queuedCount - 1], emitted[1]);

        var allAccounted = new HashSet<LogEvent>(emitted.Concat(reported));
        Assert.Equal(queuedCount + 1, allAccounted.Count);
    }

    [Fact]
    public async Task DrainOnFailureWithIgnoreShutdownSignalDrainsRemainingEvents()
    {
        var (sink, releaseFirstBatch, emitted, firstEvent) = await StartPausedSinkAsync();

        var reported = new List<LogEvent>();
        var reportedLock = new object();
        sink.SetFailureListener(new DrainShutdownListener(events =>
        {
            if (events == null) return;
            lock (reportedLock)
            {
                reported.AddRange(events);
            }
        }));

        var queued1 = Some.InformationEvent();
        var queued2 = Some.InformationEvent();
        sink.Emit(queued1);
        sink.Emit(queued2);

        sink.SignalShutdown();
        sink.DrainOnFailure(LoggingFailureKind.Final, "draining during shutdown", null, ignoreShutdownSignal: true);

        releaseFirstBatch.SetResult(true);
        sink.Dispose();

        Assert.Equal(new[] { queued1, queued2 }, reported);
        Assert.Same(firstEvent, Assert.Single(emitted));
    }
}
