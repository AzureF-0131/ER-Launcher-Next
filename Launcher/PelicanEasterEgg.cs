using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Security;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal sealed class PelicanEasterEgg
    {
        private const int SequenceLength = 5;
        private const int MaxClickGapMilliseconds = 1500;
        private const int MaxPendingChecks = 32;
        private const int SaltLength = 16;
        private const int Iterations = 25000;
        private const int IvLength = 16;
        private const int TagLength = 32;
        private const string ResourceName = "ErrorReportLauncher.Assets.PelicanPage.bin";

        // One session per project window. Only explicit commands and static About controls participate.
        private readonly Stopwatch _interval = new Stopwatch();
        private readonly Queue<string> _actions = new Queue<string>(SequenceLength);
        private readonly Lazy<byte[]> _resource = new Lazy<byte[]>(ReadResource);
        private int _generation;
        private bool _checking;
        private readonly Queue<(string Sequence, Form Owner, Action<byte[]>? Open)> _pending = new();

        public void Attach(Form dialog, Action<byte[]>? open = null)
        {
            Track(dialog);
            dialog.Deactivate += (_, _) => Reset();
            dialog.FormClosed += (_, _) => Reset();

            void Track(Control control)
            {
                control.MouseUp += OnMouseUp;
                foreach (Control child in control.Controls) Track(child);
            }

            void OnMouseUp(object sender, MouseEventArgs e)
            {
                var control = (Control)sender;
                if (e.Button != MouseButtons.Left || !control.ClientRectangle.Contains(e.Location))
                {
                    Reset();
                    return;
                }
                Record(dialog, control.Name.Length == 0 ? "background" : control.Name, open);
            }
        }

        private void Reset()
        {
            _actions.Clear();
            _interval.Reset();
            _pending.Clear();
            _generation++;
        }

        public void Record(Form owner, string action, Action<byte[]>? open = null)
        {
            if (_interval.ElapsedMilliseconds > MaxClickGapMilliseconds) Reset();
            _interval.Restart();
            if (_actions.Count == SequenceLength) _actions.Dequeue();
            _actions.Enqueue(action);
            if (_actions.Count < SequenceLength) return;

            // Snapshot before yielding. The next click can change the rolling window while a check is running.
            string sequence = string.Join("\n", _actions);
            foreach (var queued in _pending)
            {
                if (queued.Owner == owner && queued.Sequence == sequence) return;
            }
            // Keep one worker and bound the backlog even under sustained key repeat.
            if (_pending.Count == MaxPendingChecks) _pending.Dequeue();
            _pending.Enqueue((sequence, owner, open));
            if (!_checking) CheckSequence();
        }

        private async void CheckSequence()
        {
            _checking = true;
            try
            {
                while (_pending.Count > 0)
                {
                    var pending = _pending.Dequeue();
                    if (pending.Owner.IsDisposed) continue;
                    int attempt = _generation;
                    byte[]? html = await Task.Run(() => TryDecrypt(_resource.Value, pending.Sequence));
                    if (html == null) continue;
                    if (attempt != _generation || pending.Owner.IsDisposed)
                    {
                        Array.Clear(html, 0, html.Length);
                        continue;
                    }
                    Reset();
                    if (pending.Open != null) pending.Open(html);
                    else Open(pending.Owner, html);
                }
            }
            catch (Exception error) when (error is IOException || error is CryptographicException || error is SecurityException)
            {
                // A damaged optional resource must not interrupt ordinary launcher commands.
                Reset();
            }
            finally { _checking = false; }
        }

        private static void Open(IWin32Window owner, byte[] html)
        {
            OneTimeBrowserPage? page = null;
            try
            {
                page = new OneTimeBrowserPage(html, TimeSpan.FromSeconds(45));
                using Process? browser = Process.Start(new ProcessStartInfo(page.Address.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException ||
                error is Win32Exception || error is InvalidOperationException || error is CryptographicException || error is SocketException)
            {
                page?.Dispose();
                MessageBox.Show(owner, UiStrings.OpenEasterEggFailed, UiStrings.LauncherName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static byte[] ReadResource()
        {
            using Stream resource = typeof(PelicanEasterEgg).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new IOException("Embedded page is missing.");
            using var buffer = new MemoryStream();
            resource.CopyTo(buffer);
            return buffer.ToArray();
        }

        // Puzzle format: salt | IV | AES-256-CBC ciphertext | HMAC-SHA256 over all preceding bytes.
        // A short gesture can be guessed offline. Never use this for sensitive data.
        private static byte[]? TryDecrypt(byte[] payload, string sequence)
        {
            const int cipherOffset = SaltLength + IvLength;
            int cipherLength = payload.Length - cipherOffset - TagLength;
            if (cipherLength < IvLength || cipherLength % IvLength != 0)
            {
                throw new CryptographicException("Invalid page resource length.");
            }

            var salt = new byte[SaltLength];
            Buffer.BlockCopy(payload, 0, salt, 0, salt.Length);
            using var keys = new Rfc2898DeriveBytes(sequence, salt, Iterations, HashAlgorithmName.SHA256);
            byte[] encryptionKey = keys.GetBytes(32);
            byte[] authenticationKey = keys.GetBytes(32);
            try
            {
                return AuthenticateAndDecrypt(payload, cipherLength, encryptionKey, authenticationKey);
            }
            finally
            {
                Array.Clear(encryptionKey, 0, encryptionKey.Length);
                Array.Clear(authenticationKey, 0, authenticationKey.Length);
            }
        }

        private static byte[]? AuthenticateAndDecrypt(byte[] payload, int cipherLength, byte[] encryptionKey, byte[] authenticationKey)
        {
            int tagOffset = payload.Length - TagLength;
            using var hmac = new HMACSHA256(authenticationKey);
            byte[] expected = hmac.ComputeHash(payload, 0, tagOffset);
            int difference = 0;
            for (int index = 0; index < TagLength; index++)
            {
                difference |= payload[tagOffset + index] ^ expected[index];
            }
            if (difference != 0) return null;

            using Aes aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            var iv = new byte[IvLength];
            Buffer.BlockCopy(payload, SaltLength, iv, 0, IvLength);
            using ICryptoTransform decryptor = aes.CreateDecryptor(encryptionKey, iv);
            return decryptor.TransformFinalBlock(payload, SaltLength + IvLength, cipherLength);
        }
    }
}
