using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm
    {
        private const string ProjectRepositoryUrl = "https://github.com/AzureF-0131/ER-Launcher-Next";
        private readonly ToolStripMenuItem _editMenu = new ToolStripMenuItem(UiStrings.EditMenu) { Enabled = false };
        private readonly ToolStripMenuItem _generateMenu = new ToolStripMenuItem(UiStrings.GenerateMenu) { Enabled = false };
        private Action? _updatePopupMenuActions;
        private string? _executableIcon;

        private void ConfigureWorkflowMenus(ProjectMode mode)
        {
            bool cppFlow = mode == ProjectMode.CppFlow;
            bool CanEdit() => !cppFlow || !_flowPage.IsCompiling;
            int SelectedIndex() => cppFlow ? _flowPage.SelectedPopupIndex : _selectedSequenceIndex;

            void ForSelected(Action<int> action)
            {
                int index = SelectedIndex();
                if (CanEdit() && index >= 0 && index < _popups.Count)
                {
                    action(index);
                }
            }

            var add = new ToolStripMenuItem(UiStrings.AddPopupMenuItem, null, (_, _) => AddPopup(editCallName: cppFlow),
                Keys.Control | Keys.Shift | Keys.A);
            var edit = new ToolStripMenuItem(UiStrings.EditPopupMenuItem, null, (_, _) => ForSelected(index => EditPopup(index, cppFlow)));
            var copy = new ToolStripMenuItem(UiStrings.DuplicatePopup, null, (_, _) => ForSelected(CopyPopup),
                Keys.Control | Keys.Shift | Keys.D);
            var delete = new ToolStripMenuItem(UiStrings.DeletePopupMenuItem, null, (_, _) => ForSelected(DeletePopup));
            var undoList = new ToolStripMenuItem(UiStrings.UndoPopupList, null, (_, _) => RestorePopupList(redo: false))
                { ShortcutKeyDisplayString = "Ctrl+Z" };
            var redoList = new ToolStripMenuItem(UiStrings.RedoPopupList, null, (_, _) => RestorePopupList(redo: true))
                { ShortcutKeyDisplayString = "Ctrl+Y" };
            var replace = CreateReplaceItem();
            _editMenu.DropDownItems.AddRange(new ToolStripItem[] { add, edit, copy, delete, replace, new ToolStripSeparator(), undoList, redoList });
            ToolStripMenuItem? openInEditor = null;

            void UpdatePopupActions()
            {
                int index = SelectedIndex();
                add.Enabled = CanEdit();
                replace.Enabled = CanReplacePopupText;
                if (openInEditor != null) openInEditor.Enabled = _flowPage.CanOpenInEditor;
                edit.Enabled = copy.Enabled = delete.Enabled = add.Enabled && index >= 0 && index < _popups.Count;
                undoList.Enabled = CanEdit() && _popupUndo.Count > 0;
                redoList.Enabled = CanEdit() && _popupRedo.Count > 0;
            }

            _updatePopupMenuActions = UpdatePopupActions;
            _editMenu.DropDownOpening += (_, _) => UpdatePopupActions();
            _flowPage.CompilingChanged += (_, _) => UpdatePopupActions();
            const Keys generateShortcut = Keys.Control | Keys.Shift | Keys.B;
            if (cppFlow)
            {
                _flowPage.PopupSelectionChanged += (_, _) => UpdatePopupActions();
                _flowPage.ProjectChanged += (_, _) => UpdatePopupActions();
                _flowPage.AddCodeMenuItems(_editMenu);
                openInEditor = new ToolStripMenuItem(UiStrings.OpenInEditor, null, (_, _) => _flowPage.OpenInEditor(),
                    Keys.Control | Keys.Alt | Keys.E) { Name = "openInEditor" };
                _editMenu.DropDownItems.Add(openInEditor);
                _flowPage.AddBuildMenuItems(_generateMenu.DropDownItems, generateShortcut);
            }
            else
            {
                _generateMenu.DropDownItems.Add(MenuItemForButton(_generateButton, generateShortcut));
            }
            _generateMenu.DropDownItems.Add(new ToolStripSeparator());
            _generateMenu.DropDownItems.Add(CreateExecutableIconMenu());
            UpdatePopupActions();
            _editMenu.Enabled = _generateMenu.Enabled = true;
        }

        private ToolStripMenuItem CreateExecutableIconMenu()
        {
            var menu = new ToolStripMenuItem(UiStrings.ExecutableIcon);
            var choose = new ToolStripMenuItem(UiStrings.ChooseIco, null, (_, _) =>
            {
                this.RecordAction(LauncherAction.ChooseExeIcon);
                if (IconFile.Choose(this) is string icon && icon != _executableIcon)
                {
                    _executableIcon = icon;
                    MarkProjectChanged();
                }
            });
            var reset = new ToolStripMenuItem(UiStrings.ResetExecutableIcon, null, (_, _) =>
            {
                this.RecordAction(LauncherAction.ResetExeIcon);
                _executableIcon = null;
                MarkProjectChanged();
            });
            menu.DropDownItems.AddRange(new[] { choose, reset });
            menu.DropDownOpening += (_, _) => reset.Enabled = _executableIcon is not null;
            _flowPage.CompilingChanged += (_, _) => menu.Enabled = !_flowPage.IsCompiling;
            return menu;
        }

        private ToolStripMenuItem CreateLanguageMenu()
        {
            var language = new ToolStripMenuItem(UiStrings.LanguageMenu);
            var dropdown = new ToolStripDropDownMenu
            {
                ShowImageMargin = false,
                ShowCheckMargin = true,
                Renderer = new LanguageMenuRenderer(),
            };
            language.DropDown = dropdown;
            language.Disposed += (_, _) => dropdown.Dispose();
            AddLanguage(UiStrings.FollowSystemLanguage, LanguagePreference.System);
            AddLanguage(UiStrings.SimplifiedChineseLanguage, LanguagePreference.SimplifiedChinese);
            AddLanguage(UiStrings.EnglishLanguage, LanguagePreference.English);
            return language;

            void AddLanguage(string label, LanguagePreference preference)
            {
                var item = new ToolStripMenuItem(label, null, (_, _) =>
                {
                    this.RecordAction(preference switch
                    {
                        LanguagePreference.SimplifiedChinese => LauncherAction.LanguageChinese,
                        LanguagePreference.English => LauncherAction.LanguageEnglish,
                        _ => LauncherAction.LanguageSystem,
                    });
                    if (preference == UiLanguage.Preference) return;
                    if (UiLanguage.TrySavePreference(preference))
                    {
                        MessageBox.Show(this, UiStrings.RestartForLanguage, UiStrings.LanguageTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show(this, UiStrings.LanguageSaveFailed, UiStrings.LanguageTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }) { Checked = preference == UiLanguage.Preference };
                language.DropDownOpening += (_, _) => item.Checked = preference == UiLanguage.Preference;
                language.DropDownItems.Add(item);
            }
        }

        private sealed class LanguageMenuRenderer : ToolStripProfessionalRenderer
        {
            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle area = e.ImageRectangle;
                int diameter = Math.Max(3, Math.Min(area.Width, area.Height) * 2 / 5);
                Color color = SystemInformation.HighContrast && e.Item.Selected ? SystemColors.HighlightText : Ink;
                using var brush = new SolidBrush(color);
                SmoothingMode previous = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillEllipse(brush, area.X + (area.Width - diameter) / 2,
                    area.Y + (area.Height - diameter) / 2, diameter, diameter);
                e.Graphics.SmoothingMode = previous;
            }
        }

        private ToolStripMenuItem CreateHelpMenu()
        {
            var help = new ToolStripMenuItem(UiStrings.HelpMenu);
            var about = new ToolStripMenuItem(UiStrings.AboutMenuItem, null, (_, _) =>
            {
                this.RecordAction(LauncherAction.About);
                using Form dialog = CreateAboutDialog();
                dialog.ShowDialog(this);
            });
            var repository = new ToolStripMenuItem(UiStrings.OpenGitHubRepository, null, Command(LauncherAction.Repository, () => OpenProjectRepository(this)))
            {
                ToolTipText = ProjectRepositoryUrl,
            };
            help.DropDown.ShowItemToolTips = true;
            help.DropDownItems.AddRange(new ToolStripItem[] { about, repository });
            return help;
        }

        private Form CreateAboutDialog()
        {
            float scale = DpiHelper.GetScale(Handle);
            int Pixels(int value) => (int)Math.Round(value * scale);
            var dialog = new Form
            {
                Text = UiStrings.AboutTitle, Icon = Icon, Font = Font,
                StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
                AutoScaleMode = AutoScaleMode.None, AutoScroll = true, BackColor = Canvas, ForeColor = Ink,
                ClientSize = new Size(Pixels(480), Pixels(270)),
            };
            var layout = NewPanel(1);
            layout.Dock = DockStyle.Top;
            layout.AutoSize = true;
            layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.Padding = new Padding(Pixels(16));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var card = NewSection();
            card.AutoSize = true;
            card.Margin = new Padding(0);
            card.Padding = new Padding(Pixels(12));
            for (int index = 0; index < 4; index++)
            {
                card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            var heading = NewLabel(UiStrings.LauncherName);
            heading.Name = "heading";
            heading.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            heading.Margin = new Padding(0, 0, 0, Pixels(8));
            card.Controls.Add(heading, 0, 0);
            var description = NewLabel(UiStrings.LauncherDescription);
            description.Name = "description";
            description.MaximumSize = new Size(Pixels(410), 0);
            description.Margin = new Padding(0, 0, 0, Pixels(10));
            card.Controls.Add(description, 0, 1);
            var details = NewPanel(2);
            details.AutoSize = true;
            details.Margin = new Padding(0, 0, 0, Pixels(10));
            details.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddDetail("version", UiStrings.BuildVersion, LauncherVersion());
            AddDetail("maintainers", UiStrings.Maintainers, "AzureF-0131");
            AddDetail("license", UiStrings.License, "MIT");
            AddDetail("runtime", UiStrings.Runtime, "Windows x64 · .NET Framework 4.8");
            card.Controls.Add(details, 0, 2);
            var link = new LinkLabel
            {
                Name = "repository",
                Text = ProjectRepositoryUrl, AccessibleName = UiStrings.OpenGitHubRepository, AutoSize = true,
                LinkColor = UseSystemColors ? SystemColors.HotTrack : Accent, Margin = new Padding(0),
            };
            link.LinkClicked += (_, _) => OpenProjectRepository(dialog);
            card.Controls.Add(link, 0, 3);

            var close = new Button { Text = UiStrings.Close, DialogResult = DialogResult.Cancel };
            StyleButton(close, height: Pixels(30));
            var footer = NewButtons(close);
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.Margin = new Padding(0, Pixels(8), 0, 0);
            layout.Controls.Add(card, 0, 0);
            layout.Controls.Add(footer, 0, 1);
            dialog.Controls.Add(layout);
            int width = dialog.ClientSize.Width;
            int contentHeight = layout.GetPreferredSize(new Size(width, 0)).Height;
            int availableHeight = Screen.FromControl(this).WorkingArea.Height - Pixels(45);
            dialog.ClientSize = new Size(width, Math.Min(contentHeight, availableHeight));
            dialog.CancelButton = close;
            Gestures.Attach(dialog);
            return dialog;

            void AddDetail(string name, string title, string text)
            {
                int row = details.RowStyles.Count;
                details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var caption = NewLabel(title);
                caption.Name = name + "Caption";
                caption.Margin = new Padding(0, Pixels(2), Pixels(14), Pixels(2));
                caption.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                var value = NewLabel(text);
                value.Name = name;
                value.Margin = new Padding(0, Pixels(2), 0, Pixels(2));
                value.MaximumSize = new Size(Pixels(338), 0);
                details.Controls.Add(caption, 0, row);
                details.Controls.Add(value, 1, row);
            }
        }

        private static string LauncherVersion()
        {
            Assembly assembly = typeof(MainForm).Assembly;
            string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
                ?? assembly.GetName().Version?.ToString() ?? UiStrings.Unknown;
            string? betaProject = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "LauncherBetaProject")?.Value;
            return string.IsNullOrEmpty(betaProject) ? version : $"{version} (beta: Project \"{betaProject}\")";
        }

        private static void OpenProjectRepository(IWin32Window owner)
        {
            try
            {
                using Process? browser = Process.Start(new ProcessStartInfo(ProjectRepositoryUrl) { UseShellExecute = true });
            }
            catch (Exception error) when (error is Win32Exception || error is InvalidOperationException)
            {
                MessageBox.Show(owner, UiStrings.BrowserFailurePrefix + ProjectRepositoryUrl, UiStrings.OpenGitHubRepository,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
