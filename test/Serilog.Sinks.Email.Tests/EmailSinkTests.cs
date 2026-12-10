using Serilog.Debugging;
using Serilog.Events;
using Serilog.Formatting.Display;
using Serilog.Parsing;
using Serilog.Configuration;
using Serilog.Sinks.Email.Tests.Support;
using Xunit;

namespace Serilog.Sinks.Email.Tests;

[Collection(SharedStaticStateTests.CollectionName)]
public class EmailSinkTests
{
    [Fact(Skip = "Requires a localhost mail server")]
    public void Works()
    {
        var selfLogMessages = new List<string>();
        SelfLog.Enable(selfLogMessages.Add);

        using (var emailLogger = new LoggerConfiguration()
                   .WriteTo.Email(
                       from: "from@localhost.local",
                       to: "to@localhost.local",
                       host: "localhost",
                       body: "[{Level}] {Message}{NewLine}{Exception}",
                       subject: "subject")
                   .CreateLogger())
        {
            emailLogger.Information("test {test}", "test");
        }

        Assert.Equal(Enumerable.Empty<string>(), selfLogMessages);
    }

    [Fact(Skip = "Requires a smtp mail server")]
    public void WorksMultipleEventsInOneMail()
    {
        var selfLogMessages = new List<string>();
        SelfLog.Enable(selfLogMessages.Add);

        using (var emailLogger = new LoggerConfiguration()
                   .WriteTo.Email(
                       from: "from@smtpserver.local",
                       to: "to@smtpserver.local",
                       host: "smtpserver.local",
                       body: "[{Level}] {Message}{NewLine}{Exception}",
                       subject: "test subject")
                   .CreateLogger())
        {
            emailLogger.Information("first test {test}", "test1");
            emailLogger.Error("second {test}", "test2");
            emailLogger.Fatal("third {test}", "test3");
        }

        Assert.Equal(Enumerable.Empty<string>(), selfLogMessages);
    }

    [Fact]
    public void EmailTransportIsDisposedWhenEmailSinkIsDisposed()
    {
        var transport = new TestEmailTransport();
        var emailSink = CreateDefaultEmailSink(new EmailSinkOptions(), transport);

        emailSink.Dispose();

        Assert.True(transport.IsDisposed);
    }

    [Fact]
    [UseCulture("en-us")]
    public async Task SendEmailIsCorrectlyCalledWhenEventAreLogged()
    {
        var emailConnectionInfo = new EmailSinkOptions
        {
            To = ["to@localhost.local"],
            From = "from@localhost.local",
            Body = new MessageTemplateTextFormatter("[{Level}] {Message}{NewLine}{Exception}"),
            Subject = new MessageTemplateTextFormatter("[{Level}] A message")
        };

        var transport = new TestEmailTransport();

        var emailSink = CreateDefaultEmailSink(emailConnectionInfo, transport);

        // ReSharper disable once NotResolvedInText
        var exception = new ArgumentOutOfRangeException("parameter1", "Message of the exception");

        await emailSink.EmitBatchAsync(new[]
        {
            new LogEvent(
                DateTimeOffset.Now,
                LogEventLevel.Error,
                exception,
                new MessageTemplate("Subject",
                    new MessageTemplateToken[]
                    {
                        new PropertyToken("Message", "A multiline" + Environment.NewLine + "Message")
                    })
                , Enumerable.Empty<LogEventProperty>())
        });
        emailSink.Dispose();

        var actual = transport.Sent.Single();

        Assert.Equal("[Error] A multiline" + Environment.NewLine
                                           + "Message" + Environment.NewLine
                                           + "System.ArgumentOutOfRangeException: " + exception.Message
                                           + Environment.NewLine + "", actual.Body);
        Assert.Equal("[Error] A message", actual.Subject);
        Assert.Equal("from@localhost.local", actual.From);
        Assert.Equal(new[] { "to@localhost.local" }, actual.To);
        Assert.False(actual.IsBodyHtml);
    }

    [Fact]
    public void MultilineMessageCreatesSubjectWithTheFirstLineOnly()
    {
        var subjectLineFormatter = new MessageTemplateTextFormatter("{Message}", null);

        var logEvents = new[]
        {
            new LogEvent(DateTimeOffset.Now, LogEventLevel.Error, new Exception("An exception occured"),
                new MessageTemplate(@"Subject",
                    new MessageTemplateToken[]{new PropertyToken("Message", "A multiline" + Environment.NewLine + "Message")})
                , Enumerable.Empty<LogEventProperty>())
        };
        var mailSubject = EmailSink.ComputeMailSubject(subjectLineFormatter, logEvents);

        Assert.Equal("A multiline", mailSubject);
    }

    [Fact(Skip = "Flaky, needs investigation but can't block CI in the meantime.")]
    public void WorksWithIBatchTextFormatter()
    {
        var emailConnectionInfo = new EmailSinkOptions
        {
            To = ["to@example.com"],
            From = "from@localhost.local",
            IsBodyHtml = true,
            Body = new HtmlTableFormatter()
        };

        var emailTransport = new TestEmailTransport();
        var sink = new EmailSink(emailConnectionInfo, emailTransport);

        using (var emailLogger = new LoggerConfiguration()
                   .WriteTo.Sink(sink, new BatchingOptions { EagerlyEmitFirstEvent = false, BufferingTimeLimit = TimeSpan.FromSeconds(10) })
                   .CreateLogger())
        {
            emailLogger.Information("Information");
            emailLogger.Warning("Warning");
            emailLogger.Error("<Error>");
        }

        // FLAKY: sequence contains more than one element.
        var single = emailTransport.Sent.Single();
        Assert.True(single.IsBodyHtml);
        Assert.Equal("<table><tr>Information</tr><tr>Warning</tr><tr>&lt;Error&gt;</tr></table>", single.Body);
    }

    static EmailSink CreateDefaultEmailSink(EmailSinkOptions options, IEmailTransport transport)
    {
        var emailSink = new EmailSink(
            options,
            transport);
        return emailSink;
    }
}
