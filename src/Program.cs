using System;
using System.Windows.Forms;

namespace BanasthaliEditor;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // The site and PHP live inside this exe; unpack them first so the
        // window has something to open.
        Bootstrap.Prepare();

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new EditorForm());
    }
}
