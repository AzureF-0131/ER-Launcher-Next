using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal static class AudioTools
    {
        public static Control Create(string id) => id switch
        {
            "wave" => new WaveTool(),
            "chime" => new ChimeTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
    }

    internal sealed class ChimeTool : AudioToolPage
    {
        private readonly ListBox _notes = new ListBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed, AccessibleName = Choose("音符列表", "Notes")
        };
        private readonly ComboBox _pitch = Choice(Choose("音高", "Pitch"), 60,
            new[] { ChimeNote.Name(-1) }.Concat(Enumerable.Range(36, 61).Select(ChimeNote.Name)).ToArray());
        private readonly ComboBox _voice = Choice(Choose("音色", "Voice"), 106,
            Enumerable.Range(0, 4).Select(ChimeNote.Timbre).ToArray());
        private readonly NumericUpDown _level = ValueBox(Choose("音符音量百分比", "Note level %"), 0, 100, 75);
        private readonly NumericUpDown _beats = ValueBox(Choose("拍数", "Beats"), 0, 4, 1);
        private readonly NumericUpDown _bpm = ValueBox(Choose("每分钟拍数", "Tempo BPM"), 40, 240, 120);
        private readonly NumericUpDown _volume = ValueBox(Choose("总音量百分比", "Master volume %"), 0, 100, 18);
        private readonly NumericUpDown _gate = ValueBox(Choose("发声占比", "Gate %"), 20, 100, 88);
        private readonly Label _frequency = Status("");
        private readonly Label _status = Status("");
        private readonly Button _insert, _copy, _delete, _up, _down, _raise, _lower, _undoButton, _redoButton;
        private readonly List<(Chime song, int at)> _undo = new List<(Chime, int)>();
        private readonly List<(Chime song, int at)> _redo = new List<(Chime, int)>();
        private readonly Timer _delay = new Timer { Interval = 120 };
        private Chime _song = Chime.Preset(0);
        private byte[] _saved;
        private bool _busy;

        public ChimeTool() : base(false)
        {
            _saved = _song.Encode();
            var panel = Panel(0, 100, -128);
            var preset = Choice(Choose("预设", "Preset"), 134, Choose("晨光", "First light"),
                Choose("林间回声", "Grove echo"), Choose("落幕", "Curtain call"), Choose("涟漪", "Ripple"));
            var use = Button(Choose("载入预设", "Use preset"), () =>
            {
                if (ConfirmClose(this)) LoadSong(Chime.Preset(preset.SelectedIndex));
            });
            var open = Button(Choose("打开音序…", "Open sequence…"), Open);
            var save = Button(Choose("另存音序…", "Save sequence as…"), () => Save(this));
            _undoButton = Button(Choose("撤销", "Undo"), () => Restore(_undo, _redo));
            _redoButton = Button(Choose("重做", "Redo"), () => Restore(_redo, _undo));
            _insert = Button(Choose("插入", "Insert"), () => Insert(false));
            _copy = Button(Choose("复制", "Duplicate"), () => Insert(true));
            _delete = Button(Choose("删除", "Delete"), DeleteNote);
            _up = Button(Choose("上移", "Up"), () => MoveNote(-1));
            _down = Button(Choose("下移", "Down"), () => MoveNote(1));
            _lower = Button(Choose("整体降半音", "All −1 semitone"), () => Transpose(-1));
            _raise = Button(Choose("整体升半音", "All +1 semitone"), () => Transpose(1));
            _beats.DecimalPlaces = 2;
            _beats.Minimum = _beats.Increment = 0.25m;
            var actions = Toolbar(preset, use, null, open, save, _undoButton, _redoButton);
            actions.Margin = new Padding(0, 0, 0, 8);
            panel.Controls.Add(actions, 0, 0);

            var body = Columns(52, 48);
            var notes = Section(Choose("音符列表", "Notes"), _status, 0, 100, 0);
            notes.Margin = new Padding(0, 0, 6, 0);
            var header = new Panel
            {
                Dock = DockStyle.Fill, Height = 28, BackColor = UiTheme.Canvas, Margin = new Padding(3, 3, 3, 0)
            };
            header.Paint += (_, e) => DrawNoteRow(e.Graphics, new Rectangle(0, 0, _notes.ClientSize.Width, header.Height));
            _notes.ClientSizeChanged += (_, _) => header.Invalidate();
            _notes.Margin = new Padding(3, 0, 3, 3);
            _notes.DrawItem += DrawNote;
            _notes.FontChanged += (_, _) => _notes.ItemHeight = _notes.Font.Height * 2;
            _notes.ItemHeight = _notes.Font.Height * 2;
            notes.Controls.Add(header, 0, 1);
            notes.Controls.Add(_notes, 0, 2);
            foreach (var button in new[] { _insert, _copy, _delete, _up, _down })
                button.Padding = new Padding(5, 0, 5, 0);
            notes.Controls.Add(Toolbar(_insert, _copy, _delete, null, _up, _down), 0, 3);
            body.Controls.Add(notes, 0, 0);
            var waveform = Section(Choose("音序波形", "Waveform"), _frequency, 100, 0);
            waveform.Margin = new Padding(6, 0, 0, 0);
            waveform.Controls.Add(Plot, 0, 1);
            waveform.Controls.Add(Toolbar(_lower, _raise), 0, 2);
            body.Controls.Add(waveform, 1, 0);
            panel.Controls.Add(body, 0, 1);

            var settings = Columns(52, 48);
            settings.Margin = new Padding(0, 12, 0, 0);
            var note = Section(Choose("当前音符", "Selected note"), "", 100);
            note.Margin = new Padding(0, 0, 6, 0);
            note.Controls.Add(Fields((Choose("音高", "Pitch"), _pitch, 21), (Choose("拍数", "Beats"), _beats, 20),
                (Choose("音色", "Voice"), _voice, 36), (Choose("音量 %", "Level %"), _level, 23)), 0, 1);
            var mix = Section(Choose("全局设置", "Sequence settings"), "", 100);
            mix.Margin = new Padding(6, 0, 0, 0);
            mix.Controls.Add(Fields((Choose("速度 BPM", "Tempo (BPM)"), _bpm, 36),
                (Choose("总音量 %", "Master %"), _volume, 32), (Choose("发声占比 %", "Gate %"), _gate, 32)), 0, 1);
            settings.Controls.Add(note, 0, 0);
            settings.Controls.Add(mix, 1, 0);
            panel.Controls.Add(settings, 0, 2);
            Controls.Add(panel);

            _notes.SelectedIndexChanged += (_, _) => { if (!_busy && _notes.SelectedIndex >= 0) ShowNote(); };
            foreach (var numeric in new[] { _level, _beats, _bpm, _volume, _gate })
                numeric.ValueChanged += (_, _) => ApplyNote();
            _pitch.SelectedIndexChanged += (_, _) => ApplyNote();
            _voice.SelectedIndexChanged += (_, _) => ApplyNote();
            _delay.Tick += (_, _) => Render();
            ToolDrop.Attach(this, paths => OpenSequence(paths[0]));
            Rebuild(0, true);
        }

        private void DrawNote(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _notes.Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using var fill = new SolidBrush(selected ? UiTheme.Selection : SystemColors.Window);
            e.Graphics.FillRectangle(fill, e.Bounds);
            DrawNoteRow(e.Graphics, e.Bounds, e.Index, selected);
            e.DrawFocusRectangle();
        }

        private void DrawNoteRow(Graphics graphics, Rectangle row, int index = -1, bool selected = false)
        {
            void Cell(int left, int right, string value, Color color)
            {
                var bounds = new Rectangle(row.Left + row.Width * left / 100, row.Top,
                    row.Width * (right - left) / 100, row.Height);
                TextRenderer.DrawText(graphics, value, _notes.Font, bounds, selected ? UiTheme.SelectionText : color,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
            if (index < 0)
            {
                Cell(3, 13, Choose("序号", "#"), UiTheme.MutedInk);
                Cell(13, 27, Choose("音高", "Pitch"), UiTheme.MutedInk);
                Cell(27, 54, Choose("拍数", "Beats"), UiTheme.MutedInk);
                Cell(54, 83, Choose("音色", "Voice"), UiTheme.MutedInk);
                Cell(83, 99, Choose("音量", "Level"), UiTheme.MutedInk);
                return;
            }
            var note = (ChimeNote)_notes.Items[index];
            using var rule = new Pen(UiTheme.Line);
            graphics.DrawLine(rule, row.Left, row.Bottom - 1, row.Right, row.Bottom - 1);
            Cell(3, 13, (index + 1).ToString("00"), UiTheme.MutedInk);
            Cell(13, 27, ChimeNote.Name(note.Pitch), UiTheme.Accent);
            Cell(27, 54, $"{note.Ticks / 4.0:0.##}", UiTheme.Ink);
            if (note.Pitch >= 0)
            {
                Cell(54, 83, ChimeNote.Timbre(note.Voice), UiTheme.Ink);
                Cell(83, 99, note.Level + "%", UiTheme.MutedInk);
            }
        }

        private void LoadSong(Chime song)
        {
            _undo.Clear();
            _redo.Clear();
            _song = song;
            _saved = song.Encode();
            Rebuild(0, true);
        }

        private void Change(Action action, int at)
        {
            _undo.Add((_song.Copy(), _notes.SelectedIndex));
            if (_undo.Count > 48) _undo.RemoveAt(0);
            _redo.Clear();
            action();
            Rebuild(at, false);
        }

        private void Restore(List<(Chime song, int at)> from, List<(Chime song, int at)> to)
        {
            if (from.Count == 0) return;
            to.Add((_song, _notes.SelectedIndex));
            var state = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            _song = state.song;
            Rebuild(state.at, false);
        }

        private void Insert(bool duplicate)
        {
            if (_song.Notes.Count == Chime.Limit) return;
            int at = _notes.SelectedIndex;
            var note = duplicate ? _song.Notes[at].Copy() : new ChimeNote { Level = 75, Pitch = 60, Ticks = 2 };
            Change(() => _song.Notes.Insert(at + 1, note), at + 1);
        }

        private void DeleteNote()
        {
            if (_song.Notes.Count == 1) return;
            int at = _notes.SelectedIndex;
            Change(() => _song.Notes.RemoveAt(at), Math.Min(at, _song.Notes.Count - 2));
        }

        private void MoveNote(int delta)
        {
            int at = _notes.SelectedIndex;
            int next = at + delta;
            if (next < 0 || next >= _song.Notes.Count) return;
            Change(() =>
            {
                var note = _song.Notes[at];
                _song.Notes.RemoveAt(at);
                _song.Notes.Insert(next, note);
            }, next);
        }

        private bool CanTranspose(int delta) => _song.Notes.Any(n => n.Pitch >= 0) &&
            _song.Notes.All(n => n.Pitch < 0 || n.Pitch + delta >= 36 && n.Pitch + delta <= 96);

        private void Transpose(int delta)
        {
            if (!CanTranspose(delta)) return;
            Change(() =>
            {
                foreach (var note in _song.Notes)
                    if (note.Pitch >= 0) note.Pitch += delta;
            }, _notes.SelectedIndex);
        }

        private void ApplyNote()
        {
            int at = _notes.SelectedIndex;
            if (_busy || at < 0 || _pitch.SelectedIndex < 0 || _voice.SelectedIndex < 0) return;
            Change(() =>
            {
                _song.Bpm = (int)_bpm.Value;
                _song.Volume = (int)_volume.Value;
                _song.Gate = (int)_gate.Value;
                var note = _song.Notes[at];
                note.Pitch = _pitch.SelectedIndex == 0 ? -1 : _pitch.SelectedIndex + 35;
                note.Level = (int)_level.Value;
                note.Ticks = (int)Math.Round(_beats.Value * 4, MidpointRounding.AwayFromZero);
                note.Voice = _voice.SelectedIndex;
            }, at);
        }

        private void Rebuild(int at, bool immediate)
        {
            StopAudio();
            _delay.Stop();
            _busy = true;
            _notes.BeginUpdate();
            try
            {
                int first = _notes.TopIndex;
                _notes.Items.Clear();
                _notes.Items.AddRange(_song.Notes.Cast<object>().ToArray());
                _notes.TopIndex = Math.Max(0, Math.Min(first, _song.Notes.Count - 1));
                _notes.SelectedIndex = at;
                _bpm.Value = _song.Bpm;
                _volume.Value = _song.Volume;
                _gate.Value = _song.Gate;
            }
            finally
            {
                _notes.EndUpdate();
                _busy = false;
            }
            _undoButton.Enabled = _undo.Count != 0;
            _redoButton.Enabled = _redo.Count != 0;
            _raise.Enabled = CanTranspose(1);
            _lower.Enabled = CanTranspose(-1);
            _insert.Enabled = _copy.Enabled = _song.Notes.Count < Chime.Limit;
            _delete.Enabled = _song.Notes.Count > 1;
            _status.Text = (_song.Encode().SequenceEqual(_saved) ? "" : "* ") + _song.Notes.Count +
                Choose(" / 64 个音符", " / 64 notes") + $"  ·  {_song.FrameAt(_song.Notes.Sum(n => n.Ticks)) / (double)Chime.Rate:0.00} / 24 s";
            ShowNote();
            if (immediate || _song.FrameAt(_song.Notes.Sum(n => n.Ticks)) < Chime.Rate * 3) Render();
            else
            {
                Play.Enabled = Export.Enabled = false;
                _delay.Start();
            }
        }

        private void ShowNote()
        {
            int at = _notes.SelectedIndex;
            var note = _song.Notes[at];
            _up.Enabled = at > 0;
            _down.Enabled = at + 1 < _song.Notes.Count;
            _busy = true;
            _pitch.SelectedIndex = note.Pitch < 0 ? 0 : note.Pitch - 35;
            _level.Value = note.Level;
            _voice.SelectedIndex = note.Voice;
            _beats.Value = note.Ticks / 4m;
            _level.Enabled = _voice.Enabled = note.Pitch >= 0;
            _frequency.Text = (note.Pitch < 0 ? "" : $"{ChimeNote.Frequency(note.Pitch):0.0} Hz  ·  ") +
                $"{note.Ticks * 15000.0 / _song.Bpm:0} ms";
            _busy = false;
            Highlight();
        }

        private void Highlight()
        {
            int at = _notes.SelectedIndex;
            if (Plot.Wave == null || at < 0) return;
            int ticks = _song.Notes.Take(at).Sum(n => n.Ticks);
            int end = _song.FrameAt(ticks + _song.Notes[at].Ticks);
            if (end <= Plot.Wave.Frames) Plot.SelectRange(_song.FrameAt(ticks), end);
        }

        private void Render()
        {
            _delay.Stop();
            try
            {
                Plot.SetWave(_song.Render());
                Highlight();
                Info.Text = Choose("选中音符可编辑，试听及导出整段。", "Select a note to edit. Preview and export use the whole sequence.");
                Info.ForeColor = UiTheme.MutedInk;
                Play.Enabled = Export.Enabled = true;
            }
            catch (InvalidDataException ex)
            {
                Plot.SetWave(null);
                Info.Text = ex.Message;
                Info.ForeColor = Color.Firebrick;
                Play.Enabled = Export.Enabled = false;
            }
        }

        protected override PcmWave Prepare() => Plot.Wave!;
        protected override string OutputName => "chime";

        private static string Filter => Choose("提示音音序", "Chime sequence") + "|*.ermchime";

        private void Open()
        {
            StopAudio();
            using var dialog = new OpenFileDialog { Filter = Filter, RestoreDirectory = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            ToolDrop.TryOpen(this, new[] { dialog.FileName });
        }

        private void OpenSequence(string path)
        {
            StopAudio();
            var song = Chime.Load(path);
            if (ConfirmClose(this)) LoadSong(song);
        }

        private bool Save(IWin32Window owner)
        {
            StopAudio();
            using var dialog = new SaveFileDialog
            {
                Filter = Filter, FileName = "chime.ermchime", DefaultExt = "ermchime",
                OverwritePrompt = false, RestoreDirectory = true
            };
            if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
            return TryAudio(owner, () =>
            {
                if (!string.Equals(Path.GetExtension(dialog.FileName), ".ermchime", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Choose("文件扩展名应为 .ermchime。", "Use the .ermchime extension."));
                byte[] data = _song.Encode();
                PcmWave.SaveNew(dialog.FileName, s => s.Write(data, 0, data.Length));
                _saved = data;
                Rebuild(_notes.SelectedIndex, true);
            });
        }

        public override bool ConfirmClose(IWin32Window owner)
        {
            StopAudio();
            if (_song.Encode().SequenceEqual(_saved)) return true;
            var answer = MessageBox.Show(owner, Choose("要先保存修改过的音序吗？", "Save the modified sequence first?"),
                Choose("提示音音序", "Chime sequence"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return answer == DialogResult.No || answer == DialogResult.Yes && Save(owner);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _delay.Dispose();
            base.Dispose(disposing);
        }
    }
}
