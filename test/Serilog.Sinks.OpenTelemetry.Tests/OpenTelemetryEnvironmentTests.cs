using Serilog.Sinks.OpenTelemetry.Configuration;
using Xunit;

namespace Serilog.Sinks.OpenTelemetry.Tests;

public class OpenTelemetryEnvironmentTests
{
    [Fact]
    public void ConfigureFillsOptionsWithEnvironmentVariableValues()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string endpoint = "http://localhost";
        const OtlpProtocol protocol = OtlpProtocol.Grpc;
        const string headers = "header1=1,header2=2";
        const string resourceAttributes = "name1=1,name2=2";
        const string serviceName = "my-service";

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(endpoint, options.Endpoint);
        Assert.Equal(protocol, options.Protocol);
        Assert.Collection(options.Headers,
            e => Assert.Equal(("header1", "1"), (e.Key, e.Value)),
            e => Assert.Equal(("header2", "2"), (e.Key, e.Value)));
        Assert.Collection(options.ResourceAttributes,
            e => Assert.Equal(("name1", "1"), (e.Key, e.Value)),
            e => Assert.Equal(("name2", "2"), (e.Key, e.Value)),
            e => Assert.Equal(("service.name", serviceName), (e.Key, e.Value)));
        return;

        string? GetEnvVar(string name) => name switch
        {
            "OTEL_EXPORTER_OTLP_ENDPOINT" => endpoint,
            "OTEL_EXPORTER_OTLP_HEADERS" => headers,
            "OTEL_RESOURCE_ATTRIBUTES" => resourceAttributes,
            "OTEL_EXPORTER_OTLP_PROTOCOL" => "grpc",
            "OTEL_SERVICE_NAME" => serviceName,
            _ => null
        };
    }

    [Fact]
    public void ExplicitServiceNameOverridesResourceAttribute()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        var resourceAttributes = "service.name=other-service";
        var serviceName = "my-service";

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Collection(options.ResourceAttributes,
            e => Assert.Equal(("service.name", serviceName), (e.Key, e.Value)));
        return;

        string? GetEnvVar(string name) => name switch
        {
            "OTEL_RESOURCE_ATTRIBUTES" => resourceAttributes,
            "OTEL_SERVICE_NAME" => serviceName,
            _ => null
        };
    }

    [Fact]
    public void ConfigureAppendPathToEndpointIfProtocolIsHttpProtobufAndEndpointDoesntEndsWithProperValue()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string endpoint = "http://localhost";
        const OtlpProtocol protocol = OtlpProtocol.HttpProtobuf;

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(endpoint, options.Endpoint);
        Assert.Equal(protocol, options.Protocol);
        return;

        string? GetEnvVar(string name)
             => name switch
             {
                 "OTEL_EXPORTER_OTLP_ENDPOINT" => endpoint,
                 "OTEL_EXPORTER_OTLP_PROTOCOL" => "http/protobuf",
                 _ => null
             };
    }

    [Fact]
    public void ConfigureThrowsIfHeaderEnvIsInvalidFormat()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string headers = "header1";

        var exception = Assert.Throws<ArgumentException>(() => OpenTelemetryEnvironment.Configure(options, GetEnvVar));

        Assert.StartsWith("Invalid item format `header1` in OTEL_EXPORTER_OTLP_HEADERS environment variable.", exception.Message);

        string? GetEnvVar(string name)
             => name switch
             {
                 "OTEL_EXPORTER_OTLP_HEADERS" => headers,
                 _ => null
             };
    }

    [Fact]
    public void ConfigureThrowsIfResourceAttributesEnvIsInvalidFormat()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string resourceAttributes = "resource1";

        var exception = Assert.Throws<ArgumentException>(() => OpenTelemetryEnvironment.Configure(options, GetEnvVar));

        Assert.StartsWith("Invalid item format `resource1` in OTEL_RESOURCE_ATTRIBUTES environment variable.", exception.Message);

        string? GetEnvVar(string name)
             => name switch
             {
                 "OTEL_RESOURCE_ATTRIBUTES" => resourceAttributes,
                 _ => null
             };
    }

    [Fact]
    public void GzipCompressionIgnoredWhenProtocolIsGrpc()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Protocol = OtlpProtocol.Grpc
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.None, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "gzip",
                _ => null
            };
    }

    [Fact]
    public void GzipCompressionApplieddWhenProtocolIsHttpProtobuf()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Protocol = OtlpProtocol.HttpProtobuf
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.GZip, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "gzip",
                _ => null
            };
    }

    [Fact]
    public void GzipCompressionAppliedWhenProtocolVariableIsHttpProtobuf()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Protocol = OtlpProtocol.Grpc
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.GZip, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_PROTOCOL" => "http/protobuf",
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "gzip",
                _ => null
            };
    }

    [Fact]
    public void UnrecognizedCompressionSetsOptionToNone()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Compression = OtlpCompression.GZip
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.None, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "tardis",
                _ => null
            };
    }

    [Fact]
    public void UnconfiguredCompressionLeavesExistingValueUnchanged()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Compression = OtlpCompression.GZip
        };

        OpenTelemetryEnvironment.Configure(options, _ => null);

        Assert.Equal(OtlpCompression.GZip, options.Compression);
    }
}
