using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FRTeachPendant
{
    /// <summary>
    /// Hosts an Internet Explorer frame embedded into a WinForms panel.
    ///
    /// FANUC controllers allow only 2 concurrent IE frames / ECHO sessions.
    /// InternetExplorer.Application COM creates frames inside one shared
    /// iexplore.exe -Embedding broker process; Quit() closes the frame window
    /// but leaves HTTP keep-alive sockets ESTABLISHED in that broker, so the
    /// controller keeps counting stale frames and rejects new connections.
    ///
    /// This class tracks active frames globally. When the last frame closes it
    /// terminates the orphaned -Embedding broker process, which immediately
    /// closes all lingering TCP sockets to the controller. Program.Main also
    /// runs the same orphan cleanup at startup for crashes/restarts.
    /// </summary>
    internal sealed class IeBrowserHost
    {
        private static readonly Guid CLSID_InternetExplorer =
            new Guid("0002DF01-0000-0000-C000-000000000046");

        private static int activeFrames;
        private static readonly object brokerLock = new object();

        private const int GWL_STYLE = -16;
        private const int WS_CHILD = 0x40000000;
        private const int WS_VISIBLE = 0x10000000;
        private const int WS_CLIPSIBLINGS = 0x04000000;
        private const int WS_CLIPCHILDREN = 0x02000000;
        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_HIDEWINDOW = 0x0080;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const int WM_SETREDRAW = 0x000B;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(
            IntPtr hWndParent, IntPtr hWndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(
            IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("shell32.dll")]
        private static extern void DragAcceptFiles(IntPtr hWnd, bool fAccept);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool IsWow64Process(IntPtr hProcess, out bool wow64Process);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X, Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        private object comObject;
        private IntPtr hwnd = IntPtr.Zero;
        private Control host;
        private uint processId;
        private System.Windows.Forms.Timer geometryTimer;
        private int geometryRetries;
        private string pendingUrl;
        private string lastNavigationUrl;
        private int navigationRetryCount;
        private int preNavigateChecks;
        private int contentReadyChecks;
        private bool contentReadySignaled;
        private int lateDiagnosticsTicks;
        private bool lateDiagnosticsDone;

        /// <summary>
        /// Raised once the delayed ECHO navigation has finished loading (or a
        /// short timeout elapsed), so the host can remove its loading cover.
        /// </summary>
        public event EventHandler ContentReady;

        public bool IsRunning { get { return comObject != null && hwnd != IntPtr.Zero; } }
        public IntPtr Handle { get { return hwnd; } }
        public uint ProcessId { get { return processId; } }

        /// <summary>
        /// Starts an IE frame and embeds it into hostControl. Must be called on
        /// the UI thread.
        /// </summary>
        public bool Start(Control hostControl, string url)
        {
            if (hostControl == null || hostControl.IsDisposed || !hostControl.IsHandleCreated)
                return false;

            if (IsRunning)
            {
                host = hostControl;
                if (!string.IsNullOrEmpty(url))
                    Navigate(url);
                ResizeToHost();
                SyncVisibility();
                return true;
            }

            try
            {
                // A leftover 64-bit -Embedding broker from an earlier session can
                // be reused by COM even when this process is x86, which would
                // load 64-bit iexplore.exe and fail to instantiate the 32-bit
                // FANUC UIF ActiveX controls. Clear orphaned brokers first.
                if (Volatile.Read(ref activeFrames) == 0)
                    ReleaseOrphanedBroker(false);

                Type ieType = Type.GetTypeFromCLSID(CLSID_InternetExplorer, true);
                comObject = Activator.CreateInstance(ieType);
                Interlocked.Increment(ref activeFrames);
                dynamic ie = comObject;

                // Configure chrome while the frame is still invisible so COM
                // property setters cannot re-show the top-level IE window.
                // Keep Visible=false throughout COM setup: setting Visible=true
                // makes IE create a top-level 640x480 IEFrame that IE itself
                // asynchronously repositions to (0,0) before our ShowWindow(SW_HIDE)
                // runs, producing a visible white flash on the desktop.
                ie.AddressBar = false;
                ie.MenuBar = false;
                ie.StatusBar = false;
                ie.ToolBar = 0;
                // Silent suppresses ActiveX security prompts so the ECHO page
                // loads without user interaction and without modifying system
                // Internet Explorer security zone policies.
                ie.Silent = true;
                try { ie.RegisterAsDropTarget = false; }
                catch { }
                ie.Visible = false;
                ie.Left = -32000;
                ie.Top = -32000;
                ie.Width = 640;
                ie.Height = 480;
                IntPtr newHwnd = GetBrowserHwnd(ie);
                if (newHwnd == IntPtr.Zero)
                {
                    // Some IE builds delay frame creation until the first
                    // navigation; about:blank creates it without touching ECHO.
                    try { ie.Navigate2("about:blank"); }
                    catch { }
                    newHwnd = GetBrowserHwnd(ie);
                }
                if (newHwnd == IntPtr.Zero)
                {
                    // Last-resort fallback for builds with no HWND while hidden.
                    ie.Visible = true;
                    newHwnd = GetBrowserHwnd(ie);
                }
                if (newHwnd == IntPtr.Zero)
                    throw new InvalidOperationException("Internet Explorer did not provide a window handle.");

                // Hide immediately before reparenting so no white top-level
                // IE window flashes on screen.
                ShowWindow(newHwnd, SW_HIDE);
                SetWindowPos(newHwnd, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_HIDEWINDOW | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                hwnd = newHwnd;

                host = hostControl;
                // Suspend host repainting while the IE frame is reparented and
                // sized so the panel does not flash a blank rectangle.
                SendMessage(host.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                try
                {
                    SetParent(hwnd, host.Handle);
                    // Keep WS_VISIBLE off until ResizeToHost() has placed the
                    // child; otherwise the blank about:blank frame paints once
                    // at (0,0) of the host before being moved into position.
                    SetWindowLong(hwnd, GWL_STYLE,
                        WS_CHILD | WS_CLIPSIBLINGS | WS_CLIPCHILDREN);
                    try { DragAcceptFiles(hwnd, false); }
                    catch { }

                    uint pid;
                    GetWindowThreadProcessId(hwnd, out pid);
                    processId = pid;

                    ResizeToHost();
                }
                finally
                {
                    SendMessage(host.Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                    if (!host.IsDisposed)
                        host.Invalidate(true);
                }

                SyncVisibility();
                // Create the document window with about:blank first (does not
                // touch $TX), then defer ECHO navigation until that document
                // window has settled at 640x480. echo.stm's own
                // setViewPort(0,0) writes whatever window.innerWidth/Height it
                // sees into $TX on load.
                try { ie.Navigate2("about:blank"); }
                catch { }
                pendingUrl = url;
                lastNavigationUrl = url;
                navigationRetryCount = 0;
                StartGeometrySync();

                // IE10+ manager frame is always 64-bit on 64-bit Windows; the
                // 32-bit ActiveX controls live in a 32-bit tab process. Query
                // bitness via IsWow64Process only (MainModule.FileName would
                // throw a first-chance Win32Exception crossing 32/64 bit).
                string ieBitness = "unknown";
                try
                {
                    using (Process ieProc = Process.GetProcessById((int)processId))
                    {
                        bool wow64;
                        if (IsWow64Process(ieProc.Handle, out wow64))
                            ieBitness = wow64 ? "x86" : "x64";
                    }
                }
                catch { }
                DiagnosticLog.Info(
                    "Created IE frame: HWND=" + hwnd +
                    ", IE process=" + processId + ", host=" + host.Name +
                    ", managerBitness=" + ieBitness);
                return true;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Error(ex, "Failed to create IE frame");
                Close();
                return false;
            }
        }

        /// <summary>
        /// Reads the browser's top-level HWND, allowing a short window for IE
        /// to finish creating the frame asynchronously without making it visible.
        /// </summary>
        private static IntPtr GetBrowserHwnd(dynamic ie)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    IntPtr h = new IntPtr((int)ie.HWND);
                    if (h != IntPtr.Zero)
                        return h;
                }
                catch { }
                if (attempt < 9)
                    Thread.Sleep(20);
            }
            return IntPtr.Zero;
        }

        public void Navigate(string url)
        {
            if (!IsRunning || string.IsNullOrEmpty(url))
                return;
            try
            {
                if (!string.IsNullOrEmpty(pendingUrl))
                {
                    // Startup navigation is waiting for the document window
                    // to settle at the original 640x480 viewport.
                    pendingUrl = url;
                    return;
                }
                ResizeToHost();
                dynamic ie = comObject;
                ie.Navigate2(url);
                lastNavigationUrl = url;
                navigationRetryCount = 0;
                contentReadyChecks = 0;
                contentReadySignaled = false;
                lateDiagnosticsTicks = 0;
                lateDiagnosticsDone = false;
                StartGeometrySync();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "IE navigation failed: " + url);
            }
        }

        public void Show()
        {
            if (!IsRunning)
                return;
            try
            {
                ShowWindow(hwnd, SW_SHOW);
                ResizeToHost();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to show IE frame");
            }
        }

        public void Hide()
        {
            if (!IsRunning)
                return;
            try { ShowWindow(hwnd, SW_HIDE); }
            catch (Exception ex) { DiagnosticLog.Warn(ex, "Failed to hide IE frame"); }
        }

        // Original in-process WebBrowser / WebView2 geometry inside pnCGTP.
        // Keep the ECHO viewport identical so the controller page does not
        // show a black strip on the right or bottom.
        private const int ContentLeft = 3;
        private const int ContentTop = 3;
        private const int ContentWidth = 640;
        private const int ContentHeight = 480;

        /// <summary>
        /// Returns the IE document window that actually hosts the HTML viewport.
        /// IE recreates this child during navigation, so it is looked up each time.
        /// </summary>
        private IntPtr FindDocumentWindow()
        {
            if (hwnd == IntPtr.Zero)
                return IntPtr.Zero;
            IntPtr doc = FindWindowEx(hwnd, IntPtr.Zero, "Internet Explorer_Server", null);
            if (doc != IntPtr.Zero)
                return doc;
            // IE layering varies by version: Frame Tab -> TabWindowClass ->
            // Shell DocObject View -> Internet Explorer_Server.
            IntPtr found = IntPtr.Zero;
            EnumChildWindows(hwnd, delegate(IntPtr child, IntPtr lParam)
            {
                StringBuilder cls = new StringBuilder(64);
                GetClassName(child, cls, cls.Capacity);
                if (string.Equals(cls.ToString(), "Internet Explorer_Server",
                    StringComparison.OrdinalIgnoreCase))
                {
                    found = child;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>
        /// Sizes the IE window so the HTML document viewport is exactly 640x480
        /// at (3,3) inside pnCGTP, regardless of IE borders/chrome.
        /// </summary>
        public void ResizeToHost()
        {
            if (!IsRunning || host == null || host.IsDisposed || !host.IsHandleCreated)
                return;
            Form owner = host.FindForm();
            if (owner != null && owner.WindowState == FormWindowState.Minimized)
                return;
            try
            {
                RECT frameRect;
                if (!GetWindowRect(hwnd, out frameRect) ||
                    frameRect.Right <= frameRect.Left || frameRect.Bottom <= frameRect.Top)
                    return;

                IntPtr doc = FindDocumentWindow();
                int offsetX = 0, offsetY = 0, docW = 0, docH = 0;
                if (doc != IntPtr.Zero)
                {
                    RECT docClient;
                    POINT docOrigin = new POINT(0, 0);
                    if (GetClientRect(doc, out docClient) && ClientToScreen(doc, ref docOrigin))
                    {
                        offsetX = docOrigin.X - frameRect.Left;
                        offsetY = docOrigin.Y - frameRect.Top;
                        docW = docClient.Right;
                        docH = docClient.Bottom;
                    }
                }
                if (docW <= 0 || docH <= 0)
                {
                    RECT frameClient;
                    POINT origin = new POINT(0, 0);
                    if (GetClientRect(hwnd, out frameClient) && ClientToScreen(hwnd, ref origin))
                    {
                        offsetX = origin.X - frameRect.Left;
                        offsetY = origin.Y - frameRect.Top;
                        docW = frameClient.Right;
                        docH = frameClient.Bottom;
                    }
                }
                if (docW <= 0 || docH <= 0)
                    return;

                // For a WS_CHILD window SetWindowPos takes parent-client
                // coordinates, not screen coordinates.
                int newX = ContentLeft - offsetX;
                int newY = ContentTop - offsetY;
                int newW = (frameRect.Right - frameRect.Left) + (ContentWidth - docW);
                int newH = (frameRect.Bottom - frameRect.Top) + (ContentHeight - docH);

                SetWindowPos(hwnd, IntPtr.Zero, newX, newY, newW, newH,
                    SWP_NOZORDER | SWP_NOACTIVATE);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to resize IE frame");
            }
        }

        private bool GetDocumentViewport(out int width, out int height)
        {
            width = 0;
            height = 0;
            try
            {
                IntPtr doc = FindDocumentWindow();
                if (doc == IntPtr.Zero)
                    return false;
                RECT rc;
                if (!GetClientRect(doc, out rc))
                    return false;
                width = rc.Right;
                height = rc.Bottom;
                return width > 0 && height > 0;
            }
            catch { return false; }
        }

        /// <summary>
        /// IE creates/recreates its document window asynchronously. First
        /// settle the embedded document at the original 640x480, then navigate
        /// to the ECHO page so its own setViewPort(0,0) reports 640x480 to the
        /// controller instead of a transient 624x441 frame. Continue correcting
        /// geometry briefly after navigation as well.
        /// </summary>
        private void StartGeometrySync()
        {
            try
            {
                StopGeometrySync();
                geometryRetries = 48;
                preNavigateChecks = 0;
                contentReadyChecks = 0;
                navigationRetryCount = 0;
                contentReadySignaled = false;
                lateDiagnosticsTicks = 0;
                lateDiagnosticsDone = false;
                System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
                timer.Interval = 250;
                timer.Tick += delegate(object sender, EventArgs e)
                {
                    if (!IsRunning)
                    {
                        StopGeometrySync();
                        return;
                    }
                    ResizeToHost();

                    string deferred = pendingUrl;
                    if (!string.IsNullOrEmpty(deferred))
                    {
                        int w, h;
                        bool ready = GetDocumentViewport(out w, out h) &&
                                     w == ContentWidth && h == ContentHeight;
                        preNavigateChecks++;
                        if (ready || preNavigateChecks >= 16)
                        {
                            pendingUrl = null;
                            try
                            {
                                dynamic ie = comObject;
                                ie.Navigate2(deferred);
                                DiagnosticLog.Info(
                                    "Navigated IE frame after viewport settled: " + w + "x" + h);
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLog.Warn(ex, "IE navigation failed: " + deferred);
                            }
                        }
                        return;
                    }

                    if (!contentReadySignaled)
                    {
                        bool loaded = false;
                        string currentUrl = string.Empty;
                        try
                        {
                            dynamic ie = comObject;
                            loaded = !ie.Busy && ie.ReadyState == 4;
                            currentUrl = Convert.ToString(ie.LocationURL) ?? string.Empty;
                        }
                        catch { }
                        contentReadyChecks++;
                        // IE can silently ignore Navigate2 while its hidden
                        // document window is settling, leaving the panel on
                        // about:blank. Re-issue the ECHO navigation once before
                        // signaling ContentReady so a transient failure does
                        // not turn into a permanently blank pendant screen.
                        if (loaded && navigationRetryCount < 1 &&
                            !string.IsNullOrEmpty(lastNavigationUrl) &&
                            contentReadyChecks >= 4 &&
                            (string.IsNullOrEmpty(currentUrl) ||
                             string.Equals(currentUrl, "about:blank", StringComparison.OrdinalIgnoreCase)))
                        {
                            navigationRetryCount++;
                            contentReadyChecks = 0;
                            try
                            {
                                dynamic ie = comObject;
                                ie.Navigate2(lastNavigationUrl);
                                DiagnosticLog.Warn(
                                    "IE navigation stayed on about:blank; retrying: " + lastNavigationUrl);
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLog.Warn(ex,
                                    "IE navigation retry failed: " + lastNavigationUrl);
                            }
                            return;
                        }
                        // ECHO pages can remain "busy" due to long-lived streams;
                        // a 5s cap guarantees the cover is never stuck.
                        if (loaded || contentReadyChecks >= 20)
                        {
                            contentReadySignaled = true;
                            try
                            {
                                EventHandler handler = ContentReady;
                                if (handler != null)
                                    handler(this, EventArgs.Empty);
                            }
                            catch { }
                            DiagnosticLog.Info(
                                "IE ECHO content ready: " + (loaded ? "document complete" : "timeout"));
                            DumpContentDiagnostics();
                        }
                    }

                    if (contentReadySignaled && !lateDiagnosticsDone && ++lateDiagnosticsTicks >= 12)
                    {
                        lateDiagnosticsDone = true;
                        DumpContentDiagnostics(true);
                    }

                    if (contentReadySignaled && --geometryRetries <= 0)
                        StopGeometrySync();
                };
                geometryTimer = timer;
                timer.Start();
            }
            catch { }
        }

        /// <summary>
        /// Logs the actual ECHO frameset and every child frame's URL, <object>
        /// classids and visible text once loading settles, so a blank ECHO panel
        /// can be traced to navigation, ActiveX instantiation or controller
        /// registration.
        /// </summary>
        private void DumpContentDiagnostics(bool late = false)
        {
            string prefix = late ? "IE ECHO late " : "IE ECHO ";
            try
            {
                dynamic ie = comObject;
                string url = string.Empty;
                try { url = Convert.ToString(ie.LocationURL); }
                catch { }
                dynamic doc = null;
                try { doc = ie.Document; }
                catch { }
                if (doc == null)
                {
                    DiagnosticLog.Info(prefix + "content: url=" + url + ", document=<null>");
                    return;
                }
                int frameCount = 0;
                try { frameCount = doc.Frames.Length; }
                catch { }
                DiagnosticLog.Info(prefix + "content: url=" + url + ", frames=" + frameCount);

                for (int i = -1; i < frameCount; i++)
                {
                    dynamic frameDoc = null;
                    dynamic frameWin = null;
                    if (i < 0)
                        frameDoc = doc;
                    else
                    {
                        try { frameWin = doc.Frames.Item(i); }
                        catch { }
                        if (frameWin != null)
                        {
                            try { frameDoc = frameWin.Document; }
                            catch { }
                        }
                    }
                    if (frameDoc == null)
                    {
                        DiagnosticLog.Info(prefix + "frame[" + i + "]: document=<null>");
                        continue;
                    }

                    string fUrl = string.Empty;
                    string fTitle = string.Empty;
                    string fText = string.Empty;
                    string fObjects = string.Empty;
                    try
                    {
                        if (frameWin != null)
                            fUrl = Convert.ToString(frameWin.Location.Href);
                        else
                            fUrl = url;
                    }
                    catch { }
                    try { fTitle = Convert.ToString(frameDoc.Title); }
                    catch { }
                    try
                    {
                        dynamic body = frameDoc.Body;
                        if (body != null)
                        {
                            string inner = Convert.ToString(body.InnerText) ?? string.Empty;
                            inner = inner.Replace("\r", " ").Replace("\n", " ").Trim();
                            fText = inner.Length > 240 ? inner.Substring(0, 240) : inner;
                        }
                    }
                    catch { }
                    try
                    {
                        dynamic objs = frameDoc.getElementsByTagName("object");
                        int count = objs.Length;
                        StringBuilder classIds = new StringBuilder();
                        for (int k = 0; k < count && k < 8; k++)
                        {
                            try
                            {
                                dynamic obj = objs.Item(k);
                                string classId = Convert.ToString(obj.getAttribute("classid")) ?? string.Empty;
                                string inst = "?";
                                string ready = "?";
                                try { inst = (obj.Object != null) ? "yes" : "no"; }
                                catch { inst = "err"; }
                                try { ready = Convert.ToString(obj.readyState) ?? "?"; }
                                catch { }
                                classIds.Append(classId).Append("{inst=").Append(inst)
                                    .Append(",rs=").Append(ready).Append("};");
                            }
                            catch { }
                        }
                        fObjects = count.ToString() + "[" + classIds.ToString() + "]";
                    }
                    catch { }

                    DiagnosticLog.Info(
                        prefix + "frame[" + i + "]: url=" + fUrl +
                        ", title=" + fTitle + ", objects=" + fObjects +
                        ", text=" + fText);
                }
            }
            catch { }
        }

        private void StopGeometrySync()
        {
            System.Windows.Forms.Timer timer = geometryTimer;
            geometryTimer = null;
            if (timer != null)
            {
                try { timer.Stop(); timer.Dispose(); }
                catch { }
            }
        }

        public void SyncVisibility()
        {
            if (!IsRunning || host == null)
                return;
            if (host.Visible)
                Show();
            else
                Hide();
        }

        /// <summary>
        /// Unloads the FANUC ECHO page and releases this IE frame. When the last
        /// frame closes, terminates the shared -Embedding IE broker so all
        /// lingering HTTP connections to controllers are closed immediately.
        /// Safe to call repeatedly.
        /// </summary>
        public void Close()
        {
            IntPtr oldHwnd = hwnd;
            uint oldPid = processId;
            object ie = comObject;
            bool counted = ie != null;
            comObject = null;
            hwnd = IntPtr.Zero;
            host = null;
            processId = 0;
            pendingUrl = null;
            StopGeometrySync();
            try
            {
                EventHandler handler = ContentReady;
                if (handler != null)
                    handler(this, EventArgs.Empty);
            }
            catch { }

            if (ie != null)
            {
                try
                {
                    dynamic browser = ie;
                    // Do not navigate to about:blank before Quit(): that would
                    // cross back into the Internet zone (Protected Mode ON),
                    // forcing a tab process switch and disconnecting the COM
                    // object before Quit() can run (0x800706B5). The orphaned
                    // broker is killed right after the last frame closes, which
                    // unloads the ECHO page and its sockets immediately.
                    try
                    {
                        browser.Left = -32000;
                        browser.Top = -32000;
                    }
                    catch { }
                }
                catch { }
            }

            if (oldHwnd != IntPtr.Zero)
            {
                // Never reparent to the desktop: SetParent(0) turns the
                // embedded frame into a visible top-level window for one paint
                // cycle, which is the flash seen when closing.
                try
                {
                    ShowWindow(oldHwnd, SW_HIDE);
                    SetWindowPos(oldHwnd, IntPtr.Zero, 0, 0, 0, 0,
                        SWP_HIDEWINDOW | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                }
                catch { }
            }

            if (ie != null)
            {
                try
                {
                    dynamic browser = ie;
                    try { browser.Quit(); }
                    catch { }
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Warn(ex, "Failed to quit IE frame");
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(ie); }
                    catch { }
                }
            }

            if (counted && Interlocked.Decrement(ref activeFrames) <= 0)
            {
                // Release the -Embedding broker synchronously before returning.
                // Quit() only closes the frame window: its HTTP keep-alive
                // sockets to the controller stay ESTABLISHED in the broker, so
                // FANUC keeps counting those IE instances. A device switch
                // immediately opens a new frame; asynchronous cleanup would
                // lose the race and COM would reuse the stale broker, quickly
                // exceeding the controller's IE instance limit.
                ReleaseOrphanedBroker();
            }

            if (oldHwnd != IntPtr.Zero)
                DiagnosticLog.Info("Closed IE frame: HWND=" + oldHwnd + ", IE process=" + oldPid);
        }

        /// <summary>
        /// Terminates iexplore.exe processes that have no visible IEFrame
        /// window (the hidden -Embedding COM broker). Safe: normal user IE
        /// windows always have a visible IEFrame and are never touched.
        /// </summary>
        private static void ReleaseOrphanedBroker(bool delay = true)
        {
            if (delay)
                Thread.Sleep(300);
            lock (brokerLock)
            {
                if (Volatile.Read(ref activeFrames) > 0)
                    return;

                try
                {
                    HashSet<int> visibleFrames = new HashSet<int>();
                    EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                    {
                        if (!IsWindowVisible(hWnd))
                            return true;
                        StringBuilder cls = new StringBuilder(128);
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
                            DiagnosticLog.Info("Released orphaned IE broker process: " + p.Id);
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Warn(ex, "Failed to release orphaned IE broker");
                }
            }
        }
    }
}
