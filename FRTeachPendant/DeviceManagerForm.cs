using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FRTeachPendant
{
    public partial class DeviceManagerForm : Form
    {
        private const int StatusColumnIndex = 0;
        private static string SearchHint { get { return ResourceText.Get("SearchHint"); } }

        private readonly Label folderCaption = new Label();
        private readonly Panel topBar = new Panel();
        private readonly ComboBox languageCombo = new ComboBox();
        private bool applyingLanguage;

        private readonly TreeView tvFolders = new TreeView();
        private readonly DataGridView dgvDevices = new DataGridView();
        private readonly TextBox tbSearch = new TextBox();
        private bool searchHintActive = true;

        private readonly Button btAddFolder = new Button();
        private readonly Button btRenameFolder = new Button();
        private readonly Button btDeleteFolder = new Button();
        private readonly Button btAddDevice = new Button();
        private readonly Button btEditDevice = new Button();
        private readonly Button btDeleteDevice = new Button();
        private readonly Button btRefreshStatus = new Button();

        private readonly ContextMenuStrip folderMenu = new ContextMenuStrip();
        private readonly ContextMenuStrip deviceMenu = new ContextMenuStrip();
        private readonly ImageList folderImages = new ImageList();
        private const int FolderImageClosed = 0;
        private const int FolderImageOpen = 1;
        private const int FolderImageRoot = 2;
        private readonly System.Windows.Forms.Timer scanTimer = new System.Windows.Forms.Timer();
        private readonly List<mainForm> openPendantForms = new List<mainForm>();

        // A single slow FTP probe must not flip a healthy device to Offline.
        // Require several consecutive failures before going Offline; any
        // successful probe clears the counter immediately.
        private const int OfflineFailureThreshold = 3;
        private readonly Dictionary<string, int> consecutiveScanFailures = new Dictionary<string, int>();

        private DeviceLibraryData library;
        private string currentFolderId = DeviceStore.RootFolderId;
        private bool scanning;
        private bool scanPending;
        private CancellationTokenSource scanCancellation;

        private sealed class DragPayload
        {
            public bool IsFolder { get; set; }
            public string Id { get; set; }
        }

        public DeviceManagerForm()
        {
            Icon = LoadAppIcon();
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(980, 640);
            MinimumSize = new Size(860, 560);
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.FromArgb(247, 249, 252);

            library = DeviceStore.Load();
            DiagnosticLog.Info(
                "Device manager initialized with " + library.Devices.Count +
                " device(s) from " + ConfigStore.ConfigFilePath +
                "; language=" + ConfigStore.GetLanguagePreference());

            BuildUi();
            ApplyLanguage();
            BuildFolderTree();
            RefreshDeviceList();

            scanTimer.Interval = 30000;
            scanTimer.Tick += ScanTimer_Tick;
            scanTimer.Start();

            Shown += (s, e) =>
            {
                DiagnosticLog.Info("Device manager shown; starting initial scan");
                StartScan();
            };
            FormClosing += DeviceManagerForm_FormClosing;
        }

        #region UI

        private void BuildUi()
        {
            Panel left = new Panel();
            left.Dock = DockStyle.Left;
            left.Width = 264;
            left.Padding = new Padding(6, 6, 6, 6);
            left.BackColor = Color.FromArgb(243, 246, 250);

            folderCaption.Dock = DockStyle.Top;
            folderCaption.Height = 28;
            folderCaption.Font = UiFont(9F, FontStyle.Bold);
            folderCaption.ForeColor = Color.FromArgb(52, 64, 84);
            folderCaption.TextAlign = ContentAlignment.MiddleLeft;

            Panel folderButtons = new Panel();
            folderButtons.Dock = DockStyle.Top;
            folderButtons.Height = 36;
            folderButtons.BackColor = left.BackColor;
            btAddFolder.Text = ResourceText.Get("NewFolder");
            btRenameFolder.Text = ResourceText.Get("Rename");
            btDeleteFolder.Text = ResourceText.Get("Delete");
            PlaceButton(btAddFolder, folderButtons, 0, 76);
            PlaceButton(btRenameFolder, folderButtons, 1, 76);
            PlaceButton(btDeleteFolder, folderButtons, 2, 76);
            btAddFolder.Click += BtAddFolder_Click;
            btRenameFolder.Click += BtRenameFolder_Click;
            btDeleteFolder.Click += BtDeleteFolder_Click;
            StyleToolButton(btAddFolder);
            StyleToolButton(btRenameFolder);
            StyleToolButton(btDeleteFolder);

            SetupFolderImages();

            tvFolders.Dock = DockStyle.Fill;
            tvFolders.HideSelection = false;
            tvFolders.AllowDrop = true;
            tvFolders.BorderStyle = BorderStyle.None;
            tvFolders.BackColor = left.BackColor;
            tvFolders.ForeColor = Color.FromArgb(38, 50, 56);
            tvFolders.Font = UiFont();
            tvFolders.LineColor = Color.FromArgb(214, 223, 234);
            tvFolders.ImageList = folderImages;
            tvFolders.ItemHeight = 24;
            tvFolders.BeforeExpand += TvFolders_BeforeExpand;
            tvFolders.BeforeCollapse += TvFolders_BeforeCollapse;
            tvFolders.AfterSelect += TvFolders_AfterSelect;
            tvFolders.ContextMenuStrip = folderMenu;
            tvFolders.NodeMouseClick += TvFolders_NodeMouseClick;
            tvFolders.ItemDrag += TvFolders_ItemDrag;
            tvFolders.DragEnter += TvFolders_DragEnter;
            tvFolders.DragDrop += TvFolders_DragDrop;

            left.Controls.Add(tvFolders);
            left.Controls.Add(folderButtons);
            left.Controls.Add(folderCaption);

            folderMenu.Items.Add(ResourceText.Get("AddSubfolder"), null, (s, e) => AddFolder(GetSelectedFolderId()));
            folderMenu.Items.Add(ResourceText.Get("AddDeviceHere"), null, (s, e) => AddDevice());
            folderMenu.Items.Add(new ToolStripSeparator());
            folderMenu.Items.Add(ResourceText.Get("Rename"), null, (s, e) => RenameFolder());
            folderMenu.Items.Add(ResourceText.Get("Delete"), null, (s, e) => DeleteFolder());

            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.Padding = new Padding(6);
            right.BackColor = Color.FromArgb(247, 249, 252);

            Panel toolbar = new Panel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 42;
            toolbar.BackColor = right.BackColor;
            btAddDevice.Text = ResourceText.Get("AddDevice");
            btEditDevice.Text = ResourceText.Get("Edit");
            btDeleteDevice.Text = ResourceText.Get("Delete");
            btRefreshStatus.Text = ResourceText.Get("Refresh");
            PlaceButton(btAddDevice, toolbar, 0, 78);
            PlaceButton(btEditDevice, toolbar, 1, 78);
            PlaceButton(btDeleteDevice, toolbar, 2, 78);
            PlaceButton(btRefreshStatus, toolbar, 3, 78);

            btAddDevice.Click += BtAddDevice_Click;
            btEditDevice.Click += BtEditDevice_Click;
            btDeleteDevice.Click += BtDeleteDevice_Click;
            btRefreshStatus.Click += BtRefreshStatus_Click;
            StyleToolButton(btAddDevice);
            StyleToolButton(btEditDevice);
            StyleToolButton(btDeleteDevice);
            StyleToolButton(btRefreshStatus);

            // Search box: sits to the right of the tool buttons with a fixed
            // width. Uses a grey hint until the user types.
            tbSearch.Text = SearchHint;
            tbSearch.ForeColor = Color.FromArgb(140, 150, 165);
            tbSearch.Font = UiFont();
            tbSearch.BorderStyle = BorderStyle.FixedSingle;
            tbSearch.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            int searchX = 6 + 4 * (78 + 6);
            tbSearch.Location = new Point(searchX, 8);
            tbSearch.Size = new Size(240, 26);
            tbSearch.GotFocus += TbSearch_GotFocus;
            tbSearch.LostFocus += TbSearch_LostFocus;
            tbSearch.TextChanged += TbSearch_TextChanged;
            toolbar.Controls.Add(tbSearch);

            dgvDevices.Dock = DockStyle.Fill;
            dgvDevices.AllowUserToAddRows = false;
            dgvDevices.AllowUserToDeleteRows = false;
            dgvDevices.ReadOnly = false;
            dgvDevices.RowHeadersVisible = false;
            dgvDevices.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgvDevices.MultiSelect = false;
            dgvDevices.BackgroundColor = Color.White;
            dgvDevices.GridColor = Color.FromArgb(229, 234, 240);
            dgvDevices.BorderStyle = BorderStyle.None;
            dgvDevices.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            dgvDevices.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            dgvDevices.EnableHeadersVisualStyles = false;
            dgvDevices.ColumnHeadersHeight = 30;
            dgvDevices.RowTemplate.Height = 28;
            dgvDevices.AllowUserToResizeRows = false;
            dgvDevices.DefaultCellStyle.BackColor = Color.White;
            dgvDevices.DefaultCellStyle.ForeColor = Color.FromArgb(38, 50, 56);
            dgvDevices.DefaultCellStyle.SelectionBackColor = Color.FromArgb(220, 235, 255);
            dgvDevices.DefaultCellStyle.SelectionForeColor = Color.FromArgb(31, 58, 95);
            dgvDevices.DefaultCellStyle.Padding = new Padding(8, 0, 4, 0);
            dgvDevices.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(250, 251, 253);
            dgvDevices.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(243, 246, 250);
            dgvDevices.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(74, 85, 104);
            dgvDevices.ColumnHeadersDefaultCellStyle.Font = UiFont(9F, FontStyle.Bold);
            dgvDevices.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(243, 246, 250);
            dgvDevices.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.FromArgb(74, 85, 104);
            dgvDevices.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 4, 0);
            dgvDevices.MouseDown += DgvDevices_MouseDown;
            dgvDevices.ContextMenuStrip = deviceMenu;

            AddTextColumn(ResourceText.Get("Status"), 96);
            AddTextColumn(ResourceText.Get("Name"), 170);
            AddTextColumn(ResourceText.Get("IpAddress"), 130);
            AddTextColumn(ResourceText.Get("User"), 100);

            deviceMenu.Items.Add(ResourceText.Get("OpenPendant"), null, (s, e) => OpenSelectedDevice());
            deviceMenu.Items.Add(new ToolStripSeparator());
            deviceMenu.Items.Add(ResourceText.Get("EditDevice"), null, (s, e) => EditSelectedDevice());
            deviceMenu.Items.Add(ResourceText.Get("DeleteDevice"), null, (s, e) => DeleteSelectedDevice());

            right.Controls.Add(dgvDevices);
            right.Controls.Add(toolbar);

            Panel divider = new Panel
            {
                Dock = DockStyle.Left,
                Width = 1,
                BackColor = Color.FromArgb(217, 225, 234)
            };

            BuildTopBar();

            Controls.Add(right);
            Controls.Add(divider);
            Controls.Add(left);
            Controls.Add(topBar);
        }

        private void BuildTopBar()
        {
            topBar.Dock = DockStyle.Top;
            topBar.Height = 34;
            topBar.Padding = new Padding(6, 4, 6, 4);
            topBar.BackColor = Color.FromArgb(247, 249, 252);

            languageCombo.Dock = DockStyle.Right;
            languageCombo.Width = 96;
            languageCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            languageCombo.FlatStyle = FlatStyle.Flat;
            languageCombo.Font = UiFont();
            languageCombo.Items.AddRange(new object[] { string.Empty, string.Empty });
            languageCombo.SelectedIndexChanged += LanguageCombo_SelectedIndexChanged;
            topBar.Controls.Add(languageCombo);
        }

        private void LanguageCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (applyingLanguage || languageCombo.SelectedIndex < 0)
                return;
            string[] codes = { ConfigStore.LanguageEnglish, ConfigStore.LanguageChinese };
            SetLanguage(codes[languageCombo.SelectedIndex]);
        }

        private void SetLanguage(string preference)
        {
            ConfigStore.SetLanguagePreference(preference);
            System.Threading.Thread.CurrentThread.CurrentUICulture = ResourceText.CurrentCulture;
            ApplyLanguage();
            BuildFolderTree();
            RefreshDeviceList();
            foreach (mainForm pendant in openPendantForms)
            {
                try
                {
                    if (pendant != null && !pendant.IsDisposed)
                        pendant.ApplyLanguage();
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Warn(ex, "Failed to refresh pendant tips for language change");
                }
            }
        }

        internal static Font UiFont(float size = 9F, FontStyle style = FontStyle.Regular)
        {
            string family = ConfigStore.GetLanguageCode() == ConfigStore.LanguageChinese
                ? "Microsoft YaHei"
                : "Segoe UI";
            return new Font(family, size, style);
        }

        /// <summary>
        /// Refreshes every manager string in place after a language change.
        /// </summary>
        private void ApplyLanguage()
        {
            Text = ResourceText.Get("Title") + " V26.12.25";
            Font = UiFont();

            foreach (Control control in Controls)
                control.Font = UiFont();

            folderCaption.Text = ResourceText.Get("Folders");
            folderCaption.Font = UiFont(9F, FontStyle.Bold);
            btAddFolder.Text = ResourceText.Get("NewFolder");
            btRenameFolder.Text = ResourceText.Get("Rename");
            btDeleteFolder.Text = ResourceText.Get("Delete");
            btAddDevice.Text = ResourceText.Get("AddDevice");
            btEditDevice.Text = ResourceText.Get("Edit");
            btDeleteDevice.Text = ResourceText.Get("Delete");
            btRefreshStatus.Text = ResourceText.Get("Refresh");

            if (searchHintActive)
                tbSearch.Text = SearchHint;
            tbSearch.Font = UiFont();

            folderMenu.Items[0].Text = ResourceText.Get("AddSubfolder");
            folderMenu.Items[1].Text = ResourceText.Get("AddDeviceHere");
            folderMenu.Items[3].Text = ResourceText.Get("Rename");
            folderMenu.Items[4].Text = ResourceText.Get("Delete");

            deviceMenu.Items[0].Text = ResourceText.Get("OpenPendant");
            deviceMenu.Items[2].Text = ResourceText.Get("EditDevice");
            deviceMenu.Items[3].Text = ResourceText.Get("DeleteDevice");

            dgvDevices.Columns[0].HeaderText = ResourceText.Get("Status");
            dgvDevices.Columns[1].HeaderText = ResourceText.Get("Name");
            dgvDevices.Columns[2].HeaderText = ResourceText.Get("IpAddress");
            dgvDevices.Columns[3].HeaderText = ResourceText.Get("User");
            dgvDevices.ColumnHeadersDefaultCellStyle.Font = UiFont(9F, FontStyle.Bold);
            dgvDevices.DefaultCellStyle.Font = UiFont();

            applyingLanguage = true;
            try
            {
                languageCombo.Items[0] = ResourceText.Get("LanguageEnglish");
                languageCombo.Items[1] = ResourceText.Get("LanguageChinese");
                languageCombo.SelectedIndex =
                    ConfigStore.GetLanguagePreference() == ConfigStore.LanguageChinese ? 1 : 0;
            }
            finally
            {
                applyingLanguage = false;
            }
        }

        private static void PlaceButton(Button button, Panel parent, int index, int width = 70)
        {
            int x = 6;
            foreach (Control control in parent.Controls)
            {
                Button existing = control as Button;
                if (existing != null)
                    x = existing.Right + 6;
            }
            button.Size = new Size(width, 26);
            button.Location = new Point(x, 8);
            parent.Controls.Add(button);
        }

        private static void StyleToolButton(Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Font = UiFont();
            button.BackColor = Color.FromArgb(248, 250, 252);
            button.ForeColor = Color.FromArgb(52, 64, 84);
            button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
        }

        private void AddTextColumn(string header, int width)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
            column.HeaderText = header;
            column.Width = width;
            column.ReadOnly = true;
            column.SortMode = DataGridViewColumnSortMode.Automatic;
            dgvDevices.Columns.Add(column);
        }

        #endregion

        #region Folder management

        [StructLayout(LayoutKind.Sequential)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(
            string pszPath, uint dwFileAttributes, out SHFILEINFO psfi,
            uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_SMALLICON = 0x000000001;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x000000010;
        private const uint SHGFI_OPENICON = 0x000000002;

        private static Icon ExtractFolderIcon(bool open)
        {
            SHFILEINFO info = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_SMALLICON | SHGFI_USEFILEATTRIBUTES;
            if (open)
                flags |= SHGFI_OPENICON;
            IntPtr result = SHGetFileInfo(
                "folder", FILE_ATTRIBUTE_DIRECTORY, out info,
                (uint)Marshal.SizeOf(typeof(SHFILEINFO)), flags);
            if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
                return null;

            Icon icon = (Icon)Icon.FromHandle(info.hIcon).Clone();
            DestroyIcon(info.hIcon);
            return icon;
        }

        private void SetupFolderImages()
        {
            try
            {
                folderImages.ImageSize = new Size(16, 16);
                folderImages.ColorDepth = ColorDepth.Depth32Bit;

                Icon closed = ExtractFolderIcon(false);
                Icon open = ExtractFolderIcon(true);

                // Always add three slots so the image indices are stable:
                // closed folder, open folder, root (a distinct open folder).
                folderImages.Images.Add(closed ?? (open != null ? (Icon)open.Clone() : CreateBlankIcon()));
                folderImages.Images.Add(open ?? (closed != null ? (Icon)closed.Clone() : CreateBlankIcon()));
                Icon rootIcon = ExtractFolderIcon(true);
                folderImages.Images.Add(rootIcon ?? (open != null ? (Icon)open.Clone() : CreateBlankIcon()));
            }
            catch
            {
                // Folder icons are cosmetic; an empty ImageList is acceptable.
            }
        }

        private static Icon CreateBlankIcon()
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        private void BuildFolderTree()
        {
            tvFolders.Nodes.Clear();
            TreeNode root = new TreeNode(ResourceText.Get("AllDevices"));
            root.Tag = DeviceStore.RootFolderId;
            root.NodeFont = UiFont(9F, FontStyle.Bold);
            root.ImageIndex = FolderImageRoot;
            root.SelectedImageIndex = FolderImageRoot;
            tvFolders.Nodes.Add(root);

            AddFolderNodes(root, string.Empty);
            tvFolders.ExpandAll();

            TreeNode select = FindFolderNode(tvFolders.Nodes, currentFolderId);
            tvFolders.SelectedNode = select ?? root;
        }

        private void AddFolderNodes(TreeNode parent, string parentId)
        {
            if (library.Folders == null)
                return;

            IEnumerable<DeviceFolder> siblings = library.Folders
                .Where(f => string.Equals(f.ParentId ?? string.Empty, parentId, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => string.Equals(f.Id, DeviceStore.UnassignedFolderId, StringComparison.OrdinalIgnoreCase) ? 0 : 1);

            foreach (DeviceFolder folder in siblings)
            {
                string displayName = string.Equals(
                    folder.Id, DeviceStore.UnassignedFolderId, StringComparison.OrdinalIgnoreCase)
                    ? ResourceText.Get("Unassigned")
                    : folder.Name;
                TreeNode node = new TreeNode(displayName);
                node.Tag = folder.Id;
                node.ImageIndex = FolderImageClosed;
                node.SelectedImageIndex = FolderImageOpen;
                parent.Nodes.Add(node);
                AddFolderNodes(node, folder.Id);
            }
        }

        private void TvFolders_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            if (IsLockedFolderNode(e.Node))
                return;
            e.Node.ImageIndex = FolderImageOpen;
        }

        private void TvFolders_BeforeCollapse(object sender, TreeViewCancelEventArgs e)
        {
            if (IsLockedFolderNode(e.Node))
                return;
            e.Node.ImageIndex = FolderImageClosed;
        }

        private static bool IsLockedFolderNode(TreeNode node)
        {
            return node != null && node.Tag != null &&
                   IsLockedFolder(node.Tag.ToString());
        }

        private string GetSelectedFolderId()
        {
            if (tvFolders.SelectedNode != null && tvFolders.SelectedNode.Tag != null)
                return tvFolders.SelectedNode.Tag.ToString();
            return DeviceStore.RootFolderId;
        }

        private static bool IsLockedFolder(string folderId)
        {
            return string.Equals(folderId, DeviceStore.RootFolderId, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(folderId, DeviceStore.UnassignedFolderId, StringComparison.OrdinalIgnoreCase);
        }

        internal static Icon LoadAppIcon()
        {
            using (var stream = typeof(DeviceManagerForm).Assembly.GetManifestResourceStream("FRTeachPendant.AppIcon"))
                return stream == null ? null : new Icon(stream);
        }

        private void TvFolders_AfterSelect(object sender, TreeViewEventArgs e)
        {
            currentFolderId = GetSelectedFolderId();
            bool locked = IsLockedFolder(currentFolderId);
            btAddFolder.Enabled = !string.Equals(currentFolderId, DeviceStore.UnassignedFolderId, StringComparison.OrdinalIgnoreCase);
            btRenameFolder.Enabled = !locked;
            btDeleteFolder.Enabled = !locked;
            RefreshDeviceList();
        }

        private void TvFolders_NodeMouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
                return;
            tvFolders.SelectedNode = e.Node;
            bool locked = IsLockedFolder(GetSelectedFolderId());
            folderMenu.Items[0].Enabled = !string.Equals(GetSelectedFolderId(), DeviceStore.UnassignedFolderId, StringComparison.OrdinalIgnoreCase);
            folderMenu.Items[3].Enabled = !locked;
            folderMenu.Items[4].Enabled = !locked;
        }

        private void TvFolders_ItemDrag(object sender, ItemDragEventArgs e)
        {
            TreeNode node = e.Item as TreeNode;
            if (node == null || node.Tag == null)
                return;

            string folderId = node.Tag.ToString();
            if (IsLockedFolder(folderId))
                return;

            tvFolders.DoDragDrop(new DragPayload { IsFolder = true, Id = folderId }, DragDropEffects.Move);
        }

        private void TvFolders_DragEnter(object sender, DragEventArgs e)
        {
            DragPayload payload = e.Data == null
                ? null
                : e.Data.GetData(typeof(DragPayload)) as DragPayload;

            e.Effect = payload != null && !string.IsNullOrEmpty(payload.Id)
                ? DragDropEffects.Move
                : DragDropEffects.None;
        }

        private void TvFolders_DragDrop(object sender, DragEventArgs e)
        {
            DragPayload payload = e.Data == null
                ? null
                : e.Data.GetData(typeof(DragPayload)) as DragPayload;

            if (payload == null || string.IsNullOrEmpty(payload.Id))
                return;

            Point client = tvFolders.PointToClient(new Point(e.X, e.Y));
            TreeNode node = tvFolders.GetNodeAt(client);

            if (payload.IsFolder)
            {
                MoveFolder(payload.Id, node, client);
                return;
            }

            if (node != null)
                tvFolders.SelectedNode = node;

            string folderId = node == null ? currentFolderId : GetSelectedFolderId();
            if (string.Equals(folderId, DeviceStore.RootFolderId, StringComparison.OrdinalIgnoreCase))
                folderId = DeviceStore.UnassignedFolderId;

            DeviceEntry device = library.Devices.FirstOrDefault(d => string.Equals(d.Id, payload.Id, StringComparison.OrdinalIgnoreCase));
            if (device == null)
                return;

            device.FolderId = folderId;
            DeviceStore.Save(library);
            BuildFolderTree();
            SelectFolderNode(folderId);
            RefreshDeviceList();
        }

        private void MoveFolder(string folderId, TreeNode targetNode, Point client)
        {
            if (IsLockedFolder(folderId))
                return;

            DeviceFolder source = library.Folders.FirstOrDefault(
                f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));
            if (source == null)
                return;

            DeviceFolder target = null;
            bool insertAfter = false;
            if (targetNode != null && targetNode.Tag != null)
            {
                string targetId = targetNode.Tag.ToString();
                if (!string.Equals(targetId, DeviceStore.RootFolderId, StringComparison.OrdinalIgnoreCase))
                {
                    target = library.Folders.FirstOrDefault(
                        f => string.Equals(f.Id, targetId, StringComparison.OrdinalIgnoreCase));
                    insertAfter = client.Y > targetNode.Bounds.Top + targetNode.Bounds.Height / 2;
                }
            }

            if (target != null)
            {
                if (DeviceStore.WouldCreateCycle(library, folderId, target.Id))
                    return;
                source.ParentId = target.ParentId ?? string.Empty;
            }
            else
            {
                source.ParentId = string.Empty;
            }

            library.Folders.Remove(source);
            int insertIndex = target == null
                ? library.Folders.Count
                : library.Folders.IndexOf(target) + (insertAfter ? 1 : 0);
            library.Folders.Insert(insertIndex, source);

            DeviceFolder unassigned = library.Folders.FirstOrDefault(
                f => string.Equals(f.Id, DeviceStore.UnassignedFolderId, StringComparison.OrdinalIgnoreCase));
            if (unassigned != null)
            {
                int index = library.Folders.IndexOf(unassigned);
                if (index > 0)
                {
                    library.Folders.RemoveAt(index);
                    library.Folders.Insert(0, unassigned);
                }
            }

            DeviceStore.Save(library);
            BuildFolderTree();
            SelectFolderNode(folderId);
            RefreshDeviceList();
        }

        private void BtAddFolder_Click(object sender, EventArgs e)
        {
            AddFolder(GetSelectedFolderId());
        }

        private void AddFolder(string parentId)
        {
            if (string.Equals(parentId, DeviceStore.UnassignedFolderId, StringComparison.OrdinalIgnoreCase))
                return;

            string name = ShowInput(
                ResourceText.Get("NewFolder"), ResourceText.Get("FolderName"), string.Empty);
            if (string.IsNullOrEmpty(name))
                return;

            if (library.Folders.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase) &&
                                         string.Equals(f.ParentId ?? string.Empty, parentId ?? string.Empty, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(ResourceText.Get("FolderExists"), "FRiPendant", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string newFolderId = DeviceStore.NewId();
            library.Folders.Add(new DeviceFolder
            {
                Id = newFolderId,
                Name = name,
                ParentId = parentId == DeviceStore.RootFolderId ? string.Empty : parentId
            });
            DeviceStore.Save(library);
            BuildFolderTree();
            SelectFolderNode(newFolderId);
        }

        private void BtRenameFolder_Click(object sender, EventArgs e)
        {
            RenameFolder();
        }

        private void RenameFolder()
        {
            string folderId = GetSelectedFolderId();
            if (IsLockedFolder(folderId))
                return;

            DeviceFolder folder = library.Folders.FirstOrDefault(f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));
            if (folder == null)
                return;

            string name = ShowInput(
                ResourceText.Get("RenameFolder"), ResourceText.Get("FolderName"), folder.Name);
            if (string.IsNullOrEmpty(name))
                return;

            folder.Name = name;
            DeviceStore.Save(library);
            BuildFolderTree();
            SelectFolderNode(folderId);
        }

        private void BtDeleteFolder_Click(object sender, EventArgs e)
        {
            DeleteFolder();
        }

        private void DeleteFolder()
        {
            string folderId = GetSelectedFolderId();
            if (IsLockedFolder(folderId))
                return;

            DeviceFolder folder = library.Folders.FirstOrDefault(f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));
            if (folder == null)
                return;

            List<string> affected = DeviceStore.GetDescendantFolderIds(library, folderId);
            int deviceCount = library.Devices.Count(d => affected.Contains(d.FolderId));
            if (MessageBox.Show(
                    ResourceText.Format("DeleteFolder", folder.Name) + Environment.NewLine +
                    (deviceCount > 0 ? ResourceText.Format("MoveToUnassigned", deviceCount) : string.Empty),
                    "FRiPendant", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            foreach (DeviceEntry device in library.Devices)
            {
                if (affected.Contains(device.FolderId))
                    device.FolderId = DeviceStore.UnassignedFolderId;
            }
            library.Folders.RemoveAll(f => affected.Contains(f.Id));
            DeviceStore.Save(library);
            BuildFolderTree();
            currentFolderId = DeviceStore.RootFolderId;
            tvFolders.SelectedNode = tvFolders.Nodes[0];
            RefreshDeviceList();
        }

        private void SelectFolderNode(string folderId)
        {
            TreeNode node = FindFolderNode(tvFolders.Nodes, folderId);
            if (node != null)
                tvFolders.SelectedNode = node;
        }

        private static TreeNode FindFolderNode(TreeNodeCollection nodes, string folderId)
        {
            foreach (TreeNode node in nodes)
            {
                if (node.Tag != null && string.Equals(node.Tag.ToString(), folderId, StringComparison.OrdinalIgnoreCase))
                    return node;
                TreeNode child = FindFolderNode(node.Nodes, folderId);
                if (child != null)
                    return child;
            }
            return null;
        }

        private static string ShowInput(string title, string prompt, string defaultValue)
        {
            using (Form form = new Form())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterParent;
                form.ClientSize = new Size(340, 120);
                form.MinimizeBox = false;
                form.MaximizeBox = false;

                Font font = UiFont();
                Label label = new Label { Text = prompt, Font = font, Location = new Point(12, 14), Size = new Size(316, 20) };
                TextBox input = new TextBox { Text = defaultValue, Font = font, Location = new Point(12, 38), Size = new Size(316, 22) };
                Button ok = new Button { Text = ResourceText.Get("OK"), Font = font, DialogResult = DialogResult.OK, Location = new Point(180, 76), Size = new Size(70, 26) };
                Button cancel = new Button { Text = ResourceText.Get("Cancel"), Font = font, DialogResult = DialogResult.Cancel, Location = new Point(258, 76), Size = new Size(70, 26) };
                form.Controls.Add(label);
                form.Controls.Add(input);
                form.Controls.Add(ok);
                form.Controls.Add(cancel);
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                return form.ShowDialog() == DialogResult.OK ? input.Text.Trim() : null;
            }
        }

        #endregion

        #region Device list

        private void RefreshDeviceList()
        {
            dgvDevices.SuspendLayout();
            dgvDevices.Rows.Clear();

            string query = GetSearchQuery();
            // A search is global: it finds devices in any folder, otherwise the
            // list follows the currently selected folder.
            bool searching = query.Length > 0;
            bool showAll = searching ||
                string.Equals(currentFolderId, DeviceStore.RootFolderId, StringComparison.OrdinalIgnoreCase);
            List<string> folderIds = searching
                ? null
                : DeviceStore.GetDescendantFolderIds(library, currentFolderId);

            foreach (DeviceEntry device in library.Devices)
            {
                if (!showAll && !folderIds.Contains(device.FolderId))
                    continue;
                if (searching && !DeviceMatchesQuery(device, query))
                    continue;

                int row = dgvDevices.Rows.Add(
                    StatusText(device.Reachability),
                    device.Name,
                    device.Ip,
                    device.UserName);

                dgvDevices.Rows[row].Tag = device;
                SetStatusCell(dgvDevices.Rows[row].Cells[StatusColumnIndex], device.Reachability);
            }

            dgvDevices.ResumeLayout();
            UpdateSummary();
        }

        private string GetSearchQuery()
        {
            if (searchHintActive || tbSearch == null)
                return string.Empty;
            return (tbSearch.Text ?? string.Empty).Trim();
        }

        private static bool DeviceMatchesQuery(DeviceEntry device, string query)
        {
            return Contains(device.Name, query) ||
                   Contains(device.Ip, query) ||
                   Contains(device.UserName, query);
        }

        private static bool Contains(string value, string query)
        {
            return !string.IsNullOrEmpty(value) &&
                   value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void TbSearch_GotFocus(object sender, EventArgs e)
        {
            if (!searchHintActive)
                return;
            searchHintActive = false;
            tbSearch.Text = string.Empty;
            tbSearch.ForeColor = Color.FromArgb(38, 50, 56);
        }

        private void TbSearch_LostFocus(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(tbSearch.Text))
                return;
            searchHintActive = true;
            tbSearch.Text = SearchHint;
            tbSearch.ForeColor = Color.FromArgb(140, 150, 165);
            RefreshDeviceList();
        }

        private void TbSearch_TextChanged(object sender, EventArgs e)
        {
            if (searchHintActive)
                return;
            RefreshDeviceList();
        }

        private static string StatusText(DeviceReachability status)
        {
            return ResourceText.Get(status == DeviceReachability.Online ? "Online" : "Offline");
        }

        private static Color StatusColor(DeviceReachability status)
        {
            return status == DeviceReachability.Online
                ? Color.FromArgb(22, 128, 60)
                : Color.FromArgb(217, 45, 32);
        }

        private static void SetStatusCell(DataGridViewCell cell, DeviceReachability status)
        {
            Color color = StatusColor(status);
            cell.Value = StatusText(status);
            cell.Style.ForeColor = color;
            cell.Style.SelectionForeColor = color;
            cell.Style.Font = UiFont(9F, FontStyle.Bold);
        }

        private void DgvDevices_MouseDown(object sender, MouseEventArgs e)
        {
            DataGridView.HitTestInfo hit = dgvDevices.HitTest(e.X, e.Y);
            if (hit.RowIndex < 0 || hit.RowIndex >= dgvDevices.Rows.Count)
                return;

            DeviceEntry device = dgvDevices.Rows[hit.RowIndex].Tag as DeviceEntry;
            if (device == null)
                return;

            if (e.Button == MouseButtons.Right)
            {
                dgvDevices.Rows[hit.RowIndex].Selected = true;
                return;
            }

            if (e.Button != MouseButtons.Left || string.IsNullOrEmpty(device.Id))
                return;

            dgvDevices.Rows[hit.RowIndex].Selected = true;

            // Double-click opens the pendant for the selected device. Handle it
            // here rather than in CellDoubleClick: the single-click path below
            // enters DoDragDrop, which can swallow the double-click event.
            if (e.Clicks == 2)
            {
                OpenSelectedDevice();
                return;
            }

            dgvDevices.DoDragDrop(
                new DragPayload { IsFolder = false, Id = device.Id },
                DragDropEffects.Move);
        }

        private void OpenDeviceByRow(int rowIndex)
        {
            DeviceEntry device = dgvDevices.Rows[rowIndex].Tag as DeviceEntry;
            if (device == null)
                return;

            if (device.Reachability != DeviceReachability.Online)
            {
                MessageBox.Show(ResourceText.Get("DeviceOffline"), "FRiPendant", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            OpenPendantFor(device);
        }

        private DeviceEntry SelectedDevice
        {
            get
            {
                if (dgvDevices.SelectedRows.Count == 0)
                    return null;
                return dgvDevices.SelectedRows[0].Tag as DeviceEntry;
            }
        }

        private void UpdateSummary()
        {
            // Status bar removed; kept as a no-op for existing call sites.
        }

        #endregion

        #region Device actions

        private void BtAddDevice_Click(object sender, EventArgs e)
        {
            AddDevice();
        }

        private void AddDevice()
        {
            string folderId = GetSelectedFolderId();
            if (string.Equals(folderId, DeviceStore.RootFolderId, StringComparison.OrdinalIgnoreCase))
                folderId = DeviceStore.UnassignedFolderId;

            DeviceEntry device = new DeviceEntry { FolderId = folderId };
            using (DeviceEditForm form = new DeviceEditForm(device, library, folderId))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                    return;
                device = form.Device;
            }

            if (device.Id.Length == 0)
                device.Id = DeviceStore.NewId();
            library.Devices.Add(device);
            DeviceStore.Save(library);
            BuildFolderTree();
            RefreshDeviceList();
            StartScan();
        }

        private void BtEditDevice_Click(object sender, EventArgs e)
        {
            EditSelectedDevice();
        }

        private void EditSelectedDevice()
        {
            DeviceEntry device = SelectedDevice;
            if (device == null)
                return;

            using (DeviceEditForm form = new DeviceEditForm(device, library, device.FolderId))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                    return;
            }
            DeviceStore.Save(library);
            BuildFolderTree();
            RefreshDeviceList();
            StartScan();
        }

        private void BtDeleteDevice_Click(object sender, EventArgs e)
        {
            DeleteSelectedDevice();
        }

        private void BtRefreshStatus_Click(object sender, EventArgs e)
        {
            // Manual status refresh: re-run the same reachability scan used by
            // the 30-second timer. StartScan() already de-duplicates overlapping
            // requests, so a click during an active scan is queued, not stacked.
            RefreshDeviceList();
            StartScan();
        }

        private void DeleteSelectedDevice()
        {
            DeviceEntry device = SelectedDevice;
            if (device == null)
                return;
            if (MessageBox.Show(ResourceText.Format("DeleteDeviceQ", device.Name), "FRiPendant", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            library.Devices.Remove(device);
            DeviceStore.Save(library);
            BuildFolderTree();
            RefreshDeviceList();
        }

        private void OpenSelectedDevice()
        {
            DeviceEntry device = SelectedDevice;
            if (device == null)
                return;

            if (device.Reachability != DeviceReachability.Online)
            {
                MessageBox.Show(ResourceText.Get("DeviceOffline"), "FRiPendant", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            OpenPendantFor(device);
        }

        private void OpenPendantFor(DeviceEntry device)
        {
            // Each pendant is an independent instance with its own HTTP, FTP,
            // browser and key-queue state. Multiple windows may stay open at
            // the same time; only a duplicate launch for the SAME device is
            // activated instead of opening a second session to that controller.
            mainForm existing = openPendantForms.FirstOrDefault(
                f => f != null && !f.IsDisposed &&
                     string.Equals(f.LaunchDeviceId, device.Id, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                if (existing.WindowState == FormWindowState.Minimized)
                    existing.WindowState = FormWindowState.Normal;
                existing.BringToFront();
                existing.Activate();
                return;
            }

            // FANUC controllers accept at most 2 concurrent IE frame / ECHO
            // browser sessions from one PC. The limit is global to the shared
            // iexplore.exe -Embedding broker, NOT per IP+EchoPort: opening a
            // third IE pendant even on a different ECHO port makes the
            // controller reject it with "exceeded 2 IE frames". WebView2-based
            // R-50iA pendants do not use an IE frame and are not counted.
            const int MaxIePendantWindows = 2;
            int iePendantCount = openPendantForms.Count(f =>
                f != null && !f.IsDisposed && f.UsesIeBrowser);
            if (iePendantCount >= MaxIePendantWindows)
            {
                DiagnosticLog.Warn("Controller IE frame limit reached (" + iePendantCount +
                    " active IE pendants); blocked " + device.Name + " " + device.Ip + ":" + device.EchoPort);
                MessageBox.Show(
                    ResourceText.Get("IeLimitMessage"),
                    ResourceText.Get("IeLimitTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            mainForm pendant = new mainForm(device);
            openPendantForms.Add(pendant);
            pendant.FormClosed += (s, e) => openPendantForms.Remove(pendant);
            DiagnosticLog.Info("Opened independent pendant instance: " + pendant.Text);

            // Show as an independent top-level window. Using the device manager
            // as the owner makes Windows minimize/hide the pendant whenever the
            // manager is minimized. Closing the manager still closes every
            // pendant explicitly via CloseAllPendants().
            pendant.Show();
        }

        private void CloseAllPendants()
        {
            foreach (mainForm form in openPendantForms.ToArray())
            {
                try
                {
                    if (form != null && !form.IsDisposed)
                        form.Close();
                }
                catch (Exception ex)
                {
                    // Keep close failures in the session log for crash analysis.
                    DiagnosticLog.Warn(ex, "Failed to close pendant window");
                }
            }
            openPendantForms.Clear();
        }

        #endregion

        #region Reachability scan

        private void ScanTimer_Tick(object sender, EventArgs e)
        {
            StartScan();
        }

        private void StartScan()
        {
            if (library.Devices.Count == 0)
            {
                UpdateSummary();
                return;
            }

            if (scanning)
            {
                scanPending = true;
                return;
            }

            scanning = true;
            scanPending = false;
            scanCancellation = new CancellationTokenSource();
            CancellationToken token = scanCancellation.Token;
            List<DeviceEntry> devices = new List<DeviceEntry>(library.Devices);

            Task.Run(async () =>
            {
                SemaphoreSlim throttle = new SemaphoreSlim(6);
                List<Task> tasks = new List<Task>();
                foreach (DeviceEntry device in devices)
                {
                    await throttle.WaitAsync(token);
                    if (token.IsCancellationRequested)
                    {
                        throttle.Release();
                        break;
                    }
                    tasks.Add(Task.Run(async () =>
                    {
                        try
                        {
                            DeviceReachability status = await CheckDeviceAsync(device);
                            if (!IsHandleCreated || IsDisposed || token.IsCancellationRequested)
                                return;
                            try
                            {
                                BeginInvoke(new Action(() =>
                                {
                                    if (IsDisposed)
                                        return;

                                    DeviceReachability finalStatus = ResolveReachability(device, status);

                                    device.Reachability = finalStatus;
                                    device.LastChecked = DateTime.Now.ToString("HH:mm:ss");
                                    foreach (DataGridViewRow row in dgvDevices.Rows)
                                    {
                                        if (row.Tag != device)
                                            continue;

                                        SetStatusCell(row.Cells[StatusColumnIndex], finalStatus);
                                        break;
                                    }
                                    UpdateSummary();
                                }));
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLog.Warn(ex, "Failed to marshal scan result for " + device.Name);
                            }
                        }
                        catch (Exception ex)
                        {
                            // A single failed probe must not abort the whole scan.
                            DiagnosticLog.Warn(
                                ex,
                                "Device scan failed for " + device.Name + " (" + device.Ip + ")");
                        }
                        finally
                        {
                            throttle.Release();
                        }
                    }, token));
                }

                await Task.WhenAll(tasks.ToArray());
            }).ContinueWith(t =>
            {
                if (t.IsFaulted)
                    DiagnosticLog.Warn(t.Exception, "Device scan task failed");
                if (!IsHandleCreated || IsDisposed)
                    return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed)
                            return;
                        scanning = false;
                        if (scanPending && !token.IsCancellationRequested)
                            StartScan();
                    }));
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Warn(ex, "Failed to finalize device scan");
                }
            });
        }

        // Apply hysteresis so one slow probe cannot flip a healthy device to
        // Offline. Success clears the counter and restores Online immediately;
        // only repeated consecutive failures mark the device Offline.
        private DeviceReachability ResolveReachability(DeviceEntry device, DeviceReachability probed)
        {
            string key = device.Id;
            if (probed == DeviceReachability.Online)
            {
                if (consecutiveScanFailures.ContainsKey(key))
                    consecutiveScanFailures.Remove(key);
                return DeviceReachability.Online;
            }

            int failures = 0;
            if (consecutiveScanFailures.TryGetValue(key, out failures))
                failures++;
            else
                failures = 1;

            consecutiveScanFailures[key] = failures;
            if (failures >= OfflineFailureThreshold)
            {
                DiagnosticLog.Warn(
                    "Device marked Offline after " + failures +
                    " consecutive failed probes: " + device.Name + " (" + device.Ip +
                    ":" + device.FtpPort + ")");
                return DeviceReachability.Offline;
            }

            // Keep the previous status until the threshold is reached.
            return device.Reachability;
        }

        private static async Task<DeviceReachability> CheckDeviceAsync(DeviceEntry device)
        {
            if (string.IsNullOrWhiteSpace(device.Ip))
                return DeviceReachability.Offline;

            bool pingOk = false;
            try
            {
                using (Ping ping = new Ping())
                {
                    PingReply reply = await ping.SendPingAsync(device.Ip, 600);
                    pingOk = reply != null && reply.Status == IPStatus.Success;
                }
            }
            catch
            {
                pingOk = false;
            }

            if (!pingOk)
                return DeviceReachability.Offline;

            // Only a recognized FANUC controller counts as Online. GetRobotVersion
            // already applies its own connect/read timeout; keep the outer guard
            // comfortably larger so the inner timeout fires first and a normal
            // (even slightly slow) FTP greeting is not misread as Offline.
            string robotType = string.Empty;
            try
            {
                Task<string> versionTask = Task.Run(
                    () => RobotChecker.GetRobotVersion(device.Ip, device.FtpPort, 3000));
                Task completed = await Task.WhenAny(versionTask, Task.Delay(5000));
                if (completed == versionTask)
                    robotType = await versionTask;
                else
                {
                    Task observed = versionTask.ContinueWith(
                        t => { var ignored = t.Exception; },
                        TaskScheduler.Default);
                }
            }
            catch
            {
                robotType = string.Empty;
            }

            return !string.IsNullOrWhiteSpace(robotType) &&
                   !string.Equals(robotType, "Unknown", StringComparison.OrdinalIgnoreCase)
                ? DeviceReachability.Online
                : DeviceReachability.Offline;
        }

        private void DeviceManagerForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            DiagnosticLog.Info("Device manager closing");
            if (scanCancellation != null)
                scanCancellation.Cancel();
            scanTimer.Stop();

            CloseAllPendants();
        }

        #endregion
    }
}
