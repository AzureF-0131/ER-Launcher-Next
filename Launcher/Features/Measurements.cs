using System;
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
            var panel = Panel(0, 0, 100, 0);
            var family = new ComboBox { Name = "family", AccessibleName = Choose("类别", "Category"), DropDownStyle = ComboBoxStyle.DropDownList, Width = 148 };
            family.Items.AddRange(types);
            var from = new ComboBox { Name = "from", AccessibleName = Choose("原单位", "From"), DropDownStyle = ComboBoxStyle.DropDownList, Width = 102 };
            var to = new ComboBox { Name = "to", AccessibleName = Choose("目标单位", "To"), DropDownStyle = ComboBoxStyle.DropDownList, Width = 102 };
            var input = new TextBox { Name = "input", AccessibleName = Choose("数值", "Value"), Width = 170, Text = "1", MaxLength = 50 };
            var result = Label("");
            result.Name = "result";
            var font = new System.Drawing.Font("Consolas", 15, System.Drawing.FontStyle.Bold);
            result.Font = font;
            result.ForeColor = UiTheme.Accent;
            result.Disposed += (_, _) => font.Dispose();
            var note = Status("");
            var table = new ListView
            {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
                HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                MultiSelect = false, BorderStyle = BorderStyle.FixedSingle
            };
            table.Columns.Add(Choose("单位","Unit"), 145);
            table.Columns.Add(Choose("结果","Result"), 380, HorizontalAlignment.Right);
            table.Resize += (_, _) => table.Columns[1].Width = Math.Max(150,table.ClientSize.Width - table.Columns[0].Width - 28);
            string value = "";
            var copy = Button(Choose("复制数字","Copy value"), () => Copy(value));
            bool changing = false;
            void Update()
            {
                if (changing || from.SelectedIndex < 0 || to.SelectedIndex < 0) return;
                table.BeginUpdate();
                copy.Enabled = false;
                table.Items.Clear();
                result.Text = "—";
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
                    for (int i = 0; i < values.Length; i++)
                        table.Items.Add(new ListViewItem(new[] { options[i].Symbol, values[i] }));
                    table.Items[to.SelectedIndex].Selected = true;
                    value = values[to.SelectedIndex];
                    result.Text = value + "  " + to.Text;
                    copy.Enabled = true;
                    note.Text = Choose("双击任意行即可选择目标单位。显示最多 15 位有效数字。",
                        "Double-click a row to change the target. Results use up to 15 significant digits.");
                }
                catch (OverflowException) { note.Text = Choose("结果超出十进制范围。", "Result outside decimal range."); }
                finally { table.EndUpdate(); }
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
            table.DoubleClick += (_, _) => { if (table.SelectedIndices.Count == 1) to.SelectedIndex = table.SelectedIndices[0]; };
            var swap = Button(Choose("交换", "Swap"), () =>
            {
                changing = true;
                int old = to.SelectedIndex;
                to.SelectedIndex = from.SelectedIndex;
                from.SelectedIndex = old;
                changing = false;
                Update();
            });
            panel.Controls.Add(Row(family,input,from,swap,to), 0, 0);
            panel.Controls.Add(Row(result,copy),0,1);
            panel.Controls.Add(table,0,2);
            panel.Controls.Add(note,0,3);
            family.SelectedIndex = 7;
            return panel;
        }
    }
}
