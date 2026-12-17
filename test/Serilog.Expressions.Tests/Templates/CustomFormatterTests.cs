using System.Globalization;
using Serilog.Events;
using Serilog.Expressions.Tests.Support;
using Serilog.Formatting.Display;
using Serilog.Templates;
using Serilog.Templates.Themes;
using Xunit;

namespace Serilog.Expressions.Tests.Templates;

public class CustomFormatterTests
{
    sealed class CustomFormatProvider : IFormatProvider, ICustomFormatter
    {
        public object? GetFormat(Type? formatType) =>
            formatType == typeof(ICustomFormatter) ? this : null;

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) =>
            (format, arg) switch
            {
                ("ms" or null, TimeSpan ts) => $"{ts.TotalMilliseconds:0}ms",
                ("hex", int n) => $"0x{n:X}",
                ("yn", bool b) => b ? "yes" : "no",
                ("unix", DateTimeOffset dto) => dto.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                (_, CustomScalar cs) => $"<custom:{cs.Value}>",
                _ when arg is IFormattable f => f.ToString(format, CultureInfo.InvariantCulture),
                _ => arg?.ToString() ?? ""
            };
    }

    sealed class CustomScalar(string value)
    {
        public string Value { get; } = value;
        public override string ToString() => Value;
    }

    static string Render(ExpressionTemplate template, LogEvent evt)
    {
        using var output = new StringWriter();
        template.Format(evt, output);
        return output.ToString();
    }

    [Fact]
    public void MessageTokenUsesCustomFormatterForScalars()
    {
        var sink = new CollectingSink();
        using (var log = new LoggerConfiguration()
                   .Destructure.AsScalar<CustomScalar>()
                   .WriteTo.Sink(sink)
                   .CreateLogger())
        {
            log.Information(
                "Took {Duration} ({DurationMs:ms}), count {Count:hex}, ok {Ok:yn}, tag {Tag}, name {Name}, empty {Empty}",
                TimeSpan.FromMilliseconds(1500),
                TimeSpan.FromMilliseconds(250),
                255,
                true,
                new CustomScalar("abc"),
                "world",
                null);
        }

        var template = new ExpressionTemplate("{@m}", formatProvider: new CustomFormatProvider());

        Assert.Equal(
            "Took 1500ms (250ms), count 0xFF, ok yes, tag <custom:abc>, name world, empty null",
            Render(template, sink.SingleEvent));
    }

    [Fact]
    public void FormattedExpressionUsesCustomFormatterAndPreservesUnquotedStrings()
    {
        var evt = Some.InformationEvent(
            "Event {Duration} {Count} {Name}",
            TimeSpan.FromMilliseconds(1500),
            255,
            "world");

        var provider = new CustomFormatProvider();

        Assert.Equal("1500ms", Render(new ExpressionTemplate("{Duration}", formatProvider: provider), evt));
        Assert.Equal("1500ms", Render(new ExpressionTemplate("{Duration:ms}", formatProvider: provider), evt));
        Assert.Equal("0xFF", Render(new ExpressionTemplate("{Count:hex}", formatProvider: provider), evt));
        Assert.Equal("world", Render(new ExpressionTemplate("{Name}", formatProvider: provider), evt));
    }

    [Fact]
    public void TimestampTokenUsesCustomFormatter()
    {
        var timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var evt = Some.InformationEvent(timestamp, "Hello");

        var template = new ExpressionTemplate("{@t:unix}", formatProvider: new CustomFormatProvider());

        Assert.Equal(
            timestamp.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            Render(template, evt));
    }

    [Fact]
    public void ToStringFunctionUsesCustomFormatter()
    {
        var evt = Some.InformationEvent("Took {Duration}", TimeSpan.FromMilliseconds(1500));

        var template = new ExpressionTemplate("{ToString(Duration, 'ms')}", formatProvider: new CustomFormatProvider());

        Assert.Equal("1500ms", Render(template, evt));
    }

    [Fact]
    public void CustomFormatterOutputMatchesMessageTemplateTextFormatter()
    {
        var timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var evt = Some.InformationEvent(
            timestamp,
            "Processed {Count:hex} items in {Duration:ms}",
            255,
            TimeSpan.FromMilliseconds(1500));

        var provider = new CustomFormatProvider();
        var mttf = new MessageTemplateTextFormatter("{Timestamp:unix} {Message} ({Duration})", provider);
        var expr = new ExpressionTemplate("{@t:unix} {@m} ({Duration})", formatProvider: provider);

        using var mttfOutput = new StringWriter();
        mttf.Format(evt, mttfOutput);

        Assert.Equal(mttfOutput.ToString(), Render(expr, evt));
    }

    [Fact]
    public void MessageTokenPreservesScalarThemeStylesWithCustomFormatter()
    {
        var evt = Some.InformationEvent(
            "{Count:hex} {Ok:yn} {Duration:ms}",
            255,
            true,
            TimeSpan.FromMilliseconds(1500));

        var theme = new TemplateTheme(new Dictionary<TemplateThemeStyle, string>
        {
            [TemplateThemeStyle.Number] = "[NUM]",
            [TemplateThemeStyle.Boolean] = "[BOOL]",
            [TemplateThemeStyle.Scalar] = "[SCALAR]",
        });

        var template = new ExpressionTemplate(
            "{@m}",
            formatProvider: new CustomFormatProvider(),
            theme: theme,
            applyThemeWhenOutputIsRedirected: true);

        var rendered = Render(template, evt);

        Assert.Contains("[NUM]0xFF", rendered);
        Assert.Contains("[BOOL]yes", rendered);
        Assert.Contains("[SCALAR]1500ms", rendered);
    }
}
