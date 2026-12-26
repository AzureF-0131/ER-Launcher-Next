param(
    [Parameter(Mandatory = $true)] [string]$LauncherPath,
    [ValidateRange(1, 50)] [int]$Iterations = 2
)

$ErrorActionPreference = 'Stop'
# Use a transparent test window. Check paint events through the real message
# loop without moving the pointer or using DrawToBitmap to force a redraw.
Add-Type -ReferencedAssemblies System.Windows.Forms,System.Drawing -TypeDefinition @'
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public sealed class MenuPaintProbe : NativeWindow
{
    [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr window, IntPtr rect);
    [DllImport("user32.dll")] static extern bool GetUpdateRect(IntPtr window, IntPtr rect, bool erase);

    bool dropFirstPaint;
    int painted;

    // Consume the update region without rendering, as if the menu's first
    // paint had been lost. Intercept the real message even if Shown ran first.
    protected override void WndProc(ref Message message)
    {
        const int WM_PAINT = 0x000F;
        if (dropFirstPaint && message.Msg == WM_PAINT && GetUpdateRect(message.HWnd, IntPtr.Zero, false))
        {
            dropFirstPaint = false;
            ValidateRect(message.HWnd, IntPtr.Zero);
            painted = 0;
            return;
        }
        base.WndProc(ref message);
    }

    void Check(Form form, bool partial)
    {
        var menu = form.MainMenuStrip;
        if (menu.Items.Count < 6) throw new Exception("Missing top-level menus.");
        int expected = (1 << menu.Items.Count) - 1;
        for (int i = 0; i < menu.Items.Count; ++i)
        {
            int bit = 1 << i;
            menu.Items[i].Paint += delegate { painted |= bit; };
        }
        dropFirstPaint = !partial;
        menu.HandleCreated += delegate { AssignHandle(menu.Handle); };
        form.ShowInTaskbar = false;
        form.Opacity = 0;
        form.Enabled = false; // Keep focus and input with the current application.

        using (var context = new ApplicationContext())
        {
            // Let all idle subscribers finish before checking the result.
            EventHandler settled = null;
            settled = delegate {
                Application.Idle -= settled;
                form.BeginInvoke(new MethodInvoker(context.ExitThread));
            };
            form.Shown += delegate {
                if (partial)
                {
                    // Only Generate and Tools get a local invalidation, like hover.
                    ValidateRect(menu.Handle, IntPtr.Zero);
                    painted = 0;
                    menu.Items[2].Invalidate();
                    menu.Items[3].Invalidate();
                }
                Application.Idle += settled;
            };
            try
            {
                form.Show();
                Application.Run(context);
                if (dropFirstPaint) throw new Exception("First paint was never intercepted.");
                if (painted != expected)
                    throw new Exception(String.Format("Missing menu paints: {0:X} (partial={1})", expected & ~painted, partial));
            }
            finally
            {
                Application.Idle -= settled;
                ReleaseHandle();
            }
        }
    }

    public static void Run(string path, int iterations)
    {
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var app = Assembly.LoadFrom(path);
        var ctor = app.GetType("ErrorReportLauncher.MainForm", true)
            .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0];
        var language = app.GetType("ErrorReportLauncher.UiLanguage", true)
            .GetField("_useChinese", BindingFlags.Static | BindingFlags.NonPublic);
        var open = new Action<object, string, object>(delegate { });
        for (int i = 0; i < iterations; ++i)
        {
            language.SetValue(null, i % 2 == 0);
            foreach (bool partial in new[] { false, true })
                using (var form = (Form)ctor.Invoke(new object[] { open }))
                    new MenuPaintProbe().Check(form, partial);
        }
    }
}
'@

[MenuPaintProbe]::Run((Resolve-Path -LiteralPath $LauncherPath).Path, $Iterations)
Write-Output "Menu repaint passed $Iterations rounds of lost and partial paints without pointer input."
