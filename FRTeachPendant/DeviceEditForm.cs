using System;
using System.Drawing;
using System.Windows.Forms;

namespace FRTeachPendant
{
    public partial class DeviceEditForm : Form
    {
        private readonly TextBox tbName = new TextBox();
        private readonly TextBox tbIp = new TextBox();
        private readonly TextBox tbUser = new TextBox();
        private readonly TextBox tbPassword = new TextBox();
        private readonly NumericUpDown numEchoPort = new NumericUpDown();
        private readonly NumericUpDown numFtpPort = new NumericUpDown();
        private readonly DeviceLibraryData library;

        public DeviceEntry Device { get; private set; }

        public DeviceEditForm(DeviceEntry device, DeviceLibraryData library, string defaultFolderId)
        {
            this.library = library;
            Device = device ?? new DeviceEntry();
            Text = ResourceText.Get(device == null ? "AddDevice" : "EditDevice");
            Icon = DeviceManagerForm.LoadAppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(460, 349);
            Font = DeviceManagerForm.UiFont();
            BackColor = Color.FromArgb(249, 250, 252);

            BuildUi();
            LoadValues();

            // Folder is decided by the selection in the device manager:
            // a folder -> that folder, All devices -> Unassigned.
            // Do not change Device.FolderId here.
        }

        private void BuildUi()
        {
            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.ColumnCount = 2;
            table.RowCount = 6;
            table.Padding = new Padding(28, 24, 28, 12);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 6; i++)
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));

            table.Controls.Add(NewLabel(ResourceText.Get("Name")), 0, 0);
            table.Controls.Add(tbName, 1, 0);
            table.Controls.Add(NewLabel(ResourceText.Get("IpAddress")), 0, 1);
            table.Controls.Add(tbIp, 1, 1);
            table.Controls.Add(NewLabel(ResourceText.Get("User")), 0, 2);
            table.Controls.Add(tbUser, 1, 2);
            table.Controls.Add(NewLabel(ResourceText.Get("Password")), 0, 3);
            table.Controls.Add(tbPassword, 1, 3);
            table.Controls.Add(NewLabel(ResourceText.Get("EchoPort")), 0, 4);
            table.Controls.Add(numEchoPort, 1, 4);
            table.Controls.Add(NewLabel(ResourceText.Get("FtpPort")), 0, 5);
            table.Controls.Add(numFtpPort, 1, 5);

            StyleInput(tbName);
            StyleInput(tbIp);
            StyleInput(tbUser);
            StyleInput(tbPassword);
            StylePortInput(numEchoPort);
            StylePortInput(numFtpPort);

            Controls.Add(table);

            Panel buttons = new Panel();
            buttons.Dock = DockStyle.Bottom;
            buttons.Height = 58;
            buttons.BackColor = Color.FromArgb(244, 246, 249);

            Label separator = new Label();
            separator.Dock = DockStyle.Top;
            separator.Height = 1;
            separator.BackColor = Color.FromArgb(224, 229, 235);
            buttons.Controls.Add(separator);

            Button cancel = new Button
            {
                Text = ResourceText.Get("Cancel"),
                DialogResult = DialogResult.Cancel,
                Size = new Size(92, 32),
                Location = new Point(ClientSize.Width - 108, 13)
            };
            StyleButton(cancel, false);

            Button ok = new Button
            {
                Text = ResourceText.Get("OK"),
                DialogResult = DialogResult.OK,
                Size = new Size(92, 32),
                Location = new Point(ClientSize.Width - 208, 13)
            };
            StyleButton(ok, true);
            ok.Click += Ok_Click;

            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);
            Controls.Add(buttons);

            Panel accent = new Panel
            {
                Dock = DockStyle.Top,
                Height = 3,
                BackColor = Color.FromArgb(47, 111, 237)
            };
            Controls.Add(accent);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static Label NewLabel(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Color.FromArgb(74, 85, 104),
                Font = DeviceManagerForm.UiFont(),
                Margin = new Padding(0, 7, 10, 7)
            };
        }

        private static void StyleInput(TextBox box)
        {
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 7, 0, 7);
            box.Font = DeviceManagerForm.UiFont();
            box.BorderStyle = BorderStyle.FixedSingle;
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(38, 50, 56);
            box.UseSystemPasswordChar = false;
        }

        private static void StylePortInput(NumericUpDown box)
        {
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 7, 0, 7);
            box.Font = DeviceManagerForm.UiFont();
            box.BorderStyle = BorderStyle.FixedSingle;
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(38, 50, 56);
            box.Minimum = 1;
            box.Maximum = 65535;
            box.DecimalPlaces = 0;
            box.ThousandsSeparator = false;
        }

        private static void StyleButton(Button button, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Font = DeviceManagerForm.UiFont(9F, FontStyle.Bold);
            if (primary)
            {
                button.BackColor = Color.FromArgb(47, 111, 237);
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Color.FromArgb(47, 111, 237);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 96, 210);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(31, 80, 180);
            }
            else
            {
                button.BackColor = Color.White;
                button.ForeColor = Color.FromArgb(52, 64, 84);
                button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(248, 250, 252);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(237, 242, 247);
            }
        }

        private void LoadValues()
        {
            tbName.Text = Device.Name;
            tbIp.Text = Device.Ip;
            tbUser.Text = Device.UserName;
            tbPassword.Text = Device.Password;
            numEchoPort.Value = Device.EchoPort > 0 && Device.EchoPort <= 65535 ? Device.EchoPort : 80;
            numFtpPort.Value = Device.FtpPort > 0 && Device.FtpPort <= 65535 ? Device.FtpPort : 21;
        }

        // A device is considered the same only when IP, echo port and FTP port
        // all match. The same controller can therefore be added several times
        // as long as at least one of those values differs.
        private bool IsDuplicateDevice(string ip, int echoPort, int ftpPort)
        {
            if (library == null || library.Devices == null)
                return false;

            foreach (DeviceEntry existing in library.Devices)
            {
                if (existing == Device)
                    continue;
                if (string.Equals(existing.Ip, ip, StringComparison.OrdinalIgnoreCase)
                    && existing.EchoPort == echoPort
                    && existing.FtpPort == ftpPort)
                    return true;
            }
            return false;
        }

        private void Ok_Click(object sender, EventArgs e)
        {
            string name = tbName.Text.Trim();
            string ip = tbIp.Text.Trim();
            if (name.Length == 0)
            {
                MessageBox.Show(ResourceText.Get("NameRequired"), "FRiPendant", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }
            if (ip.Length == 0)
            {
                MessageBox.Show(ResourceText.Get("IpRequired"), "FRiPendant", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }
            int echoPort = (int)numEchoPort.Value;
            int ftpPort = (int)numFtpPort.Value;
            if (IsDuplicateDevice(ip, echoPort, ftpPort))
            {
                MessageBox.Show(
                    ResourceText.Get("DuplicateDevice"),
                    "FRiPendant", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }

            Device.Name = name;
            Device.Ip = ip;
            Device.UserName = tbUser.Text.Trim();
            Device.Password = tbPassword.Text;
            Device.EchoPort = echoPort;
            Device.FtpPort = ftpPort;
            Device.Model = "Auto";
        }
    }
}
