using FRTeachPendant.Properties;
using FTPClient;
using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static System.Net.WebRequestMethods;

namespace FRTeachPendant
{

    public partial class mainForm : Form
    {
        private DeviceEntry launchDevice;
        private int echoPort = 80;
        private int ftpPort = 21;

        private string EchoBaseUrl(string ip = null)
        {
            string host = string.IsNullOrEmpty(ip) ? tb_robotIP.Text : ip;
            return MkWebClient.BuildBaseUrl(host, echoPort);
        }

        public string LaunchDeviceId
        {
            get { return launchDevice != null ? launchDevice.Id : null; }
        }

        public string LaunchIp
        {
            get { return launchDevice != null ? launchDevice.Ip : null; }
        }

        public int LaunchEchoPort
        {
            get { return launchDevice != null ? launchDevice.EchoPort : 80; }
        }

        /// <summary>
        /// True while this pendant uses an embedded IE frame (R-30iA/R-30iB/
        /// R-30iB Plus). FANUC controllers accept at most 2 IE frame sessions
        /// per PC, regardless of controller IP or ECHO port. R-50iA uses
        /// WebView2 instead and does not consume an IE frame slot.
        /// Defaults to true until the controller model is known so a launch
        /// in progress is counted conservatively.
        /// </summary>
        public bool UsesIeBrowser { get; private set; } = true;

        public mainForm() : this(null)
        {
        }

        public mainForm(DeviceEntry device)
        {
            InitializeComponent();

            // Each pendant gets a dedicated WebView2 userDataFolder so its
            // msedgewebview2.exe browser process, IE session and connection
            // pool are fully isolated from every other pendant window.
            webView2UserDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FRTeachPendant", "WebView2_Instances",
                "Instance_" + Guid.NewGuid().ToString("N"));

            pnCGTP.Resize += (s, e) => ieBrowser.ResizeToHost();
            pnCGTP.VisibleChanged += (s, e) => ieBrowser.SyncVisibility();
            ieLoadingOverlay.Dock = DockStyle.Fill;
            ieLoadingOverlay.BackColor = this.BackColor;
            ieLoadingOverlay.Visible = false;
            ieLoadingOverlay.Enabled = false;
            pnCGTP.Controls.Add(ieLoadingOverlay);
            ieLoadingOverlay.BringToFront();
            ieBrowser.ContentReady += delegate
            {
                UpdateUI(() => ieLoadingOverlay.Visible = false);
            };
            // FANUC ECHO pages have a fixed layout. Suppress wheel input over
            // the browser viewport through the control-level WheelInputGuard
            // (installed in Program.Main), plus WebView2 settings/scripts.
            WheelInputGuard.Register(pnCGTP);

            PrepareFunctionKeyRow();
            LayoutFunctionKeys(0);
            SetFunctionKeysEnabled(false);

            launchDevice = device;
            if (launchDevice != null)
            {
                if (launchDevice.EchoPort > 0 && launchDevice.EchoPort <= 65535)
                    echoPort = launchDevice.EchoPort;
                if (launchDevice.FtpPort > 0 && launchDevice.FtpPort <= 65535)
                    ftpPort = launchDevice.FtpPort;
            }

            // Tooltips and UI text follow the language in config.xml
            ApplyLanguage();

            // Connection settings and connect/disconnect controls are managed by the device list.
            pn_RobotCfg.Visible = false;
            bt_ConnectRobot.Visible = false;

            if (launchDevice != null)
            {
                tb_robotIP.Text = launchDevice.Ip;
                tb_name.Text = string.IsNullOrEmpty(launchDevice.UserName) ? "anonymous" : launchDevice.UserName;
                tb_password.Text = string.IsNullOrEmpty(launchDevice.Password) ? "anonymous@" : launchDevice.Password;
                Text = "TeachPendant - " + launchDevice.Name + " (" + launchDevice.Ip + ")";
            }
        }

        #region Global Variables
        //FTP
        public bool robotIsConnected = false;
        public FTPClient.FtpClient ftpClient;

        //Button status
        bool bt_ShiftLPressed = false;

        //Robot Type
        string robotType = "";
        string robotName = "";

        // WebView2 initialization is started once on the UI thread. Connection
        // code awaits this task before navigating the R-50iA ECHO page.
        private Task<bool> webView2InitTask;
        private bool webView2Ready;
        private double desiredWebView2Zoom = 1.0;
        private readonly string webView2UserDataFolder;

        // Each pendant has its own out-of-process IE frame. Sharing the
        // in-process WebBrowser ActiveX across pendants makes FANUC controllers
        // see stale/merged IE frames and reject ECHO display.
        private readonly IeBrowserHost ieBrowser = new IeBrowserHost();
        // Opaque cover shown over pnCGTP while the embedded IE frame loads
        // about:blank and the ECHO page; hides its white blank phase.
        private readonly Panel ieLoadingOverlay = new Panel();

        // Pendant instances launched from the device manager have no manual
        // connect/disconnect controls, so an unconnected instance closes itself.
        private bool isAutoClosing = false;

        // Switching devices in the manager reconnects this single pendant
        // window instead of opening another IE frame / ECHO session.
        private int reconnectBusy;
        private DeviceEntry pendingReconnectDevice;

        // SIM_KEY reports are queued and sent strictly one at a time by a single
        // background worker. Every press is delivered in order - including the
        // per-byte stream from the Keyboard text input - while still avoiding
        // stacked concurrent HTTP calls that could freeze the controller/UI.
        private int keyWorkerRunning;

        // Connection polling is asynchronous but the WinForms timer fires every
        // 300ms. Keep only one check in flight and require several consecutive
        // failures before declaring the controller offline. The generation is
        // bumped by InitAll() so a late result from an old check is ignored.
        private const int DisconnectFailureThreshold = 3;
        private int connectionCheckRunning;
        private int consecutiveConnectionFailures;
        private long connectionCheckGeneration;

        #endregion

        #region FTP lifetime helpers

        // Each pendant instance owns its own FTP connection. Disconnecting is
        // fire-and-forget with bounded socket timeouts so closing a window or
        // losing the controller can never block the UI thread.
        private FTPClient.FtpClient TakeFtpClient()
        {
            return Interlocked.Exchange(ref ftpClient, null);
        }

        private void StoreFtpClient(FTPClient.FtpClient client)
        {
            FTPClient.FtpClient previous = Interlocked.Exchange(ref ftpClient, client);
            if (previous != null && !ReferenceEquals(previous, client))
                CloseFtpClient(previous);
        }

