using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FRTeachPendant
{
    internal static class Program
    {
        /// <summary>
        /// Main entry point of the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // Recreate the single diagnostic log before anything else so even
            // startup failures are captured in the current session file.
            DiagnosticLog.Initialize();
            DiagnosticLog.Info("Application starting");

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += Application_ThreadException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            Application.ApplicationExit += Application_ApplicationExit;

            try
            {
                AddSupportRuntimeDirectories();

                CheckUifRegistration();

                Application.EnableVisualStyles();
                DiagnosticLog.Info("Loading DeviceManagerForm");
                Application.Run(new DeviceManagerForm());
                DiagnosticLog.Info("Application exited normally");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Fatal("Fatal exception in Main", ex);
                ShowCrashMessage("The application encountered a fatal error and will close.", ex);
            }
        }

        private static void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
        {
            DiagnosticLog.Error(e.Exception, "Unhandled UI thread exception");
            ShowCrashMessage("The application encountered an error. Details have been written to the diagnostic log.", e.Exception);
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            string context = "Unhandled background-thread exception; terminating=" + e.IsTerminating;
            if (ex != null)
                DiagnosticLog.Fatal(context, ex);
            else
                DiagnosticLog.Fatal(context + "; object=" + (e.ExceptionObject ?? "<null>"), null);
        }

        private static void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            DiagnosticLog.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        }

        private static void Application_ApplicationExit(object sender, EventArgs e)
        {
            DiagnosticLog.Info("ApplicationExit event received");
            DiagnosticLog.Flush();
        }

        private static void ShowCrashMessage(string message, Exception ex)
        {
            try
            {
                MessageBox.Show(
                    message + Environment.NewLine + Environment.NewLine +
                    "Log file: " + DiagnosticLog.FilePath + Environment.NewLine +
                    "Error: " + (ex != null ? ex.Message : "<none>"),
                    "FRiPendant",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch
            {
                // The message box must never hide the original crash.
            }
        }

        private static void CheckUifRegistration()
        {
            string[] typeLibGuids = new string[]
            {
                "{34F4C4DB-A64B-4D87-99DA-042F7FB7DEBA}",
                "{71060659-0E45-11D3-81B6-0000E206D650}",
                "{F8A2CDB9-DC5A-49D2-90D1-559CAB110FFA}"
            };

            List<string> missing = new List<string>();
            foreach (string guid in typeLibGuids)
            {
                if (!CheckRegistryKeyExists(@"TypeLib\" + guid))
                    missing.Add(guid);
            }

            if (missing.Count == 0)
                return;

            DiagnosticLog.Warn(
                "Missing UIF type libraries: " + string.Join(", ", missing.ToArray()));

            MessageBox.Show(
                "FANUC UIF 控件注册不完整。" + Environment.NewLine +
                "请重新运行 FRiPendantInstallV2026.12.09.exe，在选择界面中点击 Repair/修复。" + Environment.NewLine +
                "程序仍会启动，但示教器画面可能无法显示。",
                "FRiPendant",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        private static void AddSupportRuntimeDirectories()
        {
            string exeDirectory = Path.GetDirectoryName(Application.ExecutablePath);
            if (string.IsNullOrEmpty(exeDirectory))
                return;

            List<string> candidates = new List<string>();
            string parentDirectory = Directory.GetParent(exeDirectory) == null
                ? null
                : Directory.GetParent(exeDirectory).FullName;

            string[] runtimeDirs = new string[]
            {
                Path.Combine("Support", "VB6"),
                Path.Combine("Support", "MFC42")
            };

            if (!string.IsNullOrEmpty(parentDirectory))
            {
                foreach (string relative in runtimeDirs)
                    candidates.Add(Path.Combine(parentDirectory, relative));
            }

            foreach (string relative in runtimeDirs)
                candidates.Add(Path.Combine(exeDirectory, relative));

            List<string> existingDirs = new List<string>();
            foreach (string candidate in candidates)
            {
                if (Directory.Exists(candidate) && !existingDirs.Contains(candidate))
                    existingDirs.Add(candidate);
            }

            if (existingDirs.Count == 0)
                return;

            List<string> pathEntries = new List<string>(existingDirs);
            pathEntries.Add(Environment.GetEnvironmentVariable("PATH") ?? string.Empty);
            Environment.SetEnvironmentVariable("PATH", string.Join(";", pathEntries.ToArray()));

            foreach (string dir in existingDirs)
            {
                try
                {
                    AddDllDirectory(dir);
                }
                catch
                {
                    // AddDllDirectory is not available on older Windows versions.
                    // The PATH update above still makes the runtime folders visible.
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool AddDllDirectory(string lpPathName);

        static bool CheckRegistryKeyExists(string path)
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(path, false))
                {
                    return key != null;
                }
            }
            catch (SecurityException ex)
            {
                // The current user may not have sufficient permission to access the registry key
                DiagnosticLog.Warn(ex, "Insufficient permission to read registry key: " + path);
                Console.WriteLine("Insufficient permission to check the registry key.");
                return false;
            }
        }
    }
}