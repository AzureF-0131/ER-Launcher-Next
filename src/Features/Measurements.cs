using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class Measurement
    {
        public string Symbol { get; }
        private readonly decimal _scale;
        private readonly decimal _origin;
        public Measurement(string symbol, decimal scale, decimal origin = 0)
        {
            Symbol = symbol;
            _scale = scale;
            _origin = origin;
        }
        public decimal ToBase(decimal amount) => (amount - _origin) * _scale;
        public decimal FromBase(decimal amount) => amount / _scale + _origin;
        public override string ToString() => Symbol;
    }

    internal static class Measurements
    {
        public static Measurement[][] Units() => new[]
        {
            new Measurement[] { new("mm", .001m), new("cm", .01m), new("m", 1), new("km", 1000),
                new("in", .0254m), new("ft", .3048m), new("yd", .9144m), new("mi", 1609.344m), new("nmi", 1852) },
            new Measurement[] { new("mm²", .000001m), new("cm²", .0001m), new("m²", 1), new("km²", 1000000),
                new("ha",10000), new("in²", .00064516m), new("ft²", .09290304m), new("acre",4046.8564224m) },
            new Measurement[] { new("mL", .001m), new("L", 1), new("m³", 1000), new("cm³", .001m),
                new("US gal",3.785411784m), new("UK gal",4.54609m), new("US fl oz", .0295735295625m) },
            new Measurement[] { new("mg", .000001m), new("g",.001m), new("kg", 1), new("t",1000),
                new("lb", .45359237m), new("oz", .028349523125m) },
            new Measurement[] { new("°C", 1), new("°F", 5m/9m, 32), new("K", 1, 273.15m) },
            new Measurement[] { new("m/s", 1), new("km/h", 1m/3.6m), new("mph", .44704m), new("kn", 1852m / 3600) },
            new Measurement[] { new("ns", .000000001m), new("µs",.000001m), new("ms",.001m), new("s",1),
                new("min",60), new("h",3600), new(Choose("天","days"),86400), new(Choose("周","weeks"),604800) },
            new Measurement[] { new("bit",.125m), new("B",1), new("kB",1000), new("MB",1000000),
                new("GB",1000000000), new("TB",1000000000000m), new("KiB",1024), new("MiB",1048576),
                new("GiB",1073741824), new("TiB",1099511627776m) },
            new Measurement[] { new("bit/s",.125m), new("kbit/s",125), new("Mbit/s",125000), new("Gbit/s",125000000),
                new("B/s",1), new("kB/s",1000), new("MB/s",1000000), new("KiB/s",1024), new("MiB/s",1048576) },
            new Measurement[] { new("Hz",1), new("kHz",1000), new("MHz",1000000), new("GHz",1000000000), new("rpm",1m/60m) },
            new Measurement[] { new("°", 1), new("rad", 180m / (decimal)Math.PI), new("gon", .9m), new("turn", 360) }
        };

        public static Control Create()
        {
            var types = new[]
            {
                Choose("长度","Length"), Choose("面积","Area"), Choose("体积","Volume"), Choose("质量","Mass"),
                Choose("温度","Temperature"), Choose("速度","Speed"), Choose("时间","Time"), Choose("存储容量","Storage"),
                Choose("传输速度","Transfer rate"), Choose("频率","Frequency"), Choose("角度","Angle")
            };
            var families = Units();
            var page = new ToolPage();
            var layout = Columns(46, 54);
            var left = Panel(0, 100);
            left.Margin = new Padding(0, 0, 12, 0);
            var family = Dropdown("family", Choose("类别", "Category"));
            family.Items.AddRange(types);
            var from = Dropdown("from", Choose("原单位", "From"));
            var to = Dropdown("to", Choose("目标单位", "To"));
            var input = new TextBox { Name = "input", Text = "1", MaxLength = 50 };
            var result = Label("");
            result.Name = "result";
            result.Dock = DockStyle.Fill;
            result.AutoSize = false;
            result.TextAlign = ContentAlignment.TopLeft;
            var font = new Font("Consolas", 16, FontStyle.Bold);
            result.Font = font;
            result.ForeColor = UiTheme.Accent;
            result.Disposed += (_, _) => font.Dispose();
            var note = Status("");
            var original = Status("");
            original.AutoSize = false;
            original.Dock = DockStyle.Fill;
            original.AutoEllipsis = true;
            original.TextAlign = ContentAlignment.BottomLeft;
            var table = new ResultGrid { Name = "conversions" };
            table.Configure((Choose("单位", "Unit"), 32), (Choose("换算值", "Value"), 68));
            table.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            table.Columns[1].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            foreach (DataGridViewColumn column in table.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            string value = "";
            var copy = Button(Choose("复制数字","Copy value"), () => Copy(value), true);
            bool changing = false;
            void Update()
            {
                if (changing || from.SelectedIndex < 0 || to.SelectedIndex < 0) return;
                copy.Enabled = false;
                table.ShowRows(Array.Empty<object[]>());
                result.Text = "—";
                original.Text = "";
                note.ForeColor = UiTheme.UseSystemColors ? UiTheme.Ink : Color.Firebrick;
                try
                {
                    const NumberStyles style = NumberStyles.Float;
                    if (!decimal.TryParse(input.Text, style, CultureInfo.InvariantCulture, out var number) &&
                        !decimal.TryParse(input.Text, style, CultureInfo.CurrentCulture, out number))
                    {
                        note.Text = Choose("请输入有效数值。","Enter a number.");
                        return;
                    }
                    var options = families[family.SelectedIndex];
                    decimal basis = options[from.SelectedIndex].ToBase(number);
                    if (family.SelectedIndex == 4 && basis < -273.15m)
                    {
                        note.Text = Choose("温度不能低于绝对零度。","Temperature is below absolute zero.");
                        return;
                    }
                    string[] values = options.Select(m => m.FromBase(basis).ToString("G15",CultureInfo.InvariantCulture)).ToArray();
                    table.ShowRows(options.Select((unit, i) => new object[] { unit.Symbol, values[i] }).ToArray());
                    table.CurrentCell = table[0, to.SelectedIndex];
                    value = values[to.SelectedIndex];
                    original.Text = input.Text.Trim() + "  " + from.Text + "  =";
                    result.Text = value + "  " + to.Text;
                    copy.Enabled = true;
                    note.ForeColor = UiTheme.MutedInk;
                    note.Text = Choose("换算结果最多保留 15 位有效数字。", "Results use up to 15 significant digits.");
                }
                catch (OverflowException) { note.Text = Choose("结果超出十进制范围。", "Result outside decimal range."); }
            }
            family.SelectedIndexChanged += (_, _) =>
            {
                changing = true;
                from.Items.Clear();
                to.Items.Clear();
                var options = families[family.SelectedIndex];
                from.Items.AddRange(options);
                to.Items.AddRange(options);
                from.SelectedIndex = family.SelectedIndex == 7 ? 8 : 0;
                to.SelectedIndex = family.SelectedIndex == 7 ? 4 : 1;
                changing = false;
                Update();
            };
            from.SelectedIndexChanged += (_, _) => Update();
            to.SelectedIndexChanged += (_, _) => Update();
            input.TextChanged += (_, _) => Update();
            table.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) to.SelectedIndex = e.RowIndex; };
            var swap = Button(Choose("交换", "Swap"), () =>
            {
                changing = true;
                int old = to.SelectedIndex;
                to.SelectedIndex = from.SelectedIndex;
                from.SelectedIndex = old;
                changing = false;
                Update();
            });
            var settings = Section(Choose("换算设置", "Conversion"), Choose("实时换算", "Live conversion"), 0);
            var fields = Columns(0, 100, 0);
            fields.AutoSize = true;
            fields.RowCount = 4;
            fields.RowStyles.Clear();
            void Field(int row, string caption, Control control)
            {
                fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var label = Status(caption);
                label.Margin = new Padding(4, 12, 18, 12);
                fields.Controls.Add(label, 0, row);
                fields.Controls.Add(control, 1, row);
                if (row < 2) fields.SetColumnSpan(control, 2);
            }
            Field(0, family.AccessibleName!, family);
            var amount = Choose("数值", "Value");
            Field(1, amount, Input(input, amount));
            Field(2, from.AccessibleName!, from);
            Field(3, to.AccessibleName!, to);
            swap.Anchor = AnchorStyles.None;
            swap.Margin = new Padding(8, 3, 3, 3);
            fields.Controls.Add(swap, 2, 2);
            fields.SetRowSpan(swap, 2);
            settings.Controls.Add(fields, 0, 1);
            var answer = Section(Choose("换算结果", "Result"), copy, 100);
            answer.Margin = new Padding(0, 12, 0, 0);
            var readout = Panel(46, 54);
            readout.Padding = new Padding(12, 4, 12, 4);
            readout.BackColor = UiTheme.Canvas;
            readout.Margin = new Padding(3);
            readout.Controls.Add(original, 0, 0);
            readout.Controls.Add(result, 0, 1);
            answer.Controls.Add(readout, 0, 1);
            var conversions = Section(Choose("全部单位", "All units"),
                Choose("双击一行设为目标单位", "Double-click a row to set the target"), 100);
            conversions.Controls.Add(table, 0, 1);
            left.Controls.Add(settings, 0, 0);
            left.Controls.Add(answer, 0, 1);
            layout.Controls.Add(left, 0, 0);
            layout.Controls.Add(conversions, 1, 0);
            page.Controls.Add(layout);
            page.SetFooter(note);
            family.SelectedIndex = 7;
            return page;
        }
    }
}
