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
                if (writer != null)
                    writer.Flush();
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
