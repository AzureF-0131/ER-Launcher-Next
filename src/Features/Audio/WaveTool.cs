using System;
using System.IO;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class WaveTool : AudioToolPage
    {
        private readonly NumericUpDown _in = ValueBox(Choose("起点（秒）", "Start (s)"), 0, PcmWave.MaxSeconds, 0);
        private readonly NumericUpDown _out = ValueBox(Choose("终点（秒）", "End (s)"), 0, PcmWave.MaxSeconds, 0);
        private readonly NumericUpDown _gain = ValueBox(Choose("音量百分比", "Gain %"), 0, 400, 100);
        private readonly NumericUpDown _attack = ValueBox(Choose("淡入毫秒", "Fade in (ms)"), 0, 120000, 0);
        private readonly NumericUpDown _release = ValueBox(Choose("淡出毫秒", "Fade out (ms)"), 0, 120000, 0);
        private readonly CheckBox _mono = new CheckBox { Text = Choose("转单声道", "Mono"), AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly CheckBox _reverse = new CheckBox { Text = Choose("倒放", "Reverse"), AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly Label _duration = Status("");
        private readonly Label _format = Status(Choose("整数 PCM WAV · 8/16/24/32 位 · 1–2 声道 · 8–96 kHz · 最长 120 秒，最大 48 MiB",
            "Integer PCM WAV · 8/16/24/32-bit · mono or stereo · 8–96 kHz · up to 120 s and 48 MiB"));
        private readonly Button _zoomIn, _zoomOut;
        private readonly Control _range, _effects;
        private string _name = "trim";
        private bool _busy;
        private (int Start, int End, decimal Gain, decimal Attack, decimal Release, bool Mono, bool Reverse) _saved;
        private (int, int, decimal, decimal, decimal, bool, bool) Settings =>
            (Plot.Start, Plot.End, _gain.Value, _attack.Value, _release.Value, _mono.Checked, Reverse);
        private bool Changed => Plot.Wave != null && Settings != _saved;

        protected override int First => Plot.Start;
        protected override bool Reverse => _reverse.Checked;
        protected override string OutputName => _name;

        public WaveTool() : base(true)
        {
            var panel = Panel(100, -128);
            var open = Button(Choose("打开 WAV…", "Open WAV…"), () =>
            {
                StopAudio();
                using var dialog = new OpenFileDialog { Filter = "WAV|*.wav", RestoreDirectory = true };
                if (dialog.ShowDialog(this) == DialogResult.OK) ToolDrop.TryOpen(this, new[] { dialog.FileName });
            });
            var sample = Button(Choose("示例", "Sample"), () =>
            {
                if (ConfirmClose(this)) SetWave(Chime.Preset(3).Render(), "sample");
            });
            var all = Button(Choose("全选", "Select all"), () => Plot.SelectRange(0, Plot.Wave!.Frames));
            var fit = Button(Choose("适应", "Fit"), Plot.Fit);
            var zoomTo = Button(Choose("放大选区", "Zoom selection"), Plot.ZoomToSelection);
            _zoomIn = Button("+", () => Plot.Zoom(2, 0.5));
            _zoomOut = Button("−", () => Plot.Zoom(0.5, 0.5));
            _zoomIn.AccessibleName = Choose("放大", "Zoom in");
            _zoomOut.AccessibleName = Choose("缩小", "Zoom out");
            _in.DecimalPlaces = _out.DecimalPlaces = 5;
            _in.Increment = _out.Increment = 0.01m;
            _attack.Increment = _release.Increment = 20;
            _gain.Increment = 5;
            var waveform = Section(Choose("音频波形", "Waveform"), _format, 0, 100);
            var actions = Toolbar(open, sample, null, all, _zoomOut, _zoomIn, fit, zoomTo);
            actions.Margin = new Padding(0, 0, 0, 6);
            waveform.Controls.Add(actions, 0, 1);
            waveform.Controls.Add(Plot, 0, 2);
            panel.Controls.Add(waveform, 0, 0);

            var settings = Columns(41, 59);
            settings.Margin = new Padding(0, 12, 0, 0);
            var switches = Toolbar(_mono, _reverse);
            switches.Margin = _duration.Margin = Padding.Empty;
            switches.MinimumSize = _duration.MinimumSize = new System.Drawing.Size(0, 30);
            _duration.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            var range = Section(Choose("剪辑范围", "Selection"), _duration, 100);
            range.Margin = new Padding(0, 0, 6, 0);
            _range = Fields((Choose("起点 (秒)", "Start (s)"), _in, 50), (Choose("终点 (秒)", "End (s)"), _out, 50));
            range.Controls.Add(_range, 0, 1);
            var effects = Section(Choose("音频效果", "Effects"), switches, 100);
            effects.Margin = new Padding(6, 0, 0, 0);
            _effects = Fields((Choose("音量 %", "Gain %"), _gain, 34), (Choose("淡入 (毫秒)", "Fade in (ms)"), _attack, 33),
                (Choose("淡出 (毫秒)", "Fade out (ms)"), _release, 33));
            effects.Controls.Add(_effects, 0, 1);
            settings.Controls.Add(range, 0, 0);
            settings.Controls.Add(effects, 1, 0);
            panel.Controls.Add(settings, 0, 1);
            Controls.Add(panel);
            Info.Text = Choose("波形显示原音频，效果用于试听和 16 位 WAV 导出。", "Effects apply to preview and export as 16-bit WAV.");
            all.Enabled = _mono.Enabled = _reverse.Enabled = _range.Enabled = _effects.Enabled = Play.Enabled = Export.Enabled =
                _zoomIn.Enabled = _zoomOut.Enabled = fit.Enabled = zoomTo.Enabled = false;
            Plot.WindowChanged += () =>
            {
                _zoomIn.Enabled = Plot.Window > 1;
                _zoomOut.Enabled = fit.Enabled = Plot.Wave != null && Plot.Window < Plot.Wave.Frames;
            };
            Plot.SelectionChanged += () =>
            {
                StopAudio();
                if (Plot.Wave == null) return;
                _busy = true;
                _in.Value = (decimal)Plot.Start / Plot.Wave.Rate;
                _out.Value = (decimal)Plot.End / Plot.Wave.Rate;
                _busy = false;
                _duration.Text = Choose("选中 ", "Selected ") + $"{(Plot.End - Plot.Start) / (double)Plot.Wave.Rate:0.00000} s";
                all.Enabled = zoomTo.Enabled = Plot.End - Plot.Start < Plot.Wave.Frames;
                Hint();
            };
            _in.ValueChanged += (_, _) => EditRange(true);
            _out.ValueChanged += (_, _) => EditRange(false);
            foreach (var box in new[] { _attack, _release, _gain }) box.ValueChanged += (_, _) => Hint();
            _mono.CheckedChanged += (_, _) => Hint();
            _reverse.CheckedChanged += (_, _) => Hint();
            ToolDrop.Attach(this, paths => LoadWave(paths[0]));
        }

        private void Hint()
        {
            StopAudio();
            Info.Text = (Changed ? "* " : "") + Choose("拖动选区，滚轮缩放，右键平移。导出选区为 16 位 WAV。",
                "Drag to select, wheel to zoom, right-drag to pan. 16-bit WAV out.");
        }

        private void LoadWave(string path)
        {
            StopAudio();
            var wave = PcmWave.Load(path);
            if (ConfirmClose(this)) SetWave(wave, Path.GetFileNameWithoutExtension(path));
        }

        public void SetWave(PcmWave wave, string name)
        {
            StopAudio();
            _name = name + "-clip";
            _format.Text = $"{wave.Rate:N0} Hz  ·  {wave.SourceBits} bit  ·  " +
                (wave.Channels == 1 ? Choose("单声道", "Mono") : Choose("立体声", "Stereo"));
            _reverse.Enabled = _range.Enabled = _effects.Enabled = Play.Enabled = Export.Enabled = true;
            _mono.Enabled = wave.Channels == 2;
            _mono.Checked = _reverse.Checked = false;
            _gain.Value = 100;
            _attack.Value = _release.Value = 0;
            Plot.SetWave(wave);
            _saved = Settings;
            Hint();
        }

        protected override void OnExported() => _saved = Settings;

        public override bool ConfirmClose(IWin32Window owner)
        {
            StopAudio();
            if (!Changed) return true;
            var choice = MessageBox.Show(owner, Choose("选区或效果有改动。要先导出为新的 WAV 文件吗？",
                "The selection or effects have changed. Export a new WAV file first?"),
                Choose("音频剪辑", "Wave editor"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return choice == DialogResult.No || choice == DialogResult.Yes && SaveAudio(owner);
        }

        private void EditRange(bool editingStart)
        {
            if (_busy || Plot.Wave == null) return;
            int first = Math.Min(Plot.Wave.Frames - 1, (int)Math.Round(_in.Value * Plot.Wave.Rate));
            int end = Math.Min(Plot.Wave.Frames, Math.Max(1, (int)Math.Round(_out.Value * Plot.Wave.Rate)));
            if (editingStart) first = Math.Min(first, end - 1);
            else end = Math.Max(end, first + 1);
            Plot.SelectRange(first, end);
        }

        protected override PcmWave Prepare() =>
            Plot.Wave!.Edit(Plot.Start, Plot.End, (double)_gain.Value / 100,
                (int)_attack.Value, (int)_release.Value, _mono.Checked, Reverse);
    }
}
