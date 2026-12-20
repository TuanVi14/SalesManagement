namespace SalesManagement.Desktop.Forms.Dashboard;

public sealed partial class MainForm
{
    private TableLayoutPanel shell = null!;
    private FlowLayoutPanel navigation = null!;
    private Label storeName = null!;
    private Label accountName = null!;
    private Label roleName = null!;
    private Button changePasswordButton = null!;
    private Button signOutButton = null!;
    private Label pageTitle = null!;
    private Label connectionNotice = null!;
    private Panel pageBody = null!;
    private StatusStrip statusBar = null!;
    private ToolStripStatusLabel connectionStatus = null!;
    private ToolStripStatusLabel lastChecked = null!;
    private ToolStripStatusLabel accountStatus = null!;
    private ToolStripStatusLabel versionStatus = null!;

    private void InitializeComponent()
    {
        shell = new TableLayoutPanel();
        navigation = new FlowLayoutPanel();
        storeName = new Label();
        accountName = new Label();
        roleName = new Label();
        changePasswordButton = new Button();
        signOutButton = new Button();
        pageTitle = new Label();
        connectionNotice = new Label();
        pageBody = new Panel();
        statusBar = new StatusStrip();
        connectionStatus = new ToolStripStatusLabel();
        lastChecked = new ToolStripStatusLabel();
        accountStatus = new ToolStripStatusLabel();
        versionStatus = new ToolStripStatusLabel();

        SuspendLayout();
        shell.Dock = DockStyle.Fill;
        shell.Margin = Padding.Empty;
        shell.ColumnCount = 2;
        shell.RowCount = 2;
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 178F));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        navigation.Name = "Navigation";
        navigation.AccessibleName = "Điều hướng chức năng";
        navigation.Dock = DockStyle.Fill;
        navigation.Margin = Padding.Empty;
        navigation.Padding = new Padding(10, 12, 10, 12);
        navigation.BackColor = Color.FromArgb(16, 36, 64);
        navigation.AutoScroll = true;
        navigation.FlowDirection = FlowDirection.TopDown;
        navigation.WrapContents = false;

        var workspace = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 2,
            BackColor = Color.FromArgb(242, 245, 250)
        };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        workspace.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Margin = Padding.Empty, Padding = new Padding(16, 8, 16, 8),
            ColumnCount = 3, RowCount = 3, AutoSize = true, BackColor = Color.White
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));

        storeName.Name = "StoreName";
        storeName.Font = new Font("Segoe UI", 13F, FontStyle.Bold);
        accountName.Name = "AccountName";
        roleName.Name = "RoleName";
        foreach (var label in new[] { storeName, accountName, roleName })
        {
            label.Dock = DockStyle.Fill;
            label.AutoEllipsis = true;
            label.TextAlign = ContentAlignment.MiddleLeft;
        }

        changePasswordButton.Name = "ChangePasswordButton";
        changePasswordButton.Text = "Đổi &mật khẩu";
        changePasswordButton.AutoSize = true;
        changePasswordButton.Anchor = AnchorStyles.Right;
        signOutButton.Name = "SignOutButton";
        signOutButton.Text = "Đăng &xuất";
        signOutButton.AutoSize = true;
        signOutButton.Anchor = AnchorStyles.Right;

        header.Controls.Add(storeName, 0, 0);
        header.Controls.Add(accountName, 0, 1);
        header.Controls.Add(roleName, 0, 2);
        header.Controls.Add(changePasswordButton, 1, 0);
        header.SetRowSpan(changePasswordButton, 3);
        header.Controls.Add(signOutButton, 2, 0);
        header.SetRowSpan(signOutButton, 3);
        workspace.Controls.Add(header, 0, 0);

        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(18, 14, 18, 12),
            ColumnCount = 1, RowCount = 3
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        pageTitle.Name = "PageTitle";
        pageTitle.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
        pageTitle.AutoSize = true;
        pageTitle.Margin = new Padding(0, 0, 0, 10);
        connectionNotice.Name = "ConnectionNotice";
        connectionNotice.AutoSize = true;
        connectionNotice.Dock = DockStyle.Fill;
        connectionNotice.ForeColor = Color.FromArgb(133, 57, 10);
        connectionNotice.Margin = new Padding(0, 0, 0, 8);
        connectionNotice.Visible = false;
        pageBody.Dock = DockStyle.Fill;
        pageBody.AutoScroll = true;
        pageBody.Margin = Padding.Empty;
        page.Controls.Add(pageTitle, 0, 0);
        page.Controls.Add(connectionNotice, 0, 1);
        page.Controls.Add(pageBody, 0, 2);
        workspace.Controls.Add(page, 0, 1);

        statusBar.Name = "MainStatusBar";
        statusBar.ShowItemToolTips = true;
        statusBar.Dock = DockStyle.Fill;
        statusBar.SizingGrip = false;
        connectionStatus.Name = "ConnectionStatus";
        connectionStatus.Text = "Đang kết nối…";
        lastChecked.Name = "LastConnectionCheck";
        lastChecked.Text = "Kiểm tra: —";
        accountStatus.Name = "AccountStatus";
        accountStatus.Spring = true;
        accountStatus.AutoSize = false;
        accountStatus.TextAlign = ContentAlignment.MiddleRight;
        versionStatus.Name = "VersionStatus";
        statusBar.Items.AddRange([connectionStatus, lastChecked, accountStatus, versionStatus]);
        shell.Controls.Add(navigation, 0, 0);
        shell.Controls.Add(workspace, 1, 0);
        shell.Controls.Add(statusBar, 0, 1);
        shell.SetColumnSpan(statusBar, 2);
        Controls.Add(shell);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1080, 650);
        MinimumSize = new Size(720, 420);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        Text = "Quản lý bán hàng";
        ResumeLayout();
    }
}