        private static void CloseFtpClient(FTPClient.FtpClient client)
        {
            if (client == null)
                return;
            try
            {
                Task.Run(() =>
                {
                    try { client.Disconnect(); }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Warn(ex, "FTP disconnect failed");
                    }
                });
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to schedule FTP disconnect");
            }
        }

        #endregion

        #region Connect and disconnect
        private async void bt_ConnectRobot_Click(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated || isAutoClosing)
                return;
            await ConnectToControllerAsync(sender, e);
        }

        /// <summary>
        /// Reuses this pendant window for another device. FANUC controllers
        /// accept only a small number of concurrent IE frame / ECHO sessions,
        /// so the device manager keeps one pendant and calls this method when
        /// the user switches devices. Queued switches are collapsed so the
        /// last selected device always wins.
        /// </summary>
        public async void ReconnectTo(DeviceEntry device)
        {
            if (IsDisposed || !IsHandleCreated || isAutoClosing || device == null)
                return;
            if (Interlocked.Exchange(ref reconnectBusy, 1) != 0)
            {
                pendingReconnectDevice = device;
                DiagnosticLog.Info("Queued pendant reconnect to " + device.Name + " (" + device.Ip + ")");
                return;
            }

            try
            {
                DeviceEntry target = device;
                while (target != null && !IsDisposed && IsHandleCreated && !isAutoClosing)
                {
                    pendingReconnectDevice = null;
                    // Tear down the old controller session (IE frame, FTP,
                    // key queue, polling timer) before opening the new one.
                    InitAll();
                    robotType = string.Empty;
                    robotName = string.Empty;
                    launchDevice = target;
                    if (target.EchoPort > 0 && target.EchoPort <= 65535)
                        echoPort = target.EchoPort;
                    if (target.FtpPort > 0 && target.FtpPort <= 65535)
                        ftpPort = target.FtpPort;
                    tb_robotIP.Text = target.Ip;
                    tb_name.Text = string.IsNullOrEmpty(target.UserName) ? "anonymous" : target.UserName;
                    tb_password.Text = string.IsNullOrEmpty(target.Password) ? "anonymous@" : target.Password;
                    Text = "TeachPendant - " + target.Name + " (" + target.Ip + ")";
                    DiagnosticLog.Info(
                        "Reconnect pendant to " + target.Name + " (" + target.Ip + ":" + echoPort + ")");

                    await ConnectToControllerAsync(this, EventArgs.Empty);
                    target = pendingReconnectDevice;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Error(ex, "Failed to reconnect pendant");
            }
            finally
            {
                pendingReconnectDevice = null;
                Interlocked.Exchange(ref reconnectBusy, 0);
            }
        }

        private async Task ConnectToControllerAsync(object sender, EventArgs e)
        {
            string robotIp = tb_robotIP.Text;
            string adminName = tb_name.Text;
            string adminPass = tb_password.Text;

            DiagnosticLog.BeginOperation("Connect pendant to " + robotIp);
            try
            {
                #region Ping
                bool pingOk = false;
                using (Ping ping = new Ping())
                {
                    try
                    {
                        PingReply reply = await ping.SendPingAsync(robotIp, 500);
                        pingOk = reply != null && reply.Status == IPStatus.Success;
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Warn(ex, "Ping failed for " + robotIp);
                        UpdateUI(InitAll);
                        MessageBox.Show(PFormat("MsgInvalidIp", ex.Message));
                        return;
                    }
                }
                if (!pingOk)
                {
                    UpdateUI(InitAll);
                    MessageBox.Show(PText("MsgPingFailed"));
                    return;
                }
                #endregion

                // Connect to the robot controller
                if (!robotIsConnected)
                {
                    bt_ConnectRobot.Text = PText("BtConnecting");

                    try
                    {
                        string detectedType = await Task.Run(
                            () => RobotChecker.GetRobotVersion(robotIp, ftpPort));

                        if (string.Equals(detectedType, "Unknown", StringComparison.OrdinalIgnoreCase))
                        {
                            UpdateUI(() =>
                            {
                                pnKeyboard.Enabled = false;
                                SetFunctionKeysEnabled(false);
                                InitAll();
                                MessageBox.Show(PText("MsgUnsupportedController"));
                            });
                            return;
                        }
                        robotType = detectedType;

                        // Load Karel program to the controller (background only).
                        int controllerType = ControllerType(detectedType);
                        if (controllerType == 0)
                        {
                            UpdateUI(() =>
                            {
                                InitAll();
                                MessageBox.Show(PText("MsgUnsupportedController"));
                            });
                            return;
                        }

                        bool pcLoaded = await Task.Run(
                            () => FRLoadUserPC.LoadMKWebServer(
                                robotIp, controllerType, adminName, adminPass, this, echoPort, ftpPort));

                        if (!pcLoaded)
                        {
                            UpdateUI(() =>
                            {
                                InitAll();
                                MessageBox.Show(PText("MsgKarelLoadError"));
                            });
                            return;
                        }

                        int authStatus = await Task.Run(
                            () => MkWebClient.CheckAuthStatus(EchoBaseUrl(robotIp)));
                        if (authStatus != 0)
                        {
                            UpdateUI(() =>
                            {
                                InitAll();
                                if (TopMost) bt_topMost_Click(sender, e);
                                if (authStatus == 1)
                                {
                                    MessageBox.Show(PText("Msg401"), PText("CaptionAuth"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }
                                else if (authStatus == 2)
                                {
                                    MessageBox.Show(PText("Msg402"), PText("CaptionPayment"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }
                                else if (authStatus == 3)
                                {
                                    MessageBox.Show(PText("Msg403"), PText("CaptionForbidden"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }
                                else
                                {
                                    MessageBox.Show(PText("MsgHttpError"), PText("CaptionAuth"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }
                            });
                            return;
                        }

                        Uri url = new Uri(EchoBaseUrl(robotIp) + "/frh/cgtp/echo.htm");

                        // ECHO engine is fixed by controller model. No config
                        // override may divert an R-30 series controller to
                        // WebView2:
                        //   R-30iA / R-30iB / R-30iB Plus -> IE WebBrowser (ActiveX CGTP)
                        //   R-50iA                       -> Edge WebView2 (jcgtp)
                        string model = (robotType ?? string.Empty).Trim();
                        bool useIe =
                            string.Equals(model, "R-30iA", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(model, "R-30iB", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(model, "R-30iB Plus", StringComparison.OrdinalIgnoreCase);
                        bool useEdge = string.Equals(model, "R-50iA", StringComparison.OrdinalIgnoreCase);
                        bool edgeReady = false;
                        if (useEdge && webView2InitTask != null)
                        {
                            Task<bool> initTask = webView2InitTask;
                            Task completed = await Task.WhenAny(initTask, Task.Delay(15000));
                            if (completed == initTask)
                            {
                                try { edgeReady = await initTask; }
                                catch { edgeReady = false; }
                            }
                            else
                            {
                                DiagnosticLog.Warn("WebView2 initialization timed out while connecting");
                            }
                        }

                        // Only UI state changes happen here: no HTTP/FTP calls
                        // on the UI thread.
                        UpdateUI(() =>
                        {
                            LayoutFunctionKeys(controllerType);
                            DiagnosticLog.Info(
                                "ECHO engine selected: " +
                                (useEdge
                                    ? (edgeReady ? "WebView2/jcgtp" : "WebView2/jcgtp (unavailable)")
                                    : (useIe ? "IE/ActiveX" : "none (unknown model)")) +
                                " [model=" + model + ", url=" + url + "]");
                            try
                            {
                                if (useIe)
                                {
                                    UsesIeBrowser = true;
                                    desiredWebView2Zoom = 1.0;
                                    wb_CGTP_Edge.Visible = false;
                                    if (webView2Ready && wb_CGTP_Edge.CoreWebView2 != null)
                                        wb_CGTP_Edge.Source = new Uri("about:blank");

                                    ieLoadingOverlay.Visible = true;
                                    ieLoadingOverlay.BringToFront();
                                    if (ieBrowser.Start(pnCGTP, url.ToString()))
                                    {
                                        // SetParent inserts the IE frame at the
                                        // top of pnCGTP's z-order; raise the
                                        // cover again so it stays above it.
                                        ieLoadingOverlay.BringToFront();
                                        ieBrowser.Show();
                                    }
                                    else
                                    {
                                        ieLoadingOverlay.Visible = false;
                                        SetCgTip("TipIeFailed");
                                    }
                                }
                                else if (useEdge)
                                {
                                    UsesIeBrowser = false;
                                    ieBrowser.Close();
                                    ieLoadingOverlay.Visible = false;

                                    if (edgeReady)
                                    {
                                        desiredWebView2Zoom = 0.6;
                                        wb_CGTP_Edge.Visible = true;
                                        wb_CGTP_Edge.ZoomFactor = desiredWebView2Zoom;
                                        wb_CGTP_Edge.Source = url;
                                    }
                                    else
                                    {
                                        wb_CGTP_Edge.Visible = false;
                                        SetCgTip("TipIeFailed");
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLog.Warn(ex, "Browser navigation failed during connect");
                            }
                        });

                        if (IsDisposed || !IsHandleCreated || isAutoClosing)
                            return;

                        // Read host name off the UI thread. System variables
                        // always use the R-30iB (*SYSTEM*) names on every controller.
                        string hostName;
                        try
                        {
                            hostName = await Task.Run(
                                () => MkWebClient.ReadVar(EchoBaseUrl(robotIp), "*SYSTEM*", "$HOSTNAME", "STR").Value);
                        }
                        catch (Exception ex)
                        {
                            DiagnosticLog.Warn(ex, "Failed to read controller host name");
                            UpdateUI(() =>
                            {
                                InitAll();
                                MessageBox.Show(PText("MsgHttpUnlock"));
                            });
                            return;
                        }

                        if (IsDisposed || !IsHandleCreated || isAutoClosing)
                            return;

                        bool exitView = cb_bfSelect.Checked;
                        UpdateUI(() =>
                        {
                            robotIsConnected = true;
                            robotName = hostName;
                            lb_HostName.Text = PFormat("LabHostName", hostName);
                        });

                        if (exitView)
                        {
                            SendKeyCode(robotIp, (int)KeyCodes.TpiEdit);
                            await Task.Delay(50);
                            SendKeyCode(robotIp, (int)KeyCodes.KYDisp);
                            SendKeyCode(robotIp, (int)KeyCodes.TpiEdit);
                            await Task.Delay(50);
                            SendKeyCode(robotIp, (int)KeyCodes.KYDisp);
                            SendKeyCode(robotIp, (int)KeyCodes.TpiEdit);
                            await Task.Delay(50);
                        }

                        // Connect to FTP server off the UI thread.
                        FTPClient.FtpClient newFtp = new FTPClient.FtpClient(robotIp, ftpPort, adminName, adminPass);
                        await Task.Run(() => newFtp.Connect());

                        if (IsDisposed || !IsHandleCreated || isAutoClosing)
                        {
                            CloseFtpClient(newFtp);
                            return;
                        }

                        StoreFtpClient(newFtp);

                        UpdateUI(() =>
                        {
                            timer1.Start();
                            bt_ConnectRobot.Text = PText("BtDisconnect");
                            bt_ConnectRobot.BackColor = Color.GreenYellow;
                            // Align the host name with the left edge of the CGTP
                            // display area; shift right only when the standalone
                            // Connect/Disconnect button is visible.
                            lb_HostName.Left = bt_ConnectRobot.Visible
                                ? bt_ConnectRobot.Right + 4
                                : pnCGTP.Left;
                            lb_HostName.Visible = true;
                            pnKeyboard.Enabled = true;
                            SetFunctionKeysEnabled(true);
                            pnKeyboard.Visible = true;
                            pn_RobotCfg.Visible = false;
                            try { AllowDrop = true; }
                            catch (InvalidOperationException ex)
                            {
                                // OLE drag-drop registration can fail if the
                                // shell/OLE apartment is unavailable; file
                                // upload is optional and must not break ECHO.
                                DiagnosticLog.Warn(ex, "DragDrop registration failed");
                            }
                        });
                    }
                    // Catch any exceptions that occur during the connection process.
                    catch (Exception ex)
                    {
                        DiagnosticLog.Error(ex, "Failed to connect pendant to " + robotIp);
                        UpdateUI(() =>
                        {
                            InitAll();
                            MessageBox.Show(PFormat("MsgErrorPrefix", ex.Message));
                        });
                    }
                }
                // Disconnect from the robot controller
                else if (robotIsConnected)
                {
                    UpdateUI(InitAll);
                }
            }
            finally
            {
                DiagnosticLog.EndOperation();
            }
        }

        private void UpdateUI(Action action)
        {
            if (action == null || IsDisposed || !IsHandleCreated)
                return;

            try
            {
                if (InvokeRequired)
                {
                    Invoke(action);
                }
                else if (!IsDisposed && IsHandleCreated)
                {
                    action();
                }
            }
            catch (ObjectDisposedException)
            {
                // The pendant window was closed while a background task was running.
            }
            catch (InvalidOperationException)
            {
                // The window handle is no longer available during shutdown.
            }
            catch (Exception ex)
            {
                // A UI update fault must never escape into a background thread
                // and tear down the process without a diagnostic entry.
                DiagnosticLog.Warn(ex, "UI update failed");
            }
        }

        private void UpdateUIAsync(Action action)
        {
            if (action == null || IsDisposed || !IsHandleCreated)
                return;

            try
            {
                if (InvokeRequired)
                    BeginInvoke(action);
                else if (!IsDisposed && IsHandleCreated)
                    action();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Async UI update failed");
            }
        }
        #endregion

        #region Send Key code
        public enum KeyCodes
        {
            // Arrow keys
            KyUpArrow = 212,
            KyDownArrow = 213,
            KyRightArrow = 208,
            KyLeftArrow = 209,

            // TPI keys
            TpiSelect = 143,
            TpiMenus = 144,
            TpiEdit = 145,
            TpiData = 146,
            TpiFunction = 147,

            // Misc. keys
            TpiItem = 148,
            TpiPctUp = 149,
            TpiPctDown = 150,
            TpiHold = 151,
            TpiStep = 152,
            TpiReset = 153,
            TpiGroup = 28,
            TpiIcon = 12288,

            // Shifted misc keys
            KyItemS = 154,
            TpiPctUpS = 155,
            TpiPctDownS = 156,
            TpiStepS = 157,
            TpiHoldS = 158,
            TpiResetS = 159,

            // Motion related keys
            TpiForward = 185,
            TpiBackward = 186,
            TpiCoord = 187,

            // Shifted motion related keys
            TpiForwardS = 200,
            TpiBackwardS = 201,
            TPiCoords = 202,

            // Keypad keys (shifted or unshifted)
            KyEnter = 13,
            KyBackspace = 8,
            KyComma = 44,
            KyMinus = 45,
            KyDot = 46,
            KyZero = 48,
            KyOne = 49,
            KyTwo = 50,
            KyThree = 51,
            KyFour = 52,
            KyFive = 53,
            KySix = 54,
            KySeven = 55,
            KyEight = 56,
            KyNine = 57,

            // Top row keys
            KyPrev = 128,
            KyF1 = 129,
            KyF2 = 131,
            KyF3 = 132,
            KyF4 = 133,
            KyF5 = 134,
            KyNext = 135,

            // Shifted top row keys
            KyPrevS = 136,
            KyF1S = 137,
            KyF2S = 138,
            KyF3S = 139,
            KyF4S = 140,
            KyF5S = 141,
            KyNextS = 142,

            // Shifted arrow keys
            KyUpArrowS = 204,
            KyDownArrowS = 205,
            KyRightArrowS = 206,
            KyLeftArrowS = 207,

            // User function keys
            KyUf1 = 173,
            KyUf2 = 174,
            KyUf3 = 175,
            KyUf4 = 176,
            KyUf5 = 177,
            KyUf6 = 178,
            KyUf7 = 210,

            // Shifted user function keys
            KyUf1S = 179,
            KyUf2S = 180,
            KyUf3S = 181,
            KyUf4S = 182,
            KyUf5S = 183,
            KyUf6S = 184,
            KyUf7S = 211,

            KYDispS = 227,
            KYDisp = 240,
            KYDiag = 239,
        }

        private readonly struct KeyReport
        {
            public readonly string BaseUrl;
            public readonly int Code;

            public KeyReport(string baseUrl, int code)
            {
                BaseUrl = baseUrl;
                Code = code;
            }
        }

        private readonly ConcurrentQueue<KeyReport> keyReports = new ConcurrentQueue<KeyReport>();

        public void SendKeyCode(string ip, int keyCode)
        {
            if (!robotIsConnected || IsDisposed || string.IsNullOrWhiteSpace(ip))
                return;

            // Capture the URL on the calling thread (the IP may come from the
            // UI textbox), then queue the report. Nothing is dropped: a single
            // worker sends reports one at a time in FIFO order.
            keyReports.Enqueue(new KeyReport(EchoBaseUrl(ip), keyCode));
            StartKeyWorker();
        }

        private void StartKeyWorker()
        {
            // Only one worker drains the queue at a time. If one is already
            // running it will pick up the newly queued report itself.
            if (Interlocked.CompareExchange(ref keyWorkerRunning, 1, 0) != 0)
                return;

            Task.Run(() =>
            {
                try
                {
                    KeyReport report;
                    while (!IsDisposed && robotIsConnected && keyReports.TryDequeue(out report))
                    {
                        try
                        {
                            MkWebClient.SimTpKey(report.BaseUrl, report.Code.ToString());
                        }
                        catch (Exception ex)
                        {
                            // Network errors are detected by the connection
                            // timer; record them for crash analysis only.
                            DiagnosticLog.Warn(
                                ex,
                                "SIM_KEY request failed. BaseUrl=" + report.BaseUrl +
                                ", keyCode=" + report.Code);
                        }
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref keyWorkerRunning, 0);

                    // A report may have been enqueued just as the queue emptied
                    // or the connection state changed. Re-check and restart so
                    // no queued press is left stranded.
                    if (!IsDisposed && robotIsConnected && !keyReports.IsEmpty)
                        StartKeyWorker();
                }
            });
        }

        // Drop any pending reports when the connection is torn down so a stale
        // press from the previous session is not delivered after reconnecting.
        private void ClearKeyQueue()
        {
            KeyReport ignored;
            while (keyReports.TryDequeue(out ignored))
            {
            }
        }
        #endregion

        #region Button Event
        private void bt_menu_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiMenus);
        }

        private void bt_prev_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyPrevS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyPrev);
            }
        }

        private void bt_f1_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF1S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF1);
            }

        }

        private void bt_select_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiSelect);
        }

        private void bt_edit_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiEdit);
        }

        private void bt_data_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiData);
        }

        private void bt_fctn_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiFunction);
        }

        private void bt_i_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiIcon);
        }

        private void bt_disp_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KYDispS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KYDisp);
            }
        }

        private void bt_arrowUP_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUpArrowS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUpArrow);
            }
        }

        private void bt_arrowDOWN_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyDownArrowS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyDownArrow);
            }
        }

        private void bt_arrowLEFT_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyLeftArrowS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyLeftArrow);
            }
        }

        private void bt_arrowRIGHT_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyRightArrowS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyRightArrow);
            }
        }

        private void bt_reset_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiResetS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiReset);
            }

        }

        private void bt_backspace_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyBackspace);
        }

        private void bt_item_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiItem);
        }

        private void bt_enter_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyEnter);
        }

        private void bt_num7_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KySeven);
        }

        private void bt_num8_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyEight);
        }

        private void bt_num9_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyNine);
        }

        private void bt_num4_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyFour);
        }

        private void bt_num5_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyFive);
        }

        private void bt_num6_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KySix);
        }

        private void bt_num1_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyOne);
        }

        private void bt_num2_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyTwo);
        }

        private void bt_num3_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyThree);
        }

        private void bt_num0_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyZero);
        }

        private void bt_dot_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyDot);
        }

        private void bt_comm_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyComma);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyMinus);
            }

        }

        private void bt_diag_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KYDiag);
        }

        private void bt_posn_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf7S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf7);
            }
        }

        private void bt_io_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf6S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf6);
            }
        }

        private void bt_status_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf5S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf5);
            }
        }

        private void bt_setup_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf4S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf4);
            }
        }

        private void bt_moveMenu_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf3S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf3);
            }
        }

        private void bt_tool2_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf2S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf2);
            }
        }

        private void bt_tool1_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf1S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyUf1);
            }
        }

        private void bt_step_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiStep);
        }

        private void bt_hold_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiHold);
        }

        private void bt_fwd_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiForwardS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiForward);
            }
        }

        private void bt_bwd_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiBackwardS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiBackward);
            }
        }

        private void bt_coord_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TPiCoords);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiCoord);
            }
        }

        private void bt_group_Click(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiGroup);
        }

        private void bt_speedUp_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiPctUpS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiPctUp);
            }
        }

        private void bt_speedDown_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiPctDownS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiPctDown);
            }
        }

        private void bt_shiftL_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed == false)
            {
                bt_ShiftLPressed = true;
                bt_shiftL.BackColor = Color.GreenYellow;
            }
            else
            {
                bt_ShiftLPressed = false;
                bt_shiftL.BackColor = Color.MediumBlue;
            }
        }


        private void bt_f2_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF2S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF2);
            }
        }

        private void bt_f3_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF3S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF3);
            }

        }

        private void bt_f4_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF4S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF4);
            }
        }

        private void bt_f5_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF5S);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyF5);
            }

        }

        private void bt_next_Click(object sender, EventArgs e)
        {
            if (bt_ShiftLPressed)
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyNextS);
            }
            else
            {
                SendKeyCode(tb_robotIP.Text, (int)KeyCodes.KyNext);
            }
        }

        private void bt_hold_Click_1(object sender, EventArgs e)
        {
            SendKeyCode(tb_robotIP.Text, (int)KeyCodes.TpiHold);
        }
        #endregion

        #region Window TopMost
        bool isTop = false;
        private void bt_topMost_Click(object sender, EventArgs e)
        {
            if (isTop == true)
            {
                isTop = false;
                this.TopMost = false;
                bt_topMost.BackColor = SystemColors.Control;
            }
            else
            {
                isTop = true;
                this.TopMost = true;
                bt_topMost.BackColor = Color.GreenYellow;
            }
        }
        #endregion

        #region KeyBoard
        private Thread sendThread;
        private byte[] dataBytes;
        private int sendIndex = 0;
        private bool isSending = false;
        private bool shouldStop = false;
        private void bt_KeyBoard_Click(object sender, EventArgs e)
        {
            //Disable TopMost
            this.TopMost = false;
            bt_topMost.BackColor = Color.White;

            using (InputDialog inputDialog = new InputDialog())
            {
                if (inputDialog.ShowDialog() == DialogResult.OK)
                {
                    string inputText = inputDialog.InputText;

                    dataBytes = Encoding.UTF8.GetBytes(inputText);
                    sendIndex = 0;
                    shouldStop = false;
                    isSending = true;

                    // Read the IP on the UI thread; a worker thread must not
                    // touch the TextBox directly.
                    string targetIp = tb_robotIP.Text;
                    sendThread = new Thread(() => SendBytes(targetIp));
                    sendThread.Start();
                }
            }
        }

        private void SendBytes(string targetIp)
        {
            // Queue every byte in order. SendKeyCode now enqueues instead of
            // dropping, and a single worker delivers them one at a time.
            for (int i = 0; i < dataBytes.Length; i++)
            {
                if (shouldStop || !isSending)
                    break;
                SendKeyCode(targetIp, dataBytes[i]);
                sendIndex = i + 1;
            }
            isSending = false;
        }
        #endregion

        #region Form Load and Closing

        private void LogWebView2Failure(Exception ex)
        {
            // Keep all diagnostics in the single session log instead of a
            // separate webview2.log file.
            DiagnosticLog.Error(ex, "WebView2 initialization/runtime failure");
        }

        private async Task<bool> InitializeWebView2CoreAsync()
        {
            if (wb_CGTP_Edge == null)
                return false;

            string version;
            try
            {
                version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrEmpty(version))
                    throw new InvalidOperationException(
                        "WebView2 Runtime is not installed or is not registered correctly.");
            }
            catch (Exception ex)
            {
                LogWebView2Failure(ex);
                return false;
            }

            string primaryFolder = webView2UserDataFolder;
            string recoveryFolder = primaryFolder + "_Recovery_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string[] folders = { primaryFolder, recoveryFolder };

            foreach (string folder in folders)
            {
                if (IsDisposed || isAutoClosing)
                    return false;
                try
                {
                    Directory.CreateDirectory(folder);
                    DiagnosticLog.Info("WebView2 dedicated userDataFolder: " + folder);

                    // WebView2 Runtime 159's renderer process exits immediately
                    // under this machine's sandbox policy (RenderProcessExited ->
                    // ConnectionAborted -> blank ECHO panel). Disabling the
                    // Chromium renderer sandbox for the embedded browser fixes
                    // it; ECHO pages are local controller intranet content.
                    CoreWebView2EnvironmentOptions options =
                        new CoreWebView2EnvironmentOptions();
                    options.AdditionalBrowserArguments = "--no-sandbox";
                    Task<CoreWebView2Environment> envTask = CoreWebView2Environment.CreateAsync(
                        browserExecutableFolder: null,
                        userDataFolder: folder,
                        options: options);
                    if (await Task.WhenAny(envTask, Task.Delay(15000)) != envTask)
                    {
                        DiagnosticLog.Warn("WebView2 environment creation timed out for " + folder);
                        continue;
                    }
                    if (IsDisposed || isAutoClosing)
                        return false;
                    CoreWebView2Environment env = await envTask;
                    if (IsDisposed || isAutoClosing || wb_CGTP_Edge.IsDisposed)
                        return false;

                    Task ensureTask = wb_CGTP_Edge.EnsureCoreWebView2Async(env);
                    if (await Task.WhenAny(ensureTask, Task.Delay(15000)) != ensureTask)
                    {
                        DiagnosticLog.Warn("WebView2 control initialization timed out for " + folder);
                        continue;
                    }
                    await ensureTask;

                    webView2Ready = true;

                    // Control-level zoom lock for WebView2 (no registry changes):
                    // 1) IsZoomControlEnabled = false disables Ctrl++, Ctrl+-,
                    //    Ctrl+mouse wheel and pinch zoom;
                    // 2) AreBrowserAcceleratorKeysEnabled = false removes the
                    //    remaining browser zoom shortcuts;
                    // 3) WheelInputGuard on pnCGTP swallows wheel events before
                    //    WebView2 or ECHO page scripts can handle them;
                    // 4) NavigationCompleted re-applies the application zoom.
                    // AddScriptToExecuteOnDocumentCreatedAsync is intentionally
                    // NOT used: with WebView2 Runtime 159 it fails with E_FAIL
                    // and leaves an unobserved task exception.
                    CoreWebView2 core = wb_CGTP_Edge.CoreWebView2;
                    core.Settings.IsZoomControlEnabled = false;
                    try { core.Settings.AreBrowserAcceleratorKeysEnabled = false; }
                    catch { }
                    try
                    {
                        core.NavigationStarting += (sender, args) =>
                        {
                            DiagnosticLog.Info("WebView2 navigation starting: " + args.Uri);
                        };
                        core.NavigationCompleted += async (sender, args) =>
                        {
                            try
                            {
                                DiagnosticLog.Info("WebView2 navigation completed: " + wb_CGTP_Edge.Source +
                                    ", isSuccess=" + args.IsSuccess +
                                    ", webError=" + args.WebErrorStatus);
                                if (Math.Abs(wb_CGTP_Edge.ZoomFactor - desiredWebView2Zoom) > 0.001)
                                    wb_CGTP_Edge.ZoomFactor = desiredWebView2Zoom;
                                if (!args.IsSuccess)
                                    return;
                                await Task.Delay(3000);
                                if (IsDisposed || !IsHandleCreated || wb_CGTP_Edge.IsDisposed ||
                                    wb_CGTP_Edge.CoreWebView2 == null)
                                    return;
                                string probe = await wb_CGTP_Edge.CoreWebView2.ExecuteScriptAsync(
                                    "JSON.stringify({url:location.href,title:document.title," +
                                    "html:(document.documentElement?document.documentElement.outerHTML.length:0)," +
                                    "frames:(window.frames?window.frames.length:0)," +
                                    "text:(document.body?document.body.innerText.substr(0,120):'')})");
                                DiagnosticLog.Info("WebView2 ECHO content: " + probe);
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLog.Warn(ex, "WebView2 navigation diagnostic failed");
                            }
                        };
                    }
                    catch { }

                    wb_CGTP_Edge.CoreWebView2.ProcessFailed += (sender, args) =>
                    {
                        webView2Ready = false;
                        DiagnosticLog.Warn("WebView2 process failed: " + args.ProcessFailedKind);
                    };
                    return true;
                }
                catch (Exception ex)
                {
                    LogWebView2Failure(ex);
                }
            }

            UpdateUI(() =>
            {
                wb_CGTP_Edge.Visible = false;
            });
            return false;
        }

        private void InitWebView2()
        {
            // Called from mainForm_Load on the UI thread. WebView2 controls must
            // be initialized on the thread that created them.
            webView2InitTask = InitializeWebView2CoreAsync();
        }

        private void mainForm_Load(object sender, EventArgs e)
        {
            DiagnosticLog.Info(
                "Teach pendant loading: " + Text +
                ", EchoPort=" + echoPort + ", FtpPort=" + ftpPort);
            InitWebView2();

            // Enable drag-drop on the upload target only when OLE drag-drop
            // registration succeeds; never let it crash pendant startup.
            try { bt_UploadArea.AllowDrop = true; }
            catch (InvalidOperationException ex)
            {
                DiagnosticLog.Warn(ex, "DragDrop registration failed on upload area");
            }

            if (launchDevice != null)
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || !IsHandleCreated || isAutoClosing)
                        return;
                    if (!robotIsConnected)
                        bt_ConnectRobot_Click(this, EventArgs.Empty);
                }));
            }
        }
        private void mainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            DiagnosticLog.Info("Teach pendant closing: " + Text);
            // Mark as closing so InitAll does not schedule another auto-close.
            isAutoClosing = true;
            timer1.Stop();
            CloseFtpClient(TakeFtpClient());
            InitAll();

            // Shut down this pendant's dedicated IE process and WebView2
            // browser process so the controller frees its IE frame at once.
            ieBrowser.Close();
            WheelInputGuard.Unregister(pnCGTP);
            // The WebView2 control is disposed by WinForms after FormClosing;
            // that shuts down this pendant's dedicated browser process. Clean
            // up its profile folder afterwards on a background thread.
            string folderToClean = webView2UserDataFolder;
            string recoveryPrefix = Path.GetFileName(folderToClean) + "_Recovery_";
            Task.Run(() =>
            {
                try
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Thread.Sleep(500);
                        try
                        {
                            if (Directory.Exists(folderToClean))
                                Directory.Delete(folderToClean, true);
                            string parent = Path.GetDirectoryName(folderToClean);
                            if (Directory.Exists(parent))
                            {
                                foreach (string recovery in Directory.GetDirectories(parent, recoveryPrefix + "*"))
                                {
                                    try { Directory.Delete(recovery, true); }
                                    catch { }
                                }
                            }
                            break;
                        }
                        catch (IOException)
                        {
                        }
                        catch (UnauthorizedAccessException)
                        {
                        }
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Warn(ex, "Failed to clean dedicated WebView2 folder");
                }
            });
        }
        #endregion

        #region Teach Pendant Keyboard show
       bool istbKeyboardVisible = true;
        private void bt_tbKeyShow_Click(object sender, EventArgs e)
        {
            istbKeyboardVisible = !istbKeyboardVisible;
            if (istbKeyboardVisible)
            {
                pnKeyboard.Visible = true;
                this.MaximumSize = new System.Drawing.Size(700, 870);
                this.MinimumSize = new System.Drawing.Size(700, 870);
                this.ClientSize = new System.Drawing.Size(700, 870);
                bt_tbKeyShow.BackColor = Color.GreenYellow;
            }
            else
            {
                pnKeyboard.Visible = false;
                this.MaximumSize = new System.Drawing.Size(700, 550);
                this.MinimumSize = new System.Drawing.Size(700, 550);
                this.ClientSize = new System.Drawing.Size(700, 550);
                bt_tbKeyShow.BackColor = SystemColors.Control;
            }
        }
        #endregion

        #region FTP Utilities
        #region FTP Download files
        private async void bt_download_Click(object sender, EventArgs e)
        {
            if (!robotIsConnected) return;
            try
            {
                string robotIp = tb_robotIP.Text;
                string echoBaseUrl = EchoBaseUrl(robotIp);
                FTPClient.FtpClient client = Volatile.Read(ref ftpClient);
                if (client == null || !client.IsConnected)
                {
                    MessageBox.Show(PText("MsgFtpUnavailable"), PText("CaptionError"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                // System variables always use the R-30iB (*SYSTEM*) names.
                string programName = await Task.Run(
                    () => MkWebClient.ReadVar(echoBaseUrl, "*SYSTEM*", "$TP_DEFPROG", "STR").Value);

                if (string.IsNullOrEmpty(programName))
                {
                    MessageBox.Show(PText("MsgNoProgramName"), PText("CaptionError"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                using (FolderBrowserDialog folderDialog = new FolderBrowserDialog())
                {
                    if (folderDialog.ShowDialog() != DialogResult.OK)
                        return;

                    string localBackupFolder = folderDialog.SelectedPath;
                    pbBackup.Visible = true;
                    pbBackup.Value = 0;

                    int totalFiles = 0, processedFiles = 0;

                    var progress = new Progress<int>(value => pbBackup.Value = value);

                    async Task<List<FtpFile>> ListFilesAsync(string serverPath)
                    {
                        return await Task.Run(() =>
                        {
                            client.ServerPath = serverPath;
                            return client.ListDirectory();
                        });
                    }
                    async Task DownloadFileAsync(string fileName)
                    {
                        string localFile = Path.Combine(localBackupFolder, fileName);
                        await Task.Run(() => client.Download(fileName, localFile));
                        processedFiles++;
                        int percent = totalFiles == 0 ? 0 : (int)((double)processedFiles / totalFiles * 100);
                        ((IProgress<int>)progress).Report(percent);
                    }

                    var mdbAllFiles = await ListFilesAsync("MDB:");
                    var mdbFiles = mdbAllFiles.Where(f =>
                        f.Type == FtpFileType.File &&
                        Path.GetFileNameWithoutExtension(f.Name).Equals(programName, StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    if (mdbFiles.Count == 0)
                    {
                        MessageBox.Show(PFormat("MsgProgramNotFound", programName), PText("CaptionPrompt"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        pbBackup.Visible = false;
                        return;
                    }

                    var downloadedFileNames = new HashSet<string>(mdbFiles.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

                    var mdAllFiles = await ListFilesAsync("MD:");
                    var mdFilesToDownload = mdAllFiles.Where(f =>
                        f.Type == FtpFileType.File &&
                        Path.GetFileNameWithoutExtension(f.Name).Equals(programName, StringComparison.OrdinalIgnoreCase) &&
                        !downloadedFileNames.Contains(f.Name))
                        .ToList();

                    totalFiles = mdbFiles.Count + mdFilesToDownload.Count;
                    processedFiles = 0;

                    foreach (var f in mdbFiles)
                    {
                        await DownloadFileAsync(f.Name);
                    }

                    foreach (var f in mdFilesToDownload)
                    {
                        await DownloadFileAsync(f.Name);
                    }

                    pbBackup.Visible = false;
                    MessageBox.Show(PFormat("MsgDownloadDone", programName, mdbFiles.Count + mdFilesToDownload.Count), PText("CaptionDownloadDone"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Error(ex, "FTP download failed");
                UpdateUI(() => pbBackup.Visible = false);
                MessageBox.Show(PFormat("MsgDownloadError", ex.Message), PText("CaptionError"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Parse the returned text and extract the program name
        private string ParseProgramName(string text)
        {
            try
            {
                // Use regex to extract the content inside single quotes
                var match = System.Text.RegularExpressions.Regex.Match(text, @"'([^']*)'");
                if (match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
                {
                    return match.Groups[1].Value.Trim();
                }
                else
                {
                    return null;
                }
            }
            catch
            {
                // Ignore exceptions and return null
            }
            return null;
        }
        #endregion
        #region FTP AOA backup
        private async void bt_Backup_Click(object sender, EventArgs e)
        {
            if (!robotIsConnected) return;
            FTPClient.FtpClient client = Volatile.Read(ref ftpClient);
            if (client == null || !client.IsConnected)
            {
                MessageBox.Show(PText("MsgFtpUnavailable"), PText("CaptionError"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // Disable TopMost
            TopMost = false;
            bt_topMost.BackColor = Color.White;

            string file_name = "";

            using (FolderBrowserDialog folderDialog = new FolderBrowserDialog())
            {
                if (folderDialog.ShowDialog() != DialogResult.OK)
                    return;

                string localPath = folderDialog.SelectedPath;
                string timestamp = DateTime.Now.ToString("yyyyMMddHHmm");
                string safeHostName = string.Concat((robotName ?? string.Empty)
                    .Where(c => !Path.GetInvalidFileNameChars().Contains(c)));

                string backupFolderName = $"{safeHostName}_Backup_{timestamp}";
                string backupFolderPath = Path.Combine(localPath, backupFolderName);
                Directory.CreateDirectory(backupFolderPath);

                string echoBaseUrl = EchoBaseUrl();
                bool commentsOn = cb_Comment.Checked;
                DiagnosticLog.BeginOperation("FTP AOA backup to " + backupFolderPath);

                try
                {
                    // All HTTP and FTP traffic stays on background threads.
                    // System variables always use the R-30iB (*SYSTEM*) names.
                    await Task.Run(() =>
                    {
                        MkWebClient.WriteVar(echoBaseUrl, "*SYSTEM*", "$MNDSP_CMNT", "INT", commentsOn ? "1" : "0");
                        MkWebClient.WriteVar(echoBaseUrl, "*SYSTEM*", "$UI_CONFIG.$IOSTAT_INST", "INT", commentsOn ? "1" : "0");
                        client.ServerPath = "MDB:";
                    });

                    UpdateUI(() =>
                    {
                        pbBackup.Visible = true;
                        pbBackup.Value = 0;
                    });

                    List<string> tpFileNames = new List<string>();

                    List<FtpFile> files = await Task.Run(() => client.ListDirectory());
                    int totalFiles = files.Count;
                    int processedFiles = 0;

                    foreach (FtpFile file in files)
                    {
                        if (IsDisposed || isAutoClosing)
                            return;

                        if (file.Type == FtpFileType.File)
                        {
                            string remoteFilePath = file.Name;
                            file_name = remoteFilePath;
                            string localFilePath = Path.Combine(backupFolderPath, file.Name);

                            if (remoteFilePath.Equals("A_MKWEB.PC", StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (remoteFilePath.StartsWith("-", StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (remoteFilePath.EndsWith(".TP", StringComparison.OrdinalIgnoreCase))
                                tpFileNames.Add(Path.GetFileNameWithoutExtension(remoteFilePath));

                            await Task.Run(() => client.Download(remoteFilePath, localFilePath));

                            processedFiles++;
                            UpdateUI(() =>
                                pbBackup.Value = totalFiles == 0 ? 100 :
                                    (int)((double)processedFiles / totalFiles * 100));
                        }
                    }

                    // Download MD: device files
                    await Task.Run(() => client.ServerPath = "MD:");
                    int totalTpFiles = tpFileNames.Count;
                    int processedTpFiles = 0;

                    foreach (string tpFileName in tpFileNames)
                    {
                        if (IsDisposed || isAutoClosing)
                            return;

                        string remoteFilePath = tpFileName + ".ls";
                        string localFilePath = Path.Combine(backupFolderPath, remoteFilePath);
                        await Task.Run(() => client.Download(remoteFilePath, localFilePath));

                        processedTpFiles++;
                        int done = processedFiles + processedTpFiles;
                        int total = totalFiles + totalTpFiles;
                        UpdateUI(() => pbBackup.Value = total == 0 ? 100 : (int)((double)done / total * 100));
                    }

                    UpdateUI(() =>
                    {
                        pbBackup.Visible = false;
                        MessageBox.Show(PText("MsgBackupDone"), PText("CaptionPrompt"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Error(ex, "FTP AOA backup failed at " + file_name);
                    UpdateUI(() =>
                    {
                        pbBackup.Visible = false;
                        MessageBox.Show(PFormat("MsgErrorFile", ex.Message, file_name), PText("CaptionError"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
                finally
                {
                    DiagnosticLog.EndOperation();
                }
            }
        }
        #endregion
        #region FTP Upload 
        private async void bt_UploadArea_DragDrop(object sender, DragEventArgs e)
        {
            if (!robotIsConnected) return;
            FTPClient.FtpClient client = Volatile.Read(ref ftpClient);
            if (client == null || !client.IsConnected)
            {
                MessageBox.Show(PText("MsgFtpUnavailable"), PText("CaptionError"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // Disable TopMost
            if (TopMost)
                bt_topMost_Click(sender, e);

            string echoBaseUrl = EchoBaseUrl();
            bool tpSwitchOn;
            try
            {
                tpSwitchOn = await Task.Run(
                    () => MkWebClient.GetIoValue(echoBaseUrl, IOType.OperatorPanelOutput, 7).Value != 0);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to read TP switch before upload");
                MessageBox.Show(PText("MsgSwitchUnavailable"), PText("CaptionNotify"));
                return;
            }

            // Check teachPendant on
            if (!tpSwitchOn)
            {
                MessageBox.Show(PText("MsgUploadNotAllowed"), PText("CaptionNotify"));
                return;
            }

            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files == null || files.Length == 0)
                return;

            string[] allowedExtensions = { ".TP", ".PC", ".VR", ".LS" };
            List<string> filesToUpload = new List<string>();

            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                string fileExtension = Path.GetExtension(file).ToUpper();
                if (Array.IndexOf(allowedExtensions, fileExtension) >= 0)
                    filesToUpload.Add(file);
                else
                    MessageBox.Show(PFormat("MsgFileTypeNotAllowed", fileExtension, fileName), PText("CaptionFileTypeError"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            if (filesToUpload.Count == 0)
            {
                MessageBox.Show(PText("MsgNoAllowedFiles"), PText("CaptionCanceled"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult result = MessageBox.Show(PFormat("MsgConfirmUpload", filesToUpload.Count), PText("CaptionConfirmUpload"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result != DialogResult.Yes)
            {
                MessageBox.Show(PText("MsgUploadCanceled"), PText("CaptionCanceled"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DiagnosticLog.BeginOperation("FTP upload of " + filesToUpload.Count + " file(s)");
            try
            {
                await Task.Run(() =>
                {
                    client.ServerPath = "MDB:";
                    foreach (string file in filesToUpload)
                    {
                        if (IsDisposed || isAutoClosing)
                            return;
                        client.Upload(file, Path.GetFileName(file));
                    }
                });

                UpdateUI(() => MessageBox.Show(
                    PFormat("MsgUploadSuccess", filesToUpload.Count),
                    PText("CaptionUploadSuccess"), MessageBoxButtons.OK, MessageBoxIcon.Information));
            }
            catch (Exception ex)
            {
                DiagnosticLog.Error(ex, "FTP upload failed");
                UpdateUI(() => MessageBox.Show(
                    PFormat("MsgUploadError", ex.Message),
                    PText("CaptionUploadError"), MessageBoxButtons.OK, MessageBoxIcon.Error));
            }
            finally
            {
                DiagnosticLog.EndOperation();
            }
        }
        private void bt_UploadArea_DragEnter(object sender, DragEventArgs e)
        {
            if (!robotIsConnected) return;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }
        #endregion
        #endregion

        #region Help Window
        private void bt_help_Click(object sender, EventArgs e)
        {
            HelpLauncher.Open();
        }
        #endregion

        #region Ping Robot Connection
        private async Task<bool> IsRobotConnectedAsync(string robotIp, int retryCount = 3, int timeout = 1000)
        {
            if (string.IsNullOrWhiteSpace(robotIp))
                return false;

            int successCount = 0;
            using (Ping ping = new Ping())
            {
                for (int i = 0; i < retryCount; i++)
                {
                    try
                    {
                        PingReply reply = await ping.SendPingAsync(robotIp, timeout);
                        if (reply != null && reply.Status == IPStatus.Success)
                        {
                            successCount++;
                        }
                    }
                    catch
                    {
                        //
                    }

                    await Task.Delay(100);
                }
            }

            // Majority threshold (e.g., retryCount=3 -> threshold=2)
            int threshold = (retryCount + 1) / 2;

            // Check HTTP version string using the configured ECHO port.
            string baseUrl = MkWebClient.BuildBaseUrl(robotIp, echoPort);

            string version = null;
            try
            {
                var getLibTask = Task.Run(() => MkWebClient.GetLibVersion(baseUrl));
                var completed = await Task.WhenAny(getLibTask, Task.Delay(1500));
                if (completed == getLibTask)
                {
                    version = await getLibTask;
                }
                else
                {
                    // Observe the abandoned task so a late failure does not
                    // surface as an unobserved task exception.
                    var ignored = getLibTask.ContinueWith(
                        t => { var e = t.Exception; },
                        TaskScheduler.Default);
                }
            }
            catch
            {
                // ignore errors retrieving version
            }

            bool webOk = !string.IsNullOrEmpty(version);

            // Require majority ping success and valid web version to consider fully connected
            return webOk && (successCount >= threshold);
        }

        private async void timer1_Tick(object sender, EventArgs e)
        {
            // Stop immediately if the window is closing; an async wait below can
            // otherwise resume after controls have already been disposed.
            if (IsDisposed || !IsHandleCreated || isAutoClosing)
            {
                timer1.Stop();
                return;
            }

            // The 300ms timer must not start another check while a previous one
            // is still waiting for ping or HTTP responses.
            if (Interlocked.CompareExchange(ref connectionCheckRunning, 1, 0) != 0)
                return;

            long generation = Interlocked.Read(ref connectionCheckGeneration);

            try
            {
                string robotIp = tb_robotIP.Text;
                bool connectedNow;
                try
                {
                    connectedNow = await IsRobotConnectedAsync(robotIp);
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Warn(ex, "Connection check threw an exception");
                    connectedNow = false;
                }

                // The pendant may have been closed or reconnected while the
                // check was running. A stale result must not change the state.
                if (IsDisposed || !IsHandleCreated || isAutoClosing ||
                    Interlocked.Read(ref connectionCheckGeneration) != generation)
                    return;

                if (connectedNow)
                {
                    consecutiveConnectionFailures = 0;
                    robotIsConnected = true;

                    // Read the TP switch on a worker thread. A slow controller
                    // must never block the UI thread from this 300ms timer.
                    string echoBaseUrl = EchoBaseUrl(robotIp);
                    try
                    {
                        Task<GetIoValueResponse> ioTask = Task.Run(
                            () => MkWebClient.GetIoValue(echoBaseUrl, IOType.OperatorPanelOutput, 7));
                        Task completed = await Task.WhenAny(ioTask, Task.Delay(3000));
                        if (completed != ioTask)
                        {
                            var ignored = ioTask.ContinueWith(
                                t => { var ignoredException = t.Exception; },
                                TaskScheduler.Default);
                            throw new TimeoutException("TP switch read timed out after 3000 ms");
                        }

                        GetIoValueResponse ioValue = await ioTask;

                        if (IsDisposed || !IsHandleCreated || isAutoClosing ||
                            Interlocked.Read(ref connectionCheckGeneration) != generation)
                            return;

                        pb_TPSwitch.Image = ioValue != null && ioValue.Value != 0
                            ? FRTeachPendant.Properties.Resources.tpenon
                            : FRTeachPendant.Properties.Resources.tpenoff;
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Warn(ex, "Failed to read TP switch state");
                        if (!IsDisposed && IsHandleCreated && !isAutoClosing &&
                            Interlocked.Read(ref connectionCheckGeneration) == generation)
                            pb_TPSwitch.Image = FRTeachPendant.Properties.Resources.tpenoff;
                    }
                }
                else
                {
                    consecutiveConnectionFailures++;
                    DiagnosticLog.Warn(
                        "Connection check failed " + consecutiveConnectionFailures +
                        "/" + DisconnectFailureThreshold + " times; keeping current state for now");

                    if (consecutiveConnectionFailures >= DisconnectFailureThreshold)
                    {
                        DiagnosticLog.Warn("Connection check failed repeatedly; disconnecting");
                        consecutiveConnectionFailures = 0;
                        robotIsConnected = false;
                        InitAll();
                    }
                }
            }
            finally
            {
                // InitAll() bumps the generation when it invalidates an in-flight
                // check. In that case the old check must not release the lock of
                // a newer check that may already have started.
                if (Interlocked.Read(ref connectionCheckGeneration) == generation)
                    Interlocked.Exchange(ref connectionCheckRunning, 0);
            }
        }
        #endregion

        #region Function key layout

        private const int FunctionKeyRowTop = 515;

        private Button[] FunctionKeyButtons()
        {
            return new[] { bt_prev, bt_f1, bt_f2, bt_f3, bt_f4, bt_f5, bt_next };
        }

        // FRTP scales its dialog units to final client pixels at 1.2 px per
        // unit. Its seven function-row positions therefore become:
        //   compact  : 22,82,172,262,352,442,496 -> 26,98,206,314,422,530,595
        //   standard : 22,111,186,261,336,411,496 -> 26,133,223,313,403,493,595
        // The WinForms buttons used to live inside an offset keyboard panel,
        // which prevented PREV/NEXT from reaching those absolute positions.
        private void PrepareFunctionKeyRow()
        {
            foreach (Button button in FunctionKeyButtons())
            {
                if (button == null || button.IsDisposed)
                    continue;

                if (button.Parent != this)
                    button.Parent = this;

                // Reparenting appends the button at the END of the form's
                // Controls collection, which places it BELOW pnKeyboard in
                // z-order. PREV/NEXT sit outside that panel and remain visible,
                // but F1-F5 fall inside its bounds and are completely hidden.
                // Bring the whole row to the front so all seven are drawn.
                button.BringToFront();

                button.Top = FunctionKeyRowTop;
                button.Visible = true;
            }
        }

        private void SetFunctionKeysEnabled(bool enabled)
        {
            foreach (Button button in FunctionKeyButtons())
            {
                if (button != null && !button.IsDisposed)
                    button.Enabled = enabled;
            }
        }

        // Mirrors FRTP's LayoutFunctionKeys behavior. R-30iA / R-30iB use the
        // compact controller spacing; R-30iB Plus / R-50iA keep standard.
        private static int ControllerType(string robotType)
        {
            if (string.Equals(robotType, "R-30iA", StringComparison.OrdinalIgnoreCase))
                return 1;
            if (string.Equals(robotType, "R-30iB", StringComparison.OrdinalIgnoreCase))
                return 2;
            if (string.Equals(robotType, "R-30iB Plus", StringComparison.OrdinalIgnoreCase))
                return 3;
            if (string.Equals(robotType, "R-50iA", StringComparison.OrdinalIgnoreCase))
                return 4;
            return 0;
        }

        private void LayoutFunctionKeys(int controllerType)
        {
            Button[] buttons = FunctionKeyButtons();
            int[] standardLefts = { 26, 133, 223, 313, 403, 493, 595 };
            int[] compactLefts = { 26, 98, 206, 314, 422, 530, 595 };
            int[] lefts = controllerType == 1 || controllerType == 2
                ? compactLefts
                : standardLefts;

            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                if (button == null || button.IsDisposed)
                    continue;

                if (button.Left != lefts[i])
                    button.Left = lefts[i];
                if (button.Top != FunctionKeyRowTop)
                    button.Top = FunctionKeyRowTop;
            }
        }

        #endregion

        #region Initialize
        private void InitAll()
        {
            if (IsDisposed || !IsHandleCreated)
                return;

            timer1.Stop();
            LayoutFunctionKeys(0);

            // Invalidate any in-flight connection check so its late result
            // cannot undo this disconnect, then allow the next check to run.
            Interlocked.Increment(ref connectionCheckGeneration);
            Interlocked.Exchange(ref connectionCheckRunning, 0);
            consecutiveConnectionFailures = 0;

            // Disconnect the FTP control session owned by this pendant.
            CloseFtpClient(TakeFtpClient());

            robotIsConnected = false;
            // Discard queued key reports from the dropped session so they are
            // not delivered after a later reconnect.
            ClearKeyQueue();
            pnKeyboard.Enabled = false;
            SetFunctionKeysEnabled(false);
            this.AllowDrop = false;
            bt_ConnectRobot.Text = PText("BtConnect");
            bt_ConnectRobot.BackColor = Color.White;
            lb_HostName.Text = "";

            // Quit the dedicated IE process so the controller immediately
            // releases this pendant's IE frame instead of holding a stale slot.
            ieBrowser.Close();
            try
            {
                if (webView2Ready && wb_CGTP_Edge.CoreWebView2 != null)
                    wb_CGTP_Edge.Source = new Uri("about:blank");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "WebView2 reset to about:blank failed");
            }

            pnKeyboard.Enabled = false;
            SetFunctionKeysEnabled(false);
            tb_robotIP.Enabled = true; 
            lb_HostName.Visible = false;
            pn_RobotCfg.Visible = launchDevice == null;
            bt_ConnectRobot.Visible = false;

            // Keep the window open even when launched from the manager: an
            // auto-close here makes a failed connection look like a crash and
            // hides the error message. The user can retry or close manually.
        }
        #endregion

    }
}
