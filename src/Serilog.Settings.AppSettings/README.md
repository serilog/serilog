# Serilog.Settings.AppSettings [![Build status](https://github.com/serilog/serilog/actions/workflows/publish.yml/badge.svg?branch=main)](https://github.com/serilog/serilog/actions) [![NuGet Version](http://img.shields.io/nuget/v/Serilog.Settings.AppSettings.svg?style=flat)](https://www.nuget.org/packages/Serilog.Settings.AppSettings/) [![Join the chat at https://gitter.im/serilog/serilog](https://img.shields.io/gitter/room/serilog/serilog.svg)](https://gitter.im/serilog/serilog)

An XML `<appSettings>` reader for [Serilog](https://serilog.net).

### Getting started

The `<appSettings>` support package needs to be installed from NuGet:

```powershell
Install-Package Serilog.Settings.AppSettings
```

To read configuration from `<appSettings>` use the `ReadFrom.AppSettings()` extension method on your `LoggerConfiguration`:

```csharp
Log.Logger = new LoggerConfiguration()
  .ReadFrom.AppSettings()
  ... // Other configuration here, then
  .CreateLogger()
```

You can mix and match XML and code-based configuration, but each sink must be configured **either** using XML **or** in code - sinks added in code can't be modified via app settings.

### Configuration syntax

To configure the logger, an `<appSettings>` element should be included in the program's _App.config_ or _Web.config_ file.

```xml
<?xml version="1.0" encoding="utf-8" ?>
<configuration>
  <appSettings>
    <add key="serilog:minimum-level" value="Verbose" />
    <!-- More settings here -->
```

Serilog settings are prefixed with `serilog:`.

### Setting the minimum level

To set the logging level for the app use the `serilog:minimum-level` setting key. 

```xml
    <add key="serilog:minimum-level" value="Verbose" />
```

Valid values are those defined in the `LogEventLevel` enumeration: `Verbose`, `Debug`, `Information`, `Warning`, `Error`, `Fatal`.

### Adding a sink

Sinks are added with the `serilog:write-to` key. The setting name matches the configuration method name that you'd use in code, so the following are equivalent:

```csharp
    .WriteTo.Console()
```

In XML:

```xml
    <add key="serilog:write-to:Console" />
```

**NOTE: When using `serilog:*` keys need to be unique.**

Sink assemblies must be specified using the `serilog:using` syntax. For example, to configure 

```csharp
<add key="serilog:using:Console" value="Serilog.Sinks.Console" />
<add key="serilog:write-to:Console"/>
```

If the sink accepts parameters, these are specified by appending the parameter name to the setting.

```csharp
    .WriteTo.File(@"C:\Logs\myapp-{Date}.txt", retainedFileCountLimit: 10)
```

In XML:

```xml
    <add key="serilog:write-to:File.path" value="C:\Logs\myapp-{Date}.txt" />
    <add key="serilog:write-to:File.retainedFileCountLimit" value="10" />
```

Any environment variables specified in a setting value (e.g. `%TEMP%`) will be expanded appropriately when read.

### Using sink extensions from additional assemblies

To use sinks, enrichers, filters and destructuring configuration methods from additional assemblies, specify them with a `serilog:using` key.

For example, to use configuration from the `Serilog.Sinks.EventLog` assembly:

```xml 
    <add key="serilog:using:EventLog" value="Serilog.Sinks.EventLog" />
    <add key="serilog:write-to:EventLog.source" value="Serilog Demo" />
```

### Enriching with properties

To attach additional properties to log events, specify them with the `serilog:enrich:with-property` directive.

For example, to add the property `Release` with the value `"1.2-develop"` to all events:

```xml 
    <add key="serilog:enrich:with-property:Release" value="1.2-develop" />
```

An enricher type can also be applied with the `serilog:enrich:With.enricher` setting, giving the assembly-qualified name of the enricher type — the app settings equivalent of `Enrich.With<TEnricher>()` in code:

```xml
    <add key="serilog:enrich:With.enricher" value="MyApp.MyEnricher, MyAssembly" />
```

### Adding minimum level overrides

Since Serilog 2.1, [minimum level overrides](https://nblumhardt.com/2016/07/serilog-2-minimumlevel-override/) can be added to change the minimum level for some specific namespaces. This is done with the setting key `serilog:minimum-level:override:` followed by the *source context prefix*.

For instance, the following are equivalent :

```csharp
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore.Mvc", LogEventLevel.Error)
```

and in XML

```xml
    <add key="serilog:minimum-level" value="Information" />
    <add key="serilog:minimum-level:override:Microsoft" value="Warning" />
    <add key="serilog:minimum-level:override:Microsoft.AspNetCore.Mvc" value="Error" />
```

### Filtering

A filter type can be applied with the `serilog:filter:With.filter` setting, giving the assembly-qualified name of the filter type — the app settings equivalent of `Filter.With<TFilter>()` in code:

```xml
    <add key="serilog:filter:With.filter" value="MyApp.MyFilter, MyAssembly" />
```

Filters can also be specified using the _Serilog.Filters.Expressions_ package; see the [README](https://github.com/serilog/serilog-filters-expressions) there for more information.

### Setting values from enumerations

When configuring sink settings with values from enumerations, use the member name, without specifying the name of the enumeration.

For example, to configure the `RollingInterval` of the [File Sink](https://github.com/serilog/serilog/tree/main/src/Serilog.Sinks.File) to create a new log file per day, use `Day` instead of `RollingInterval.Day`:

```xml
    <add key="serilog:write-to:File.rollingInterval" value="Day"/>
```

If you specify the the name of the enumeration, you'll receive an error similar to `System.ArgumentException: Requested value 'RollingInterval.Day' was not found`

### Destructuring

```csharp

LoggerConfiguration
    .Destructure.ToMaximumDepth(maximumDestructuringDepth: 3)
    .Destructure.ToMaximumStringLength(maximumStringLength: 3)
    .Destructure.ToMaximumCollectionCount(maximumCollectionCount: 3)
    .Destructure.AsScalar(typeof(System.Version))
    .Destructure.With(new CustomPolicy());
```

and in XML

```xml
<add key="serilog:destructure:ToMaximumDepth.maximumDestructuringDepth" value="3" />
<add key="serilog:destructure:ToMaximumStringLength.maximumStringLength" value="3" />
<add key="serilog:destructure:ToMaximumCollectionCount.maximumCollectionCount" value="3" />
<add key="serilog:destructure:AsScalar.scalarType" value="System.Version" />
<add key="serilog:destructure:With.policy" value="My.CustomPolicy, MyAssembly, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null" />
```

Where code would use the generic overloads `Destructure.With<T>()` or `Destructure.AsScalar<T>()`, app settings give the type name as the setting value instead, as shown above (`With.policy` and `AsScalar.scalarType`). For `AsScalar`, either a short type name such as `System.Version` or an assembly-qualified name can be used; for `With.policy`, give the assembly-qualified name of a policy type with a parameterless constructor. Each callable method can be specified only once, since setting keys must be unique.

Extension methods for `LoggerDestructuringConfiguration` from assemblies named with a `serilog:using` key can be called the same way, using the extension method name and its argument names. For example, an extension method `WithRedactedProperties(this LoggerDestructuringConfiguration, string propertyName)` can be configured with:

```xml
    <add key="serilog:using:MyApp" value="MyApp" />
    <add key="serilog:destructure:WithRedactedProperties.propertyName" value="Password" />
```

Destructuring methods whose parameters cannot be represented in app settings — such as `ByTransforming<T>()` and `ByTransformingWhere<T>()`, which take a `Func<...>` in code — cannot be called from app settings. Use a destructuring policy (`With.policy`, above) or an extension method with settings-friendly parameters instead.
