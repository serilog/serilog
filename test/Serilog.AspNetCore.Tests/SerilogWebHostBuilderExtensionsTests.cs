// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Xunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Serilog.Filters;
using Serilog.AspNetCore.Tests.Support;
using Serilog.Events;

// Newer frameworks provide IHostBuilder
#pragma warning disable CS0618

namespace Serilog.AspNetCore.Tests;

public class SerilogWebHostBuilderExtensionsTests : IClassFixture<SerilogWebApplicationFactory>
{
    readonly SerilogWebApplicationFactory _web;

    public SerilogWebHostBuilderExtensionsTests(SerilogWebApplicationFactory web)
    {
        _web = web;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisposeShouldBeHandled(bool dispose)
    {
        var logger = new DisposeTrackingLogger();
        using (var web = Setup(logger, dispose))
        {
            await web.CreateClient().GetAsync("/");
        }

        Assert.Equal(dispose, logger.IsDisposed);
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldEnrich()
    {
        var (sink, web) = Setup(options =>
        {
            options.EnrichDiagnosticContext += (diagnosticContext, _) =>
            {
                diagnosticContext.Set("SomeInteger", 42);
            };
        });

        await web.CreateClient().GetAsync("/resource");

        Assert.NotEmpty(sink.Writes);

        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));

        Assert.Equal(42, completionEvent.Properties["SomeInteger"].LiteralValue());
        Assert.Equal("string", completionEvent.Properties["SomeString"].LiteralValue());
        Assert.Equal("/resource", completionEvent.Properties["RequestPath"].LiteralValue());
        Assert.Equal(200, completionEvent.Properties["StatusCode"].LiteralValue());
        Assert.Equal("GET", completionEvent.Properties["RequestMethod"].LiteralValue());
        Assert.True(completionEvent.Properties.ContainsKey("Elapsed"));
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldEnrichWithCustomisedProperties()
    {
        var (sink, web) = Setup(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} responded {Status} in {ElapsedMilliseconds:0.0000} ms";
            options.GetMessageTemplateProperties = (ctx, _, elapsedMs, status) =>
                [
                    new LogEventProperty("RequestMethod", new ScalarValue(ctx.Request.Method)),
                    new LogEventProperty("Status", new ScalarValue(status)),
                    new LogEventProperty("ElapsedMilliseconds", new ScalarValue(elapsedMs))
                ];
        });

        await web.CreateClient().GetAsync("/resource");

