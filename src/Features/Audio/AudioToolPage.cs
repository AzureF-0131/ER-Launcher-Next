using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.Serialization;
using System.Security;
using System.Windows.Forms;
using System.Xml;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal abstract class AudioToolPage : ToolPage, IToolCloseGuard
    {
        // SoundPlayer shares playback within the process. Stop the old timer as well as the old sound.
        private static AudioToolPage? _activePreview;
        protected readonly WavePlot Plot;
        protected readonly Label Info = Status(string.Empty);
        protected readonly Button Play, Stop, Export;
        private readonly Timer _timer = new Timer { Interval = 45 };
        private readonly Stopwatch _clock = new Stopwatch();
        private SoundPlayer? _player;
        private MemoryStream? _preview;
        private int _first, _frames, _rate;
        private bool _reverse;

        protected AudioToolPage(bool interactive)
        {
            Plot = new WavePlot(interactive);
            Play = Button(Choose("低音量试听", "Quiet preview"), Preview);
            Stop = Button(Choose("停止", "Stop"), StopAudio);
            Stop.Enabled = false;
            Export = Button(Choose("导出 WAV…", "Export WAV…"), () => SaveAudio(this), true);
            SetFooter(Info, Play, Stop, Export);
            _timer.Tick += (_, _) =>
            {
                int frame = (int)(_clock.Elapsed.TotalSeconds * _rate);
                if (frame >= _frames) { StopAudio(); return; }
                Plot.Playhead = _first + (_reverse ? _frames - frame - 1 : frame);
                Plot.Invalidate();
            };
            VisibleChanged += (_, _) => { if (!Visible) StopAudio(); };
        }

        // A null cell separates the left and right command groups.
        protected static TableLayoutPanel Toolbar(params Control?[] controls)
        {
            var row = Columns(Array.ConvertAll(controls, control => control == null ? 100F : 0F));
            row.AutoSize = true;
            for (int i = 0; i < controls.Length; ++i)
            {
                if (controls[i] is Control control) row.Controls.Add(control, i, 0);
            }
            return row;
        }

        protected static TableLayoutPanel Fields(params (string Caption, Control Input, float Width)[] fields)
        {
            var grid = Columns(Array.ConvertAll(fields, field => field.Width));
            grid.RowStyles.Clear();
            grid.RowCount = 2;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int col = 0; col < fields.Length; ++col)
            {
                var (caption, input, _) = fields[col];
                var label = Status(caption);
                label.Margin = new Padding(3, 0, 3, 3);
                input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                grid.Controls.Add(label, col, 0);
                grid.Controls.Add(input, col, 1);
            }
            return grid;
        }

        protected static NumericUpDown ValueBox(string label, int min, int max, int value) =>
            new NumericUpDown
            {
                AccessibleName = label, Minimum = min, Maximum = max, Value = value,
                ForeColor = UiTheme.Ink, TextAlign = HorizontalAlignment.Right,
                BorderStyle = UiTheme.UseSystemColors ? BorderStyle.Fixed3D : BorderStyle.FixedSingle
            };

        protected static ComboBox Choice(string label, int width, params string[] choices)
        {
            var box = new ComboBox
            {
                AccessibleName = label, Width = width, ForeColor = UiTheme.Ink, DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left, MaxDropDownItems = 12, IntegralHeight = false
            };
            box.Items.AddRange(choices);
            box.SelectedIndex = 0;
            return box;
        }

        protected static bool TryAudio(IWin32Window owner, Action action)
        {
            try { action(); return true; }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is SecurityException ||
                error is UnauthorizedAccessException || error is ArgumentException || error is InvalidOperationException ||
                error is TimeoutException || error is SerializationException || error is XmlException || error is NotSupportedException ||
                error is FormatException || error is OverflowException)
            {
                string reason = error is SerializationException || error is XmlException ?
                    Choose("无法读取音序文件。请检查文件格式。", "Cannot read the sequence. Check the file format.") : error.Message;
                MessageBox.Show(owner, reason, Choose("音频工具", "Audio tools"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        public abstract bool ConfirmClose(IWin32Window owner);
        protected abstract PcmWave Prepare();
        protected virtual void OnExported() { }
        protected abstract string OutputName { get; }
        protected virtual bool Reverse => false;
        protected virtual int First => 0;

        // Preview is click-only. Attenuate the actual sample data, never the OS mixer.
        private void Preview()
        {
            StopAudio();
            bool started = TryAudio(this, () =>
            {
                PcmWave wave = Prepare();
                _preview = new MemoryStream(44 + wave.Samples.Length * 2);
                wave.WritePreview(_preview);
                _preview.Position = 0;
                _player = new SoundPlayer(_preview);
                _player.Load();
                _activePreview?.StopAudio();
                _activePreview = this;
                _player.Play();
                _rate = wave.Rate;
                _first = First;
                _frames = wave.Frames;
                _reverse = Reverse;
                Play.Enabled = false;
                Stop.Enabled = true;
                _clock.Restart();
                _timer.Start();
            });
            if (!started) StopAudio();
        }

        protected void StopAudio()
        {
            if (_player == null && _preview == null) return;
            _timer.Stop();
            _clock.Reset();
            if (_activePreview == this)
            {
                _activePreview = null;
                _player?.Stop();
            }
            _player?.Dispose();
            _player = null;
            _preview?.Dispose();
            _preview = null;
            Plot.Playhead = -1;
            Plot.Invalidate();
            Stop.Enabled = false;
            Play.Enabled = Plot.Wave != null;
        }

        protected bool SaveAudio(IWin32Window owner)
        {
            StopAudio();
            using var picker = new SaveFileDialog
            {
                Filter = "WAV|*.wav", FileName = OutputName + ".wav", DefaultExt = "wav",
                OverwritePrompt = false, RestoreDirectory = true
            };
            if (picker.ShowDialog(owner) != DialogResult.OK) return false;
            bool saved = false;
            TryAudio(owner, () =>
            {
                if (!string.Equals(Path.GetExtension(picker.FileName), ".wav", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Choose("文件扩展名应为 .wav。", "Use the .wav extension."));
                PcmWave output = Prepare();
                if (output.Clipped > 0 && MessageBox.Show(owner,
                    Choose("增益过高，部分采样会削波。仍要导出吗？", "The gain will clip some samples. Export anyway?"),
                    Choose("音量过高", "Clipping"), MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                PcmWave.SaveNew(picker.FileName, output.Write);
                saved = true;
                OnExported();
                Info.Text = Choose("已导出 ", "Exported ") + Path.GetFileName(picker.FileName);
            });
            return saved;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopAudio();
                _timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
