using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace FRTeachPendant
{
    /// <summary>
    /// Single-file diagnostic log. The file is recreated on every application
    /// start so that only the current session is kept for crash analysis.
    /// </summary>
    internal static class DiagnosticLog
    {
        private const string LogFileName = "diagnostic.log";
        private const string LegacyWebViewLogName = "webview2.log";

        private static readonly object SyncRoot = new object();
        private static readonly string SessionId =
            Guid.NewGuid().ToString("N").Substring(0, 8);

        private static bool initialized;
        private static StreamWriter writer;
        private static string currentFilePath = LogFileName;

        // Watchdog state used to record why the UI or a worker stopped making
        // progress. All access is protected by SyncRoot.
        private static string activeOperation = "<idle>";
        private static DateTime activeOperationStartedUtc = DateTime.UtcNow;
        private static DateTime lastUiHeartbeatUtc = DateTime.UtcNow;
        private static string lastUiStackTrace = "<not captured>";
        private static readonly HashSet<string> reportedFirstChanceTypes =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        [ThreadStatic]
        private static bool inFirstChanceReport;

        /// <summary>
        /// Full path of the active log file.
        /// </summary>
        public static string FilePath
        {
            get
            {
                lock (SyncRoot)
                {
                    EnsureInitializedNoLock();
                    return currentFilePath;
                }
            }
        }

        /// <summary>
        /// Recreates the log file and writes a new session header. Call this
        /// once at the very beginning of Main().
        /// </summary>
        public static void Initialize()
        {
            lock (SyncRoot)
            {
                EnsureInitializedNoLock();
            }
        }

        public static void Info(string message)
        {
            WriteEntry("INFO", message);
        }

        public static void Warn(string message)
        {
            WriteEntry("WARN", message);
        }

        public static void Warn(Exception ex, string context)
        {
            WriteEntry("WARN", FormatException(ex, context));
        }

        public static void Error(string message)
        {
            WriteEntry("ERROR", message);
        }

        public static void Error(Exception ex, string context)
        {
            WriteEntry("ERROR", FormatException(ex, context));
        }

        public static void Fatal(string message, Exception ex)
        {
            WriteEntry("FATAL", FormatException(ex, message));
            Flush();
        }

        public static void Flush()
        {
            lock (SyncRoot)
            {
                try
                {
                    if (writer != null)
                        writer.Flush();
                }
                catch
                {
                    // Flushing must never turn a crash into a second exception.
                }
            }
        }

        /// <summary>
        /// Marks the start of a potentially blocking operation (HTTP, FTP,
        /// WebView2, IE). If the UI stops responding or the operation never
        /// finishes, the watchdog writes this description into the log.
        /// </summary>
        public static void BeginOperation(string description)
        {
            lock (SyncRoot)
            {
                EnsureInitializedNoLock();
                activeOperation = string.IsNullOrWhiteSpace(description) ? "<unnamed>" : description;
                activeOperationStartedUtc = DateTime.UtcNow;
            }
        }

        public static void EndOperation()
        {
            lock (SyncRoot)
            {
                activeOperation = "<idle>";
                activeOperationStartedUtc = DateTime.UtcNow;
            }
        }

        public static int GetActiveOperationAgeMs()
        {
            lock (SyncRoot)
            {
                if (string.Equals(activeOperation, "<idle>", StringComparison.Ordinal))
                    return 0;
                return (int)(DateTime.UtcNow - activeOperationStartedUtc).TotalMilliseconds;
            }
        }

        /// <summary>
        /// Called periodically by HangMonitor on the UI thread. Keeps the last
        /// managed stack of the UI thread so a hang can be diagnosed even when
        /// no exception was thrown.
        /// </summary>
        public static void UiHeartbeat(string stackTrace)
        {
            lock (SyncRoot)
            {
                lastUiHeartbeatUtc = DateTime.UtcNow;
                if (!string.IsNullOrEmpty(stackTrace))
                    lastUiStackTrace = stackTrace;
            }
        }

        /// <summary>
        /// Writes a HANG entry with the last UI stack, active operation and
        /// process snapshot. Called by the watchdog when the UI thread has been
        /// unresponsive for too long.
        /// </summary>
        public static void ReportHang(int unresponsiveMs)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("UI thread unresponsive for " + unresponsiveMs + " ms; no exception was thrown.");
            AppendDiagnosticsNoLock(text);
            WriteEntry("HANG", text.ToString());
        }

        /// <summary>
        /// Writes a STALL entry when a tracked operation stays active longer
        /// than expected (even if the UI thread itself is still pumping).
        /// </summary>
        public static void ReportOperationStall(int activeMs)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Tracked operation still active after " + activeMs + " ms.");
            AppendDiagnosticsNoLock(text);
            WriteEntry("STALL", text.ToString());
        }

        /// <summary>
        /// Logs a first-chance fault once per exception type/HRESULT so native
        /// COM (IE/WebView2) or runtime failures leave a trace even when
        /// another component swallows the exception.
        /// </summary>
        public static void ReportFirstChanceFault(Exception ex)
        {
            if (ex == null || inFirstChanceReport)
                return;

            inFirstChanceReport = true;
            try
            {
                string key = ex.GetType().FullName;
                var comEx = ex as System.Runtime.InteropServices.COMException;
                if (comEx != null)
                    key += " HRESULT=0x" + comEx.ErrorCode.ToString("X8", CultureInfo.InvariantCulture);

                lock (SyncRoot)
                {
                    EnsureInitializedNoLock();
                    if (!reportedFirstChanceTypes.Add(key))
                        return;
                }

                WriteEntry("FAULT", "First-chance exception (" + key + "): " + ex.Message);
            }
            catch
            {
                // Never let diagnostic reporting affect the application.
            }
            finally
            {
                inFirstChanceReport = false;
            }
        }

        private static void AppendDiagnosticsNoLock(StringBuilder text)
        {
            lock (SyncRoot)
            {
                text.AppendLine("Active operation : " + activeOperation);
                text.AppendLine("Operation age ms : " +
                    (long)(DateTime.UtcNow - activeOperationStartedUtc).TotalMilliseconds);
                text.AppendLine("Last UI heartbeat: " +
                    lastUiHeartbeatUtc.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " UTC");
                text.AppendLine("Last UI stack trace:");
                text.AppendLine(lastUiStackTrace);
            }

            try
            {
                Process process = Process.GetCurrentProcess();
                text.AppendLine("Threads: " + process.Threads.Count +
                    ", Handles: " + process.HandleCount +
                    ", WorkingSet MB: " + (process.WorkingSet64 / (1024L * 1024L)) +
                    ", Responding: " + process.Responding);
            }
            catch (Exception ex)
            {
                text.AppendLine("Process snapshot unavailable: " + ex.Message);
            }
        }

        private static void EnsureInitializedNoLock()
        {
            if (initialized)
                return;

            // Set first so a failure in file setup cannot recurse back here.
            initialized = true;
            TryOpenLogNoLock();

            if (writer == null)
                return;

            WriteRawNoLock("================================================================================");
            WriteRawNoLock("FRiPendant diagnostic session");
            WriteRawNoLock("Session      : " + SessionId);
            WriteRawNoLock("Started      : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
            WriteRawNoLock("Process id   : " + GetProcessId());
            WriteRawNoLock("Executable   : " + GetExecutablePath());
            WriteRawNoLock("Version      : " + GetAssemblyVersion());
            WriteRawNoLock("OS           : " + Environment.OSVersion);
            WriteRawNoLock("Framework    : " + Environment.Version);
            WriteRawNoLock("Culture      : " + CultureInfo.CurrentCulture.Name);
            WriteRawNoLock("User         : " + Environment.UserName);
            WriteRawNoLock("Command line : " + Environment.CommandLine);
            WriteRawNoLock("Log file     : " + currentFilePath);
            WriteRawNoLock("================================================================================");
            writer.Flush();
        }

        private static void TryOpenLogNoLock()
        {
            string exeDirectory = GetExecutableDirectory();
            string localDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FRTeachPendant");

            List<string> candidates = new List<string>();
            AddCandidateDirectory(candidates, exeDirectory);
            AddCandidateDirectory(candidates, localDirectory);

            foreach (string directory in candidates)
            {
                FileStream stream = null;
                try
                {
                    Directory.CreateDirectory(directory);
                    string path = Path.Combine(directory, LogFileName);
                    stream = new FileStream(
                        path,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.ReadWrite);

                    writer = new StreamWriter(stream, new UTF8Encoding(false));
                    writer.AutoFlush = true;
                    currentFilePath = path;

                    RemoveLegacyLogs(exeDirectory, localDirectory);
                    return;
                }
                catch
                {
                    if (stream != null)
                        stream.Dispose();
                    writer = null;
                }
            }
        }

        private static void AddCandidateDirectory(List<string> directories, string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                return;

            foreach (string existing in directories)
            {
                if (string.Equals(existing, directory, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            directories.Add(directory);
        }

        private static void RemoveLegacyLogs(string exeDirectory, string localDirectory)
        {
            TryDeleteLog(Path.Combine(localDirectory, LegacyWebViewLogName));

            if (!string.Equals(exeDirectory, localDirectory, StringComparison.OrdinalIgnoreCase))
                TryDeleteLog(Path.Combine(exeDirectory, LegacyWebViewLogName));
        }

        private static void TryDeleteLog(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // A stale log must never prevent the current session from starting.
            }
        }

        private static void WriteEntry(string level, string message)
        {
            lock (SyncRoot)
            {
                EnsureInitializedNoLock();
                if (writer == null)
                    return;

                string text = message ?? string.Empty;
                string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                string timestamp = DateTime.Now.ToString(
                    "yyyy-MM-dd HH:mm:ss.fff",
                    CultureInfo.InvariantCulture);

                string prefix = timestamp + " [" + level + "] [" + SessionId + "] [T" +
                                Thread.CurrentThread.ManagedThreadId.ToString(CultureInfo.InvariantCulture) + "] ";

                writer.WriteLine(prefix + (lines.Length > 0 ? lines[0] : string.Empty));
                for (int i = 1; i < lines.Length; i++)
                    writer.WriteLine("    " + lines[i]);

                writer.Flush();
            }
        }

        private static void WriteRawNoLock(string line)
        {
            if (writer == null)
                return;
            writer.WriteLine(line);
        }

        private static string FormatException(Exception ex, string context)
        {
            StringBuilder text = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(context))
                text.Append(context.TrimEnd());

            if (ex != null)
            {
                if (text.Length > 0)
                    text.AppendLine();
                text.Append(ex.ToString());
            }
            else
            {
                if (text.Length > 0)
                    text.AppendLine();
                text.Append("No exception object was supplied.");
            }

            text.AppendLine();
            text.Append("Thread name: " + (Thread.CurrentThread.Name ?? "<unnamed>"));
            text.Append(", thread pool: " + Thread.CurrentThread.IsThreadPoolThread);
            text.Append(", UI thread: " + (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA));
            text.AppendLine();
            lock (SyncRoot)
                text.Append("Active operation: " + activeOperation);
            return text.ToString();
        }

        private static string GetProcessId()
        {
            try
            {
                return Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return "<unavailable>";
            }
        }

        private static string GetExecutablePath()
        {
            try
            {
                return Assembly.GetExecutingAssembly().Location;
            }
            catch
            {
                return "<unavailable>";
            }
        }

        private static string GetExecutableDirectory()
        {
            string path = GetExecutablePath();
            if (string.IsNullOrEmpty(path) || path == "<unavailable>")
                return AppDomain.CurrentDomain.BaseDirectory;

            try
            {
                return Path.GetDirectoryName(path);
            }
            catch
            {
                return AppDomain.CurrentDomain.BaseDirectory;
            }
        }

        private static string GetAssemblyVersion()
        {
            try
            {
                AssemblyName name = Assembly.GetExecutingAssembly().GetName();
                return name.Version != null ? name.Version.ToString() : "<none>";
            }
            catch
            {
                return "<unavailable>";
            }
        }
    }
}