        Assert.NotEmpty(sink.Writes);

        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));

        Assert.Equal("string", completionEvent.Properties["SomeString"].LiteralValue());
        Assert.Equal(200, completionEvent.Properties["Status"].LiteralValue());
        Assert.Equal("GET", completionEvent.Properties["RequestMethod"].LiteralValue());
        Assert.True(completionEvent.Properties.ContainsKey("ElapsedMilliseconds"));
        Assert.False(completionEvent.Properties.ContainsKey("Elapsed"));
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldEnrichWithCollectedExceptionIfNoUnhandledException()
    {
        var diagnosticContextException = new Exception("Exception set in diagnostic context");
        var (sink, web) = Setup(options =>
        {
            options.EnrichDiagnosticContext += (diagnosticContext, _) =>
            {
                diagnosticContext.SetException(diagnosticContextException);
            };
        });

        await web.CreateClient().GetAsync("/resource");

        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));

        Assert.Same(diagnosticContextException, completionEvent.Exception);
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldLogSelectedStatusCodeForUnhandledException()
    {
        var (sink, web) = Setup(
            options => options.StatusCodeSelector = ex => ((BadHttpRequestException)ex).StatusCode,
            actionCallback: _ => throw new BadHttpRequestException("Bad request"));

        await Assert.ThrowsAsync<BadHttpRequestException>(() => web.CreateClient().GetAsync("/resource"));

        var completionEvent = Assert.Single(sink.Writes, Matching.FromSource<RequestLoggingMiddleware>().Invoke);
        Assert.Equal(StatusCodes.Status400BadRequest, completionEvent.Properties["StatusCode"].LiteralValue());
    }

    [Theory]
    [InlineData(false, true, StatusCodes.Status499ClientClosedRequest)]
    [InlineData(true, true, StatusCodes.Status499ClientClosedRequest)]
    [InlineData(false, false, StatusCodes.Status500InternalServerError)]
    public async Task RequestLoggingMiddlewareShouldLogStatusCodeForRequestCancellation(
        bool useIOException, bool requestAborted, int expectedStatusCode)
    {
        Exception exception = useIOException ? new IOException() : new OperationCanceledException();
        var (sink, web) = Setup(actionCallback: context =>
        {
            context.RequestAborted = new CancellationToken(requestAborted);
            throw exception;
        });

        await Assert.ThrowsAsync(exception.GetType(), () => web.CreateClient().GetAsync("/resource"));

        var completionEvent = Assert.Single(sink.Writes, Matching.FromSource<RequestLoggingMiddleware>().Invoke);
        Assert.Equal(expectedStatusCode, completionEvent.Properties["StatusCode"].LiteralValue());
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldLogStartedResponseStatusCode()
    {
        var (sink, web) = Setup(
            options => options.StatusCodeSelector = _ => StatusCodes.Status500InternalServerError,
            actionCallback: context =>
            {
                context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature
                {
                    StatusCode = StatusCodes.Status202Accepted
                });
                throw new InvalidOperationException();
            });

        await Assert.ThrowsAsync<InvalidOperationException>(() => web.CreateClient().GetAsync("/resource"));

        var completionEvent = Assert.Single(sink.Writes, Matching.FromSource<RequestLoggingMiddleware>().Invoke);
        Assert.Equal(StatusCodes.Status202Accepted, completionEvent.Properties["StatusCode"].LiteralValue());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestLoggingMiddlewareShouldEnrichWithUnhandledExceptionEvenIfExceptionIsSetInDiagnosticContext(bool setExceptionInDiagnosticContext)
    {
        var diagnosticContextException = new Exception("Exception set in diagnostic context");
        var unhandledException = new Exception("Unhandled exception thrown in API action");
        var (sink, web) = Setup(options =>
        {
            options.EnrichDiagnosticContext += (diagnosticContext, _) =>
            {
                if (setExceptionInDiagnosticContext)
                    diagnosticContext.SetException(diagnosticContextException);
            };
        }, actionCallback: _ => throw unhandledException);

        Func<Task> act = () => web.CreateClient().GetAsync("/resource");

        var thrownException = await Assert.ThrowsAsync<Exception>(act);
        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));
        Assert.Same(unhandledException, completionEvent.Exception);
        Assert.Same(unhandledException, thrownException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestLoggingMiddlewareShouldNotEnrichWithExceptionWhenRequestIsAborted(bool useIOException)
    {
        Exception abortedException = useIOException
            ? new IOException("Request aborted")
            : new OperationCanceledException("Request aborted");
        var (sink, web) = Setup(actionCallback: context =>
        {
            context.RequestAborted = new CancellationToken(canceled: true);
            throw abortedException;
        });

        Func<Task> act = () => web.CreateClient().GetAsync("/resource");

        var thrownException = await Assert.ThrowsAnyAsync<Exception>(act);
        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));
        Assert.Null(completionEvent.Exception);
        Assert.Same(abortedException, thrownException);
        Assert.Equal(LogEventLevel.Error, completionEvent.Level);
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldEnrichWithCancellationExceptionWhenRequestIsNotAborted()
    {
        var cancellationException = new OperationCanceledException("Request canceled");
        var (sink, web) = Setup(actionCallback: _ => throw cancellationException);

        Func<Task> act = () => web.CreateClient().GetAsync("/resource");

        var thrownException = await Assert.ThrowsAsync<OperationCanceledException>(act);
        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));
        Assert.Same(cancellationException, completionEvent.Exception);
        Assert.Same(cancellationException, thrownException);
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldPreserveCollectedExceptionWhenRequestIsAborted()
    {
        var collectedException = new Exception("Exception set in diagnostic context");
        var escapingException = new OperationCanceledException("Request aborted");
        var (sink, web) = Setup(options =>
        {
            options.EnrichDiagnosticContext += (diagnosticContext, _) =>
            {
                diagnosticContext.SetException(collectedException);
            };
        }, actionCallback: context =>
        {
            context.RequestAborted = new CancellationToken(canceled: true);
            throw escapingException;
        });

        Func<Task> act = () => web.CreateClient().GetAsync("/resource");

        var thrownException = await Assert.ThrowsAsync<OperationCanceledException>(act);
        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));
        Assert.Same(collectedException, completionEvent.Exception);
        Assert.Same(escapingException, thrownException);
    }

    WebApplicationFactory<TestEntryPoint> Setup(
        ILogger logger,
        bool dispose,
        Action<RequestLoggingOptions>? configureOptions = null,
        Action<HttpContext>? actionCallback = null)
    {
        var web = _web.WithWebHostBuilder(
            builder => builder
                .ConfigureServices(sc => sc.Configure<RequestLoggingOptions>(options =>
                {
                    options.Logger = logger;
                    options.EnrichDiagnosticContext += (diagnosticContext, _) =>
                    {
                        diagnosticContext.Set("SomeString", "string");
                    };
                }))
                .Configure(app =>
                {
                    app.UseSerilogRequestLogging(configureOptions);
                    app.Run(ctx =>
                    {
                        actionCallback?.Invoke(ctx);
                        return Task.CompletedTask;
                    }); // 200 OK
                })
                .ConfigureServices(sc => sc.AddSerilog(logger, dispose)));

        return web;
    }

    [Fact]
    public async Task RequestLoggingMiddlewareShouldAddTraceAndSpanIds()
    {
        var (sink, web) = Setup();

        await web.CreateClient().GetAsync("/resource");

        var completionEvent = sink.Writes.First(logEvent => Matching.FromSource<RequestLoggingMiddleware>()(logEvent));

        Assert.NotNull(completionEvent.TraceId);
        Assert.NotNull(completionEvent.SpanId);
    }

    (SerilogSink, WebApplicationFactory<TestEntryPoint>) Setup(
        Action<RequestLoggingOptions>? configureOptions = null,
        Action<HttpContext>? actionCallback = null)
    {
        var sink = new SerilogSink();
        var logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(sink)
            .CreateLogger();

        var web = Setup(logger, true, configureOptions, actionCallback);

        return (sink, web);
    }

    sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }
}
