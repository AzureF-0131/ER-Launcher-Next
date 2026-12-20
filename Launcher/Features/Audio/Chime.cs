using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    [DataContract]
    internal sealed class ChimeNote
    {
        // MIDI pitches 36 through 96 (C2 to C7), or -1 for a rest. Four ticks make a beat.
        [DataMember(IsRequired = true)] public int Pitch { get; set; }
        [DataMember(IsRequired = true)] public int Ticks { get; set; }
        [DataMember(IsRequired = true)] public int Level { get; set; }
        [DataMember(IsRequired = true)] public int Voice { get; set; }
        public ChimeNote Copy() => (ChimeNote)MemberwiseClone();

        private static readonly string[] Keys = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        public static string Name(int pitch) => pitch == -1 ? Choose("休止", "Rest") : Keys[pitch % 12] + (pitch / 12 - 1);
        public static double Frequency(int pitch) => 440 * Math.Pow(2, (pitch - 69) / 12.0);
        public static string Timbre(int voice) => voice switch
        {
            0 => Choose("正弦", "Sine"),
            1 => Choose("柔和三角波", "Soft triangle"),
            2 => Choose("风铃", "Bell"),
            _ => Choose("木琴", "Wood")
        };
        public override string ToString() => $"{Name(Pitch)}   {Ticks / 4.0:0.##}" +
            Choose(" 拍", Ticks == 4 ? " beat" : " beats") +
            (Pitch < 0 ? "" : $"   {Timbre(Voice)}   {Level}%");
    }

    [DataContract]
    internal sealed class Chime
    {
        public const int Rate = 44100;
        public const int Limit = 64;
        public const int Seconds = 24;
        [DataMember(IsRequired = true)] public int Version { get; private set; } = 1;
        [DataMember(IsRequired = true)] public List<ChimeNote> Notes { get; private set; } = new List<ChimeNote>();
        [DataMember(IsRequired = true)] public int Bpm { get; set; } = 120;
        [DataMember(IsRequired = true)] public int Volume { get; set; } = 18;
        [DataMember(IsRequired = true)] public int Gate { get; set; } = 88;

        public Chime Copy()
        {
            var next = (Chime)MemberwiseClone();
            next.Notes = Notes.Select(n => n.Copy()).ToList();
            return next;
        }

        public static Chime Preset(int index)
        {
            var tune = new Chime();
            void Add(int pitch, int ticks, int voice, int level) =>
                tune.Notes.Add(new ChimeNote { Pitch = pitch, Ticks = ticks, Voice = voice, Level = pitch < 0 ? 75 : level });
            switch (index)
            {
                case 0:
                    tune.Bpm = 152;
                    Add(67, 1, 0, 75); Add(74, 2, 0, 82); Add(76, 5, 2, 65);
                    break;
                case 1:
                    tune.Bpm = 138;
                    Add(66, 2, 3, 88); Add(-1, 1, 0, 0); Add(73, 3, 3, 80); Add(71, 4, 2, 57);
                    break;
                case 2:
                    tune.Bpm = 104;
                    Add(76, 2, 1, 75); Add(71, 1, 1, 56); Add(64, 5, 0, 61);
                    break;
                case 3:
                    tune.Bpm = 160;
                    Add(60, 1, 3, 83); Add(67, 1, 3, 76); Add(72, 3, 1, 77);
                    Add(-1, 1, 0, 0); Add(79, 5, 2, 55);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
            return tune;
        }

        private static InvalidDataException Invalid() => new InvalidDataException(Choose(
            "音序无效。请检查文件格式、音高、音色、节拍及音量。", "Invalid sequence. Check the format, pitch, voice, beats and volume."));

        private void Validate()
        {
            if (Version != 1 || Notes == null || Notes.Count < 1 || Notes.Count > Limit ||
                Bpm < 40 || Bpm > 240 || Volume < 0 || Volume > 100 || Gate < 20 || Gate > 100) throw Invalid();
            foreach (var note in Notes)
                if (note == null || (note.Pitch != -1 && (note.Pitch < 36 || note.Pitch > 96)) ||
                    note.Ticks < 1 || note.Ticks > 16 || note.Voice < 0 || note.Voice > 3 ||
                    note.Level < 0 || note.Level > 100) throw Invalid();
        }

        public byte[] Encode()
        {
            Validate();
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(Chime)).WriteObject(stream, this);
            return stream.ToArray();
        }

        public static Chime Load(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".ermchime", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Choose("请打开 .ermchime 音序文件。", "Open an .ermchime sequence file."));
            using var stream = File.OpenRead(path);
            if (stream.Length > 65536) throw Invalid();
            ToolFile.SkipUtf8Bom(stream);
            var serializer = new DataContractJsonSerializer(typeof(Chime), new DataContractJsonSerializerSettings
                { MaxItemsInObjectGraph = 1024 });
            var tune = serializer.ReadObject(stream) as Chime ?? throw Invalid();
            tune.Validate();
            return tune;
        }

        public int FrameAt(int ticks) => (int)Math.Round(ticks * (Rate * 15.0 / Bpm));

        public PcmWave Render()
        {
            Validate();
            int frames = FrameAt(Notes.Sum(n => n.Ticks));
            if (frames > Rate * Seconds)
                throw new InvalidDataException(Choose("音序超过 24 秒。请缩短音符或提高速度。", "The sequence exceeds 24 s. Shorten notes or increase the tempo."));
            var result = new PcmWave(Rate, 1, new short[frames], 16);
            int ticks = 0;
            foreach (var note in Notes)
            {
                int start = FrameAt(ticks);
                ticks += note.Ticks;
                if (note.Pitch == -1 || note.Level == 0 || Volume == 0) continue;
                int play = (int)Math.Round((FrameAt(ticks) - start) * (Gate / 100.0));
                double phaseStep = 2 * Math.PI * ChimeNote.Frequency(note.Pitch) / Rate;
                double gain = short.MaxValue * (Volume / 100.0) * (note.Level / 100.0);
                double attack = Math.Min(play / 3.0, Rate * 0.005);
                double release = Math.Min(play / 2.0, Rate * 0.045);
                for (int i = 0; i < play; i++)
                {
                    double x = i * phaseStep;
                    double t = i / (double)Rate;
                    double envelope = Math.Min(1, Math.Min(i / attack, (play - 1 - i) / release));
                    double tone = note.Voice switch
                    {
                        0 => Math.Sin(x),
                        1 => 0.85 * Math.Sin(x) - 0.11 * Math.Sin(3 * x) + 0.04 * Math.Sin(5 * x),
                        2 => (0.75 * Math.Sin(x) + 0.17 * Math.Sin(2.01 * x) + 0.08 * Math.Sin(4.08 * x)) * Math.Exp(-t * 4.1),
                        _ => (0.72 * Math.Sin(x) + 0.28 * Math.Sin(3.07 * x)) * Math.Exp(-t * 13)
                    };
                    result.Samples[start + i] = (short)Math.Round(gain * envelope * tone);
                }
            }
            return result;
        }
    }
}
