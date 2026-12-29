using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdminWorks
{
    internal sealed class MainForm : AdminWorksForm
    {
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

        private readonly Label _titleLbl;
        private readonly Label _badgePro;
        private readonly Label _updateBadge;
        private readonly Label _sysBadge;
        private readonly Panel _searchPill;
        private readonly Panel _searchInputHost;
        private readonly TextBox _searchBox;
        private readonly Label _searchCountLbl;
        private readonly ToolTip _upTip = new ToolTip();

        private readonly Panel _logContainer;
        private readonly Label _termStatus;
        private readonly RichTextBox _logBox;
        private readonly Win11Button _btnToggleDrawer;
        private readonly Panel _viewContainer;
        private readonly Panel _sidebarList;

        private readonly Win11StatCard _statCpu;
        private readonly Win11StatCard _statRam;
        private readonly Win11StatCard _statDisk;
        private readonly Win11StatCard _statUp;

        private readonly Timer _telemetryTimer;
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _hasCpuBaseline;

        private readonly string _osCaption;
        private readonly string _sysDriveRoot;

        private string _currentTabId = "Maint";
        private bool _isExecuting;
        private string _currentRunningTask = "Ready";
        private readonly ActionContext _actionContext;
        private int _logLineCount;
        private const int MaxLogLines = 3000;

        public MainForm(int osBuild)
        {
            _osBuild = osBuild;
            _tabs = ActionCatalog.BuildTabs();
            _actionContext = new ActionContext(WriteLog, ConfirmUserAction, ExportProfile, ImportProfile);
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

            // Capture initial CPU times immediately (0.005ms kernel32 call — zero PerformanceCounter lag!)
            SampleCpuBaseline();

            // ---- Native Windows 11 Title Bar / Header (48px) ----
            var header = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Theme.Header };
            HeaderControl = header;

            // Right: native caption buttons (flush top-right, 46x32, Win11 #C42B1C close red)
            var ctrlBox = new Panel { Dock = DockStyle.Right, Width = 138, BackColor = Theme.Header };
            var btnMin = CreateCaptionBtn(ctrlBox, Icons.Minimize, 0, Theme.SidebarActive, (_, __) => WindowState = FormWindowState.Minimized);
            var btnMax = CreateCaptionBtn(ctrlBox, Icons.Maximize, 46, Theme.SidebarActive, (_, __) =>
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized);
            var btnClose = CreateCaptionBtn(ctrlBox, Icons.Close, 92, Theme.Danger, (_, __) => Close());
            ClientSizeChanged += (_, __) => btnMax.Text = WindowState == FormWindowState.Maximized ? Icons.Restore : Icons.Maximize;

            // Brand area (left, matches sidebar width)
            var brandPanel = new Panel { Dock = DockStyle.Left, Width = 248, BackColor = Theme.Header };
            var logoIcon = new Label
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
            _updateBadge.Click += (_, __) =>
            {
                WriteLog("Navigating to AdminWorks GitHub Releases...", LogLevel.Exec);
                SystemHelpers.ShellOpen(Program.ReleasesUrl);
                _updateBadge.Text = "Opened";
            };
            brandPanel.Controls.AddRange(new Control[] { logoIcon, _titleLbl, _badgePro, _updateBadge });
            brandPanel.Layout += (_, __) =>
            {
                int badgeX = _titleLbl.Right + 8;
                int badgeY = _titleLbl.Top + ((_titleLbl.Height - _badgePro.Height) / 2);
                _badgePro.Location = new Point(badgeX, badgeY);
                _updateBadge.Location = new Point(badgeX, badgeY);
            };

            // Center bar: AutoSuggestBox search pill + subtle system info label
            var centerHeader = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Header, Padding = new Padding(12, 8, 12, 8) };

            _searchPill = new Panel { Dock = DockStyle.Left, Width = 310, BackColor = Theme.TextBoxBg };
            var searchIconLbl = new Label
            {
                Text = Icons.Search,
                Dock = DockStyle.Right,
                Width = 30,
                ForeColor = Theme.TextSubtle,
                Font = Theme.IconSearchFont,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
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
                BackColor = Color.Transparent,
                Visible = false,
                UseMnemonic = false
            };
            _searchInputHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 2, 0), BackColor = Color.Transparent };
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
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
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
                _searchBox.BackColor = Theme.TextBoxFocusBg;
                if (_searchBox.Text == Theme.SearchPlaceholder)
                {
                    _searchBox.Text = "";
                    _searchBox.ForeColor = Theme.TextMain;
                }
                _searchPill.Invalidate();
            };
            _searchBox.LostFocus += (_, __) =>
            {
                bool stillActive = IsSearchActive();
                _searchBox.BackColor = stillActive ? Theme.TextBoxFocusBg : Theme.TextBoxBg;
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
            _searchPill.Controls.Add(searchIconLbl);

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

            centerHeader.Controls.Add(_sysBadge);
            centerHeader.Controls.Add(_searchPill);
            header.Controls.Add(centerHeader);
            header.Controls.Add(brandPanel);
            header.Controls.Add(ctrlBox);

            // Wire caption hit-testing so dragging works across labels in the header
            MaximizeButton = btnMax;
            MinimizeButton = btnMin;
            CloseButton = btnClose;
            CloseHoverColor = Theme.Danger;
            ButtonHoverColor = Theme.SidebarActive;
            TextMutedColor = Theme.TextMuted;
            ClientHitControls = new Control[] { _updateBadge, _searchPill, _searchBox, searchIconLbl, _searchCountLbl };
            DragPassThroughControls = new Control[] { brandPanel, logoIcon, _titleLbl, _badgePro, centerHeader, _sysBadge };

            Controls.Add(header);

            // ---- Bottom Console Drawer (38px collapsed, 190px expanded) ----
            _logContainer = new Panel { Dock = DockStyle.Bottom, Height = 38, BackColor = Theme.TerminalBg };
            var termHeader = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Theme.TerminalBg, Padding = new Padding(16, 0, 16, 0) };
            termHeader.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.Divider, 1))
                    e.Graphics.DrawLine(pen, 0, 0, termHeader.Width, 0);
            };
            var termTitle = new Label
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

            var termBtnHost = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 340,
                Height = 38,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 0),
                BackColor = Theme.TerminalBg
            };
            _btnToggleDrawer = CreateTermBtn(termBtnHost, "Expand", 76, Theme.TextMain, (_, __) => ToggleConsole());
            CreateTermBtn(termBtnHost, "Export", 68, Theme.TextMain, (_, __) =>
            {
                string path = Path.Combine(SystemHelpers.GetDesktopPath(), $"AdminWorks_Log_{DateTime.Now:yyyy-MM-dd_HHmmss}.txt");
                File.WriteAllText(path, _logBox.Text, Encoding.UTF8);
                WriteLog($"Log exported to: {path}", LogLevel.Success);
            });
            CreateTermBtn(termBtnHost, "Copy", 60, Theme.TextMain, (_, __) =>
            {
                if (!string.IsNullOrWhiteSpace(_logBox.Text))
                {
                    Clipboard.SetText(_logBox.Text);
                    WriteLog("Console copied.", LogLevel.Success);
                }
            });
            CreateTermBtn(termBtnHost, "Clear", 60, Theme.TextMain, (_, __) =>
            {
                _logBox.Clear();
                _logLineCount = 0;
                WriteLog("Console cleared.", LogLevel.Info);
            });

            termHeader.Controls.Add(_termStatus);
            termHeader.Controls.Add(termTitle);
            termHeader.Controls.Add(termBtnHost);

            _logBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.ConsoleBg,
                ForeColor = Theme.TextMain,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                Font = Theme.CreateMonoFont(9f)
            };
            var logPaddingHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 6, 14, 10), BackColor = Theme.ConsoleBg };
            logPaddingHost.Controls.Add(_logBox);

            _logContainer.Controls.Add(logPaddingHost);
            _logContainer.Controls.Add(termHeader);
            Controls.Add(_logContainer);

            // ---- Main Body (Seamless Win11 #202020 NavigationView) ----
            var bodyPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(bodyPanel);
            header.SendToBack();
            _logContainer.SendToBack();
            bodyPanel.BringToFront();

            // Left NavigationView pane
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 248, BackColor = Theme.Sidebar };
            var navHeader = new Label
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
            var navFooter = new Label
            {
                Text = $"Ctrl+F Search  {Icons.Bullet}  Ctrl+J Console",
                Dock = DockStyle.Bottom,
                Height = 32,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.TextSubtle,
                Font = Theme.SubFont,
                BackColor = Theme.Sidebar,
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            navFooter.Click += (_, __) => SystemHelpers.ShellOpen(Program.ReleasesUrl);
            _sidebarList = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Sidebar,
                Padding = new Padding(12, 4, 12, 8)
            };
            _sidebarList.HandleCreated += (_, __) =>
            {
                try { NativeMethods.SetWindowTheme(_sidebarList.Handle, "DarkMode_Explorer", null); } catch { }
            };
            sidebar.Controls.Add(_sidebarList);
            sidebar.Controls.Add(navHeader);
            sidebar.Controls.Add(navFooter);
            bodyPanel.Controls.Add(sidebar);

            // Right Content Area
            var contentArea = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            bodyPanel.Controls.Add(contentArea);
            sidebar.SendToBack();
            contentArea.BringToFront();

            // Telemetry cards strip (native #202020 canvas with rounded #2B2B2B cards)
            var telemetryBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 82,
                BackColor = Theme.Bg,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(20, 10, 20, 4)
            };
            for (int i = 0; i < 4; i++)
                telemetryBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            _statCpu = AddStatCard(telemetryBar, Icons.Cpu, "CPU load", true);
            _statRam = AddStatCard(telemetryBar, Icons.Ram, "Memory used", true);
            _statDisk = AddStatCard(telemetryBar, Icons.Disk, $"System drive ({_sysDriveRoot.TrimEnd('\\')})", true);
            _statUp = AddStatCard(telemetryBar, Icons.Uptime, "System uptime", false);
            contentArea.Controls.Add(telemetryBar);

            _viewContainer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            EnableDoubleBuffering(_viewContainer);
            _viewContainer.SizeChanged += (_, __) => UpdateResponsiveLayout();
            contentArea.Controls.Add(_viewContainer);
            telemetryBar.SendToBack();
            _viewContainer.BringToFront();

            // Build sidebar immediately + ONLY the initial "Maint" tab for blazing-fast startup!
            BuildSidebar();
            EnsureTabBuilt("Maint");

            ResumeLayout(false);
            SelectTab("Maint");

            KeyDown += OnFormKeyDown;

            _telemetryTimer = new Timer { Interval = 2000, Enabled = false };
            _telemetryTimer.Tick += (_, __) => UpdateTelemetry();

            FormClosing += OnMainFormClosing;
            Shown += (_, __) =>
            {
                WriteLog($"AdminWorks Pro v{Program.AppVersion} ready.", LogLevel.Success);
                UpdateTelemetry();
                _telemetryTimer.Start();

                // Background: resolve local IP, check GitHub updates, warm up remaining tabs smoothly
                Task.Run(PopulateLocalIpAsync);
                Task.Run(CheckForUpdatesAsync);
                QueueRemainingTabsWarmup();
            };
        }

        private void ApplyDwmAttributes()
        {
            try
            {
                int darkMode = 1;
                NativeMethods.DwmSetWindowAttribute(Handle, 20, ref darkMode, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
                int rounded = 2;
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref rounded, 4);  // DWMWA_WINDOW_CORNER_PREFERENCE = Round
                int borderColor = 0x003D3D3D;
                NativeMethods.DwmSetWindowAttribute(Handle, 34, ref borderColor, 4); // DWMWA_BORDER_COLOR
                if (_osBuild >= 22621)
                {
                    int mica = 2;
                    NativeMethods.DwmSetWindowAttribute(Handle, 38, ref mica, 4); // DWMWA_SYSTEMBACKDROP_TYPE = Mica
                }
            }
            catch { }
        }

        private static Button CreateCaptionBtn(Panel parent, string glyph, int x, Color hoverColor, EventHandler onClick)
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
            btn.MouseEnter += (_, __) => { btn.BackColor = hoverColor; btn.ForeColor = Color.White; };
            btn.MouseLeave += (_, __) => { btn.BackColor = Theme.Header; btn.ForeColor = Theme.TextMuted; };
            parent.Controls.Add(btn);
            return btn;
        }

        private static Win11Button CreateTermBtn(FlowLayoutPanel parent, string text, int width, Color fg, EventHandler onClick)
        {
            var btn = new Win11Button
            {
                Text = text,
                Size = new Size(width, 26),
                Margin = new Padding(4, 0, 0, 0),
                CornerRadius = 4,
                SurfaceBackColor = Theme.TerminalBg,
                ForeColor = fg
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
                Padding = new Padding(20, 8, 20, 18),
                Visible = false,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight
            };
            EnableDoubleBuffering(flow);
            flow.HorizontalScroll.Enabled = false;
            flow.HorizontalScroll.Visible = false;
            flow.HorizontalScroll.Maximum = 0;
            flow.HandleCreated += (_, __) =>
            {
                try
                {
                    NativeMethods.SetWindowTheme(flow.Handle, "DarkMode_Explorer", null);
                    NativeMethods.ShowScrollBar(flow.Handle, 0, false);
                }
                catch { }
            };
            flow.MouseEnter += (_, __) => { if (flow.CanFocus) flow.Focus(); };

            // Win11 Settings Page Header (title + subtitle)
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

            // Load toggle states asynchronously so tab creation stays instant
            if (newToggles.Count > 0)
            {
                Task.Run(() => RefreshToggleBatch(newToggles));
            }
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

        private bool RunTaskAsync(string title, Action<ActionContext> action, Control triggerCtrl, Action<bool> onComplete)
        {
            if (_isExecuting)
            {
                MessageBox.Show(
                    this,
                    $"Another task is currently running ({_currentRunningTask}).\nPlease wait for it to complete.",
                    "Operation in Progress",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return false;
            }

            _isExecuting = true;
            _currentRunningTask = title;
            _termStatus.Text = $"Running: {title}...";
            _termStatus.ForeColor = Theme.Warning;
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
                try { action?.Invoke(_actionContext); }
                catch (Exception ex)
                {
                    ok = false;
                    WriteLog($"Execution Error: {ex.Message}", LogLevel.Error);
                }

                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _isExecuting = false;
                        _currentRunningTask = "Ready";
                        _termStatus.Text = ok ? $"Completed: {title}" : $"Failed: {title}";
                        _termStatus.ForeColor = ok ? Theme.TextSubtle : Theme.DangerText;
                        if (triggerCtrl != null && !triggerCtrl.IsDisposed)
                            triggerCtrl.Enabled = true;
                        onComplete?.Invoke(ok);
                    }));
                }
                catch { }
            });

            return true;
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
            btn.ForeColor = foreColor;
            btn.Invalidate();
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
                    MessageBox.Show(this, $"Another task is currently running ({_currentRunningTask}).\nPlease wait for it to complete.",
                        "Operation in Progress", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                SetButtonState(btn, "Apply", Theme.ControlBg, Theme.TextMain);
        }

        private void SelectTab(string tabId)
        {
            EnsureTabBuilt(tabId);
            _currentTabId = tabId;
            if (!string.Equals(_searchBox.Text, Theme.SearchPlaceholder, StringComparison.Ordinal))
            {
                _searchBox.Text = Theme.SearchPlaceholder;
                _searchBox.ForeColor = Theme.TextSubtle;
                _searchBox.BackColor = Theme.TextBoxBg;
                _searchPill.Invalidate();
            }
            foreach (var kv in _categoryPanels) kv.Value.Visible = kv.Key == tabId;
            foreach (var entry in _allCards) entry.Panel.Visible = true;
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
            _searchBox.BackColor = Theme.TextBoxBg;
            _searchPill.Invalidate();
            Focus();
        }

        private void ApplySearchFilter()
        {
            string query = _searchBox.Text.Trim();
            bool searching = !string.IsNullOrWhiteSpace(query) &&
                             !string.Equals(query, Theme.SearchPlaceholder, StringComparison.OrdinalIgnoreCase);

            if (!searching)
            {
                foreach (var entry in _allCards) entry.Panel.Visible = true;
                foreach (var kv in _categoryPanels) kv.Value.Visible = kv.Key == _currentTabId;
                _searchCountLbl.Visible = false;
                UpdateSidebarAppearance(_currentTabId);
                UpdateResponsiveLayout();
                return;
            }

            // Compute match counts directly from metadata (fast even before lazy tabs are built!)
            string firstMatchTab = null;
            var counts = new Dictionary<string, int>();
            foreach (var tab in _tabs)
            {
                int matchCount = tab.Cards.Count(c =>
                    c.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    c.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    c.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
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
                bool match =
                    entry.Def.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    entry.Def.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    entry.Def.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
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
            if (_logContainer.Height > 44)
            {
                _logContainer.Height = 38;
                _btnToggleDrawer.Text = "Expand";
            }
            else
            {
                _logContainer.Height = 190;
                _btnToggleDrawer.Text = "Collapse";
            }
        }

        private void ExpandConsole()
        {
            if (_logContainer.Height <= 44)
            {
                _logContainer.Height = 190;
                _btnToggleDrawer.Text = "Collapse";
            }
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
            if (!NativeMethods.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
                return -1;

            ulong idle = idleFt.ToUInt64();
            ulong kernel = kernelFt.ToUInt64();
            ulong user = userFt.ToUInt64();

            if (!_hasCpuBaseline)
            {
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _hasCpuBaseline = true;
                return -1;
            }

            ulong idleDiff = idle - _prevIdle;
            ulong totalDiff = (kernel - _prevKernel) + (user - _prevUser);
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;

            if (totalDiff == 0) return -1;
            double busy = (double)(totalDiff - idleDiff) / totalDiff * 100.0;
            return (int)Math.Max(0, Math.Min(100, Math.Round(busy)));
        }

        private void UpdateTelemetry()
        {
            try
            {
                int cpu = SampleCpuPercent();
                if (cpu >= 0)
                {
                    Color c = cpu > 85 ? Theme.Danger : cpu > 60 ? Theme.WarningSolid : Theme.Accent;
                    _statCpu.UpdateStat($"{cpu}%", cpu, c);
                }

                var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX)) };
                if (NativeMethods.GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
                {
                    double totGb = mem.ullTotalPhys / (1024d * 1024 * 1024);
                    double availGb = mem.ullAvailPhys / (1024d * 1024 * 1024);
                    double usedGb = totGb - availGb;
                    int pct = Math.Max(0, Math.Min(100, (int)((usedGb / totGb) * 100)));
                    Color c = pct > 90 ? Theme.Danger : pct > 75 ? Theme.WarningSolid : Theme.Accent;
                    _statRam.UpdateStat($"{usedGb:0.0} / {totGb:0.0} GB", pct, c);
                }

                var drive = new DriveInfo(_sysDriveRoot);
                if (drive.IsReady && drive.TotalSize > 0)
                {
                    double freeGb = drive.AvailableFreeSpace / (1024d * 1024 * 1024);
                    double totGb = drive.TotalSize / (1024d * 1024 * 1024);
                    int pct = Math.Max(0, Math.Min(100, (int)(((totGb - freeGb) / totGb) * 100)));
                    Color c = pct > 90 ? Theme.Danger : Theme.Success;
                    _statDisk.UpdateStat($"{freeGb:0.0} GB free", pct, c);
                }

                // Instant uptime via kernel32 GetTickCount64 (zero WMI overhead!)
                TimeSpan up = TimeSpan.FromMilliseconds(NativeMethods.GetTickCount64());
                _statUp.UpdateStat($"{up.Days}d {up.Hours}h {up.Minutes}m");
            }
            catch { }
        }

        private void PopulateLocalIpAsync()
        {
            string localIp = GetLocalIp();
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    _sysBadge.Text = $"{Environment.MachineName}  {Icons.Bullet}  {localIp}  {Icons.Bullet}  {_osCaption}";
                }));
            }
            catch { }
        }

        private async Task CheckForUpdatesAsync()
        {
            try
            {
                string json = await SystemHelpers.SharedHttp
                    .GetStringAsync($"https://api.github.com/repos/{Program.RepoSlug}/releases/latest")
                    .ConfigureAwait(false);
                var map = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                string latestTag = SystemHelpers.GetString(map, "tag_name", string.Empty);
                if (string.IsNullOrEmpty(latestTag)) return;

                string cleanLatest = Regex.Replace(Regex.Replace(latestTag, @"^[^\d]*", ""), @"[^\d\.]", "");
                if (!Version.TryParse(cleanLatest, out var vLatest)) return;

                var asmVer = Assembly.GetExecutingAssembly().GetName().Version;
                Version vCur = (asmVer != null && asmVer.Revision > 0)
                    ? new Version(asmVer.Major, asmVer.Minor, asmVer.Revision)
                    : Version.Parse(Program.AppVersion);

                bool hasNewer = vCur.Build < 0
                    ? new Version(vLatest.Major, vLatest.Minor) > new Version(vCur.Major, vCur.Minor)
                    : vLatest > vCur;

                if (hasNewer && !IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        _badgePro.Visible = false;
                        _updateBadge.Text = latestTag.Length <= 8 ? latestTag : "Update";
                        _updateBadge.Visible = true;
                        _upTip.SetToolTip(_updateBadge, $"Update {latestTag} available on GitHub. Click to view.");
                        WriteLog($"Update available: {latestTag}", LogLevel.Success);
                    }));
                }
            }
            catch { }
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.F)
            {
                _searchBox.Focus();
                _searchBox.SelectAll();
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.L)
            {
                _logBox.Clear();
                _logLineCount = 0;
                WriteLog("Console cleared.", LogLevel.Info);
                e.SuppressKeyPress = true;
            }
            else if (e.Control && (e.KeyCode == Keys.Oemtilde || e.KeyCode == Keys.J))
            {
                ToggleConsole();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape && IsSearchActive())
            {
                ResetSearch();
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9)
            {
                int idx = e.KeyCode - Keys.D1;
                if (idx < _tabs.Count)
                {
                    SelectTab(_tabs[idx].Id);
                    e.SuppressKeyPress = true;
                }
            }
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isExecuting)
            {
                var res = MessageBox.Show(
                    this,
                    $"A task ({_currentRunningTask}) is currently running.\n\nClosing AdminWorks now may interrupt system changes. Exit anyway?",
                    "Task in Progress",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (res != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            _telemetryTimer.Stop();
            _telemetryTimer.Dispose();
            _upTip.Dispose();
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
