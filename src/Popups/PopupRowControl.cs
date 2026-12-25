using System;
using System.Drawing;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    /// <summary>弹窗组中的一行，提供次数设置和编辑、复制、删除操作。</summary>
    internal sealed class PopupRowControl : UserControl
    {
        private readonly TextBox _countBox = new TextBox { TextAlign = HorizontalAlignment.Center };
        private readonly CheckBox _infiniteCheck = new CheckBox();
        private readonly Panel _infiniteHost = new Panel();
        private readonly Label _dragHandle = new Label();
        private readonly Label _indexLabel = new Label();
        private readonly TextBox _summaryLabel = new TextBox();
        private readonly Button _editButton = new Button();
        private readonly Button _copyButton = new Button();
        private readonly Button _deleteButton = new Button();

        private readonly float _scale;
        private readonly int _index;
        private bool _updating;
        private bool _dragging;
        private bool _suppressCountValidation;
        private bool _recordedCountEdit;
        private Point _dragStart;

        public PopupDefinition Popup { get; }

        public event EventHandler? EditRequested;
        public event EventHandler? CopyRequested;
        public event EventHandler? DeleteRequested;
        public event EventHandler? Changing;
        public event EventHandler? Changed;
        public event EventHandler? SelectionRequested;

        public PopupRowControl(PopupDefinition popup, int index, float scale, int rowHeight, Font font)
        {
            Popup = popup;
            _index = index;
            _scale = scale;
            Font = font;
            Height = rowHeight;
            Margin = new Padding(0);
            Padding = new Padding(0, S(4), 0, S(4));
            BackColor = SystemColors.Window;
            ForeColor = Ink;
            DoubleBuffered = true;

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 8,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Color.Transparent,
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(40)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(50)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(86)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LoopColumnWidth(Font, _scale)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(56)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, CopyColumnWidth(Font, _scale)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(64)));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            _dragHandle.Text = string.Empty;
            _dragHandle.TextAlign = ContentAlignment.MiddleCenter;
            _dragHandle.Dock = DockStyle.Fill;
            _dragHandle.Cursor = Cursors.SizeAll;
            _dragHandle.Margin = new Padding(0);
            _dragHandle.AccessibleName = UiStrings.DragToReorder;
            _dragHandle.Paint += DragHandlePaint;
            _dragHandle.MouseDown += DragHandleMouseDown;
            _dragHandle.MouseUp += DragHandleMouseUp;
            _dragHandle.MouseMove += DragHandleMouseMove;
            table.Controls.Add(_dragHandle, 0, 0);

            _indexLabel.Text = (index + 1).ToString();
            _indexLabel.TextAlign = ContentAlignment.MiddleCenter;
            _indexLabel.Dock = DockStyle.Fill;
            _indexLabel.Margin = new Padding(0);
            table.Controls.Add(_indexLabel, 1, 0);

            _summaryLabel.Text = popup.GetShortDisplayText();
            _summaryLabel.ReadOnly = true;
            _summaryLabel.BorderStyle = BorderStyle.None;
            _summaryLabel.BackColor = SystemColors.Window;
            _summaryLabel.ForeColor = Ink;
            _summaryLabel.TabStop = false;
            _summaryLabel.WordWrap = false;
            _summaryLabel.AutoSize = false;
            _summaryLabel.Height = Math.Max(S(20), _summaryLabel.PreferredHeight);
            _summaryLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _summaryLabel.Margin = new Padding(S(6), 0, S(6), 0);
            var summaryTip = new ToolTip();
            summaryTip.SetToolTip(_summaryLabel, popup.GetDisplayText());
            table.Controls.Add(_summaryLabel, 2, 0);

            _countBox.KeyPress += CountBoxKeyPress;
            _countBox.Leave += (_, _) =>
            {
                ValidateCount();
                _recordedCountEdit = false;
            };
            _countBox.TextChanged += CountBoxTextChanged;
            var countField = NewPathField(_countBox, UiStrings.Repeats);
            countField.Margin = new Padding(S(4), S(4), S(4), S(4));
            table.Controls.Add(countField, 3, 0);

            _infiniteCheck.Text = UiStrings.LoopForever;
            _infiniteCheck.AutoSize = true;
            _infiniteCheck.Margin = new Padding(0);
            _infiniteCheck.CheckedChanged += InfiniteCheckChanged;
            _infiniteCheck.Click += (_, _) => this.RecordAction(_infiniteCheck.Checked
                ? LauncherAction.EnableLoop : LauncherAction.DisableLoop);
            _infiniteCheck.SizeChanged += (_, _) => CenterInfiniteCheck();
            _infiniteHost.Dock = DockStyle.Fill;
            _infiniteHost.Margin = new Padding(0);
            _infiniteHost.BackColor = Color.Transparent;
            _infiniteHost.Controls.Add(_infiniteCheck);
            _infiniteHost.Resize += (_, _) => CenterInfiniteCheck();
            _infiniteHost.Layout += (_, _) => CenterInfiniteCheck();
            table.Controls.Add(_infiniteHost, 4, 0);

            _editButton.Text = UiStrings.Edit;
            StyleButton(_editButton, height: S(28), horizontalPadding: S(4));
            _editButton.Anchor = AnchorStyles.None;
            _editButton.Margin = new Padding(0);
            _editButton.Click += (_, _) => EditRequested?.Invoke(this, EventArgs.Empty);
            table.Controls.Add(_editButton, 5, 0);

            _copyButton.Text = UiStrings.Duplicate;
            _copyButton.AccessibleName = UiStrings.DuplicatePopup;
            StyleButton(_copyButton, height: S(28), horizontalPadding: S(4));
            _copyButton.Anchor = AnchorStyles.None;
            _copyButton.Margin = new Padding(0);
            _copyButton.Click += (_, _) => CopyRequested?.Invoke(this, EventArgs.Empty);
            table.Controls.Add(_copyButton, 6, 0);

            _deleteButton.Text = UiStrings.Delete;
            StyleButton(_deleteButton, height: S(28), horizontalPadding: S(4));
            _deleteButton.Anchor = AnchorStyles.None;
            _deleteButton.Margin = new Padding(0);
            _deleteButton.Click += (_, _) => DeleteRequested?.Invoke(this, EventArgs.Empty);
            table.Controls.Add(_deleteButton, 7, 0);

            Controls.Add(table);
            Enter += (_, _) => SelectionRequested?.Invoke(this, EventArgs.Empty);
            foreach (Control target in new Control[]
                     { this, table, _indexLabel, _summaryLabel, _dragHandle, countField, _countBox, _infiniteHost, _infiniteCheck,
                         _editButton, _copyButton, _deleteButton })
            {
                target.MouseDown += (_, e) =>
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        SelectionRequested?.Invoke(this, EventArgs.Empty);
                    }
                };
            }
            ApplyState();
            CenterInfiniteCheck();
        }

        public void SelectRow(bool selected)
        {
            BackColor = _summaryLabel.BackColor = selected ? Selection : SystemColors.Window;
            ForeColor = _summaryLabel.ForeColor = selected ? SelectionText : Ink;
            _dragHandle.ForeColor = selected ? SelectionText : MutedInk;
            _dragHandle.Invalidate();
        }

        private void CenterInfiniteCheck()
        {
            if (_infiniteHost.ClientSize.Width <= 0)
            {
                return;
            }

            _infiniteCheck.Location = new Point(
                Math.Max(0, (_infiniteHost.ClientSize.Width - _infiniteCheck.Width) / 2),
                Math.Max(0, (_infiniteHost.ClientSize.Height - _infiniteCheck.Height) / 2));
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            CenterInfiniteCheck();
        }

        private int S(float value)
        {
            return Math.Max(1, (int)Math.Round(value * _scale));
        }

        public static int LoopColumnWidth(Font font, float scale) =>
            Math.Max((int)Math.Round(95 * scale), TextRenderer.MeasureText(UiStrings.LoopForever, font).Width + (int)Math.Ceiling(24 * scale));

        public static int CopyColumnWidth(Font font, float scale) =>
            Math.Max((int)Math.Round(56 * scale), TextRenderer.MeasureText(UiStrings.Duplicate, font).Width + (int)Math.Ceiling(24 * scale));

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Line);
            e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }

        private void ApplyState()
        {
            _updating = true;
            _infiniteCheck.Checked = Popup.Infinite;
            _countBox.Text = Popup.Infinite ? "∞" : Math.Max(1, Popup.RepeatCount).ToString();
            _countBox.Enabled = !Popup.Infinite;
            _updating = false;
        }

        private void InfiniteCheckChanged(object? sender, EventArgs e)
        {
            if (_updating)
            {
                return;
            }

            Changing?.Invoke(this, EventArgs.Empty);
            Popup.Infinite = _infiniteCheck.Checked;
            if (Popup.Infinite)
            {
                Popup.RepeatCount = 1;
            }

            _updating = true;
            _countBox.Text = Popup.Infinite ? "∞" : "1";
            _countBox.Enabled = !Popup.Infinite;
            _updating = false;

            if (!Popup.Infinite)
            {
                Popup.RepeatCount = 1;
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void CountBoxKeyPress(object? sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
            {
                e.Handled = true;
            }
        }

        private void CountBoxTextChanged(object? sender, EventArgs e)
        {
            if (_updating || Popup.Infinite)
            {
                return;
            }
            if (int.TryParse(_countBox.Text, out int count) && count >= 1 && count != Popup.RepeatCount)
            {
                if (!_recordedCountEdit)
                {
                    Changing?.Invoke(this, EventArgs.Empty);
                    _recordedCountEdit = true;
                }
                Popup.RepeatCount = count;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private void ValidateCount()
        {
            if (Popup.Infinite || _suppressCountValidation)
            {
                return;
            }

            if (!int.TryParse(_countBox.Text, out int count) || count < 1)
            {
                count = Math.Max(1, Popup.RepeatCount);
            }

            Popup.RepeatCount = count;
            _countBox.Text = count.ToString();
        }

        private void DragHandlePaint(object? sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int lineWidth = S(14);
            int gap = S(5);
            int thickness = Math.Max(2, S(2));
            int centerX = _dragHandle.Width / 2;
            int centerY = _dragHandle.Height / 2;
            using var pen = new Pen(_dragHandle.ForeColor, thickness)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Flat,
                EndCap = System.Drawing.Drawing2D.LineCap.Flat,
            };
            for (int i = -1; i <= 1; i++)
            {
                int y = centerY + i * gap;
                e.Graphics.DrawLine(
                    pen,
                    centerX - lineWidth / 2,
                    y,
                    centerX + lineWidth / 2,
                    y);
            }
        }

        private void DragHandleMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            // 拖拽开始时先提交输入框里的文字，避免随后的 Leave 事件读到中间状态。
            ValidateCount();
            _suppressCountValidation = true;
            _dragStart = e.Location;
            _dragging = true;
        }

        private void DragHandleMouseUp(object? sender, MouseEventArgs e)
        {
            _suppressCountValidation = false;
            _dragging = false;
        }

        private void DragHandleMouseMove(object? sender, MouseEventArgs e)
        {
            if (!_dragging || e.Button != MouseButtons.Left)
            {
                return;
            }
            if (Math.Abs(e.X - _dragStart.X) < 6 && Math.Abs(e.Y - _dragStart.Y) < 6)
            {
                return;
            }

            _dragging = false;
            try
            {
                DoDragDrop(_index, DragDropEffects.Move);
            }
            finally
            {
                _suppressCountValidation = false;
            }
        }
    }
}
