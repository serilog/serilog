using Microsoft.Extensions.Configuration;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Settings.Configuration.Assemblies;
using Serilog.Settings.Configuration.Tests.Support;
using System.Reflection;
using static Serilog.Settings.Configuration.Tests.Support.ConfigurationReaderTestHelpers;

namespace Serilog.Settings.Configuration.Tests;

public class ConfigurationReaderTests
{
    readonly ConfigurationReader _configurationReader = new(
        JsonStringConfigSource.LoadSection("{ \"Serilog\": {  } }", "Serilog"),
        AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies),
        new ConfigurationReaderOptions());

    [Fact]
    public void WriteToSupportSimplifiedSyntax()
    {
        // language=json
        var json = """
        {
            "WriteTo": [ "LiterateConsole", "DiagnosticTrace" ]
        }
        """;

        var result = _configurationReader.GetMethodCalls(JsonStringConfigSource.LoadSection(json, "WriteTo"));
        Assert.Equal(2, result.Count);
        Assert.True(result.Contains("LiterateConsole"));
        Assert.True(result.Contains("DiagnosticTrace"));

        Assert.Single(result["LiterateConsole"]);
        Assert.Single(result["DiagnosticTrace"]);
    }

    [Fact]
    public void WriteToSupportExpandedSyntaxWithoutArgs()
    {
        // language=json
        var json = """
        {
            "WriteTo": [ {
                "Name": "LiterateConsole"
            }]
        }
        """;

        var result = _configurationReader.GetMethodCalls(JsonStringConfigSource.LoadSection(json, "WriteTo"));
        Assert.Equal(1, result.Count);
        Assert.True(result.Contains("LiterateConsole"));

        Assert.Single(result["LiterateConsole"]);
    }

    [Fact]
    public void WriteToSupportExpandedSyntaxWithArgs()
    {
        // language=json
        var json = """
        {
            "WriteTo": [ {
                "Name": "LiterateConsole",
                "Args": {
                    "outputTemplate": "{Message}"
                }
            }]
        }
        """;

        var result = _configurationReader.GetMethodCalls(JsonStringConfigSource.LoadSection(json, "WriteTo"));

        Assert.Single(result);
        Assert.True(result.Contains("LiterateConsole"));

        Assert.Single(result["LiterateConsole"]);

        var args = result["LiterateConsole"].Single().ToArray();

        Assert.Single(args);
        Assert.Equal("outputTemplate", args[0].Key);
        Assert.Equal("{Message}", args[0].Value.ConvertTo(typeof(string), new ResolutionContext()));
    }

    [Fact]
    public void WriteToSupportMultipleSinksOfTheSameKind()
    {
        // language=json
        var json = """
        {
            "WriteTo": [
              {
                "Name": "LiterateConsole",
                "Args": {
                    "outputTemplate": "{Message}"
                  }
              },
              "DiagnosticTrace"
            ],
            "WriteTo:File1": {
                "Name": "File",
                "Args": {
                    "outputTemplate": "{Message}"
                }
            },
            "WriteTo:File2": {
                "Name": "File",
                "Args": {
                    "outputTemplate": "{Message}"
                }
            }
        }
        """;

        var result = _configurationReader.GetMethodCalls(JsonStringConfigSource.LoadSection(json, "WriteTo"));

        Assert.Equal(3, result.Count);
        Assert.True(result.Contains("LiterateConsole"));
        Assert.True(result.Contains("DiagnosticTrace"));
        Assert.True(result.Contains("File"));

        Assert.Single(result["LiterateConsole"]);
        Assert.Single(result["DiagnosticTrace"]);
        Assert.Equal(2, result["File"].Count());
    }

    [Fact]
    public void Enrich_SupportSimplifiedSyntax()
    {
        // language=json
        var json = """
        {
            "Enrich": [ "FromLogContext", "WithMachineName", "WithThreadId" ]
        }
        """;

        var result = _configurationReader.GetMethodCalls(JsonStringConfigSource.LoadSection(json, "Enrich"));
        Assert.Equal(3, result.Count);
        Assert.True(result.Contains("FromLogContext"));
        Assert.True(result.Contains("WithMachineName"));
        Assert.True(result.Contains("WithThreadId"));

        Assert.Single(result["FromLogContext"]);
        Assert.Single(result["WithMachineName"]);
        Assert.Single(result["WithThreadId"]);
    }

    [Fact]
    public void CallableMethodsAreSelected()
    {
        var options = typeof(DummyLoggerConfigurationExtensions).GetTypeInfo().DeclaredMethods.ToList();
        Assert.Equal(2, options.Count(mi => mi.Name == "DummyRollingFile"));
        var suppliedArgumentNames = new[] { "pathFormat" };

        var selected = ConfigurationReader.SelectConfigurationMethod(options, "DummyRollingFile", suppliedArgumentNames);
        Assert.Equal(typeof(string), selected?.GetParameters()[1].ParameterType);
    }

    [Fact]
    public void MethodsAreSelectedBasedOnCountOfMatchedArguments()
    {
        var options = typeof(DummyLoggerConfigurationExtensions).GetTypeInfo().DeclaredMethods.ToList();
        Assert.Equal(2, options.Count(mi => mi.Name == "DummyRollingFile"));

        var suppliedArgumentNames = new[] { "pathFormat", "formatter" };

        var selected = ConfigurationReader.SelectConfigurationMethod(options, "DummyRollingFile", suppliedArgumentNames);
        Assert.Equal(typeof(ITextFormatter), selected?.GetParameters()[1].ParameterType);
    }

    [Fact]
    public void MethodsAreSelectedBasedOnCountOfMatchedArgumentsAndThenStringType()
    {
        var options = typeof(DummyLoggerConfigurationWithMultipleMethodsExtensions).GetTypeInfo().DeclaredMethods.ToList();
        Assert.Equal(3, options.Count(mi => mi.Name == "DummyRollingFile"));

        var suppliedArgumentNames = new[] { "pathFormat", "formatter" };

        var selected = ConfigurationReader.SelectConfigurationMethod(options, "DummyRollingFile", suppliedArgumentNames);
        Assert.Equal(typeof(string), selected?.GetParameters()[2].ParameterType);
    }

    public static IEnumerable<object[]> FlatMinimumLevel =>
    [
        [GetConfigRoot(appsettingsJsonLevel: minimumLevelFlatTemplate.Format(LogEventLevel.Error)), LogEventLevel.Error],
        [GetConfigRoot(appsettingsDevelopmentJsonLevel: minimumLevelFlatTemplate.Format(LogEventLevel.Error)), LogEventLevel.Error],
        [GetConfigRoot(envVariables: new Dictionary<string, string?> {{minimumLevelFlatKey, LogEventLevel.Error.ToString()}}), LogEventLevel.Error],
        [GetConfigRoot(
                appsettingsJsonLevel: minimumLevelFlatTemplate.Format(LogEventLevel.Debug),
                envVariables: new Dictionary<string, string?> {{minimumLevelFlatKey, LogEventLevel.Error.ToString()}}),
            LogEventLevel.Error
        ]
    ];

    [Theory]
    [MemberData(nameof(FlatMinimumLevel))]
    public void FlatMinimumLevelCorrectOneIsEnabledOnLogger(IConfigurationRoot root, LogEventLevel expectedMinimumLevel)
    {
        var reader = new ConfigurationReader(root.GetSection("Serilog"), AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies), new ConfigurationReaderOptions(), root);
        var loggerConfig = new LoggerConfiguration();

        reader.Configure(loggerConfig);

        AssertLogEventLevels(loggerConfig, expectedMinimumLevel);
    }

    public static IEnumerable<object[]> ObjectMinimumLevel =>
    [
        [GetConfigRoot(appsettingsJsonLevel: minimumLevelObjectTemplate.Format(LogEventLevel.Error)), LogEventLevel.Error],
        [GetConfigRoot(appsettingsJsonLevel: minimumLevelObjectTemplate.Format(nameof(LogEventLevel.Error).ToUpperInvariant())), LogEventLevel.Error],
        [GetConfigRoot(appsettingsDevelopmentJsonLevel: minimumLevelObjectTemplate.Format(LogEventLevel.Error)), LogEventLevel.Error],
        [GetConfigRoot(envVariables: new Dictionary<string, string?>{{minimumLevelObjectKey, nameof(LogEventLevel.Error) } }), LogEventLevel.Error],
        [GetConfigRoot(
            appsettingsJsonLevel: minimumLevelObjectTemplate.Format(LogEventLevel.Error),
            appsettingsDevelopmentJsonLevel: minimumLevelObjectTemplate.Format(LogEventLevel.Debug)),
            LogEventLevel.Debug ]
    ];

    [Theory]
    [MemberData(nameof(ObjectMinimumLevel))]
    public void ObjectMinimumLevelCorrectOneIsEnabledOnLogger(IConfigurationRoot root, LogEventLevel expectedMinimumLevel)
    {
        var reader = new ConfigurationReader(root.GetSection("Serilog"), AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies), new ConfigurationReaderOptions(), root);
        var loggerConfig = new LoggerConfiguration();

        reader.Configure(loggerConfig);

        AssertLogEventLevels(loggerConfig, expectedMinimumLevel);
    }

    // currently only works in the .NET 4.6.1 and .NET Standard builds of Serilog.Settings.Configuration
    public static IEnumerable<object[]> MixedMinimumLevel =>
    [
        [
            GetConfigRoot(
                appsettingsJsonLevel: minimumLevelObjectTemplate.Format(LogEventLevel.Error),
                appsettingsDevelopmentJsonLevel: minimumLevelFlatTemplate.Format(LogEventLevel.Debug)),
            LogEventLevel.Debug
        ],
        [
            GetConfigRoot(
                appsettingsJsonLevel: minimumLevelFlatTemplate.Format(LogEventLevel.Error),
                appsettingsDevelopmentJsonLevel: minimumLevelObjectTemplate.Format(LogEventLevel.Debug)),
            LogEventLevel.Debug
        ],
        // precedence should be flat > object if from the same source
        [
            GetConfigRoot(
                envVariables: new Dictionary<string, string?>()
                {
                    {minimumLevelObjectKey, LogEventLevel.Error.ToString()},
                    {minimumLevelFlatKey, LogEventLevel.Debug.ToString()}
                }),
            LogEventLevel.Debug
        ]
    ];

    [Theory]
    [MemberData(nameof(MixedMinimumLevel))]
    public void MixedMinimumLevelCorrectOneIsEnabledOnLogger(IConfigurationRoot root, LogEventLevel expectedMinimumLevel)
    {
        var reader = new ConfigurationReader(root.GetSection("Serilog"), AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies), new ConfigurationReaderOptions(), root);
        var loggerConfig = new LoggerConfiguration();

        reader.Configure(loggerConfig);

        AssertLogEventLevels(loggerConfig, expectedMinimumLevel);
    }

    [Fact]
    public void NoConfigurationRootUsedStillValid()
    {
        // language=json
        var json = """
        {
            "Nest": {
                "Serilog": {
                    "MinimumLevel": "Error"
                }
            }
        }
        """;

        var section = JsonStringConfigSource.LoadSection(json, "Nest");
        var reader = new ConfigurationReader(section.GetSection("Serilog"), AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies), new ConfigurationReaderOptions(), section);
        var loggerConfig = new LoggerConfiguration();

        reader.Configure(loggerConfig);

        AssertLogEventLevels(loggerConfig, LogEventLevel.Error);
    }

    [Theory]
    // Standard LogEventLevel enum values
    [InlineData("Verbose", LogEventLevel.Verbose)]
    [InlineData("Debug", LogEventLevel.Debug)]
    [InlineData("Information", LogEventLevel.Information)]
    [InlineData("Warning", LogEventLevel.Warning)]
    [InlineData("Error", LogEventLevel.Error)]
    [InlineData("Fatal", LogEventLevel.Fatal)]
    // Case insensitivity
    [InlineData("verbose", LogEventLevel.Verbose)]
    [InlineData("INFORMATION", LogEventLevel.Information)]
    [InlineData("warning", LogEventLevel.Warning)]
    // LevelAlias values
    [InlineData("Off", LevelAlias.Off)]
    [InlineData("off", LevelAlias.Off)]
    [InlineData("OFF", LevelAlias.Off)]
    [InlineData("Minimum", LevelAlias.Minimum)]
    [InlineData("minimum", LevelAlias.Minimum)]
    [InlineData("Maximum", LevelAlias.Maximum)]
    [InlineData("maximum", LevelAlias.Maximum)]
    public void ParseLogEventLevelHandlesAllLevelValues(string value, LogEventLevel expected)
    {
        var result = ConfigurationReader.ParseLogEventLevel(value);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("InvalidLevel")]
    [InlineData("")]
    [InlineData("None")]
    public void ParseLogEventLevelThrowsForInvalidValues(string value)
    {
        Assert.Throws<InvalidOperationException>(() => ConfigurationReader.ParseLogEventLevel(value));
    }

    [Theory]
    [InlineData("Information", LogEventLevel.Information)]
    [InlineData("warning", LogEventLevel.Warning)]
    [InlineData("Off", LevelAlias.Off)]
    [InlineData("off", LevelAlias.Off)]
    [InlineData("Minimum", LevelAlias.Minimum)]
    [InlineData("Maximum", LevelAlias.Maximum)]
    [InlineData(" Fatal ", LogEventLevel.Fatal)]
    [InlineData(" Off ", LevelAlias.Off)]
    public void TryParseLogEventLevelHandlesAllLevelValues(string value, LogEventLevel expected)
    {
        Assert.True(ConfigurationReader.TryParseLogEventLevel(value, out var result));
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("InvalidLevel")]
    [InlineData("$switch")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("3")]
    [InlineData("42")]
    [InlineData("Debug,Error")]
    public void TryParseLogEventLevelReturnsFalseForInvalidValues(string? value)
    {
        Assert.False(ConfigurationReader.TryParseLogEventLevel(value, out _));
    }

    [Fact]
    public void ParamsStringArrayParameter_WithNoArgsSupplied_IsMatchedAsOptional()
    {
        var candidateMethods = typeof(DummyLoggerConfigurationExtensions)
            .GetTypeInfo()
            .DeclaredMethods
            .ToList();

        var selected = ConfigurationReader.SelectConfigurationMethod(
            candidateMethods, "DummyParamsArray", Array.Empty<string>());

        Assert.NotNull(selected);
    }

    [Fact]
    public void ParamsStringArrayParameter_ImplicitValueIsEmptyArray()
    {
        var reader = new ConfigurationReader(
            JsonStringConfigSource.LoadSection("{}", "Serilog"),
            AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies),
            new ConfigurationReaderOptions());

        var method = typeof(DummyLoggerConfigurationExtensions).GetMethod("DummyParamsArray")!;
        var param = method.GetParameters().Last(); // params string[] values

        var result = reader.GetImplicitValueForNotSpecifiedKey(param, method);

        var array = Assert.IsType<string[]>(result);
        Assert.Empty(array);
    }

    [Fact]
    public void ParamsEnumerableParameter_GracefullyReturnsDefaultValue()
    {
        var reader = new ConfigurationReader(
            JsonStringConfigSource.LoadSection("{}", "Serilog"),
            AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies),
            new ConfigurationReaderOptions());

        var method = typeof(DummyLoggerConfigurationExtensions).GetMethod("DummyParamsEnumerable")!;
        var param = method.GetParameters().Last(); // params IEnumerable<string>

        var result = reader.GetImplicitValueForNotSpecifiedKey(param, method);
        var array = Assert.IsType<string[]>(result);
        Assert.Empty(array);
    }

    [Fact]
    public void ParamsListParameter_ReturnsEmptyList()
    {
        var reader = new ConfigurationReader(
            JsonStringConfigSource.LoadSection("{}", "Serilog"),
            AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies),
            new ConfigurationReaderOptions());

        // Assuming you have a DummyParamsList method in your TestDummies
        var method = typeof(DummyLoggerConfigurationExtensions).GetMethod("DummyParamsList")!;
        var param = method.GetParameters().Last(); // params List<string>

        var result = reader.GetImplicitValueForNotSpecifiedKey(param, method);

        var list = Assert.IsType<List<string>>(result);
        Assert.Empty(list);
    }

    [Fact]
    public void ParamsSpanParameter_GracefullyReturnsDefaultValue()
    {
        var reader = new ConfigurationReader(
            JsonStringConfigSource.LoadSection("{}", "Serilog"),
            AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies),
            new ConfigurationReaderOptions());

        var method = typeof(DummyLoggerConfigurationExtensions).GetMethod("DummyParamsSpan")!;
        var param = method.GetParameters().Last(); // params ReadOnlySpan<string>

        var result = reader.GetImplicitValueForNotSpecifiedKey(param, method);

        Assert.Null(result);
    }

    [Fact]
    public void UnsupportedCollection_LogsToSelfLogAndReturnsNull()
    {
        var logs = new List<string>();
        Debugging.SelfLog.Enable(msg => logs.Add(msg));

        try
        {
            var reader = new ConfigurationReader(
                JsonStringConfigSource.LoadSection("{}", "Serilog"),
                AssemblyFinder.ForSource(ConfigurationAssemblySource.UseLoadedAssemblies),
                new ConfigurationReaderOptions());

            var method = typeof(BrokenLoggerConfigurationExtensions).GetMethod("DummyBrokenCollection")!;
            var param = method.GetParameters().Last();

            _ = reader.GetImplicitValueForNotSpecifiedKey(param, method);

            Assert.NotEmpty(logs);
            Assert.Contains(logs, l => l.Contains("Unable to create an implicit instance"));
        }
        finally
        {
            Debugging.SelfLog.Disable();
        }
    }
}
