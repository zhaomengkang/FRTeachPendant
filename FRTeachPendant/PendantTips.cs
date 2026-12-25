using System;
using System.Windows.Forms;

namespace FRTeachPendant
{
    /// <summary>
    /// All teach pendant tooltips ("Mengk Tips") are defined in this single
    /// file and read from Strings.resx / Strings.zh-CN.resx so they follow the
    /// language configured in config.xml.
    /// </summary>
    public partial class mainForm
    {
        private string cgTipKey;
        private object[] cgTipArgs;

        private void initToolTips()
        {
            if (toolTip1 == null)
                return;

            toolTip1.ToolTipTitle = ResourceText.Get("TipsTitle");

            SetPendantTip(tb_robotIP, "TipRobotIp");
            SetPendantTip(bt_ConnectRobot, "TipConnectRobot");
            SetPendantTip(bt_tbKeyShow, "TipKeyShow");
            SetPendantTip(bt_topMost, "TipTopMost");
            SetPendantTip(bt_Backup, "TipBackup");
            SetPendantTip(bt_KeyBoard, "TipKeyBoard");
            SetPendantTip(tb_name, "TipName");
            SetPendantTip(tb_password, "TipPassword");
            SetPendantTip(bt_help, "TipHelp");
            SetPendantTip(cb_bfSelect, "TipExitUi");
            SetPendantTip(bt_UploadArea, "TipUploadArea");
            SetPendantTip(bt_download, "TipDownload");
            SetPendantTip(cb_Comment, "TipComment");

            if (!string.IsNullOrEmpty(cgTipKey))
                SetCgTip(cgTipKey, cgTipArgs);
        }

        private void SetPendantTip(Control control, string key)
        {
            if (control != null && !control.IsDisposed)
                toolTip1.SetToolTip(control, ResourceText.Get(key));
        }

        private void SetCgTip(string key, params object[] args)
        {
            cgTipKey = key;
            cgTipArgs = args;
            if (pnCGTP != null && !pnCGTP.IsDisposed)
            {
                toolTip1.SetToolTip(pnCGTP,
                    args != null && args.Length > 0
                        ? ResourceText.Format(key, args)
                        : ResourceText.Get(key));
            }
        }

    }
}
