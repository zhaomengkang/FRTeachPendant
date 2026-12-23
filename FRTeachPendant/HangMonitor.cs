using System;
using System.Threading;
using System.Windows.Forms;

namespace FRTeachPendant
{
    /// <summary>
    /// Detects UI freezes and stalled blocking operations without throwing
    /// exceptions. A heartbeat timer runs on the UI thread; a background
    /// watchdog compares its last tick against the clock and writes a full
    /// HANG / STALL entry into the single diagnostic log when progress stops.
    /// </summary>
    internal static class HangMonitor
    {
        private const int HeartbeatIntervalMs = 1000;
        private const int CheckIntervalMs = 2000;
        private const int UiHangThresholdMs = 8000;
        private const int OperationStallThresholdMs = 20000;
        private const int RepeatLogIntervalMs = 15000;

        private static readonly object SyncRoot = new object();
        private static System.Windows.Forms.Timer heartbeatTimer;
        private static System.Threading.Timer watchdogTimer;
        private static DateTime lastHeartbeatUtc = DateTime.UtcNow;
        private static DateTime lastHangLogUtc = DateTime.MinValue;
        private static DateTime lastStallLogUtc = DateTime.MinValue;
        private static int heartbeatTicks;
        private static bool started;

        public static void Start()
        {
            lock (SyncRoot)
            {
                if (started)
                    return;
                started = true;
                lastHeartbeatUtc = DateTime.UtcNow;
                lastHangLogUtc = DateTime.MinValue;
                lastStallLogUtc = DateTime.MinValue;
                heartbeatTicks = 0;
            }

            // Created on the UI thread so WM_TIMER is pumped by WinForms,
            // including during modal dialogs on that thread.
            heartbeatTimer = new System.Windows.Forms.Timer { Interval = HeartbeatIntervalMs };
            heartbeatTimer.Tick += HeartbeatTimer_Tick;
            heartbeatTimer.Start();

            // Capture the startup UI stack immediately so a hang during the
            // first second still has a stack trace in the log.
            DiagnosticLog.UiHeartbeat(Environment.StackTrace);

            watchdogTimer = new System.Threading.Timer(
                _ => Check(),
                null,
                CheckIntervalMs,
                CheckIntervalMs);

            DiagnosticLog.Info("Hang monitor started");
        }

        public static void Stop()
        {
            lock (SyncRoot)
            {
                if (!started)
                    return;
                started = false;
            }

            try { if (heartbeatTimer != null) heartbeatTimer.Stop(); } catch { }
            try { if (watchdogTimer != null) watchdogTimer.Dispose(); } catch { }
            DiagnosticLog.Info("Hang monitor stopped");
        }

        private static void HeartbeatTimer_Tick(object sender, EventArgs e)
        {
            lock (SyncRoot)
                lastHeartbeatUtc = DateTime.UtcNow;

            // Capture the managed stack every second tick to keep overhead low.
            int tick = Interlocked.Increment(ref heartbeatTicks);
            if (tick == 1 || tick % 2 == 0)
                DiagnosticLog.UiHeartbeat(Environment.StackTrace);
        }

        private static void Check()
        {
            DateTime now = DateTime.UtcNow;
            int uiSilenceMs;
            lock (SyncRoot)
                uiSilenceMs = (int)(now - lastHeartbeatUtc).TotalMilliseconds;

            if (uiSilenceMs >= UiHangThresholdMs)
            {
                bool shouldLog;
                lock (SyncRoot)
                {
                    shouldLog = (now - lastHangLogUtc).TotalMilliseconds >= RepeatLogIntervalMs;
                    if (shouldLog)
                        lastHangLogUtc = now;
                }
                if (shouldLog)
                    DiagnosticLog.ReportHang(uiSilenceMs);
            }

            // A background HTTP/FTP/WebView2 call that never finishes is also a
            // fault worth recording even if the UI thread remains responsive.
            int operationAgeMs = DiagnosticLog.GetActiveOperationAgeMs();
            if (operationAgeMs >= OperationStallThresholdMs)
            {
                bool shouldLog;
                lock (SyncRoot)
                {
                    shouldLog = (now - lastStallLogUtc).TotalMilliseconds >= RepeatLogIntervalMs;
                    if (shouldLog)
                        lastStallLogUtc = now;
                }
                if (shouldLog)
                    DiagnosticLog.ReportOperationStall(operationAgeMs);
            }
        }
    }
}
