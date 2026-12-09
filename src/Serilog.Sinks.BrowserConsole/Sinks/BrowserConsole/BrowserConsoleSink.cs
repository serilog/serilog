// Copyright 2020 Serilog Contributors
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using Microsoft.JSInterop;
using Serilog.Core;
using Serilog.Debugging;
using Serilog.Events;
using Serilog.Sinks.BrowserConsole.Output;

namespace Serilog.Sinks.BrowserConsole;

class BrowserConsoleSink : ILogEventSink, ISetLoggingFailureListener
{
    readonly IJSRuntime _runtime;
    readonly OutputTemplateRenderer _formatter;
    ILoggingFailureListener _failureListener = SelfLog.FailureListener;

    public BrowserConsoleSink(IJSRuntime? runtime, OutputTemplateRenderer formatter)
    {
        _runtime = runtime ?? DefaultWebAssemblyJSRuntime.Instance;
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
    }

    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        var outputStream = SelectConsoleMethod(logEvent.Level);
        var args = _formatter.Format(logEvent);
#pragma warning disable BL0016 // JS interop call is not guarded with a try/catch block. The caller handles exceptions thrown from `Emit()`.
        _runtime.InvokeAsync<string>(outputStream, args)
            .AsTask()
            .ContinueWith(
                t => _failureListener.OnLoggingFailed(this, LoggingFailureKind.Permanent, "console interop call failed", [logEvent], t.Exception),
                TaskContinuationOptions.OnlyOnFaulted);
#pragma warning restore BL0016
    }

    public void SetFailureListener(ILoggingFailureListener failureListener)
    {
        _failureListener = failureListener ?? throw new ArgumentNullException(nameof(failureListener));
    }

    static string SelectConsoleMethod(LogEventLevel logLevel) =>
        logLevel switch
        {
            >= LogEventLevel.Error => "console.error",
            LogEventLevel.Warning => "console.warn",
            LogEventLevel.Information => "console.info",
            LogEventLevel.Debug => "console.debug",
            _ => "console.log"
        };
}
