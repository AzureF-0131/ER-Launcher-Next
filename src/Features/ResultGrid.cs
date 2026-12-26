using System;
using System.Collections;
using System.Drawing;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    // Virtual mode avoids allocating a control per result.
    internal sealed class ResultGrid : DataGridView
    {
        private object[][] _rows = Array.Empty<object[]>();
        private int _sortColumn = -1;
        private bool _descending;
        public string Hint { get; set; } = "";
        public object[]? Selected => CurrentCell is { } cell && cell.RowIndex >= 0 &&
            cell.RowIndex < _rows.Length ? _rows[cell.RowIndex] : null;

        public ResultGrid()
        {
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToResizeRows = false;
            MultiSelect = false;
            ReadOnly = VirtualMode = true;
            SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            BorderStyle = BorderStyle.None;
            RowHeadersVisible = false;
            BackgroundColor = SystemColors.Window;
            GridColor = UiTheme.Line;
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            EnableHeadersVisualStyles = false;
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            ColumnHeadersDefaultCellStyle.BackColor = UiTheme.Canvas;
            ColumnHeadersDefaultCellStyle.ForeColor = UiTheme.Ink;
            ColumnHeadersDefaultCellStyle.SelectionBackColor = UiTheme.Canvas;
            ColumnHeadersDefaultCellStyle.SelectionForeColor = UiTheme.Ink;
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
            DefaultCellStyle.Padding = new Padding(5, 0, 5, 0);
            DefaultCellStyle.ForeColor = UiTheme.Ink;
            DefaultCellStyle.SelectionBackColor = UiTheme.Selection;
            DefaultCellStyle.SelectionForeColor = UiTheme.SelectionText;
            ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
            RowTemplate.Height = Font.Height + 14;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            RowTemplate.Height = Font.Height + 14;
            int selected = CurrentCell?.RowIndex ?? -1;
            if (RowCount > 0) RowCount = 0;
            ShowRows(_rows);
            if (selected >= 0 && selected < RowCount) CurrentCell = this[0, selected];
        }

        public void Configure(params (string title, int weight)[] headers)
        {
            ShowRows(Array.Empty<object[]>());
            Columns.Clear();
            foreach (var header in headers)
            {
                Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = header.title,
                    SortMode = DataGridViewColumnSortMode.Programmatic,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    MinimumWidth = 72,
                    FillWeight = header.weight,
                });
            }
        }

        public void ShowRows(object[][] values)
        {
            if (_sortColumn >= 0) Columns[_sortColumn].HeaderCell.SortGlyphDirection = SortOrder.None;
            _sortColumn = -1;
            _rows = values;
            RowCount = _rows.Length;
            if (RowCount > 0)
            {
                CurrentCell = Rows[0].Cells[0];
                if (DisplayedRowCount(true) > 0) FirstDisplayedScrollingRowIndex = 0;
            }
            Invalidate();
        }

        private static string Display(object value) => value?.ToString() ?? "";

        protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex >= 0 && e.RowIndex < _rows.Length && e.ColumnIndex >= 0)
                e.Value = Display(_rows[e.RowIndex][e.ColumnIndex]);
            base.OnCellValueNeeded(e);
        }

        protected override void OnCellToolTipTextNeeded(DataGridViewCellToolTipTextNeededEventArgs e)
        {
            if (e.RowIndex >= 0 && e.RowIndex < _rows.Length && e.ColumnIndex >= 0)
            {
                e.ToolTipText = Display(_rows[e.RowIndex][e.ColumnIndex]);
            }
            base.OnCellToolTipTextNeeded(e);
        }

        protected override void OnColumnHeaderMouseClick(DataGridViewCellMouseEventArgs e)
        {
            if (e.ColumnIndex >= 0 && _rows.Length > 0 &&
                Columns[e.ColumnIndex].SortMode != DataGridViewColumnSortMode.NotSortable)
            {
                if (_sortColumn >= 0) Columns[_sortColumn].HeaderCell.SortGlyphDirection = SortOrder.None;
                _descending = _sortColumn == e.ColumnIndex && !_descending;
                _sortColumn = e.ColumnIndex;
                var selected = Selected;
                int direction = _descending ? -1 : 1;
                Array.Sort(_rows, (a, b) => direction * Comparer.DefaultInvariant.Compare(a[_sortColumn], b[_sortColumn]));
                Columns[_sortColumn].HeaderCell.SortGlyphDirection = _descending ? SortOrder.Descending : SortOrder.Ascending;
                if (selected != null) CurrentCell = Rows[Array.IndexOf(_rows, selected)].Cells[0];
                if (DisplayedRowCount(true) > 0) FirstDisplayedScrollingRowIndex = 0;
                Invalidate();
            }
            base.OnColumnHeaderMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (RowCount != 0 || Hint.Length == 0) return;
            var area = new Rectangle(12, ColumnHeadersHeight, Width - 24, Height - ColumnHeadersHeight);
            if (area.Width <= 0 || area.Height <= 0) return;
            TextRenderer.DrawText(e.Graphics, Hint, Font, area, UiTheme.MutedInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }
}
