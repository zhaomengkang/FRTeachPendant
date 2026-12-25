using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FRTeachPendant
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\FRiPendant_DeviceManager_SingleInstance";
        private const string ManagerWindowTitlePrefix = "FRiPendant Device Manager";

        // Keep the mutex rooted for the lifetime of the process.
        private static Mutex managerMutex;

        /// <summary>
        /// Main entry point of the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // Single-instance check must happen before DiagnosticLog.Initialize(),
            // otherwise a second launch would truncate the running session's log.
            bool createdNew;
            try
            {
                managerMutex = new Mutex(true, SingleInstanceMutexName, out createdNew);
            }
            catch (AbandonedMutexException)
            {
                createdNew = true;
            }

            if (!createdNew)
            {
                ActivateExistingManager();
                return;
            }

            // Recreate the single diagnostic log before anything else so even
            // startup failures are captured in the current session file.
            DiagnosticLog.Initialize();
            DiagnosticLog.Info("Application starting");

            // Load config.xml (language preference + device library) before any
            // UI is created, and select the matching satellite resource DLL.
            ConfigStore.Load();
            Thread.CurrentThread.CurrentUICulture = ResourceText.CurrentCulture;

            CleanupStaleWebView2Profiles();
            CleanupOrphanedIeFrames();
            WheelInputGuard.Install();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += Application_ThreadException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            AppDomain.CurrentDomain.FirstChanceException += CurrentDomain_FirstChanceException;
            AppDomain.CurrentDomain.ProcessExit += CurrentDomain_ProcessExit;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            Application.ApplicationExit += Application_ApplicationExit;

            try
            {
                AddSupportRuntimeDirectories();

                CheckUifRegistration();

                Application.EnableVisualStyles();
                HangMonitor.Start();
                DiagnosticLog.Info("Loading DeviceManagerForm");
                Application.Run(new DeviceManagerForm());
                DiagnosticLog.Info("Application exited normally");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Fatal("Fatal exception in Main", ex);
                ShowCrashMessage("The application encountered a fatal error and will close.", ex);
            }
            finally
            {
                WheelInputGuard.Uninstall();
                HangMonitor.Stop();
                DiagnosticLog.Info("Application shutdown");
                DiagnosticLog.Flush();
            }
        }

        /// <summary>
        /// A second launch restores and focuses the already-running device
        /// manager instead of starting another process.
        /// </summary>
        private static void ActivateExistingManager()
        {
            IntPtr target = IntPtr.Zero;
            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hwnd))
                    return true;

                int length = GetWindowTextLength(hwnd);
                if (length <= 0)
                    return true;

                StringBuilder title = new StringBuilder(length + 1);
                GetWindowText(hwnd, title, title.Capacity);
                if (title.ToString().StartsWith(ManagerWindowTitlePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    target = hwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            if (target == IntPtr.Zero)
                return;

            ShowWindow(target, SW_RESTORE);
            BringWindowToTop(target);
            SetForegroundWindow(target);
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

        private static void CurrentDomain_FirstChanceException(
            object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            DiagnosticLog.ReportFirstChanceFault(e.Exception);
        }

        private static void CurrentDomain_ProcessExit(object sender, EventArgs e)
        {
            DiagnosticLog.Info("ProcessExit event received");
            DiagnosticLog.Flush();
        }

        // Remove orphaned per-pendant WebView2 profile folders left behind by
        // crashes or forced shutdowns. Never touch folders still in use.
        private static void CleanupStaleWebView2Profiles()
        {
            try
            {
                string root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FRTeachPendant", "WebView2_Instances");
                if (!Directory.Exists(root))
                    return;

                DateTime cutoff = DateTime.Now.AddDays(-2);
                foreach (string dir in Directory.GetDirectories(root))
                {
                    try
                    {
                        DirectoryInfo info = new DirectoryInfo(dir);
                        if (info.LastWriteTimeUtc < cutoff.ToUniversalTime())
                            Directory.Delete(dir, true);
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to clean stale WebView2 profiles");
            }
        }

        // Previous versions created IE frames through InternetExplorer.Application,
        // which all shared one iexplore.exe -Embedding broker. Quit() closed the
        // window but left HTTP keep-alive sockets open to FANUC controllers, so
        // the controller kept counting stale IE frames and rejected new ECHO
        // connections. Kill orphaned brokers that have no visible IE window.
        private static void CleanupOrphanedIeFrames()
        {
            try
            {
                HashSet<int> visibleFrames = new HashSet<int>();
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd))
                        return true;
                    System.Text.StringBuilder cls = new System.Text.StringBuilder(128);
                    GetClassName(hWnd, cls, cls.Capacity);
                    if (string.Equals(cls.ToString(), "IEFrame", StringComparison.OrdinalIgnoreCase))
                    {
                        uint pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (pid > 0)
                            visibleFrames.Add((int)pid);
                    }
                    return true;
                }, IntPtr.Zero);

                foreach (Process p in Process.GetProcessesByName("iexplore"))
                {
                    try
                    {
                        if (visibleFrames.Contains(p.Id))
                            continue;
                        ProcessStartInfo psi = new ProcessStartInfo("taskkill", "/T /F /PID " + p.Id);
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                        psi.RedirectStandardOutput = true;
                        psi.RedirectStandardError = true;
                        using (Process killer = Process.Start(psi))
                        {
                            killer.WaitForExit(2000);
                        }
                        DiagnosticLog.Info("Cleaned orphaned IE process: " + p.Id);
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to clean orphaned IE frames");
            }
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
                "请重新运行 FRiPendantInstallV2026.12.25.exe，在选择界面中点击 Repair/修复。" + Environment.NewLine +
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

        private const int SW_RESTORE = 9;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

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