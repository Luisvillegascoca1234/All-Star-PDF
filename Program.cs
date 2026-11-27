using System;
using System.Drawing;
using System.Windows.Forms;

namespace AllStarPdf
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] arguments)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            using (var window = new MainForm(arguments))
            {
                window.Icon = icon;
                Application.Run(window);
            }
        }
    }
}
