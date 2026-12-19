using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal sealed class IconFile
    {
        private const int MaxBytes = 2 * 1024 * 1024;
        internal const string PayloadPrefix = "ico:";

        [DllImport("user32.dll")]
        private static extern IntPtr CreateIconFromResourceEx(byte[] image, uint length, bool icon,
            uint version, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        internal sealed class Frame
        {
            public byte[] DirectoryEntry { get; }
            public byte[] Image { get; }
            public int Size => Math.Max(Dimension(DirectoryEntry[0]), Dimension(DirectoryEntry[1]));

            public Frame(byte[] entry, byte[] image)
            {
                DirectoryEntry = entry;
                Image = image;
            }

            private static int Dimension(byte value) => value == 0 ? 256 : value;
        }

        public IReadOnlyList<Frame> Frames { get; }

        private IconFile(IReadOnlyList<Frame> frames) => Frames = frames;

        public Frame PopupFrame => Frames.OrderBy(frame => frame.Size < 64).ThenBy(frame => Math.Abs(frame.Size - 64))
            .ThenByDescending(frame => BitConverter.ToUInt16(frame.DirectoryEntry, 6)).First();

        public static IconFile Parse(string encoded)
        {
            if (encoded.Length > (MaxBytes + 2) / 3 * 4) throw new InvalidDataException(UiStrings.InvalidIco);
            try { return Parse(Convert.FromBase64String(encoded)); }
            catch (FormatException error) { throw new InvalidDataException(UiStrings.InvalidIco, error); }
        }

        private static IconFile Parse(byte[] bytes)
        {
            if (bytes.Length < 22 || bytes.Length > MaxBytes || BitConverter.ToUInt16(bytes, 0) != 0 ||
                BitConverter.ToUInt16(bytes, 2) != 1) throw new InvalidDataException(UiStrings.InvalidIco);

            int count = BitConverter.ToUInt16(bytes, 4);
            int directoryEnd = 6 + count * 16;
            if (count < 1 || count > 256 || directoryEnd > bytes.Length) throw new InvalidDataException(UiStrings.InvalidIco);

            var frames = new List<Frame>(count);
            long imageBytes = 0;
            for (int index = 0; index < count; index++)
            {
                int entry = 6 + index * 16;
                uint size = BitConverter.ToUInt32(bytes, entry + 8);
                uint offset = BitConverter.ToUInt32(bytes, entry + 12);
                imageBytes += size;
                if (size < 4 || offset < directoryEnd || (long)offset + size > bytes.Length || imageBytes > MaxBytes)
                {
                    throw new InvalidDataException(UiStrings.InvalidIco);
                }
                var directory = new byte[12];
                var image = new byte[size];
                Buffer.BlockCopy(bytes, entry, directory, 0, directory.Length);
                Buffer.BlockCopy(bytes, (int)offset, image, 0, image.Length);
                frames.Add(new Frame(directory, image));
            }
            return new IconFile(frames);
        }

        public static Bitmap CreatePreview(string encoded)
        {
            byte[] image = Parse(encoded).PopupFrame.Image;
            IntPtr handle = CreateIconFromResourceEx(image, (uint)image.Length, true, 0x00030000, 32, 32, 0);
            if (handle == IntPtr.Zero) throw new InvalidDataException(UiStrings.InvalidIco);
            try
            {
                using Icon icon = Icon.FromHandle(handle);
                return icon.ToBitmap();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }

        public static string? Choose(IWin32Window owner)
        {
            using var dialog = new OpenFileDialog
            {
                Title = UiStrings.ChooseIco, Filter = UiStrings.IcoFilter, RestoreDirectory = true,
            };
            if (dialog.ShowDialog(owner) != DialogResult.OK) return null;

            string? encoded = TryReadIcon(dialog.FileName);
            if (encoded is null)
            {
                MessageBox.Show(owner, UiStrings.InvalidIco, UiStrings.ChooseIco, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return encoded;
        }

        private static string? TryReadIcon(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                if (stream.Length > MaxBytes) throw new InvalidDataException(UiStrings.InvalidIco);
                var bytes = new byte[stream.Length];
                using var reader = new BinaryReader(stream);
                if (reader.Read(bytes, 0, bytes.Length) != bytes.Length) throw new InvalidDataException(UiStrings.InvalidIco);
                string encoded = Convert.ToBase64String(bytes);
                using Bitmap preview = CreatePreview(encoded);
                return encoded;
            }
            catch (Exception error) when (error is InvalidDataException || error is IOException || error is UnauthorizedAccessException ||
                error is ArgumentException || error is ExternalException)
            {
                return null;
            }
        }
    }
}
