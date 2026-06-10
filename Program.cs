using System;
using System.IO;
using System.Net;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using Microsoft.Win32;

namespace TrafficMonitor
{
    // --- Data Models & Storage ---
    public class TrafficData
    {
        public double Upload { get; set; }
        public double Download { get; set; }
        public double Total { get; set; }
        public long Expire { get; set; }

        public double Used
        {
            get { return Upload + Download; }
        }

        public double Remaining
        {
            get { return Total - Used; }
        }

        public double UsedGB
        {
            get { return Used / (1024.0 * 1024.0 * 1024.0); }
        }

        public double TotalGB
        {
            get { return Total / (1024.0 * 1024.0 * 1024.0); }
        }

        public double RemainingGB
        {
            get { return Remaining / (1024.0 * 1024.0 * 1024.0); }
        }

        public double PercentUsed
        {
            get { return Total > 0 ? (Used / Total) * 100.0 : 0.0; }
        }
    }

    public class TrafficConfig
    {
        public string SubscriptionUrl { get; set; }

        public TrafficConfig()
        {
            SubscriptionUrl = "";
        }

        public static TrafficConfig Load(string path)
        {
            TrafficConfig config = new TrafficConfig();
            if (File.Exists(path))
            {
                try
                {
                    string[] lines = File.ReadAllLines(path);
                    foreach (string line in lines)
                    {
                        if (line.StartsWith("Url="))
                        {
                            config.SubscriptionUrl = line.Substring(4).Trim();
                        }
                    }
                }
                catch
                {
                    // Ignore load errors, return default config
                }
            }
            return config;
        }

