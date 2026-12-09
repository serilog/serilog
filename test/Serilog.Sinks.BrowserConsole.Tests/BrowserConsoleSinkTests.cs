using Microsoft.JSInterop;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using Serilog.Sinks.BrowserConsole.Output;
using Xunit;

namespace Serilog.Sinks.BrowserConsole.Tests;

public class BrowserConsoleSinkTests
{
    [Fact]
    public async Task FailedInteropCallsAreReportedToTheFailureListener()
    {
        var failure = new InvalidOperationException("Interop failed.");
        var listener = new CollectingFailureListener();
        var sink = new BrowserConsoleSink(new FailingJSRuntime(failure), new OutputTemplateRenderer("{Message}", null));
        sink.SetFailureListener(listener);

        var logEvent = new LogEvent(
            DateTimeOffset.Now,
            LogEventLevel.Information,
            null,
            new MessageTemplateParser().Parse("Hello"),
            []);

        sink.Emit(logEvent);

        var (sender, kind, events, exception) = await listener.Failure.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Same(sink, sender);
        Assert.Equal(LoggingFailureKind.Permanent, kind);
        Assert.Same(logEvent, Assert.Single(events!));
        Assert.Same(failure, Assert.IsType<AggregateException>(exception).InnerException);
    }

    class FailingJSRuntime(Exception failure) : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            ValueTask.FromException<TValue>(failure);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromException<TValue>(failure);
    }

    class CollectingFailureListener : ILoggingFailureListener
    {
        public TaskCompletionSource<(object, LoggingFailureKind, IReadOnlyCollection<LogEvent>?, Exception?)> Failure { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception) =>
            Failure.TrySetResult((sender, kind, events, exception));
    }
}
