using System;
using System.Drawing;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    internal sealed class CppPopupRenameDialog : Form
    {
        public CppPopupRenameDialog(Form owner, string oldName, string newName, CppPopupRename rename)
        {
            Text = UiStrings.RenamePopupCall;
            Font = owner.Font;
            BackColor = Canvas;
            ForeColor = Ink;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            float scale = DpiHelper.GetScale(owner.Handle);
            int Pixels(int value) => (int)Math.Round(value * scale);
            Rectangle work = Screen.FromControl(owner).WorkingArea;
            ClientSize = new Size(Math.Min(Pixels(650), work.Width - Pixels(32)),
                Math.Min(Pixels(rename.CallCount == 0 ? 200 : 365), work.Height - Pixels(50)));

            var layout = NewPanel(1);
            layout.Padding = new Padding(Pixels(14));
            layout.RowCount = rename.CallCount == 0 ? 2 : 3;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var summary = SectionHeader($"{oldName} → {newName}", string.Empty);
            summary.MaximumSize = new Size(Math.Max(1, ClientSize.Width - layout.Padding.Horizontal - Pixels(12)), 0);
            layout.Controls.Add(summary, 0, 0);

            if (rename.CallCount > 0)
            {
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.Controls.Add(new TextBox
                {
                    Dock = DockStyle.Fill, Multiline = true, WordWrap = false, ReadOnly = true,
                    ScrollBars = ScrollBars.Both, BackColor = SystemColors.Window,
                    Text = rename.PreviewLines(), Font = new Font("Consolas", 9F), AccessibleName = UiStrings.RenameAffectedLines,
                }, 0, 1);
            }

            var footer = NewPanel(1);
            footer.AutoSize = true;
            footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var note = NewLabel(rename.CallCount == 0 ? UiStrings.RenameNoCalls : UiStrings.RenameCallCount(rename.CallCount, rename.Lines.Count));
            note.MaximumSize = summary.MaximumSize;
            note.ForeColor = MutedInk;
            note.Margin = new Padding(Pixels(4), Pixels(8), Pixels(4), Pixels(8));
            footer.Controls.Add(note, 0, 0);
            var apply = new Button { Text = UiStrings.RenameApply, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = UiStrings.Cancel, DialogResult = DialogResult.Cancel };
            apply.BindAction(LauncherAction.ApplyRename);
            cancel.BindAction(LauncherAction.CancelRename);
            StyleButton(apply, primary: true, height: Pixels(30), horizontalPadding: Pixels(10));
            StyleButton(cancel, height: Pixels(30), horizontalPadding: Pixels(10));
            var buttons = NewButtons(apply, cancel);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            footer.Controls.Add(buttons, 0, 1);
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(footer, 0, layout.RowCount - 1);
            Controls.Add(layout);
            AcceptButton = apply;
            CancelButton = cancel;
            ActiveControl = cancel;
        }
    }
}
