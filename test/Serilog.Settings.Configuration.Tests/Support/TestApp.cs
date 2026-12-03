using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using CliWrap;
using CliWrap.Exceptions;
using Xunit.Abstractions;
using Xunit.Sdk;
using static Serilog.Settings.Configuration.Tests.Support.PublishModeExtensions;

namespace Serilog.Settings.Configuration.Tests.Support;

public class TestApp : IAsyncLifetime
{
    readonly IMessageSink _messageSink;
    readonly DirectoryInfo _workingDirectory;
    readonly DirectoryInfo _artifactsDirectory;
    readonly Dictionary<PublishMode, FileInfo> _executables;

    public TestApp(IMessageSink messageSink)
    {
        _messageSink = messageSink;
        _workingDirectory = GetDirectory("test", $"Serilog.Settings.Configuration.TestApp-{TargetFramework}");
        _workingDirectory.Create();
        _artifactsDirectory = _workingDirectory.SubDirectory("artifacts");
        foreach (var file in GetDirectory("test", "Serilog.Settings.Configuration.TestApp").EnumerateFiles())
        {
            file.CopyTo(_workingDirectory.File(file.Name).FullName, overwrite: true);
        }
        _executables = [];
    }

    async Task IAsyncLifetime.InitializeAsync()
    {
        await CreateTestAppAsync();
    }

    Task IAsyncLifetime.DisposeAsync()
    {
        _workingDirectory.Delete(recursive: true);
        return Task.CompletedTask;
    }

    public string GetExecutablePath(PublishMode publishMode) => _executables[publishMode].FullName;

    public IReadOnlyDictionary<string, string?> EnvironmentVariables { get; } = GetEnvironmentVariables();

    static Dictionary<string, string?> GetEnvironmentVariables()
    {
        var environmentVariables = new Dictionary<string, string?>();

        // Support test runners where `DOTNET_ROOT` is undefined.
        if (!IsDesktop && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_ROOT")))
        {
            var dotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
            if (Directory.Exists(Path.Combine(dotnetRoot, "host", "fxr")))
            {
                environmentVariables["DOTNET_ROOT"] = dotnetRoot;
            }
        }

        return environmentVariables;
    }

    async Task CreateTestAppAsync()
    {
        // It might be tempting to do restore -> build --no-restore -> publish --no-build (and parallelize over publish modes)
        // But this would fail because of https://github.com/dotnet/sdk/issues/17526 and probably because of other unforeseen bugs
        // preventing from running multiple `dotnet publish` commands with different parameters.

        // The test app references Serilog.Settings.Configuration, and through it Serilog, as projects. Everything is restored and
        // built under an artifacts path inside the working directory, so that `bin` and `obj` under `src` are left exactly as the
        // main build produced them: `Build.ps1` packs those outputs with `--no-build` once the tests have run. It also means that
        // the test runs for different target frameworks never write to the same files.

        await RestoreAsync();
        foreach (var publishMode in GetPublishModes())
        {
            await PublishAsync(publishMode);
        }
    }

    async Task RestoreAsync()
    {
        var restoreArgs = new[] {
            "restore",
            "--artifacts-path", _artifactsDirectory.FullName,
            "-p:Configuration=Release",
            $"-p:TestAppTargetFramework={TargetFramework}",
        };
        await RunDotnetAsync(_workingDirectory, restoreArgs);
    }

    async Task PublishAsync(PublishMode publishMode)
    {
        var publishDirectory = _workingDirectory.SubDirectory("publish");
        var fodyWeaversXml = _workingDirectory.File("FodyWeavers.xml");

        var outputDirectory = publishDirectory.SubDirectory(publishMode.ToString());

        File.WriteAllText(fodyWeaversXml.FullName, publishMode == PublishMode.SingleFile && IsDesktop ? "<Weavers><Costura/></Weavers>" : "<Weavers/>");

        var publishArgsBase = new[] {
            "publish",
            "--no-restore",
            "--configuration", "Release",
            "--artifacts-path", _artifactsDirectory.FullName,
            "--output", outputDirectory.FullName,
            $"-p:TestAppTargetFramework={TargetFramework}"
        };
        var autoGenerateBindingRedirects = $"-p:AutoGenerateBindingRedirects={publishMode is PublishMode.Standard}";
        var publishSingleFile = $"-p:PublishSingleFile={publishMode is PublishMode.SingleFile or PublishMode.SelfContained}";
        var selfContained = $"-p:SelfContained={publishMode is PublishMode.SelfContained}";
        var publishArgs = (IsDesktop ? publishArgsBase.Append(autoGenerateBindingRedirects) : publishArgsBase.Append(publishSingleFile).Append(selfContained)).ToArray();
        await RunDotnetAsync(_workingDirectory, publishArgs);

        var executableFileName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "TestApp.exe" : "TestApp";
        var executableFile = new FileInfo(Path.Combine(outputDirectory.FullName, executableFileName));
        Assert.True(executableFile.Exists);
        var dlls = executableFile.Directory!.EnumerateFiles("*.dll");
        if (publishMode == PublishMode.Standard)
        {
            // the test app was _not_ published as single-file
            Assert.NotEmpty(dlls);
        }
        else
        {
            // the test app was published as single-file
            Assert.Empty(dlls);
            Assert.Single(executableFile.Directory.EnumerateFiles(), f => f.FullName == executableFile.FullName);
        }

        _executables[publishMode] = executableFile;
    }

    async Task RunDotnetAsync(DirectoryInfo workingDirectory, params string[] arguments)
    {
        _messageSink.OnMessage(new DiagnosticMessage($"cd {workingDirectory}"));
        _messageSink.OnMessage(new DiagnosticMessage($"dotnet {string.Join(" ", arguments)}"));
        var outBuilder = new StringBuilder();
        var errBuilder = new StringBuilder();
        var command = Cli.Wrap("dotnet")
            .WithValidation(CommandResultValidation.None)
            .WithWorkingDirectory(workingDirectory.FullName)
            .WithArguments(arguments)
            // Without this, MSBuild leaves worker nodes running for reuse, and these inherit the output pipes of the `dotnet` process. CliWrap
            // waits for those pipes to close, so each command that starts new nodes stalls until they reach their 15 minute idle timeout.
            .WithEnvironmentVariables(env => env.Set("MSBUILDDISABLENODEREUSE", "1"))
            .WithStandardOutputPipe(PipeTarget.ToDelegate(line =>
            {
                outBuilder.AppendLine(line);
                _messageSink.OnMessage(new DiagnosticMessage($"==> out: {line}"));
            }))
            .WithStandardErrorPipe(PipeTarget.ToDelegate(line =>
            {
                errBuilder.AppendLine(line);
                _messageSink.OnMessage(new DiagnosticMessage($"==> err: {line}"));
            }));

        var result = await command.ExecuteAsync();
        if (result.ExitCode != 0)
        {
            throw new CommandExecutionException(command, result.ExitCode, $"An unexpected exception has occurred while running {command}{Environment.NewLine}{errBuilder}{outBuilder}".Trim());
        }
    }

    static DirectoryInfo GetDirectory(params string[] paths) => new(GetFullPath(paths));

    static string GetFullPath(params string[] paths) => Path.GetFullPath(Path.Combine(new[] { GetThisDirectory(), "..", "..", ".." }.Concat(paths).ToArray()));

    static string GetThisDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
