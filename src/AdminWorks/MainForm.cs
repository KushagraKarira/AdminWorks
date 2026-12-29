using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace AdminWorks
{
    internal sealed class MainForm : AdminWorksForm
    {
        private enum CardFilter { All, Toggles, Actions, Enabled }

        private sealed class CardEntry
        {
            public CardDef Def;
            public Win11CardPanel Panel;
            public Win11ToggleSwitch Toggle;
            public bool IsActive;
        }

        private readonly int _osBuild;
        private readonly List<TabDef> _tabs;
        private readonly List<CardEntry> _allCards = new List<CardEntry>();
        private readonly Dictionary<string, FlowLayoutPanel> _categoryPanels = new Dictionary<string, FlowLayoutPanel>();
        private readonly Dictionary<string, Win11NavItem> _navItems = new Dictionary<string, Win11NavItem>();
        private readonly HashSet<string> _builtTabIds = new HashSet<string>();

        private readonly Panel _header;
        private readonly Panel _brandPanel;
        private readonly Panel _ctrlBox;
        private readonly Panel _centerHeader;
        private readonly Label _logoIcon;
        private readonly Label _titleLbl;
        private readonly Label _badgePro;
        private readonly Label _updateBadge;
        private readonly Label _sysBadge;
        private readonly Panel _searchPill;
        private readonly Panel _searchInputHost;
        private readonly TextBox _searchBox;
        private readonly Label _searchIconLbl;
        private readonly Label _searchCountLbl;
        private readonly Button _btnMin;
        private readonly Button _btnMax;
        private readonly Button _btnClose;

        private readonly Panel _logContainer;
        private readonly Panel _termHeader;
        private readonly Panel _logPaddingHost;
        private readonly Label _termTitle;
        private readonly Label _termStatus;
        private readonly FlowLayoutPanel _termBtnHost;
        private readonly Win11Button _btnCancelTask;
        private readonly Win11Button _btnToggleDrawer;
        private readonly RichTextBox _logBox;

        private readonly Panel _bodyPanel;
        private readonly Panel _sidebar;
        private readonly Panel _sidebarList;
        private readonly Label _navHeader;
        private readonly Win11Button _btnTheme;
        private readonly Win11Button _btnAbout;
        private readonly Label _navFooter;
        private readonly Panel _contentArea;
        private readonly TableLayoutPanel _telemetryBar;
        private readonly Panel _filterBar;
        private readonly Dictionary<CardFilter, Win11Button> _filterBtns = new Dictionary<CardFilter, Win11Button>();
        private readonly Panel _viewContainer;

        private readonly Win11StatCard _statCpu;
        private readonly Win11StatCard _statRam;
        private readonly Win11StatCard _statDisk;
        private readonly Win11StatCard _statUp;

        private readonly ToolTip _upTip = new ToolTip();
        private readonly ToolTip _cardTip = new ToolTip { InitialDelay = 450, AutoPopDelay = 12000, ReshowDelay = 150 };

        private readonly Timer _telemetryTimer;
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _hasCpuBaseline;

        private readonly string _osCaption;
        private readonly string _sysDriveRoot;
        private string _localIp = string.Empty;

        private string _currentTabId = "Presets";
        private CardFilter _currentFilter = CardFilter.All;
        private bool _isExecuting;
        private string _currentRunningTask = "Ready";
        private CancellationTokenSource _activeCts;
        private Process _activeProcess;
        private readonly object _procLock = new object();

        private ReleaseAssetInfo _availableRelease;
        private readonly ActionContext _actionContext;
        private int _logLineCount;
        private const int MaxLogLines = 3000;

        public MainForm(int osBuild)
        {
            _osBuild = osBuild;
            _tabs = ActionCatalog.BuildTabs();
            _actionContext = new ActionContext(
                osBuild,
                WriteLog,
                ConfirmUserAction,
                ExportProfile,
                ImportProfile,
                RestoreRegistryBackup,
                OpenStartupManager,
                RunPreset,
                CheckForUpdatesInteractive,
                () => _activeCts != null ? _activeCts.Token : CancellationToken.None,
                RegisterActiveProcess);

            _sysDriveRoot = SystemHelpers.GetSystemDriveRoot();
            string productName = SystemHelpers.GetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName")?.ToString();
            _osCaption = string.IsNullOrEmpty(productName) || productName.IndexOf("Windows 10", StringComparison.OrdinalIgnoreCase) >= 0
                ? $"Windows 11 (Build {_osBuild})"
                : productName;

            var area = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Max(1040, Math.Min(1920, (int)(area.Width * 0.82)));
            int initH = Math.Max(680, Math.Min(1200, (int)(area.Height * 0.84)));

            AutoScaleMode = AutoScaleMode.None;
            Text = "AdminWorks Pro";
            Size = new Size(initW, initH);
            MinimumSize = new Size(920, 620);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            BackColor = Theme.Bg;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            EnableDoubleBuffering(this);

            SuspendLayout();
            ApplyDwmAttributes();
            SampleCpuBaseline();

            // ---- Native Windows 11 Title Bar / Header (48px) ----
            _header = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Theme.Header };
            HeaderControl = _header;

            _ctrlBox = new Panel { Dock = DockStyle.Right, Width = 138, BackColor = Theme.Header };
            _btnMin = CreateCaptionBtn(_ctrlBox, Icons.Minimize, 0, () => Theme.SidebarActive, (_, __) => WindowState = FormWindowState.Minimized);
            _btnMax = CreateCaptionBtn(_ctrlBox, Icons.Maximize, 46, () => Theme.SidebarActive, (_, __) =>
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized);
            _btnClose = CreateCaptionBtn(_ctrlBox, Icons.Close, 92, () => Theme.Danger, (_, __) => Close());
            ClientSizeChanged += (_, __) => _btnMax.Text = WindowState == FormWindowState.Maximized ? Icons.Restore : Icons.Maximize;

            _brandPanel = new Panel { Dock = DockStyle.Left, Width = 248, BackColor = Theme.Header };
            _logoIcon = new Label
            {
                Text = Icons.Bolt,
                Location = new Point(16, 12),
                Size = new Size(22, 24),
                ForeColor = Theme.Accent,
                Font = Theme.IconLogoFont,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Theme.Header,
                UseMnemonic = false
            };
            _titleLbl = new Label
            {
                Text = "AdminWorks",
                Location = new Point(44, 13),
                AutoSize = true,
                ForeColor = Theme.TextMain,
                Font = Theme.BrandFont,
                BackColor = Theme.Header,
                UseMnemonic = false
            };
            _badgePro = new Label
            {
                Text = $"v{Program.AppVersion}",
                Size = new Size(36, 18),
                BackColor = Theme.AccentSoft,
                ForeColor = Theme.Accent,
                Font = Theme.BadgeFont,
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };
            _updateBadge = new Label
            {
                Text = "Update",
                Size = new Size(64, 18),
                BackColor = Theme.SuccessSoft,
                ForeColor = Theme.Success,
                Font = Theme.BadgeFont,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                Visible = false,
                UseMnemonic = false
            };
            _updateBadge.MouseEnter += (_, __) => { _updateBadge.BackColor = Theme.Success; _updateBadge.ForeColor = Color.Black; };
            _updateBadge.MouseLeave += (_, __) => { _updateBadge.BackColor = Theme.SuccessSoft; _updateBadge.ForeColor = Theme.Success; };
            _updateBadge.Click += (_, __) => TriggerInAppUpdate();
            _brandPanel.Controls.AddRange(new Control[] { _logoIcon, _titleLbl, _badgePro, _updateBadge });
            _brandPanel.Layout += (_, __) =>
            {
                int badgeX = _titleLbl.Right + 8;
                int badgeY = _titleLbl.Top + ((_titleLbl.Height - _badgePro.Height) / 2);
                _badgePro.Location = new Point(badgeX, badgeY);
                _updateBadge.Location = new Point(badgeX, badgeY);
            };

            _centerHeader = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Header, Padding = new Padding(12, 8, 12, 8) };
            _searchPill = new Panel { Dock = DockStyle.Left, Width = 310, BackColor = Theme.Header };
            _searchIconLbl = new Label
            {
                Text = Icons.Search,
                Dock = DockStyle.Right,
                Width = 30,
                ForeColor = Theme.TextSubtle,
                Font = Theme.IconSearchFont,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Theme.TextBoxBg,
                UseMnemonic = false
            };
            _searchCountLbl = new Label
            {
                Text = "",
                Dock = DockStyle.Right,
                Width = 58,
                ForeColor = Theme.Accent,
                Font = Theme.BadgeFont,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = Theme.TextBoxBg,
                Visible = false,
                UseMnemonic = false
            };
            _searchInputHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 2, 0), BackColor = Theme.TextBoxBg };
            _searchBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.TextBoxBg,
                ForeColor = Theme.TextSubtle,
                Font = Theme.SearchFont,
                Width = 200,
                Text = Theme.SearchPlaceholder
            };
            _searchInputHost.Controls.Add(_searchBox);
            _searchInputHost.Layout += (_, __) =>
            {
                _searchBox.Left = _searchInputHost.Padding.Left;
                _searchBox.Width = Math.Max(40, _searchInputHost.ClientSize.Width - _searchInputHost.Padding.Horizontal);
                _searchBox.Top = Math.Max(0, (_searchInputHost.ClientSize.Height - _searchBox.PreferredHeight) / 2);
            };
            _searchPill.Paint += (_, e) =>
            {
                bool active = _searchBox.Focused || IsSearchActive();
                Color bg = active ? Theme.TextBoxFocusBg : Theme.TextBoxBg;
                Color border = active ? Theme.ControlBorder : Theme.CardBorder;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(Theme.Header);
                var rect = new RectangleF(0.5f, 0.5f, _searchPill.Width - 2f, _searchPill.Height - 2f);
                using (var path = DrawHelpers.CreateRoundedPath(rect, 4f))
                {
                    using (var b = new SolidBrush(bg)) e.Graphics.FillPath(b, path);
                    using (var p = new Pen(border, 1f)) e.Graphics.DrawPath(p, path);
                }
                if (active)
                {
                    using (var ap = new Pen(Theme.Accent, 2f))
                        e.Graphics.DrawLine(ap, 3, _searchPill.Height - 2, _searchPill.Width - 4, _searchPill.Height - 2);
                }
            };
            _searchBox.GotFocus += (_, __) =>
            {
                SyncSearchColors(true);
                if (_searchBox.Text == Theme.SearchPlaceholder)
                {
                    _searchBox.Text = "";
                    _searchBox.ForeColor = Theme.TextMain;
                }
                _searchPill.Invalidate();
            };
            _searchBox.LostFocus += (_, __) =>
            {
                bool active = IsSearchActive();
                SyncSearchColors(active);
                if (string.IsNullOrWhiteSpace(_searchBox.Text))
                {
                    _searchBox.Text = Theme.SearchPlaceholder;
                    _searchBox.ForeColor = Theme.TextSubtle;
                }
                _searchPill.Invalidate();
            };
            _searchBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape) { ResetSearch(); e.SuppressKeyPress = true; }
            };
            _searchBox.TextChanged += (_, __) => ApplySearchFilter();
            _searchPill.Controls.Add(_searchInputHost);
            _searchPill.Controls.Add(_searchCountLbl);
            _searchPill.Controls.Add(_searchIconLbl);

            _sysBadge = new Label
            {
                Text = $"{Environment.MachineName}  {Icons.Bullet}  {_osCaption}",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(12, 0, 12, 0),
                ForeColor = Theme.TextSubtle,
                Font = Theme.SubFont,
                AutoEllipsis = true,
                BackColor = Theme.Header,
                UseMnemonic = false
            };

            _centerHeader.Controls.Add(_sysBadge);
            _centerHeader.Controls.Add(_searchPill);
            _header.Controls.Add(_centerHeader);
            _header.Controls.Add(_brandPanel);
            _header.Controls.Add(_ctrlBox);

            MaximizeButton = _btnMax;
            MinimizeButton = _btnMin;
            CloseButton = _btnClose;
            ClientHitControls = new Control[] { _updateBadge, _searchPill, _searchBox, _searchIconLbl, _searchCountLbl };
            DragPassThroughControls = new Control[] { _brandPanel, _logoIcon, _titleLbl, _badgePro, _centerHeader, _sysBadge };

            Controls.Add(_header);

            // ---- Bottom Console Drawer (38px collapsed, 190px expanded) ----
            _logContainer = new Panel { Dock = DockStyle.Bottom, Height = 38, BackColor = Theme.TerminalBg };
            _termHeader = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Theme.TerminalBg, Padding = new Padding(16, 0, 16, 0) };
            _termHeader.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.Divider, 1))
                    e.Graphics.DrawLine(pen, 0, 0, _termHeader.Width, 0);
            };
            _termTitle = new Label
            {
                Text = $"{Icons.Dot}  Output Console",
                Dock = DockStyle.Left,
                Width = 122,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Theme.Success,
                Font = Theme.ConsoleHeaderFont,
                UseMnemonic = false
            };
            _termStatus = new Label
            {
                Text = "Ready",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                ForeColor = Theme.TextSubtle,
                Font = Theme.SubFont,
                AutoEllipsis = true,
                UseMnemonic = false
            };

            _termBtnHost = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 390,
                Height = 38,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 0),
                BackColor = Theme.TerminalBg
            };
            _btnToggleDrawer = CreateTermBtn(_termBtnHost, "Expand", 74, (_, __) => ToggleConsole());
            CreateTermBtn(_termBtnHost, "Export", 64, (_, __) =>
            {
                string path = Path.Combine(SystemHelpers.GetDesktopPath(), $"AdminWorks_Log_{DateTime.Now:yyyy-MM-dd_HHmmss}.txt");
                File.WriteAllText(path, _logBox.Text, Encoding.UTF8);
                WriteLog($"Log exported to: {path}", LogLevel.Success);
            });
            CreateTermBtn(_termBtnHost, "Copy", 56, (_, __) =>
            {
                if (!string.IsNullOrWhiteSpace(_logBox.Text))
                {
                    Clipboard.SetText(_logBox.Text);
                    WriteLog("Console copied.", LogLevel.Success);
                }
            });
            CreateTermBtn(_termBtnHost, "Clear", 56, (_, __) =>
            {
                _logBox.Clear();
                _logLineCount = 0;
                WriteLog("Console cleared.", LogLevel.Info);
            });
            _btnCancelTask = new Win11Button
            {
                Text = "Cancel",
                Size = new Size(68, 26),
                Margin = new Padding(4, 0, 0, 0),
                CornerRadius = 4,
                NormalBackColor = Theme.Danger,
                UseCustomForeColor = true,
                ForeColor = Color.White,
                SurfaceBackColor = Theme.TerminalBg,
                Visible = false
            };
            _btnCancelTask.Click += (_, __) => CancelActiveTask();
            _termBtnHost.Controls.Add(_btnCancelTask);

            _termHeader.Controls.Add(_termStatus);
            _termHeader.Controls.Add(_termTitle);
            _termHeader.Controls.Add(_termBtnHost);

            _logBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.ConsoleBg,
                ForeColor = Theme.TextMain,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                Font = Theme.CreateMonoFont(9f)
            };
            _logPaddingHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 6, 14, 10), BackColor = Theme.ConsoleBg };
            _logPaddingHost.Controls.Add(_logBox);

            _logContainer.Controls.Add(_logPaddingHost);
            _logContainer.Controls.Add(_termHeader);
            Controls.Add(_logContainer);

            // ---- Main Body ----
            _bodyPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(_bodyPanel);
            _header.SendToBack();
            _logContainer.SendToBack();
            _bodyPanel.BringToFront();

            // Left NavigationView pane
            _sidebar = new Panel { Dock = DockStyle.Left, Width = 248, BackColor = Theme.Sidebar };
            _navHeader = new Label
            {
                Text = "CATEGORIES",
                Dock = DockStyle.Top,
                Height = 28,
                Padding = new Padding(20, 10, 0, 0),
                ForeColor = Theme.TextSubtle,
                Font = Theme.NavSectionFont,
                BackColor = Theme.Sidebar,
                UseMnemonic = false
            };
            var navBottom = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Theme.Sidebar, Padding = new Padding(12, 4, 12, 6) };
            var navBtnRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 28,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Sidebar,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            navBtnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
            navBtnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));
            _btnTheme = new Win11Button
            {
                Text = GetThemeButtonText(),
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 3, 0),
                CornerRadius = 4,
                SurfaceBackColor = Theme.Sidebar
            };
            _btnTheme.Click += (_, __) => CycleThemeMode();
            _btnAbout = new Win11Button
            {
                Text = $"{Icons.Info}  About",
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 0, 0, 0),
                CornerRadius = 4,
                SurfaceBackColor = Theme.Sidebar
            };
            _btnAbout.Click += (_, __) => OpenAboutDialog();
            navBtnRow.Controls.Add(_btnTheme, 0, 0);
            navBtnRow.Controls.Add(_btnAbout, 1, 0);
            _navFooter = new Label
            {
                Text = $"Ctrl+F Search  {Icons.Bullet}  Ctrl+J Console",
                Dock = DockStyle.Bottom,
                Height = 24,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.TextSubtle,
                Font = Theme.SubFont,
                BackColor = Theme.Sidebar,
                UseMnemonic = false
            };
            navBottom.Controls.Add(navBtnRow);
            navBottom.Controls.Add(_navFooter);

            _sidebarList = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Sidebar,
                Padding = new Padding(12, 4, 12, 8)
            };
            _sidebarList.HandleCreated += (_, __) => ApplyScrollbarTheme(_sidebarList);
            _sidebar.Controls.Add(_sidebarList);
            _sidebar.Controls.Add(_navHeader);
            _sidebar.Controls.Add(navBottom);
            _bodyPanel.Controls.Add(_sidebar);

            // Right Content Area
            _contentArea = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            _bodyPanel.Controls.Add(_contentArea);
            _sidebar.SendToBack();
            _contentArea.BringToFront();

            _telemetryBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 82,
                BackColor = Theme.Bg,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(20, 10, 20, 4)
            };
            for (int i = 0; i < 4; i++)
                _telemetryBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            _statCpu = AddStatCard(_telemetryBar, Icons.Cpu, "CPU load", true);
            _statRam = AddStatCard(_telemetryBar, Icons.Ram, "Memory used", true);
            _statDisk = AddStatCard(_telemetryBar, Icons.Disk, $"System drive ({_sysDriveRoot.TrimEnd('\\')})", true);
            _statUp = AddStatCard(_telemetryBar, Icons.Uptime, "System uptime", false);

            // Filter Pills strip (All | Toggles | Actions | Enabled)
            _filterBar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Theme.Bg, Padding = new Padding(26, 4, 26, 2) };
            var filterFlow = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Theme.Bg };
            foreach (var (filter, label) in new[]
            {
                (CardFilter.All, "All"),
                (CardFilter.Toggles, "Toggles"),
                (CardFilter.Actions, "Actions"),
                (CardFilter.Enabled, "Enabled")
            })
            {
                var f = filter;
                var pill = new Win11Button
                {
                    Text = label,
                    Size = new Size(72, 26),
                    Margin = new Padding(0, 0, 6, 0),
                    CornerRadius = 13,
                    SurfaceBackColor = Theme.Bg,
                    IsAccent = f == _currentFilter
                };
                pill.Click += (_, __) => SetCardFilter(f);
                filterFlow.Controls.Add(pill);
                _filterBtns[f] = pill;
            }
            _filterBar.Controls.Add(filterFlow);

            _viewContainer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            EnableDoubleBuffering(_viewContainer);
            _viewContainer.SizeChanged += (_, __) => UpdateResponsiveLayout();

            _contentArea.Controls.Add(_viewContainer);
            _contentArea.Controls.Add(_filterBar);
            _contentArea.Controls.Add(_telemetryBar);
            _viewContainer.BringToFront();

            BuildSidebar();
            EnsureTabBuilt("Presets");

            ResumeLayout(false);
            SelectTab("Presets");

            KeyDown += OnFormKeyDown;

            _telemetryTimer = new Timer { Interval = 2000, Enabled = false };
            _telemetryTimer.Tick += (_, __) => UpdateTelemetry();

            FormClosing += OnMainFormClosing;
            Shown += (_, __) =>
            {
                WriteLog($"AdminWorks Pro v{Program.AppVersion} ready (automatic registry backup enabled).", LogLevel.Success);
                UpdateTelemetry();
                _telemetryTimer.Start();

                Task.Run(PopulateLocalIpAsync);
                Task.Run(CheckForUpdatesSilentAsync);
                QueueRemainingTabsWarmup();
            };
        }

        private string GetThemeButtonText()
        {
            return $"{Icons.ThemeIcon}  Theme: {Theme.ActiveMode}";
        }

        private void CycleThemeMode()
        {
            ThemeMode next = Theme.ActiveMode == ThemeMode.System ? ThemeMode.Dark :
                             Theme.ActiveMode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.System;
            AppSettings.SaveThemeMode(next);
            Theme.Apply(next);
            ApplyThemeToUi();
            WriteLog($"Theme switched to {next} ({(Theme.IsDark ? "Dark" : "Light")}).", LogLevel.Info);
        }

        private void ApplyThemeToUi()
        {
            ApplyDwmAttributes();
            BackColor = Theme.Bg;
            CloseHoverColor = Theme.Danger;
            ButtonHoverColor = Theme.SidebarActive;
            TextMutedColor = Theme.TextMuted;

            _header.BackColor = Theme.Header;
            _brandPanel.BackColor = Theme.Header;
            _ctrlBox.BackColor = Theme.Header;
            _centerHeader.BackColor = Theme.Header;
            _logoIcon.BackColor = Theme.Header;
            _logoIcon.ForeColor = Theme.Accent;
            _titleLbl.BackColor = Theme.Header;
            _titleLbl.ForeColor = Theme.TextMain;
            _badgePro.BackColor = Theme.AccentSoft;
            _badgePro.ForeColor = Theme.Accent;
            _updateBadge.BackColor = Theme.SuccessSoft;
            _updateBadge.ForeColor = Theme.Success;
            _sysBadge.BackColor = Theme.Header;
            _sysBadge.ForeColor = Theme.TextSubtle;
            _searchPill.BackColor = Theme.Header;
            SyncSearchColors(_searchBox.Focused || IsSearchActive());
            _searchBox.ForeColor = IsSearchActive() ? Theme.TextMain : Theme.TextSubtle;
            _searchIconLbl.ForeColor = Theme.TextSubtle;
            _searchCountLbl.ForeColor = Theme.Accent;
            _btnMin.BackColor = Theme.Header; _btnMin.ForeColor = Theme.TextMuted;
            _btnMax.BackColor = Theme.Header; _btnMax.ForeColor = Theme.TextMuted;
            _btnClose.BackColor = Theme.Header; _btnClose.ForeColor = Theme.TextMuted;

            _logContainer.BackColor = Theme.TerminalBg;
            _termHeader.BackColor = Theme.TerminalBg;
            _termTitle.ForeColor = Theme.Success;
            _termStatus.ForeColor = _isExecuting ? Theme.Warning : Theme.TextSubtle;
            _termBtnHost.BackColor = Theme.TerminalBg;
            foreach (Control c in _termBtnHost.Controls)
                if (c is Win11Button wb) { wb.SurfaceBackColor = Theme.TerminalBg; wb.Invalidate(); }
            _logPaddingHost.BackColor = Theme.ConsoleBg;
            _logBox.BackColor = Theme.ConsoleBg;
            _logBox.ForeColor = Theme.TextMain;

            _bodyPanel.BackColor = Theme.Bg;
            _sidebar.BackColor = Theme.Sidebar;
            _sidebarList.BackColor = Theme.Sidebar;
            _navHeader.BackColor = Theme.Sidebar;
            _navHeader.ForeColor = Theme.TextSubtle;
            _navFooter.BackColor = Theme.Sidebar;
            _navFooter.ForeColor = Theme.TextSubtle;
            _btnTheme.Parent.BackColor = Theme.Sidebar;
            _btnTheme.Parent.Parent.BackColor = Theme.Sidebar;
            _btnTheme.SurfaceBackColor = Theme.Sidebar;
            _btnTheme.Text = GetThemeButtonText();
            _btnTheme.Invalidate();
            _btnAbout.SurfaceBackColor = Theme.Sidebar;
            _btnAbout.Invalidate();
            ApplyScrollbarTheme(_sidebarList);

            foreach (var nav in _navItems.Values)
            {
                nav.BackColor = Theme.Sidebar;
                nav.Invalidate();
            }

            _contentArea.BackColor = Theme.Bg;
            _telemetryBar.BackColor = Theme.Bg;
            _filterBar.BackColor = Theme.Bg;
            foreach (Control c in _filterBar.Controls) c.BackColor = Theme.Bg;
            foreach (var kv in _filterBtns)
            {
                kv.Value.SurfaceBackColor = Theme.Bg;
                kv.Value.IsAccent = kv.Key == _currentFilter;
                kv.Value.Invalidate();
            }
            _viewContainer.BackColor = Theme.Bg;

            foreach (var flow in _categoryPanels.Values)
            {
                flow.BackColor = Theme.Bg;
                ApplyScrollbarTheme(flow);
                foreach (Control ctrl in flow.Controls)
                {
                    if (Equals(ctrl.Tag, "Banner"))
                    {
                        ctrl.BackColor = Theme.Bg;
                        if (ctrl.Controls.Count >= 3)
                        {
                            ctrl.Controls[0].ForeColor = Theme.Accent;
                            ctrl.Controls[1].ForeColor = Theme.TextMain;
                            ctrl.Controls[2].ForeColor = Theme.TextSubtle;
                        }
                    }
                    else if (ctrl is Win11CardPanel cp)
                    {
                        cp.BackColor = Theme.Bg;
                        if (cp.BoundToggle != null)
                        {
                            cp.BoundToggle.SurfaceBackColor = cp.IsHovered ? Theme.CardHover : Theme.Card;
                            cp.BoundToggle.BackColor = cp.BoundToggle.SurfaceBackColor;
                            cp.BoundToggle.Invalidate();
                        }
                        if (cp.BoundButton != null)
                        {
                            cp.BoundButton.SurfaceBackColor = cp.IsHovered ? Theme.CardHover : Theme.Card;
                            cp.BoundButton.Invalidate();
                        }
                    }
                }
            }

            Invalidate(true);
        }

        private void SyncSearchColors(bool active)
        {
            Color bg = active ? Theme.TextBoxFocusBg : Theme.TextBoxBg;
            _searchInputHost.BackColor = bg;
            _searchBox.BackColor = bg;
            _searchIconLbl.BackColor = bg;
            _searchCountLbl.BackColor = bg;
        }

        private static void ApplyScrollbarTheme(Control ctrl)
        {
            if (ctrl == null || !ctrl.IsHandleCreated) return;
            try
            {
                NativeMethods.SetWindowTheme(ctrl.Handle, Theme.IsDark ? "DarkMode_Explorer" : "Explorer", null);
                NativeMethods.ShowScrollBar(ctrl.Handle, 0, false);
            }
            catch { }
        }

        private void ApplyDwmAttributes()
        {
            try
            {
                int darkMode = Theme.IsDark ? 1 : 0;
                NativeMethods.DwmSetWindowAttribute(Handle, 20, ref darkMode, 4);
                int rounded = 2;
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
                int borderColor = Theme.IsDark ? 0x003D3D3D : 0x00DCDCDC;
                NativeMethods.DwmSetWindowAttribute(Handle, 34, ref borderColor, 4);
                if (_osBuild >= 22621)
                {
                    int mica = 2;
                    NativeMethods.DwmSetWindowAttribute(Handle, 38, ref mica, 4);
                }
            }
            catch { }
        }

        private static Button CreateCaptionBtn(Panel parent, string glyph, int x, Func<Color> hoverColor, EventHandler onClick)
        {
            var btn = new Button
            {
                Text = glyph,
                Size = new Size(46, 32),
                Location = new Point(x, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Header,
                ForeColor = Theme.TextMuted,
                Font = Theme.IconCaptionFont,
                TabStop = false,
                UseMnemonic = false
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += onClick;
            btn.MouseEnter += (_, __) => { btn.BackColor = hoverColor(); btn.ForeColor = Color.White; };
            btn.MouseLeave += (_, __) => { btn.BackColor = Theme.Header; btn.ForeColor = Theme.TextMuted; };
            parent.Controls.Add(btn);
            return btn;
        }

        private static Win11Button CreateTermBtn(FlowLayoutPanel parent, string text, int width, EventHandler onClick)
        {
            var btn = new Win11Button
            {
                Text = text,
                Size = new Size(width, 26),
                Margin = new Padding(4, 0, 0, 0),
                CornerRadius = 4,
                SurfaceBackColor = Theme.TerminalBg
            };
            btn.Click += onClick;
            parent.Controls.Add(btn);
            return btn;
        }

        private static Win11StatCard AddStatCard(TableLayoutPanel parent, string iconGlyph, string title, bool showProgress)
        {
            var card = new Win11StatCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 2, 6, 2),
                IconGlyph = iconGlyph,
                TitleText = title,
                ShowProgress = showProgress
            };
            parent.Controls.Add(card);
            return card;
        }

        private void BuildSidebar()
        {
            int btnY = 4;
            foreach (var tab in _tabs)
            {
                string tabId = tab.Id;
                var item = new Win11NavItem
                {
                    TabId = tabId,
                    IconGlyph = tab.Icon,
                    LabelText = tab.Name,
                    BadgeText = tab.Cards.Count.ToString(),
                    Location = new Point(12, btnY),
                    Width = 224,
                    Height = 36
                };
                item.Click += (_, __) => SelectTab(tabId);
                _sidebarList.Controls.Add(item);
                _navItems[tabId] = item;
                btnY += 40;
            }
        }

        private void QueueRemainingTabsWarmup()
        {
            var pending = _tabs.Select(t => t.Id).Where(id => !_builtTabIds.Contains(id)).ToList();
            if (pending.Count == 0) return;

            var warmupTimer = new Timer { Interval = 45 };
            int idx = 0;
            warmupTimer.Tick += (_, __) =>
            {
                if (IsDisposed || idx >= pending.Count)
                {
                    warmupTimer.Stop();
                    warmupTimer.Dispose();
                    return;
                }
                string id = pending[idx++];
                if (!_builtTabIds.Contains(id))
                    EnsureTabBuilt(id);
            };
            warmupTimer.Start();
        }

        private void EnsureAllTabsBuilt()
        {
            foreach (var tab in _tabs)
                EnsureTabBuilt(tab.Id);
        }

        private void EnsureTabBuilt(string tabId)
        {
            if (_builtTabIds.Contains(tabId)) return;
            var tab = _tabs.FirstOrDefault(t => t.Id == tabId);
            if (tab == null) return;

            _builtTabIds.Add(tabId);

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Bg,
                Padding = new Padding(20, 4, 20, 18),
                Visible = false,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight
            };
            EnableDoubleBuffering(flow);
            flow.HorizontalScroll.Enabled = false;
            flow.HorizontalScroll.Visible = false;
            flow.HorizontalScroll.Maximum = 0;
            flow.HandleCreated += (_, __) => ApplyScrollbarTheme(flow);
            flow.MouseEnter += (_, __) => { if (flow.CanFocus) flow.Focus(); };

            var banner = new Panel
            {
                Height = 52,
                Width = 800,
                BackColor = Theme.Bg,
                Margin = new Padding(6, 4, 6, 8),
                Tag = "Banner"
            };
            var bannerIcon = new Label
            {
                Text = tab.Icon,
                Location = new Point(2, 6),
                Size = new Size(28, 28),
                ForeColor = Theme.Accent,
                Font = Theme.IconBannerFont,
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };
            var bannerTitle = new Label
            {
                Text = tab.Name,
                Location = new Point(36, 4),
                AutoSize = true,
                ForeColor = Theme.TextMain,
                Font = Theme.BannerTitleFont,
                UseMnemonic = false
            };
            var bannerDesc = new Label
            {
                Text = tab.Desc,
                Location = new Point(38, 30),
                Size = new Size(740, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Theme.TextSubtle,
                Font = Theme.BannerDescFont,
                AutoEllipsis = true,
                UseMnemonic = false
            };
            banner.Controls.AddRange(new Control[] { bannerIcon, bannerTitle, bannerDesc });
            flow.Controls.Add(banner);
            flow.SetFlowBreak(banner, true);

            flow.SuspendLayout();
            var newToggles = new List<CardEntry>();
            foreach (var cardDef in tab.Cards)
            {
                var entry = AddCardToFlow(flow, cardDef);
                if (entry.Def.IsToggle && entry.Def.CheckState != null)
                    newToggles.Add(entry);
            }
            flow.ResumeLayout(false);

            _viewContainer.Controls.Add(flow);
            _categoryPanels[tab.Id] = flow;

            if (newToggles.Count > 0)
                Task.Run(() => RefreshToggleBatch(newToggles));
        }

        private CardEntry AddCardToFlow(FlowLayoutPanel flow, CardDef def)
        {
            var card = new Win11CardPanel
            {
                Size = new Size(320, 168),
                Margin = new Padding(6),
                BorderRadius = 8,
                IconGlyph = def.Icon,
                TitleText = def.Title,
                CategoryText = def.IsToggle ? $"{def.Category}  {Icons.Bullet}  Toggle" : def.Category,
                DescriptionText = def.Description
            };

            if (!string.IsNullOrWhiteSpace(def.Details))
                _cardTip.SetToolTip(card, $"What this changes:\n{def.Details}");

            var entry = new CardEntry { Def = def, Panel = card };

            if (def.IsToggle)
            {
                var toggle = new Win11ToggleSwitch
                {
                    Location = new Point(card.Width - 16 - 78, card.Height - 36),
                    Size = new Size(78, 24),
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right
                };
                toggle.CheckedChanged += (_, __) =>
                {
                    bool prev = entry.IsActive;
                    bool target = toggle.Checked;
                    bool started = RunTaskAsync(def.Title, target ? def.Enable : def.Disable, toggle, ok =>
                    {
                        if (ok) entry.IsActive = target;
                        else toggle.SetCheckedSilently(prev);
                    });
                    if (!started) toggle.SetCheckedSilently(prev);
                };
                card.BoundToggle = toggle;
                entry.Toggle = toggle;
                card.Controls.Add(toggle);
            }
            else
            {
                var btn = new Win11Button
                {
                    Text = "Apply",
                    Size = new Size(88, 28),
                    Location = new Point(card.Width - 16 - 88, card.Height - 38),
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                    CornerRadius = 4,
                    SurfaceBackColor = Theme.Card
                };
                btn.Click += (_, __) =>
                {
                    if (def.RunOnUiThread)
                    {
                        def.ExecuteOnUi?.Invoke(_actionContext, btn);
                    }
                    else
                    {
                        RunTaskAsync(def.Title, def.Execute, btn, ok =>
                        {
                            SetButtonState(btn, ok ? "Done" : "Error",
                                ok ? Theme.Success : Theme.Danger,
                                ok ? Color.Black : Color.White);
                        });
                    }
                };
                card.BoundButton = btn;
                card.Controls.Add(btn);
            }

            flow.Controls.Add(card);
            _allCards.Add(entry);
            return entry;
        }

        private void RegisterActiveProcess(Process proc)
        {
            lock (_procLock) { _activeProcess = proc; }
        }

        private void CancelActiveTask()
        {
            if (!_isExecuting) return;
            WriteLog($"Cancellation requested for '{_currentRunningTask}'...", LogLevel.Warning);
            try { _activeCts?.Cancel(); } catch { }
            lock (_procLock)
            {
                try
                {
                    if (_activeProcess != null && !_activeProcess.HasExited)
                        _activeProcess.Kill();
                }
                catch { }
            }
        }

        private bool RunTaskAsync(string title, Action<ActionContext> action, Control triggerCtrl, Action<bool> onComplete, bool skipBackup = false)
        {
            if (_isExecuting)
            {
                MessageBox.Show(
                    this,
                    $"Another task is currently running ({_currentRunningTask}).\nPlease wait for it to complete or click Cancel.",
                    "Operation in Progress",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return false;
            }

            _isExecuting = true;
            _currentRunningTask = title;
            _activeCts = new CancellationTokenSource();
            var token = _activeCts.Token;

            _termStatus.Text = $"Running: {title}...";
            _termStatus.ForeColor = Theme.Warning;
            _btnCancelTask.Visible = true;
            if (triggerCtrl != null && !triggerCtrl.IsDisposed)
            {
                triggerCtrl.Enabled = false;
                if (triggerCtrl is Win11Button b)
                    SetButtonState(b, "Running...", Theme.WarningSolid, Color.Black, enabled: false);
            }
            ExpandConsole();

            Task.Run(() =>
            {
                bool ok = true;
                bool canceled = false;
                string backupPath = null;
                try
                {
                    if (!skipBackup) BackupManager.BeginSession(title);
                    action?.Invoke(_actionContext);
                    if (token.IsCancellationRequested)
                    {
                        canceled = true;
                        ok = false;
                    }
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                    ok = false;
                    WriteLog($"Task cancelled: {title}.", LogLevel.Warning);
                }
                catch (Exception ex)
                {
                    ok = false;
                    WriteLog($"Execution Error: {ex.Message}", LogLevel.Error);
                }
                finally
                {
                    if (!skipBackup) backupPath = BackupManager.EndSessionAndSave();
                    lock (_procLock) { _activeProcess = null; }
                }

                if (!string.IsNullOrEmpty(backupPath))
                    WriteLog($"Registry backup saved: {Path.GetFileName(backupPath)}", LogLevel.Info);

                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _activeCts?.Dispose();
                        _activeCts = null;
                        _isExecuting = false;
                        _currentRunningTask = "Ready";
                        _btnCancelTask.Visible = false;
                        _termStatus.Text = canceled ? $"Cancelled: {title}" : ok ? $"Completed: {title}" : $"Failed: {title}";
                        _termStatus.ForeColor = canceled ? Theme.Warning : ok ? Theme.TextSubtle : Theme.DangerText;
                        if (triggerCtrl != null && !triggerCtrl.IsDisposed)
                            triggerCtrl.Enabled = true;
                        onComplete?.Invoke(ok);
                    }));
                }
                catch { }
            });

            return true;
        }

        private void RunPreset(string presetName, string[] stepTitles, Win11Button triggerBtn)
        {
            if (_isExecuting)
            {
                MessageBox.Show(this, $"Another task is currently running ({_currentRunningTask}).", "Operation in Progress",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string preview = string.Join("\n", stepTitles.Select((s, i) => $"  {i + 1}. {s}"));
            if (!ConfirmUserAction($"Apply '{presetName}' preset?\n\nSteps to run sequentially:\n{preview}\n\nRegistry changes are automatically backed up.", $"Confirm {presetName}"))
                return;

            EnsureAllTabsBuilt();
            var queue = new Queue<CardEntry>();
            foreach (string title in stepTitles)
            {
                var match = _allCards.FirstOrDefault(c => string.Equals(c.Def.Title, title, StringComparison.OrdinalIgnoreCase));
                if (match != null) queue.Enqueue(match);
            }

            if (queue.Count == 0)
            {
                WriteLog($"No matching actions found for preset '{presetName}'.", LogLevel.Warning);
                return;
            }

            ExpandConsole();
            WriteLog($"Starting preset '{presetName}' ({queue.Count} steps)...", LogLevel.Exec);
            SetButtonState(triggerBtn, "Running...", Theme.WarningSolid, Color.Black, enabled: false);
            RunPresetQueue(presetName, queue, triggerBtn);
        }

        private void RunPresetQueue(string presetName, Queue<CardEntry> queue, Win11Button triggerBtn)
        {
            if (queue.Count == 0)
            {
                WriteLog($"Preset '{presetName}' complete.", LogLevel.Success);
                SetButtonState(triggerBtn, "Done", Theme.Success, Color.Black);
                return;
            }

            var entry = queue.Dequeue();
            if (entry.Def.IsToggle && entry.IsActive)
            {
                WriteLog($"Skipping '{entry.Def.Title}' (already On).", LogLevel.Info);
                RunPresetQueue(presetName, queue, triggerBtn);
                return;
            }

            Action<ActionContext> action = entry.Def.IsToggle ? entry.Def.Enable : entry.Def.Execute;
            bool started = RunTaskAsync($"{presetName}: {entry.Def.Title}", action, entry.Def.IsToggle ? (Control)entry.Toggle : null, ok =>
            {
                if (ok && entry.Def.IsToggle)
                {
                    entry.IsActive = true;
                    entry.Toggle?.SetCheckedSilently(true);
                }
                if (!ok)
                {
                    WriteLog($"Preset '{presetName}' stopped on step '{entry.Def.Title}'.", LogLevel.Warning);
                    SetButtonState(triggerBtn, "Stopped", Theme.WarningSolid, Color.Black);
                    return;
                }
                RunPresetQueue(presetName, queue, triggerBtn);
            });
            if (!started)
                SetButtonState(triggerBtn, "Apply", Color.Empty, Theme.TextMain);
        }

        private void RestoreRegistryBackup(Win11Button btn)
        {
            if (_isExecuting)
            {
                MessageBox.Show(this, $"Another task is currently running ({_currentRunningTask}).", "Operation in Progress",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (!Directory.Exists(BackupManager.BackupsDir) || Directory.GetFiles(BackupManager.BackupsDir, "backup_*.json").Length == 0)
            {
                MessageBox.Show(this, $"No automatic registry backups found yet.\n\nBackups are created automatically under:\n{BackupManager.BackupsDir}",
                    "No Backups Found", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string selected;
            using (var dlg = new OpenFileDialog
            {
                Title = "Select Registry Backup to Restore",
                Filter = "AdminWorks Backup (*.json)|*.json",
                InitialDirectory = BackupManager.BackupsDir,
                CheckFileExists = true
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                selected = dlg.FileName;
            }

            RegBackupSnapshot snapshot;
            try { snapshot = BackupManager.LoadSnapshot(selected); }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not read backup file:\n{ex.Message}", "Invalid Backup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!ConfirmUserAction($"Restore {snapshot.Entries.Count} registry value(s) from task '{snapshot.TaskName}' ({snapshot.CreatedUtc})?", "Confirm Registry Rollback"))
                return;

            RunTaskAsync($"Restore Backup: {snapshot.TaskName}", ctx =>
            {
                int count = BackupManager.RestoreSnapshot(snapshot, ctx.Log);
                ctx.Log($"Registry rollback complete ({count} value(s) restored).", LogLevel.Success);
            }, btn, ok =>
            {
                SetButtonState(btn, ok ? "Restored" : "Error", ok ? Theme.Success : Theme.Danger, ok ? Color.Black : Color.White);
                Task.Run(() => RefreshToggleBatch(_allCards.Where(c => c.Def.IsToggle && c.Def.CheckState != null).ToList()));
            }, skipBackup: true);
        }

        private void OpenStartupManager()
        {
            using (var dlg = new StartupManagerForm())
                dlg.ShowDialog(this);
        }

        private void OpenAboutDialog()
        {
            using (var dlg = new AboutForm(CheckForUpdatesInteractive))
                dlg.ShowDialog(this);
        }

        private void RefreshToggleBatch(List<CardEntry> toggles)
        {
            foreach (var entry in toggles)
            {
                bool state = false;
                try { state = entry.Def.CheckState(); } catch { }
                entry.IsActive = state;
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() => entry.Toggle?.SetCheckedSilently(state)));
                }
                catch { }
            }
        }

        private static void SetButtonState(Win11Button btn, string text, Color backColor, Color foreColor, bool enabled = true)
        {
            if (btn == null || btn.IsDisposed) return;
            btn.Enabled = enabled;
            btn.Text = text;
            btn.NormalBackColor = backColor;
            btn.UseCustomForeColor = !backColor.IsEmpty;
            btn.ForeColor = foreColor;
            btn.Invalidate();
        }

        private void SetCardFilter(CardFilter filter)
        {
            _currentFilter = filter;
            foreach (var kv in _filterBtns)
            {
                kv.Value.IsAccent = kv.Key == filter;
                kv.Value.Invalidate();
            }
            ApplySearchFilter();
        }

        private void UpdateSidebarAppearance(string activeTabId, Dictionary<string, int> matchCounts = null)
        {
            bool searching = matchCounts != null;
            foreach (var kv in _navItems)
            {
                var item = kv.Value;
                bool active = kv.Key == activeTabId;
                int count = searching ? matchCounts[kv.Key] : _tabs.First(t => t.Id == kv.Key).Cards.Count;

                item.IsSelected = active;
                item.BadgeText = count.ToString();
                item.HighlightBadge = searching && count > 0;
                item.Dimmed = searching && count == 0;
                item.Invalidate();
            }
        }

        private void ExportProfile(Win11Button btn)
        {
            try
            {
                EnsureAllTabsBuilt();
                ExpandConsole();
                string path = Path.Combine(SystemHelpers.GetDesktopPath(), $"AdminWorks_Profile_{DateTime.Now:yyyyMMdd_HHmmss}.json");
                var data = new Dictionary<string, bool>();
                foreach (var entry in _allCards.Where(c => c.Def.IsToggle))
                {
                    bool state = false;
                    try { state = entry.Def.CheckState(); } catch { }
                    data[entry.Def.Title] = state;
                }
                string json = SystemHelpers.FormatJsonIndented(new JavaScriptSerializer().Serialize(data));
                File.WriteAllText(path, json, Encoding.UTF8);
                WriteLog($"Tweak profile exported to: {path}", LogLevel.Success);
                SetButtonState(btn, "Done", Theme.Success, Color.Black);
            }
            catch (Exception ex)
            {
                WriteLog($"Profile export failed: {ex.Message}", LogLevel.Error);
                SetButtonState(btn, "Error", Theme.Danger, Color.White);
            }
        }

        private void ImportProfile(Win11Button btn)
        {
            try
            {
                if (_isExecuting)
                {
                    MessageBox.Show(this, $"Another task is currently running ({_currentRunningTask}).", "Operation in Progress",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                string selectedPath;
                using (var dlg = new OpenFileDialog
                {
                    Title = "Select AdminWorks Tweak Profile",
                    Filter = "AdminWorks Profile (*.json)|*.json|All Files (*.*)|*.*",
                    InitialDirectory = SystemHelpers.GetDesktopPath(),
                    CheckFileExists = true
                })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    selectedPath = dlg.FileName;
                }

                EnsureAllTabsBuilt();
                ExpandConsole();
                WriteLog($"Importing profile: {Path.GetFileName(selectedPath)}...", LogLevel.Exec);
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string, bool>>(File.ReadAllText(selectedPath));
                var queue = new Queue<(CardEntry entry, bool desired)>();
                foreach (var kv in data)
                {
                    var match = _allCards.FirstOrDefault(c => c.Def.IsToggle && string.Equals(c.Def.Title, kv.Key, StringComparison.Ordinal));
                    if (match != null && match.IsActive != kv.Value)
                        queue.Enqueue((match, kv.Value));
                }
                if (queue.Count == 0)
                {
                    WriteLog("All toggles already match profile state.", LogLevel.Success);
                    SetButtonState(btn, "Done", Theme.Success, Color.Black);
                    return;
                }
                SetButtonState(btn, "Running...", Theme.WarningSolid, Color.Black, enabled: false);
                RunImportQueue(queue, btn);
            }
            catch (Exception ex)
            {
                WriteLog($"Profile import failed: {ex.Message}", LogLevel.Error);
                SetButtonState(btn, "Error", Theme.Danger, Color.White);
            }
        }

        private void RunImportQueue(Queue<(CardEntry entry, bool desired)> queue, Win11Button btn)
        {
            if (queue.Count == 0)
            {
                WriteLog("Profile import complete.", LogLevel.Success);
                SetButtonState(btn, "Done", Theme.Success, Color.Black);
                return;
            }

            var (entry, desired) = queue.Dequeue();
            WriteLog($"Applying profile: {entry.Def.Title} -> {(desired ? "On" : "Off")}", LogLevel.Info);
            bool started = RunTaskAsync(entry.Def.Title, desired ? entry.Def.Enable : entry.Def.Disable, entry.Toggle, ok =>
            {
                if (ok)
                {
                    entry.IsActive = desired;
                    entry.Toggle?.SetCheckedSilently(desired);
                }
                RunImportQueue(queue, btn);
            });
            if (!started)
                SetButtonState(btn, "Apply", Color.Empty, Theme.TextMain);
        }

        private void SelectTab(string tabId)
        {
            EnsureTabBuilt(tabId);
            _currentTabId = tabId;
            if (!string.Equals(_searchBox.Text, Theme.SearchPlaceholder, StringComparison.Ordinal))
            {
                _searchBox.Text = Theme.SearchPlaceholder;
                _searchBox.ForeColor = Theme.TextSubtle;
                SyncSearchColors(false);
                _searchPill.Invalidate();
            }
            foreach (var kv in _categoryPanels) kv.Value.Visible = kv.Key == tabId;
            ApplyFilterToBuiltCards();
            UpdateSidebarAppearance(tabId);
            UpdateResponsiveLayout();
        }

        private bool IsSearchActive()
        {
            string q = _searchBox.Text.Trim();
            return !string.IsNullOrWhiteSpace(q) &&
                   !string.Equals(q, Theme.SearchPlaceholder, StringComparison.OrdinalIgnoreCase);
        }

        private void ResetSearch()
        {
            _searchBox.Text = Theme.SearchPlaceholder;
            _searchBox.ForeColor = Theme.TextSubtle;
            SyncSearchColors(false);
            _searchPill.Invalidate();
            Focus();
        }

        private bool MatchesFilter(CardEntry entry)
        {
            switch (_currentFilter)
            {
                case CardFilter.Toggles: return entry.Def.IsToggle;
                case CardFilter.Actions: return !entry.Def.IsToggle;
                case CardFilter.Enabled: return entry.Def.IsToggle && entry.IsActive;
                default: return true;
            }
        }

        private void ApplyFilterToBuiltCards()
        {
            foreach (var entry in _allCards)
                entry.Panel.Visible = MatchesFilter(entry);
        }

        private void ApplySearchFilter()
        {
            string query = _searchBox.Text.Trim();
            bool searching = !string.IsNullOrWhiteSpace(query) &&
                             !string.Equals(query, Theme.SearchPlaceholder, StringComparison.OrdinalIgnoreCase);

            if (!searching)
            {
                ApplyFilterToBuiltCards();
                foreach (var kv in _categoryPanels) kv.Value.Visible = kv.Key == _currentTabId;
                _searchCountLbl.Visible = false;
                UpdateSidebarAppearance(_currentTabId);
                UpdateResponsiveLayout();
                return;
            }

            string firstMatchTab = null;
            var counts = new Dictionary<string, int>();
            foreach (var tab in _tabs)
            {
                int matchCount = tab.Cards.Count(c =>
                    (c.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     c.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     c.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) &&
                    (_currentFilter == CardFilter.All ||
                     (_currentFilter == CardFilter.Toggles && c.IsToggle) ||
                     (_currentFilter == CardFilter.Actions && !c.IsToggle) ||
                     (_currentFilter == CardFilter.Enabled && c.IsToggle)));
                counts[tab.Id] = matchCount;
                if (matchCount > 0 && firstMatchTab == null) firstMatchTab = tab.Id;
            }

            string targetTab = _currentTabId;
            if (counts[targetTab] == 0 && firstMatchTab != null)
            {
                targetTab = firstMatchTab;
                _currentTabId = targetTab;
            }

            EnsureTabBuilt(targetTab);
            foreach (var entry in _allCards)
            {
                bool match = MatchesFilter(entry) &&
                    (entry.Def.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     entry.Def.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     entry.Def.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                entry.Panel.Visible = match;
            }

            foreach (var kv in _categoryPanels) kv.Value.Visible = kv.Key == targetTab;
            _searchCountLbl.Text = $"{counts.Values.Sum()} found";
            _searchCountLbl.Visible = true;
            UpdateSidebarAppearance(targetTab, counts);
            UpdateResponsiveLayout();
        }

        private void UpdateResponsiveLayout()
        {
            if (_viewContainer.ClientSize.Width <= 100) return;
            int sbWidth = Math.Max(18, SystemInformation.VerticalScrollBarWidth);
            int availWidth = Math.Max(280, _viewContainer.ClientSize.Width - 40 - sbWidth);
            int cols = Math.Min(16, Math.Max(1, availWidth / 320));
            int targetWidth = (availWidth / cols) - 12;
            if (targetWidth < 276 && cols > 1)
            {
                cols--;
                targetWidth = (availWidth / cols) - 12;
            }
            targetWidth = Math.Max(276, targetWidth);

            if (_categoryPanels.TryGetValue(_currentTabId, out var panel))
            {
                panel.SuspendLayout();
                foreach (Control ctrl in panel.Controls)
                {
                    if (Equals(ctrl.Tag, "Banner")) { ctrl.Width = availWidth; ctrl.Height = 52; }
                    else if (ctrl is Win11CardPanel) ctrl.Width = targetWidth;
                }
                panel.ResumeLayout(true);
            }
        }

        private void ToggleConsole()
        {
            if (_logContainer.Height > 44) { _logContainer.Height = 38; _btnToggleDrawer.Text = "Expand"; }
            else { _logContainer.Height = 190; _btnToggleDrawer.Text = "Collapse"; }
        }

        private void ExpandConsole()
        {
            if (_logContainer.Height <= 44) { _logContainer.Height = 190; _btnToggleDrawer.Text = "Collapse"; }
        }

        private void WriteLog(string msg, LogLevel level)
        {
            if (string.IsNullOrWhiteSpace(msg) || _logBox.IsDisposed) return;

            void Append()
            {
                if (_logBox.IsDisposed) return;
                if (_logLineCount > MaxLogLines)
                {
                    int cut = _logBox.Text.IndexOf('\n', _logBox.TextLength / 2);
                    if (cut > 0)
                    {
                        _logBox.Select(0, cut + 1);
                        _logBox.SelectedText = string.Empty;
                        _logLineCount /= 2;
                    }
                }
                Color color = level == LogLevel.Success ? Theme.Success :
                              level == LogLevel.Warning ? Theme.Warning :
                              level == LogLevel.Error ? Theme.DangerText :
                              level == LogLevel.Exec ? Theme.Accent : Theme.TextMuted;
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.SelectionColor = color;
                _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] [{level.ToString().ToUpperInvariant().PadRight(7)}] {msg}\n");
                _logBox.ScrollToCaret();
                _logLineCount++;
            }

            try
            {
                if (_logBox.IsHandleCreated && _logBox.InvokeRequired)
                    _logBox.BeginInvoke((Action)Append);
                else
                    Append();
            }
            catch { }
        }

        private bool ConfirmUserAction(string message, string title)
        {
            bool Show() => MessageBox.Show(this, message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
            if (IsHandleCreated && InvokeRequired)
                return (bool)Invoke((Func<bool>)Show);
            return Show();
        }

        private void SampleCpuBaseline()
        {
            try
            {
                if (NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
                {
                    _prevIdle = idle.ToUInt64();
                    _prevKernel = kernel.ToUInt64();
                    _prevUser = user.ToUInt64();
                    _hasCpuBaseline = true;
                }
            }
            catch { }
        }

        private int SampleCpuPercent()
        {
            if (!NativeMethods.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt)) return -1;
            ulong idle = idleFt.ToUInt64(), kernel = kernelFt.ToUInt64(), user = userFt.ToUInt64();
            if (!_hasCpuBaseline)
            {
                _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
                _hasCpuBaseline = true;
                return -1;
            }
            ulong idleDiff = idle - _prevIdle;
            ulong totalDiff = (kernel - _prevKernel) + (user - _prevUser);
            _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
            if (totalDiff == 0) return -1;
            return (int)Math.Max(0, Math.Min(100, Math.Round((double)(totalDiff - idleDiff) / totalDiff * 100.0)));
        }

        private void UpdateTelemetry()
        {
            try
            {
                int cpu = SampleCpuPercent();
                if (cpu >= 0)
                    _statCpu.UpdateStat($"{cpu}%", cpu, cpu > 85 ? Theme.Danger : cpu > 60 ? Theme.WarningSolid : Theme.Accent);

                var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX)) };
                if (NativeMethods.GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
                {
                    double totGb = mem.ullTotalPhys / (1024d * 1024 * 1024);
                    double usedGb = totGb - (mem.ullAvailPhys / (1024d * 1024 * 1024));
                    int pct = Math.Max(0, Math.Min(100, (int)((usedGb / totGb) * 100)));
                    _statRam.UpdateStat($"{usedGb:0.0} / {totGb:0.0} GB", pct, pct > 90 ? Theme.Danger : pct > 75 ? Theme.WarningSolid : Theme.Accent);
                }

                var drive = new DriveInfo(_sysDriveRoot);
                if (drive.IsReady && drive.TotalSize > 0)
                {
                    double freeGb = drive.AvailableFreeSpace / (1024d * 1024 * 1024);
                    double totGb = drive.TotalSize / (1024d * 1024 * 1024);
                    int pct = Math.Max(0, Math.Min(100, (int)(((totGb - freeGb) / totGb) * 100)));
                    _statDisk.UpdateStat($"{freeGb:0.0} GB free", pct, pct > 90 ? Theme.Danger : Theme.Success);
                }

                TimeSpan up = TimeSpan.FromMilliseconds(NativeMethods.GetTickCount64());
                _statUp.UpdateStat($"{up.Days}d {up.Hours}h {up.Minutes}m");
            }
            catch { }
        }

        private void PopulateLocalIpAsync()
        {
            _localIp = GetLocalIp();
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    _sysBadge.Text = $"{Environment.MachineName}  {Icons.Bullet}  {_localIp}  {Icons.Bullet}  {_osCaption}";
                }));
            }
            catch { }
        }

        private async Task CheckForUpdatesSilentAsync()
        {
            try
            {
                var rel = await SelfUpdater.FetchLatestReleaseAsync().ConfigureAwait(false);
                if (rel == null || string.IsNullOrEmpty(rel.TagName)) return;
                if (!IsNewerVersion(rel.TagName)) return;
                _availableRelease = rel;

                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        _badgePro.Visible = false;
                        _updateBadge.Text = rel.TagName.Length <= 8 ? rel.TagName : "Update";
                        _updateBadge.Visible = true;
                        _upTip.SetToolTip(_updateBadge, $"Update {rel.TagName} available from {Program.RepoSlug}. Click to verify & install.");
                        WriteLog($"Update available: {rel.TagName}", LogLevel.Success);
                    }));
                }
            }
            catch { }
        }

        private void CheckForUpdatesInteractive()
        {
            ExpandConsole();
            WriteLog($"Checking {Program.RepoUrl}/releases for updates...", LogLevel.Exec);
            Task.Run(async () =>
            {
                try
                {
                    var rel = await SelfUpdater.FetchLatestReleaseAsync().ConfigureAwait(false);
                    if (rel == null || string.IsNullOrEmpty(rel.TagName))
                    {
                        WriteLog("Could not retrieve latest release info.", LogLevel.Warning);
                        return;
                    }
                    if (!IsNewerVersion(rel.TagName))
                    {
                        WriteLog($"You are already up to date (v{Program.AppVersion}; latest: {rel.TagName}).", LogLevel.Success);
                        return;
                    }
                    _availableRelease = rel;
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke((Action)TriggerInAppUpdate);
                }
                catch (Exception ex)
                {
                    WriteLog($"Update check failed: {ex.Message}", LogLevel.Error);
                }
            });
        }

        private async void TriggerInAppUpdate()
        {
            var rel = _availableRelease;
            if (rel == null)
            {
                SystemHelpers.ShellOpen(Program.ReleasesUrl);
                return;
            }
            if (!ConfirmUserAction(
                $"Download and install AdminWorks {rel.TagName} from:\n{Program.RepoUrl}\n\nMade by {Program.AuthorName} ({Program.AuthorDomain})\n\nThe executable will be verified against its GitHub SHA-256 checksum (and Authenticode signature if signed) before relaunching.",
                "Update AdminWorks"))
                return;

            ExpandConsole();
            bool readyToExit = await SelfUpdater.DownloadVerifyAndApplyAsync(rel, this, WriteLog);
            if (readyToExit) Close();
        }

        private static bool IsNewerVersion(string tagName)
        {
            string cleanLatest = Regex.Replace(Regex.Replace(tagName, @"^[^\d]*", ""), @"[^\d\.]", "");
            if (!Version.TryParse(cleanLatest, out var vLatest)) return false;

            var asmVer = Assembly.GetExecutingAssembly().GetName().Version;
            Version vCur = (asmVer != null && asmVer.Revision > 0)
                ? new Version(asmVer.Major, asmVer.Minor, asmVer.Revision)
                : Version.Parse(Program.AppVersion);

            return vCur.Build < 0
                ? new Version(vLatest.Major, vLatest.Minor) > new Version(vCur.Major, vCur.Minor)
                : vLatest > vCur;
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.F)
            {
                _searchBox.Focus(); _searchBox.SelectAll(); e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.L)
            {
                _logBox.Clear(); _logLineCount = 0; WriteLog("Console cleared.", LogLevel.Info); e.SuppressKeyPress = true;
            }
            else if (e.Control && (e.KeyCode == Keys.Oemtilde || e.KeyCode == Keys.J))
            {
                ToggleConsole(); e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape && IsSearchActive())
            {
                ResetSearch(); e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9)
            {
                int idx = e.KeyCode - Keys.D1;
                if (idx < _tabs.Count) { SelectTab(_tabs[idx].Id); e.SuppressKeyPress = true; }
            }
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isExecuting)
            {
                var res = MessageBox.Show(
                    this,
                    $"A task ({_currentRunningTask}) is currently running.\n\nClosing AdminWorks now will cancel it. Exit anyway?",
                    "Task in Progress",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (res != DialogResult.Yes) { e.Cancel = true; return; }
                CancelActiveTask();
            }
            _telemetryTimer.Stop();
            _telemetryTimer.Dispose();
            _upTip.Dispose();
            _cardTip.Dispose();
        }

        private static string GetLocalIp()
        {
            try
            {
                var ip = Dns.GetHostAddresses(Dns.GetHostName())
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
                return ip != null ? ip.ToString() : "LAN";
            }
            catch { return "LAN"; }
        }

        private static void EnableDoubleBuffering(Control ctrl)
        {
            try
            {
                typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(ctrl, true, null);
            }
            catch { }
        }
    }
}
