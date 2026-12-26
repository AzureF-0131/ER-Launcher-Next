using System;
using System.Drawing;
using System.Windows.Forms;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class WavePlot : Control
    {
        private const int Block = 128;
        private short[] _min = Array.Empty<short>(), _max = Array.Empty<short>();
        private int _anchor = -1;
        private int _dragX, _panStart = -1;
        private bool _selecting;
        public PcmWave? Wave { get; private set; }
        public bool Interactive { get; }
        public int Start { get; private set; }
        public int End { get; private set; }
        public int First { get; private set; }
        public int Window { get; private set; }
        public int Playhead { get; set; } = -1;
        public event Action? SelectionChanged;
        public event Action? WindowChanged;
        private int Inset => Math.Max(8, Font.Height * 2 / 3);
        private Rectangle Plot => new Rectangle(Inset, Font.Height + Inset, Math.Max(1, Width - 2 * Inset),
            Math.Max(1, Height - Font.Height - 2 * Inset));

        public WavePlot(bool interactive)
        {
            Interactive = interactive;
            AccessibleName = Choose("音频波形", "Audio waveform");
            DoubleBuffered = true;
            ResizeRedraw = true;
            Dock = DockStyle.Fill;
            BackColor = UiTheme.Canvas;
            TabStop = interactive;
            SetStyle(ControlStyles.Selectable, interactive);
        }

        public void SetWave(PcmWave? wave)
        {
            Wave = wave;
            Cursor = Interactive && Wave != null ? Cursors.Cross : Cursors.Default;
            _anchor = _panStart = Playhead = -1;
            _selecting = false;
            Capture = false;
            First = Start = 0;
            Window = End = wave?.Frames ?? 0;
            int slots = wave == null ? 0 : ((wave.Frames + Block - 1) / Block) * wave.Channels;
            _min = new short[slots];
            _max = new short[slots];
            if (wave != null)
            {
                for (int i = 0; i < slots; i++)
                {
                    int index = (i / wave.Channels) * Block * wave.Channels + i % wave.Channels;
                    int stop = Math.Min(wave.Samples.Length, index + Block * wave.Channels);
                    short low = short.MaxValue, high = short.MinValue;
                    for (int frame = index; frame < stop; frame += wave.Channels)
                    {
                        short sample = wave.Samples[frame];
                        if (sample > high) high = sample;
                        if (sample < low) low = sample;
                    }
                    _min[i] = low;
                    _max[i] = high;
                }
            }
            SelectionChanged?.Invoke();
            WindowChanged?.Invoke();
            Invalidate();
        }

        public void SelectRange(int first, int end)
        {
            if (Wave == null || first < 0 || first >= end || end > Wave.Frames) throw new ArgumentOutOfRangeException();
            Start = first;
            End = end;
            SelectionChanged?.Invoke();
            Invalidate();
        }

        private void SetView(int first, int visible)
        {
            if (Wave == null) return;
            Window = Math.Max(1, Math.Min(Wave.Frames, visible));
            First = Math.Max(0, Math.Min(Wave.Frames - Window, first));
            WindowChanged?.Invoke();
            Invalidate();
        }

        public void ZoomToSelection() => SetView(Start, End - Start);
        public void Fit() => SetView(0, Wave?.Frames ?? 0);
        public void Zoom(double factor, double focus)
        {
            if (Wave == null) return;
            int visible = Math.Max(1, Math.Min(Wave.Frames, (int)Math.Round(Window / factor)));
            SetView(First + (int)Math.Round((Window - visible) * focus), visible);
        }

        private int FromX(int x) => First + (int)Math.Round(Window * Math.Max(0, Math.Min(1.0, (x - Plot.Left) / (double)Plot.Width)));
        private int ToX(int frame) => Plot.Left +
            (int)Math.Round((frame - First) / (double)Window * Plot.Width);

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Wave != null && Interactive)
                Zoom(e.Delta > 0 ? 2 : 0.5, Math.Max(0, Math.Min(1.0, (e.X - Plot.Left) / (double)Plot.Width)));
            else base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Wave == null || !Interactive || !Plot.Contains(e.Location)) return;
            Focus();
            if (e.Button == MouseButtons.Right)
            {
                _panStart = First;
                _dragX = e.X;
                Cursor = Cursors.SizeWE;
                Capture = true;
            }
            else if (e.Button == MouseButtons.Left)
            {
                // Drag near a selection edge to adjust just that edge.
                if (Start >= First && Start <= First + Window && Math.Abs(ToX(Start) - e.X) < 5) _anchor = End;
                else if (End >= First && End <= First + Window && Math.Abs(ToX(End) - e.X) < 5) _anchor = Start;
                else _anchor = FromX(e.X);
                _selecting = true;
                Capture = true;
            }
        }

        private void Drag(int x)
        {
            if (_panStart >= 0) SetView(_panStart + (int)Math.Round((_dragX - x) / (double)Plot.Width * Window), Window);
            else if (_selecting)
            {
                int at = FromX(x);
                if (at != _anchor) SelectRange(Math.Min(_anchor, at), Math.Max(_anchor, at));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Drag(e.X); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            Drag(e.X);
            Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            _selecting = false;
            _anchor = _panStart = -1;
            Cursor = Interactive && Wave != null ? Cursors.Cross : Cursors.Default;
        }

        // Each column covers complete peak blocks plus the exact samples at either boundary.
        private void Range(PcmWave wave, int channel, int from, int until, out short low, out short high)
        {
            low = short.MaxValue;
            high = short.MinValue;
            while (from < until)
            {
                if (from % Block == 0 && from + Block <= until)
                {
                    int slot = from / Block * wave.Channels + channel;
                    if (_min[slot] < low) low = _min[slot];
                    if (_max[slot] > high) high = _max[slot];
                    from += Block;
                }
                else
                {
                    short value = wave.Samples[from * wave.Channels + channel];
                    if (value < low) low = value;
                    if (value > high) high = value;
                    from++;
                }
            }
        }

        private void DrawPlaceholder(Graphics graphics)
        {
            string hint = Interactive ? Choose("将 WAV 文件拖到此处，或打开示例。", "Drop a WAV file here or load the sample.") :
                Choose("等待生成波形", "Waiting for a waveform");
            int top = (Height - Font.Height) / 2;
            if (Interactive && Height >= Font.Height * 5)
            {
                int step = Math.Max(4, Font.Height / 3);
                int middle = Height / 2 - Font.Height;
                using var pen = new Pen(UiTheme.Accent, step * 0.55F)
                {
                    StartCap = System.Drawing.Drawing2D.LineCap.Round,
                    EndCap = System.Drawing.Drawing2D.LineCap.Round
                };
                var previous = graphics.SmoothingMode;
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int x = Width / 2 - 3 * step;
                foreach (int height in new[] { 1, 3, 5, 2, 4, 3, 1 })
                {
                    graphics.DrawLine(pen, x, middle - height * step / 2, x, middle + height * step / 2);
                    x += step;
                }
                graphics.SmoothingMode = previous;
                top = (Height + Font.Height) / 2;
            }
            TextRenderer.DrawText(graphics, hint, Font, new Rectangle(0, top, Width, Font.Height + 4), UiTheme.MutedInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            if (Wave == null)
            {
                DrawPlaceholder(g);
                return;
            }
            var plot = Plot;
            int x1 = ToX(Math.Min(First + Window, Math.Max(First, Start)));
            int x2 = ToX(Math.Min(First + Window, Math.Max(First, End)));
            using var shade = new SolidBrush(UiTheme.Selection);
            using var grid = new Pen(UiTheme.Line);
            if (x1 < x2) g.FillRectangle(shade, x1, plot.Top, x2 - x1, plot.Height);
            int ticks = Math.Max(1, Math.Min(Math.Min(8, Window), plot.Width / Math.Max(80, Font.Height * 6)));
            int previousEnd = -1;
            for (int i = 0; i <= ticks; i++)
            {
                int x = plot.Left + i * plot.Width / ticks;
                double t = (First + Window * (double)i / ticks) / Wave.Rate;
                string stamp = Window < Wave.Rate / 100 ? $"#{FromX(x)}" :
                    Window < Wave.Rate / 10 ? $"{t * 1000:0.00} ms" : $"{t:0.000} s";
                int w = TextRenderer.MeasureText(stamp, Font).Width;
                int label = Math.Max(0, Math.Min(Width - w, x - w / 2));
                if (label > previousEnd)
                {
                    TextRenderer.DrawText(g, stamp, Font, new Point(label, Inset / 2), UiTheme.MutedInk);
                    previousEnd = label + w + 2;
                }
                g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
            }
            for (int channel = 0; channel < Wave.Channels; channel++)
            {
                using var pen = new Pen(channel == 0 ? UiTheme.Accent : Color.FromArgb(14, 128, 105));
                int height = plot.Height / Wave.Channels;
                int mid = plot.Top + channel * height + height / 2;
                g.DrawLine(grid, plot.Left, mid, plot.Right, mid);
                double scale = Math.Max(1, height - 8) / 65536.0;
                for (int x = 0; x < plot.Width; x++)
                {
                    int from = First + (int)((long)x * Window / plot.Width);
                    int until = First + (int)((long)(x + 1) * Window / plot.Width);
                    Range(Wave, channel, from, Math.Max(from + 1, until), out short low, out short high);
                    int top = mid - (int)Math.Round(high * scale), bottom = mid - (int)Math.Round(low * scale);
                    g.DrawLine(pen, x + plot.Left, top, x + plot.Left, Math.Max(top + 1, bottom));
                }
            }
            using var edge = new Pen(UiTheme.Accent, 2);
            if (Start >= First && Start <= First + Window) g.DrawLine(edge, x1, plot.Top, x1, plot.Bottom);
            if (End >= First && End <= First + Window) g.DrawLine(edge, x2, plot.Top, x2, plot.Bottom);
            if (Playhead >= First && Playhead <= First + Window)
            {
                using var position = new Pen(Color.OrangeRed, 2);
                g.DrawLine(position, ToX(Playhead), plot.Top, ToX(Playhead), plot.Bottom);
            }
        }
    }
}
