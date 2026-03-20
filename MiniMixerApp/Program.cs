using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MiniMixerApp;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        try
        {
            DarkModeHelper.TryEnableAppDarkMode();
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.ToString(), "Startup Crash");
        }
    }
}

internal static class DarkModeHelper
{
    private const int DwAttributeUseImmersiveDarkMode = 20;

    public static void TryEnableAppDarkMode()
    {
        try
        {
            _ = SetPreferredAppMode(PreferredAppMode.AllowDark);
            FlushMenuThemes();
        }
        catch
        {
            // Ignore on unsupported Windows builds.
        }
    }

    public static void TryApplyWindowDarkMode(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            int useDarkMode = 1;
            _ = DwmSetWindowAttribute(handle, DwAttributeUseImmersiveDarkMode, ref useDarkMode, Marshal.SizeOf<int>());
        }
        catch
        {
            // Ignore on unsupported Windows builds.
        }
    }

    public static void TryApplyDarkTheme(Control control)
    {
        if (control is null)
        {
            return;
        }

        void Apply(Control current)
        {
            void ApplyNativeTheme()
            {
                if (!current.IsHandleCreated)
                {
                    return;
                }

                try
                {
                    _ = SetWindowTheme(current.Handle, "DarkMode_Explorer", null);
                }
                catch
                {
                    // Ignore on unsupported controls or Windows builds.
                }
            }

            ApplyNativeTheme();
            current.HandleCreated += (_, _) => ApplyNativeTheme();

            foreach (Control child in current.Controls)
            {
                Apply(child);
            }

            current.ControlAdded += (_, args) =>
            {
                if (args.Control is Control addedControl)
                {
                    Apply(addedControl);
                }
            };
        }

        Apply(control);
    }

    private enum PreferredAppMode
    {
        Default,
        AllowDark,
        ForceDark,
        ForceLight,
        Max
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("uxtheme.dll", EntryPoint = "#135", CharSet = CharSet.Unicode)]
    private static extern PreferredAppMode SetPreferredAppMode(PreferredAppMode appMode);

    [DllImport("uxtheme.dll", EntryPoint = "#136")]
    private static extern void FlushMenuThemes();

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? pszSubAppName, string? pszSubIdList);
}
