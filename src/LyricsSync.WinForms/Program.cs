using System;
using System.Windows.Forms;
using WinFormsApplication = System.Windows.Forms.Application;

namespace LyricsSync.WinForms
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            WinFormsApplication.EnableVisualStyles();
            WinFormsApplication.SetCompatibleTextRenderingDefault(false);
            WinFormsApplication.Run(new MainForm());
        }
    }
}
