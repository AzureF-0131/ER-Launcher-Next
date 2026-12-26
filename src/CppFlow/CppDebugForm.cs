using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    internal sealed class CppDebugForm : Form
    {
        private readonly CppFlowCompiler.DebugBuild _build;
        private readonly Label _status = NewLabel(UiStrings.DebugStarting);
        private readonly CppCodeEditor _source = new CppCodeEditor
        {
            Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, HideSelection = false,
            DetectUrls = false, BorderStyle = BorderStyle.None, ScrollBars = RichTextBoxScrollBars.Both,
            BackColor = UseSystemColors ? SystemColors.Window : Canvas, ForeColor = Ink,
            Font = new Font("Consolas", 10F),
        };
        private readonly Button _continue;
        private readonly Button _stepOver;
        private readonly Button _stepInto;
        private readonly Button _stepOut;
        private readonly Button _stop;
        private GdbSession? _session;
        private string _displayedFile;
        private bool _finished;
        private bool _stopping;
        private bool _allowClose;

        public CppDebugForm(Form owner, CppFlowCompiler.DebugBuild build, string code)
        {
            _build = build;
            Text = UiStrings.DebugTitle;
            Icon = owner.Icon;
            Font = owner.Font;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Canvas;
            ForeColor = Ink;
            float scale = DpiHelper.GetScale(owner.Handle);
            int Pixels(int value) => (int)Math.Round(value * scale);
            Rectangle work = Screen.FromControl(owner).WorkingArea;
            ClientSize = new Size(Math.Min(Pixels(810), work.Width - Pixels(32)), Math.Min(Pixels(520), work.Height - Pixels(45)));
            MinimumSize = new Size(Math.Min(Width, Pixels(570)), Math.Min(Height, Pixels(345)));

            var layout = NewPanel(1);
            layout.Padding = new Padding(Pixels(14));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _status.Margin = new Padding(0, 0, 0, Pixels(10));
            void FitStatus() => _status.MaximumSize = new Size(Math.Max(1, ClientSize.Width - layout.Padding.Horizontal), 0);
            ClientSizeChanged += (_, _) => FitStatus();
            FitStatus();
            layout.Controls.Add(_status, 0, 0);
            var editor = new Panel { Dock = DockStyle.Fill, BackColor = _source.BackColor, Padding = new Padding(Pixels(6)) };
            editor.Controls.Add(_source);
            editor.Controls.Add(new CodeLineNumbers(_source));
            layout.Controls.Add(editor, 0, 1);
            _displayedFile = Path.Combine(build.Directory, CppFlowProject.FlowFile);
            SetSource(code);

            _continue = NewButton(UiStrings.DebugContinue, async () => await RunAsync(session => session.ContinueAsync()), LauncherAction.ContinueDebug);
            _stepOver = NewButton(UiStrings.DebugStepOver, async () => await RunAsync(session => session.StepOverAsync()), LauncherAction.StepOver);
            _stepInto = NewButton(UiStrings.DebugStepInto, async () => await RunAsync(session => session.StepIntoAsync()), LauncherAction.StepInto);
            _stepOut = NewButton(UiStrings.DebugStepOut, async () => await RunAsync(session => session.StepOutAsync()), LauncherAction.StepOut);
            _stop = NewButton(UiStrings.DebugStop, Close, LauncherAction.StopDebug);
            var actions = NewButtons(_continue, _stepOver, _stepInto, _stepOut, _stop);
            actions.WrapContents = true;
            actions.Margin = new Padding(0, Pixels(8), 0, 0);
            layout.Controls.Add(actions, 0, 2);
            Controls.Add(layout);
            CancelButton = _stop;
            SetPaused(false);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                var session = new GdbSession(_build.DebuggerPath, _build.Directory);
                _session = session;
                session.Stopped += stop => Post(async () => await OnStoppedAsync(stop));
                session.Closed += message => Post(() =>
                {
                    if (!_finished && !_stopping) ShowFailure(message);
                });
                await session.StartAsync();
            }
            catch (Exception error) when (IsDebuggerError(error))
            {
                if (!_finished && !_stopping) ShowFailure(error.Message);
            }
        }

        private void Post(Action action)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        private Task RunAsync(Func<GdbSession, Task> command) =>
            _session is GdbSession session && _continue.Enabled ? ResumeAsync(session, command) : Task.CompletedTask;

        private async Task ResumeAsync(GdbSession session, Func<GdbSession, Task> command)
        {
            SetPaused(false);
            _status.Text = UiStrings.DebugRunning;
            _source.Select(_source.SelectionStart, 0);
            try
            {
                await command(session);
            }
            catch (Exception error) when (IsDebuggerError(error))
            {
                if (!_finished && !_stopping)
                {
                    SetPaused(true);
                    MessageBox.Show(this, error.Message, UiStrings.DebugFailed, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _status.Text = UiStrings.DebugNoLine;
                }
            }
        }

        private async Task OnStoppedAsync(GdbStop stop)
        {
            if (_finished || _stopping) return;
            if (stop.Exited)
            {
                Finish(stop.Reason == "exited-normally" ? UiStrings.DebugFlowCompleted : UiStrings.DebugExited);
                return;
            }

            if (_session is GdbSession session && IsAtPlayerEntryPoint(stop))
            {
                // RunFlow returned to the generated player. Wait for the real process exit.
                await ResumeAsync(session, debugger => debugger.ContinueAsync());
                return;
            }

            SetPaused(true);
            string file = stop.File.Length > 0 ? stop.File : stop.FullName;
            string name = file.Substring(Math.Max(file.LastIndexOf('/'), file.LastIndexOf('\\')) + 1);
            string location = file.Length > 0 && stop.Line > 0
                ? UiStrings.DebugAt(name, stop.Line) : UiStrings.DebugNoLine;
            if (stop.Signal.Length > 0) location += " · " + stop.Signal;
            _status.Text = location;
            _source.Select(_source.SelectionStart, 0);
            if (stop.Line <= 0) return;

            try
            {
                string? path = ResolveSource(stop.FullName) ?? ResolveSource(stop.File);
                if (path is null)
                {
                    _status.Text += Environment.NewLine + UiStrings.DebugSourceUnavailable;
                    return;
                }
                if (!string.Equals(path, _displayedFile, StringComparison.OrdinalIgnoreCase))
                {
                    SetSource(CppFlowProject.ReadCode(path));
                    _displayedFile = path;
                }
                int start = _source.GetFirstCharIndexFromLine(stop.Line - 1);
                if (start >= 0)
                {
                    string text = _source.Text;
                    int end = text.IndexOf('\n', start);
                    _source.Select(start, (end < 0 ? text.Length : end) - start);
                    _source.ScrollToCaret();
                }
            }
            catch (Exception error) when (error is ArgumentException || error is IOException ||
                error is InvalidDataException || error is UnauthorizedAccessException)
            {
                _status.Text += Environment.NewLine + UiStrings.DebugSourceUnavailable;
            }
        }

        private bool IsAtPlayerEntryPoint(GdbStop stop)
        {
            if (stop.Reason is not ("end-stepping-range" or "function-finished") ||
                stop.Function is not ("wWinMain" or "wWinMain@16")) return false;

            string path = stop.FullName.Length > 0 ? stop.FullName : stop.File;
            try
            {
                return string.Equals(ResolveSource(path), Path.Combine(_build.Directory, "PopupFlow.cpp"),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception error) when (error is ArgumentException || error is IOException || error is NotSupportedException)
            {
                return false;
            }
        }

        private string? ResolveSource(string path)
        {
            if (path.Length == 0) return null;
            string fullPath = Path.GetFullPath(Path.Combine(_build.Directory, path));
            return fullPath.StartsWith(_build.Directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(fullPath) ? fullPath : null;
        }

        private void SetSource(string text)
        {
            _source.HighlightEnabled = text.Length <= 4000;
            _source.Text = text;
            _source.ApplyParagraphStyle();
            _source.HighlightSyntax();
        }

        private void SetPaused(bool paused) => _continue.Enabled = _stepOver.Enabled = _stepInto.Enabled = _stepOut.Enabled = paused;

        private void Finish(string message)
        {
            _finished = true;
            SetPaused(false);
            _status.Text = message;
            _source.Select(_source.SelectionStart, 0);
            _stop.Text = UiStrings.Close;
        }

        private void ShowFailure(string message)
        {
            Finish(UiStrings.DebugFailed);
            MessageBox.Show(this, message, UiStrings.DebugFailed, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            Button? command = keyData switch
            {
                Keys.F5 => _continue,
                Keys.F10 => _stepOver,
                Keys.F11 => _stepInto,
                Keys.Shift | Keys.F11 => _stepOut,
                Keys.Shift | Keys.F5 => _stop,
                _ => null,
            };
            if (command is null) return base.ProcessCmdKey(ref message, keyData);
            command.PerformClick();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (_allowClose || _session is null || e.CloseReason == CloseReason.WindowsShutDown) return;
            e.Cancel = true;
            if (!_stopping) _ = StopAndCloseAsync(_session);
        }

        private async Task StopAndCloseAsync(GdbSession session)
        {
            _stopping = true;
            SetPaused(false);
            _stop.Enabled = false;
            _status.Text = UiStrings.DebugStopping;
            try
            {
                await session.StopAsync();
                _allowClose = true;
                // The first close can complete synchronously if GDB has already exited.
                Post(Close);
            }
            catch (Exception error) when (IsDebuggerError(error))
            {
                _stopping = false;
                _stop.Enabled = true;
                ShowFailure(error.Message);
            }
        }

        private static bool IsDebuggerError(Exception error) => error is IOException || error is InvalidOperationException ||
            error is Win32Exception || error is TimeoutException;

        protected override void Dispose(bool disposing)
        {
            if (disposing) _session?.Dispose();
            base.Dispose(disposing);
        }
    }
}
