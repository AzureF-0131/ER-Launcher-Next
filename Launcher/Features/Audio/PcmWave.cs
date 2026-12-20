using System;
using System.IO;
using System.Text;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    // Samples are signed 16-bit interleaved PCM. Selection and timeline coordinates always use frames.
    internal sealed class PcmWave
    {
        public const int MaxSeconds = 120;
        // Large enough to reopen any 120 s, 96 kHz stereo 16-bit export.
        public const int MaxFile = 48 * 1024 * 1024;
        public int Rate { get; }
        public int Channels { get; }
        public int SourceBits { get; }
        public short[] Samples { get; }
        public int Frames => Samples.Length / Channels;
        public double Seconds => Frames / (double)Rate;
        public int Clipped { get; private set; }

        public PcmWave(int rate, int channels, short[] data, int bits)
        {
            if (rate < 8000 || rate > 96000 || channels < 1 || channels > 2 ||
                data.Length == 0 || data.Length % channels != 0 || data.Length / channels > rate * MaxSeconds)
                throw Invalid();
            Rate = rate;
            Channels = channels;
            Samples = data;
            SourceBits = bits;
        }

        private static InvalidDataException Invalid() => new InvalidDataException(Choose(
            "无法读取 WAV。请选择 8/16/24/32 位整数 PCM，单声道或双声道，8–96 kHz，最长 120 秒，最多 48 MiB。",
            "Use a valid WAV with 8/16/24/32-bit integer PCM, mono or stereo, 8–96 kHz, up to 120 seconds and 48 MiB."));

        public static PcmWave Load(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Choose("请打开 .wav 音频文件。", "Open a .wav audio file."));
            using var stream = File.OpenRead(path);
            return Read(stream);
        }

        public static PcmWave Read(Stream stream)
        {
            if (!stream.CanSeek || stream.Length < 44 || stream.Length > MaxFile) throw Invalid();
            stream.Position = 0;
            using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
            string Code() => Encoding.ASCII.GetString(reader.ReadBytes(4));
            if (Code() != "RIFF") throw Invalid();
            long limit = 8L + reader.ReadUInt32();
            if (limit > stream.Length || limit < 44 || Code() != "WAVE") throw Invalid();
            int channels = 0, rate = 0, bits = 0, alignment = 0, chunks = 0, count = 0;
            long data = -1;
            while (stream.Position + 8 <= limit)
            {
                if (++chunks > 4096) throw Invalid();
                string type = Code();
                uint length = reader.ReadUInt32();
                long end = stream.Position + length;
                if (end > limit) throw Invalid();
                if (type == "fmt ")
                {
                    if (rate != 0 || length < 16 || reader.ReadUInt16() != 1) throw Invalid();
                    channels = reader.ReadUInt16();
                    rate = reader.ReadInt32();
                    int bytesPerSecond = reader.ReadInt32();
                    alignment = reader.ReadUInt16();
                    bits = reader.ReadUInt16();
                    if (channels < 1 || channels > 2 || rate < 8000 || rate > 96000 ||
                        bits is not (8 or 16 or 24 or 32) || alignment != channels * (bits / 8) ||
                        bytesPerSecond != rate * alignment) throw Invalid();
                }
                else if (type == "data")
                {
                    if (data >= 0 || length == 0) throw Invalid();
                    data = stream.Position;
                    count = (int)length;
                }
                // Unknown RIFF chunks (LIST, JUNK, etc.) are skipped on even-byte boundaries.
                stream.Position = end + (length & 1);
            }
            if (data < 0 || rate == 0 || count % alignment != 0 || count / alignment > rate * MaxSeconds)
                throw Invalid();
            stream.Position = data;
            int stride = bits / 8;
            var samples = new short[count / stride];
            var buffer = new byte[48 * 1024];
            int outIndex = 0;
            while (count > 0)
            {
                int take = Math.Min(buffer.Length, count);
                for (int offset = 0; offset < take;)
                {
                    int read = stream.Read(buffer, offset, take - offset);
                    if (read <= 0) throw Invalid();
                    offset += read;
                }
                if (bits == 16)
                {
                    Buffer.BlockCopy(buffer, 0, samples, outIndex * 2, take);
                    outIndex += take / 2;
                }
                else if (bits == 8)
                {
                    for (int n = 0; n < take; n++) samples[outIndex++] = (short)((buffer[n] - 128) << 8);
                }
                else
                {
                    // PCM 24/32 is little-endian. Keep the most significant 16 bits.
                    for (int n = stride - 2; n < take; n += stride)
                        samples[outIndex++] = unchecked((short)(buffer[n] | (buffer[n + 1] << 8)));
                }
                count -= take;
            }
            return new PcmWave(rate, channels, samples, bits);
        }

        public void Write(Stream stream) => WritePcm(stream, false);

        public void WritePreview(Stream stream) => WritePcm(stream, true);

        private void WritePcm(Stream stream, bool quiet)
        {
            int length = Samples.Length * 2;
            using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + length);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((ushort)1);
            writer.Write((ushort)Channels);
            writer.Write(Rate);
            writer.Write(Rate * Channels * 2);
            writer.Write((ushort)(Channels * 2));
            writer.Write((ushort)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(length);
            var buffer = new byte[Math.Min(65536, length)];
            for (int offset = 0; offset < length; offset += buffer.Length)
            {
                int take = Math.Min(buffer.Length, length - offset);
                Buffer.BlockCopy(Samples, offset, buffer, 0, take);
                if (quiet)
                {
                    // Attenuate only the output block. Large previews need no second sample array.
                    for (int i = 0; i < take; i += 2)
                    {
                        short sample = unchecked((short)(buffer[i] | (buffer[i + 1] << 8)));
                        int value = sample / 5;
                        buffer[i] = unchecked((byte)value);
                        buffer[i + 1] = unchecked((byte)(value >> 8));
                    }
                }
                writer.Write(buffer, 0, take);
            }
        }

        public PcmWave Edit(int start, int end, double volume, int fadeInMs, int fadeOutMs, bool mono, bool reverse)
        {
            if (start < 0 || end > Frames || end <= start || !(volume >= 0 && volume <= 4) ||
                fadeInMs < 0 || fadeOutMs < 0 || fadeInMs > 120000 || fadeOutMs > 120000)
                throw new ArgumentOutOfRangeException();
            int frames = end - start;
            int channels = mono ? 1 : Channels;
            int attack = Math.Min(frames, (int)Math.Round(Rate * (fadeInMs / 1000.0)));
            int release = Math.Min(frames, (int)Math.Round(Rate * (fadeOutMs / 1000.0)));
            var result = new PcmWave(Rate, channels, new short[frames * channels], 16);
            for (int n = 0; n < frames; n++)
            {
                int index = (reverse ? end - n - 1 : start + n) * Channels;
                double gain = volume;
                if (n < attack) gain *= n / (double)Math.Max(1, attack - 1);
                if (frames - n <= release) gain *= (frames - n - 1) / (double)Math.Max(1, release - 1);
                for (int c = 0; c < channels; c++)
                {
                    double sample = mono && Channels == 2 ? (Samples[index] + Samples[index + 1]) * 0.5 : Samples[index + c];
                    int value = (int)Math.Round(sample * gain);
                    if (value > short.MaxValue || value < short.MinValue) result.Clipped++;
                    result.Samples[n * channels + c] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, value));
                }
            }
            return result;
        }

        public static void SaveNew(string path, Action<Stream> encode) =>
            ToolFile.Write(path, Path.GetExtension(path), false, encode);
    }
}
