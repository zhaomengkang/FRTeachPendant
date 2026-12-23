using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FRTeachPendant
{
    public partial class Help : Form
    {
        public Help()
        {
            InitializeComponent();
            Load += Help_Load;
        }

        private async void Help_Load(object sender, EventArgs e)
        {
            try
            {
                string htmlPath = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "res", "Helper", "help.html");

                if (!File.Exists(htmlPath))
                {
                    DiagnosticLog.Warn("Help page not found: " + htmlPath);
                    return;
                }

                // Initialize exactly once. Calling EnsureCoreWebView2Async twice
                // with different userDataFolders (as the old code did) could
                // deadlock or crash the Help window.
                Task initTask = wb_Helper.EnsureCoreWebView2Async(null);
                if (await Task.WhenAny(initTask, Task.Delay(15000)) != initTask)
                {
                    DiagnosticLog.Error("Help WebView2 initialization timed out");
                    return;
                }
                await initTask;

                wb_Helper.CoreWebView2.Settings.IsZoomControlEnabled = false;
                wb_Helper.ZoomFactor = 0.7;
                wb_Helper.CoreWebView2.Navigate(new Uri(htmlPath).AbsoluteUri);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Error(ex, "Help WebView2 initialization failed");
            }
        }
    }
}
