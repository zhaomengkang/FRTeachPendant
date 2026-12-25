using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace FRTeachPendant
{
    /// <summary>
    /// Opens the help document in the system default browser using the
    /// language configured in config.xml (English: help.html, Chinese: helpch.html).
    /// WebView2's renderer crashes in some desktop environments and the
    /// WebBrowser control cannot render the modern CSS layout, so the browser
    /// guarantees the exact HTML appearance.
    /// </summary>
    internal static class HelpLauncher
    {
        public static void Open()
        {
            string helperDir = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "res", "Helper");
            bool chinese = ConfigStore.GetLanguageCode() == ConfigStore.LanguageChinese;
            string htmlPath = Path.Combine(
                helperDir, chinese ? "helpch.html" : "help.html");

            if (!File.Exists(htmlPath))
            {
                DiagnosticLog.Warn("Help page not found: " + htmlPath);
                MessageBox.Show("Help file not found: " + htmlPath, "FRiPendant",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DiagnosticLog.Info("Opening help page: " + htmlPath);
            Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true });
        }
    }
}
