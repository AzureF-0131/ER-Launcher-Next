using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ErrorReportLauncher
{
    internal sealed class GdbStop
    {
        public GdbStop(string record)
        {
            Reason = GdbSession.Field(record, "reason");
            Function = GdbSession.Field(record, "func");
            File = GdbSession.Field(record, "file");
            FullName = GdbSession.Field(record, "fullname");
            Signal = GdbSession.Field(record, "signal-name");
            int.TryParse(GdbSession.Field(record, "line"), NumberStyles.None, CultureInfo.InvariantCulture, out int line);
            Line = line;
        }

        public string Reason { get; }
        public string Function { get; }
        public string File { get; }
        public string FullName { get; }
        public string Signal { get; }
        public int Line { get; }
        public bool Exited => Reason.StartsWith("exited", StringComparison.Ordinal);
    }

    internal sealed class GdbSession : IDisposable
    {
        private static readonly Regex Fields = new Regex(
            @"(?:^|[,{])(?<name>[\w-]+)=""(?<value>(?:\\.|[^""\\])*)""");
        private readonly Process _process;
        private readonly object _gate = new object();
        private readonly Dictionary<int, TaskCompletionSource<string>> _replies = new Dictionary<int, TaskCompletionSource<string>>();
        private int _token;
        private bool _closed;
        private volatile string _lastError = string.Empty;

        public event Action<GdbStop>? Stopped;
        public event Action<string>? Closed;

        public GdbSession(string debuggerPath, string directory)
        {
            var start = new ProcessStartInfo(debuggerPath, "--quiet --nx --interpreter=mi2")
            {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            start.EnvironmentVariables["PATH"] = Path.GetDirectoryName(debuggerPath) + Path.PathSeparator + start.EnvironmentVariables["PATH"];
            start.EnvironmentVariables["LC_ALL"] = "C";
            _process = Process.Start(start) ?? throw new InvalidOperationException(UiStrings.GdbStartFailed);
            _process.ErrorDataReceived += (_, eventArgs) =>
            {
                if (!string.IsNullOrWhiteSpace(eventArgs.Data))
                {
                    _lastError = eventArgs.Data!;
                }
            };
            _process.BeginErrorReadLine();
            _ = ReadOutputAsync(_process.StandardOutput);
        }

        public async Task StartAsync()
        {
            await CommandAsync("-gdb-set confirm off").ConfigureAwait(false);
            await CommandAsync("-gdb-set auto-load off").ConfigureAwait(false);
            try
            {
                await CommandAsync("-gdb-set mi-async on").ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                await CommandAsync("-gdb-set target-async on").ConfigureAwait(false);
            }
            await CommandAsync("-file-exec-and-symbols player.exe").ConfigureAwait(false);
            await CommandAsync("-break-insert -t RunFlow").ConfigureAwait(false);
            await CommandAsync("-exec-run").ConfigureAwait(false);
        }

        public Task StepOverAsync() => CommandAsync("-exec-next");
        public Task StepIntoAsync() => CommandAsync("-exec-step");
        public Task StepOutAsync() => CommandAsync("-exec-finish");
        public Task ContinueAsync() => CommandAsync("-exec-continue");

        private async Task CommandAsync(string command, int timeout = 10000)
        {
            var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            int token;
            lock (_gate)
            {
                if (_closed) throw new InvalidOperationException(ClosedMessage());
                token = ++_token;
                _replies.Add(token, completion);
            }

            try
            {
                lock (_gate)
                {
                    _process.StandardInput.WriteLine(token.ToString(CultureInfo.InvariantCulture) + command);
                }
                if (await Task.WhenAny(completion.Task, Task.Delay(timeout)).ConfigureAwait(false) != completion.Task)
                {
                    throw new TimeoutException(UiStrings.GdbCommandTimeout);
                }
                string response = await completion.Task.ConfigureAwait(false);
                if (response.StartsWith("^error", StringComparison.Ordinal))
                {
                    string message = Field(response, "msg");
                    throw new InvalidOperationException(message.Length > 0 ? message : UiStrings.GdbCommandFailed);
                }
            }
            finally
            {
                lock (_gate)
                {
                    _replies.Remove(token);
                }
            }
        }

        private async Task ReadOutputAsync(StreamReader output)
        {
            try
            {
                while (await output.ReadLineAsync().ConfigureAwait(false) is string line)
                {
                    if (line.StartsWith("*stopped", StringComparison.Ordinal))
                    {
                        Stopped?.Invoke(new GdbStop(line));
                        continue;
                    }
                    int separator = line.IndexOf('^');
                    if (separator > 0 && int.TryParse(line.Substring(0, separator), NumberStyles.None,
                        CultureInfo.InvariantCulture, out int token))
                    {
                        lock (_gate)
                        {
                            if (_replies.TryGetValue(token, out TaskCompletionSource<string> reply))
                            {
                                reply.TrySetResult(line.Substring(separator));
                            }
                        }
                    }
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            finally
            {
                string message = ClosedMessage();
                lock (_gate)
                {
                    _closed = true;
                    foreach (TaskCompletionSource<string> reply in _replies.Values)
                    {
                        reply.TrySetException(new IOException(message));
                    }
                }
                Closed?.Invoke(message);
            }
        }

        private string ClosedMessage() => _lastError.Length == 0 ? UiStrings.GdbClosed : _lastError;

        public async Task StopAsync()
        {
            if (_process.HasExited) return;
            try
            {
                await CommandAsync("-gdb-exit", timeout: 1200).ConfigureAwait(false);
            }
            catch (Exception error) when (error is InvalidOperationException || error is IOException || error is TimeoutException) { }

            await Task.Run(() =>
            {
                if (!_process.WaitForExit(1200))
                {
                    TerminateDebugger();
                }
            }).ConfigureAwait(false);
        }

        private void TerminateDebugger()
        {
            if (!_process.HasExited)
            {
                try
                {
                    _process.Kill();
                }
                catch (InvalidOperationException) when (_process.HasExited) { }
                if (!_process.WaitForExit(1500))
                {
                    throw new TimeoutException(UiStrings.GdbStopTimeout);
                }
            }
        }

        public void Dispose()
        {
            try
            {
                TerminateDebugger();
            }
            catch (Exception error) when (error is Win32Exception || error is InvalidOperationException || error is TimeoutException) { }
            finally
            {
                _process.Dispose();
            }
        }

        internal static string Field(string record, string name)
        {
            foreach (Match match in Fields.Matches(record))
            {
                if (match.Groups["name"].Value == name)
                {
                    string value = match.Groups["value"].Value;
                    try { return Regex.Unescape(value); }
                    catch (ArgumentException) { return value; }
                }
            }
            return string.Empty;
        }
    }
}