        public void Save(string path)
        {
            try
            {
                File.WriteAllLines(path, new string[] { "Url=" + SubscriptionUrl });
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存配置文件失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    // --- Registry Startup Manager ---
    public static class StartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "TrafficMonitor";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(AppName);
                        if (val != null)
                        {
                            return val.ToString() == Application.ExecutablePath;
                        }
                    }
                }
            }
            catch
            {
                // Registry access failed
            }
            return false;
        }

        public static void Set(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key != null)
                    {
                        if (enable)
                        {
                            key.SetValue(AppName, Application.ExecutablePath);
                        }
                        else
                        {
                            key.DeleteValue(AppName, false);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("设置开机自启失败，请检查权限: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    // --- Main Config Form (Modern Dark Theme UI) ---
    public class ConfigForm : Form
    {
        private TrafficConfig config;
        private TrafficTrayContext context;

        private Panel titlePanel;
        private Label lblTitle;
        private Button btnClose;

        private Label lblUrl;
        private Panel txtBorder;
        private TextBox txtUrl;

        private Button btnSave;
        private Button btnStartup;
        private Label lblStatus;

        // P/Invoke for window dragging (borderless form)
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HT_CAPTION = 0x2;

        public ConfigForm(TrafficConfig config, TrafficTrayContext context)
        {
            this.config = config;
            this.context = context;

            InitializeComponent();
            UpdateStartupButtonUI();
        }

        private void InitializeComponent()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.Size = new Size(460, 260);
            this.BackColor = Color.FromArgb(30, 30, 36);
            this.ForeColor = Color.FromArgb(240, 240, 240);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.ShowInTaskbar = true;
            this.Text = "流量监控配置";

            // Title Bar Panel
            titlePanel = new Panel();
            titlePanel.Size = new Size(this.Width, 40);
            titlePanel.Location = new Point(0, 0);
            titlePanel.BackColor = Color.FromArgb(40, 40, 48);
            titlePanel.MouseDown += TitlePanel_MouseDown;

            lblTitle = new Label();
            lblTitle.Text = "📊 流量监控配置";
            lblTitle.Font = new Font("Microsoft YaHei", 10F, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(12, 10);
            lblTitle.MouseDown += TitlePanel_MouseDown;

            btnClose = new Button();
            btnClose.Text = "×";
            btnClose.Font = new Font("Segoe UI", 14F);
            btnClose.Size = new Size(40, 40);
            btnClose.Location = new Point(this.Width - 40, 0);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.BackColor = Color.Transparent;
            btnClose.ForeColor = Color.White;
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Close();
            btnClose.MouseEnter += (s, e) => { btnClose.BackColor = Color.FromArgb(232, 17, 35); };
            btnClose.MouseLeave += (s, e) => { btnClose.BackColor = Color.Transparent; };

            titlePanel.Controls.Add(lblTitle);
            titlePanel.Controls.Add(btnClose);
            this.Controls.Add(titlePanel);

            // Label for URL
            lblUrl = new Label();
            lblUrl.Text = "订阅链接 (Subscription URL):";
            lblUrl.Font = new Font("Microsoft YaHei", 9F, FontStyle.Regular);
            lblUrl.ForeColor = Color.FromArgb(170, 170, 180);
            lblUrl.Location = new Point(20, 60);
            lblUrl.Size = new Size(420, 20);
            this.Controls.Add(lblUrl);

            // Textbox Border Panel (to simulate flat look)
            txtBorder = new Panel();
            txtBorder.Size = new Size(420, 32);
            txtBorder.Location = new Point(20, 85);
            txtBorder.BackColor = Color.FromArgb(42, 42, 52);
            txtBorder.Padding = new Padding(8, 7, 8, 7);

            txtUrl = new TextBox();
            txtUrl.BorderStyle = BorderStyle.None;
            txtUrl.BackColor = Color.FromArgb(42, 42, 52);
            txtUrl.ForeColor = Color.White;
            txtUrl.Font = new Font("Segoe UI", 10F);
            txtUrl.Text = config.SubscriptionUrl;
            txtUrl.Dock = DockStyle.Fill;
            txtBorder.Controls.Add(txtUrl);
            this.Controls.Add(txtBorder);

            // Save & Refresh Button
            btnSave = new Button();
            btnSave.Text = "保存并刷新";
            btnSave.Size = new Size(200, 38);
            btnSave.Location = new Point(20, 135);
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.BackColor = Color.FromArgb(0, 173, 181); // Teal
            btnSave.ForeColor = Color.White;
            btnSave.Font = new Font("Microsoft YaHei", 9.5F, FontStyle.Bold);
            btnSave.Cursor = Cursors.Hand;
            btnSave.Click += BtnSave_Click;
            btnSave.MouseEnter += (s, e) => { btnSave.BackColor = Color.FromArgb(0, 190, 199); };
            btnSave.MouseLeave += (s, e) => { btnSave.BackColor = Color.FromArgb(0, 173, 181); };
            this.Controls.Add(btnSave);

            // Startup Toggle Button
            btnStartup = new Button();
            btnStartup.Size = new Size(200, 38);
            btnStartup.Location = new Point(240, 135);
            btnStartup.FlatStyle = FlatStyle.Flat;
            btnStartup.FlatAppearance.BorderSize = 0;
            btnStartup.Cursor = Cursors.Hand;
            btnStartup.Click += BtnStartup_Click;
            this.Controls.Add(btnStartup);

            // Status Label
            lblStatus = new Label();
            lblStatus.Text = "准备就绪";
            lblStatus.Font = new Font("Microsoft YaHei", 9F, FontStyle.Regular);
            lblStatus.ForeColor = Color.FromArgb(140, 140, 150);
            lblStatus.Location = new Point(20, 190);
            lblStatus.Size = new Size(420, 50);
            lblStatus.TextAlign = ContentAlignment.MiddleCenter;
            this.Controls.Add(lblStatus);
        }

        private void TitlePanel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(this.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        private void UpdateStartupButtonUI()
        {
            bool enabled = StartupManager.IsEnabled();
            if (enabled)
            {
                btnStartup.Text = "已设自启 (点击取消)";
                btnStartup.BackColor = Color.FromArgb(46, 117, 89); // Greenish
                btnStartup.ForeColor = Color.White;
                btnStartup.Font = new Font("Microsoft YaHei", 9.5F, FontStyle.Bold);
                btnStartup.MouseEnter += (s, e) => { btnStartup.BackColor = Color.FromArgb(232, 17, 35); btnStartup.Text = "取消自启"; };
                btnStartup.MouseLeave += (s, e) => { btnStartup.BackColor = Color.FromArgb(46, 117, 89); btnStartup.Text = "已设自启 (点击取消)"; };
            }
            else
            {
                btnStartup.Text = "开机自启";
                btnStartup.BackColor = Color.FromArgb(42, 42, 52); // Dark grey
                btnStartup.ForeColor = Color.White;
                btnStartup.Font = new Font("Microsoft YaHei", 9.5F, FontStyle.Regular);
                btnStartup.MouseEnter += (s, e) => { btnStartup.BackColor = Color.FromArgb(52, 52, 65); };
                btnStartup.MouseLeave += (s, e) => { btnStartup.BackColor = Color.FromArgb(42, 42, 52); };
            }
        }

        private void BtnStartup_Click(object sender, EventArgs e)
        {
            bool current = StartupManager.IsEnabled();
            StartupManager.Set(!current);
            UpdateStartupButtonUI();
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            string url = txtUrl.Text.Trim();
            if (string.IsNullOrEmpty(url))
            {
                MessageBox.Show("订阅链接不能为空！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            config.SubscriptionUrl = url;
            config.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini"));

            SetStatus("正在更新并同步流量数据...", false);
            btnSave.Enabled = false;

            context.RefreshTrafficData(true, (data, error) =>
            {
                this.BeginInvoke((Action)(() =>
                {
                    btnSave.Enabled = true;
                    if (data != null)
                    {
                        string status = string.Format("同步成功!\n已用: {0:F2} GB / 总计: {1:F2} GB", data.UsedGB, data.TotalGB);
                        SetStatus(status, false);
                    }
                    else
                    {
                        SetStatus(error, true);
                    }
                }));
            });
        }

        public void SetStatus(string text, bool isError)
        {
            lblStatus.Text = text;
            lblStatus.ForeColor = isError ? Color.FromArgb(255, 85, 85) : Color.FromArgb(0, 173, 181);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Intercept user clicking 'X' or Alt+F4 to hide instead of exit
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                this.Hide();
            }
            else
            {
                base.OnFormClosing(e);
            }
        }
    }

    // --- Tray Icon Application Context ---
    public class TrafficTrayContext : ApplicationContext
    {
        private NotifyIcon trayIcon;
        private ConfigForm configForm;
        private string configPath;
        private TrafficConfig config;
        private System.Windows.Forms.Timer refreshTimer;
        private IntPtr currentHIcon = IntPtr.Zero;

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        public TrafficTrayContext()
        {
            configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini");
            config = TrafficConfig.Load(configPath);

            configForm = new ConfigForm(config, this);

            // Force handle creation on the UI thread to guarantee IsHandleCreated is always true,
            // allowing safe control marshalling (BeginInvoke) from background threads.
            IntPtr dummy = configForm.Handle;

            // Initialize NotifyIcon
            trayIcon = new NotifyIcon();
            trayIcon.Text = "流量监控 - 未配置订阅";
            trayIcon.Visible = true;
            trayIcon.DoubleClick += TrayIcon_DoubleClick;

            // Context Menu
            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("显示配置", ShowConfig_Click);
            menu.MenuItems.Add("立即刷新", Refresh_Click);
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("退出", Exit_Click);
            trayIcon.ContextMenu = menu;

            // Generate initial gray circle icon
            UpdateTrayIcon(null);

            // Timer (10 minutes)
            refreshTimer = new System.Windows.Forms.Timer();
            refreshTimer.Interval = 10 * 60 * 1000;
            refreshTimer.Tick += RefreshTimer_Tick;
            refreshTimer.Start();

            // First run check
            if (string.IsNullOrEmpty(config.SubscriptionUrl))
            {
                configForm.Show();
                configForm.SetStatus("请先输入订阅链接并保存！", false);
            }
            else
            {
                RefreshTrafficData(false);
            }
        }

        private void TrayIcon_DoubleClick(object sender, EventArgs e)
        {
            ShowConfigForm();
        }

        private void ShowConfig_Click(object sender, EventArgs e)
        {
            ShowConfigForm();
        }

        private void Refresh_Click(object sender, EventArgs e)
        {
            RefreshTrafficData(true);
        }

        private void RefreshTimer_Tick(object sender, EventArgs e)
        {
            RefreshTrafficData(false);
        }

        private void Exit_Click(object sender, EventArgs e)
        {
            // Close form and exit
            refreshTimer.Stop();
            trayIcon.Visible = false;

            if (currentHIcon != IntPtr.Zero)
            {
                DestroyIcon(currentHIcon);
            }

            // Exiting application
            configForm.Dispose();
            Application.Exit();
        }

        private void ShowConfigForm()
        {
            if (configForm.Visible)
            {
                configForm.Activate();
            }
            else
            {
                configForm.Show();
            }
        }

        public void RefreshTrafficData(bool manual, Action<TrafficData, string> onCompleted = null)
        {
            string url = config.SubscriptionUrl;
            if (string.IsNullOrEmpty(url))
            {
                if (manual)
                {
                    MessageBox.Show("请先配置订阅链接！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            ThreadPool.QueueUserWorkItem(state =>
            {
                try
                {
                    // Enable TLS 1.2 and TLS 1.3
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;

                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                    request.Method = "HEAD";
                    request.UserAgent = "NekoBox/1.4.2";
                    request.Timeout = 12000;

                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    {
                        string info = response.Headers["subscription-userinfo"];
                        if (string.IsNullOrEmpty(info))
                        {
                            string err = "响应头中未包含流量数据 'subscription-userinfo'。";
                            HandleFetchResult(null, err, manual, onCompleted);
                            return;
                        }

                        TrafficData data = ParseUserInfo(info);
                        if (data == null)
                        {
                            string err = "流量数据解析失败。";
                            HandleFetchResult(null, err, manual, onCompleted);
                        }
                        else
                        {
                            HandleFetchResult(data, null, manual, onCompleted);
                        }
                    }
                }
                catch (Exception ex)
                {
                    string err = "网络刷新失败: " + ex.Message;
                    HandleFetchResult(null, err, manual, onCompleted);
                }
            });
        }

        private void HandleFetchResult(TrafficData data, string error, bool manual, Action<TrafficData, string> onCompleted)
        {
            // Use WinForms sync mechanism to marshal to UI thread
            if (trayIcon != null)
            {
                // Run on UI Thread
                Control target = configForm;
                if (target.IsHandleCreated)
                {
                    target.BeginInvoke((Action)(() =>
                    {
                        UpdateState(data, error, manual);
                        if (onCompleted != null) onCompleted(data, error);
                    }));
                }
                else
                {
                    // If window handle is not created yet, wait a bit or use context sync
                    UpdateState(data, error, manual);
                    if (onCompleted != null) onCompleted(data, error);
                }
            }
        }

        private void UpdateState(TrafficData data, string error, bool manual)
        {
            if (data != null)
            {
                // Hover text (max 63 chars in WinForms)
                string hoverText = string.Format("已用: {0:F2}G / 共: {1:F2}G", data.UsedGB, data.TotalGB);
                if (hoverText.Length > 63) hoverText = hoverText.Substring(0, 63);
                trayIcon.Text = hoverText;

                UpdateTrayIcon(data);

                if (manual)
                {
                    trayIcon.ShowBalloonTip(3000, "流量数据更新成功", hoverText, ToolTipIcon.Info);
                }
            }
            else
            {
                if (manual)
                {
                    MessageBox.Show(error, "同步失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else
                {
                    // Set hover text to display error
                    string errText = "流量刷新失败，请检查配置或网络";
                    trayIcon.Text = errText;
                    UpdateTrayIcon(null);
                }
            }
        }

        private TrafficData ParseUserInfo(string info)
        {
            try
            {
                TrafficData data = new TrafficData();
                string[] parts = info.Split(';');
                foreach (string part in parts)
                {
                    string[] kv = part.Split('=');
                    if (kv.Length == 2)
                    {
                        string key = kv[0].Trim().ToLower();
                        string valStr = kv[1].Trim();
                        double val;
                        if (double.TryParse(valStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out val))
                        {
                            if (key == "upload") data.Upload = val;
                            else if (key == "download") data.Download = val;
                            else if (key == "total") data.Total = val;
                            else if (key == "expire") data.Expire = (long)val;
                        }
                    }
                }
                return data;
            }
            catch
            {
                return null;
            }
        }

        private void UpdateTrayIcon(TrafficData data)
        {
            Icon newIcon = null;
            IntPtr hIcon = IntPtr.Zero;

            try
            {
                double percentUsed = 0.0;
                if (data != null)
                {
                    percentUsed = data.PercentUsed;
                }

                using (Bitmap bmp = new Bitmap(32, 32))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);

                        // Background circle
                        using (Pen bgPen = new Pen(Color.FromArgb(60, 60, 70), 4))
                        {
                            g.DrawEllipse(bgPen, 4, 4, 24, 24);
                        }

                        Color arcColor = Color.FromArgb(120, 120, 130);
                        double percentRemaining = 0.0;

                        if (data != null)
                        {
                            percentRemaining = 100.0 - percentUsed;
                            if (percentRemaining < 10)
                                arcColor = Color.FromArgb(255, 85, 85); // Red (critical)
                            else if (percentRemaining < 30)
                                arcColor = Color.FromArgb(255, 170, 0); // Orange (warning)
                            else
                                arcColor = Color.FromArgb(0, 173, 181); // Teal (good)
                        }

                        float sweepAngle = (float)(360.0 * (percentUsed / 100.0));
                        if (sweepAngle > 360f) sweepAngle = 360f;
                        if (sweepAngle < 0f) sweepAngle = 0f;

                        if (data == null)
                        {
                            // Draw gray question circle
                            sweepAngle = 360f;
                            using (Pen progressPen = new Pen(arcColor, 4))
                            {
                                g.DrawArc(progressPen, 4, 4, 24, 24, -90, sweepAngle);
                            }
                            using (Font font = new Font("Segoe UI", 12, FontStyle.Bold))
                            using (Brush brush = new SolidBrush(arcColor))
                            {
                                // Draw question mark inside the icon
                                g.DrawString("?", font, brush, 10, 6);
                            }
                        }
                        else
                        {
                            // Draw dynamic remaining arc
                            using (Pen progressPen = new Pen(arcColor, 4))
                            {
                                g.DrawArc(progressPen, 4, 4, 24, 24, -90, sweepAngle);
                            }
                            // Draw core dot
                            using (Brush brush = new SolidBrush(arcColor))
                            {
                                g.FillEllipse(brush, 13, 13, 6, 6);
                            }
                        }
                    }

                    hIcon = bmp.GetHicon();
                    newIcon = Icon.FromHandle(hIcon);
                }

                Icon oldIcon = trayIcon.Icon;
                trayIcon.Icon = newIcon;

                // Destroy native Win32 icon handles to prevent leaks
                if (currentHIcon != IntPtr.Zero)
                {
                    DestroyIcon(currentHIcon);
                }
                if (oldIcon != null)
                {
                    oldIcon.Dispose();
                }

                currentHIcon = hIcon;
            }
            catch
            {
                trayIcon.Icon = SystemIcons.Application;
            }
        }
    }

    // --- Entry Point ---
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Enable Security Protocol configuration for network stack
            ServicePointManager.Expect100Continue = true;

            // Start tray application context
            Application.Run(new TrafficTrayContext());
        }
    }
}
