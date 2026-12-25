using System;
using System.Windows.Forms;

namespace FRTeachPendant
{
    /// <summary>
    /// Pendant UI localization. Reads from FRTeachPendant.Lang.dll and is
    /// refreshed immediately when the device manager changes config.xml's
    /// language preference. Tooltips live in PendantTips.cs.
    /// </summary>
    public partial class mainForm
    {
        internal static string PText(string key)
        {
            return ResourceText.Get(key);
        }

        internal static string PFormat(string key, params object[] args)
        {
            return ResourceText.Format(key, args);
        }

        internal void ApplyLanguage()
        {
            if (IsDisposed)
                return;

            if (launchDevice != null)
                Text = PFormat("PendantDeviceTitle", launchDevice.Name, launchDevice.Ip);
            else
                Text = PText("PendantTitle");

            SetControlText(lb_name, "LabUser");
            SetControlText(lb_password, "LabPwd");
            SetControlText(cb_bfSelect, "CbExitUi");
            SetControlText(bt_UploadArea, "BtUploadArea");
            SetControlText(bt_download, "BtDownload");
            SetControlText(cb_Comment, "CbComment");
            SetControlText(gb_FTPUtilities, "GbFtpUtilities");
            SetControlText(bt_Backup, "BtBackup");
            SetControlText(bt_KeyBoard, "BtKeyBoard");

            if (robotIsConnected)
                SetControlText(bt_ConnectRobot, "BtDisconnect");
            else
                SetControlText(bt_ConnectRobot, "BtConnect");

            initToolTips();
        }

        private static void SetControlText(Control control, string key)
        {
            if (control != null && !control.IsDisposed)
                control.Text = ResourceText.Get(key);
        }
    }
}
