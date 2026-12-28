using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        private sealed class SidebarEntry
        {
            public Panel Panel;
            public Panel Indicator;
            public Label Icon;
            public Label Text;
            public Label Badge;
        }

        private sealed class CardEntry
        {
            public CardDef Def;
            public Panel Panel;
            public Win11ToggleSwitch Toggle;
            public bool IsActive;
        }

        private readonly int _osBuild;
        private readonly List<TabDef> _tabs;
        private readonly List<CardEntry> _allCards = new List<CardEntry>();
        private readonly Dictionary<string, FlowLayoutPanel> _categoryPanels = new Dictionary<string, FlowLayoutPanel>();
        private readonly Dictionary<string, SidebarEntry> _sidebarItems = new Dictionary<string, SidebarEntry>();

        private readonly Panel _searchPill;
        private readonly TextBox _searchBox;
        private readonly Label _searchCountLbl;
        private readonly Label _badgePro;
        private readonly Label _updateBadge;
        private readonly ToolTip _upTip = new ToolTip();

        private readonly Panel _logContainer;
        private readonly RichTextBox _logBox;
        private readonly Win11Button _btnToggleDrawer;
        private readonly Panel _viewContainer;
        private readonly Panel _sidebar;

        private readonly Label _statCpu;
        private readonly Win11ProgressBar _meterCpu;
        private readonly Label _statRam;
        private readonly Win11ProgressBar _meterRam;
        private readonly Label _statDisk;
        private readonly Win11ProgressBar _meterDisk;
        private readonly Label _statUp;

        private readonly Timer _telemetryTimer;
        private readonly PerformanceCounter _cpuCounter;
        private DateTime? _lastBootTime;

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

            var area = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Max(1024, Math.Min(2200, (int)(area.Width * 0.85)));
            int initH = Math.Max(680, Math.Min(1400, (int)(area.Height * 0.85)));

            Text = "ADMINWORKS PRO - WINDOWS 11";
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

            // Header
            var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Theme.Header };
            header.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.CardBorder, 1))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            HeaderControl = header;

            var brandPanel = new Panel { Dock = DockStyle.Left, Width = 265, BackColor = Theme.Header };
            var logoIcon = new Label
            {
                Text = Icons.Bolt,
                Location = new Point(14, 14),
                Size = new Size(26, 26),
                ForeColor = Theme.AccentGlow,
                Font = new Font(Theme.IconFont, 14, FontStyle.Regular),
                UseMnemonic = false
            };
            var titleLbl = new Label
            {
                Text = "ADMINWORKS",
                Location = new Point(44, 12),
                AutoSize = true,
                ForeColor = Theme.TextMain,
                Font = new Font(Theme.GlobalFont, 12, FontStyle.Bold),
                UseMnemonic = false
            };
            _badgePro = new Label
            {
                Text = $"v{Program.AppVersion}",
                Location = new Point(168, 14),
                Size = new Size(42, 17),
                BackColor = Color.FromArgb(26, 34, 48),
                ForeColor = Theme.AccentGlow,
                Font = new Font(Theme.GlobalFont, 7, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };
            _badgePro.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.CardBorder, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, _badgePro.Width - 1, _badgePro.Height - 1);
            };

            var titleSub = new Label
            {
                Text = $"Windows 11  {Icons.Bullet}  Kushagra Karira",
                Location = new Point(44, 35),
                Size = new Size(215, 18),
                ForeColor = Theme.TextMuted,
                Font = new Font(Theme.GlobalFontText, 7.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseMnemonic = false,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
            titleSub.Click += (_, __) => SystemHelpers.ShellOpen(Program.ReleasesUrl);
            titleSub.MouseEnter += (_, __) => titleSub.ForeColor = Theme.AccentGlow;
            titleSub.MouseLeave += (_, __) => titleSub.ForeColor = Theme.TextMuted;

            _updateBadge = new Label
            {
                Text = "UPDATE",
                Location = new Point(168, 14),
                Size = new Size(68, 17),
                BackColor = Color.FromArgb(16, 45, 32),
                ForeColor = Theme.Success,
                Font = new Font(Theme.GlobalFont, 7, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                Visible = false,
                UseMnemonic = false
            };
            _updateBadge.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.Success, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, _updateBadge.Width - 1, _updateBadge.Height - 1);
            };
            _updateBadge.MouseEnter += (_, __) => { _updateBadge.BackColor = Theme.Success; _updateBadge.ForeColor = Color.White; };
            _updateBadge.MouseLeave += (_, __) => { _updateBadge.BackColor = Color.FromArgb(16, 45, 32); _updateBadge.ForeColor = Theme.Success; };
            _updateBadge.Click += (_, __) =>
            {
                WriteLog("Navigating to AdminWorks GitHub Releases...", LogLevel.Exec);
                SystemHelpers.ShellOpen(Program.ReleasesUrl);
                _updateBadge.Text = "OPENED";
                _updateBadge.BackColor = Theme.Success;
                _updateBadge.ForeColor = Color.White;
            };
            brandPanel.Controls.AddRange(new Control[] { logoIcon, titleLbl, _badgePro, titleSub, _updateBadge });

            var rightHeader = new Panel { Dock = DockStyle.Right, Width = 440, BackColor = Theme.Header };
            var ctrlBox = new Panel { Dock = DockStyle.Right, Width = 135, BackColor = Theme.Header };
            rightHeader.Controls.Add(ctrlBox);

            var btnClose = CreateWindowBtn(ctrlBox, Icons.Close, 88, Theme.Danger, (_, __) => Close());
            var btnMax = CreateWindowBtn(ctrlBox, Icons.Maximize, 44, Theme.CardHover, (_, __) =>
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized);
            var btnMin = CreateWindowBtn(ctrlBox, Icons.Minimize, 2, Theme.CardHover, (_, __) =>
                WindowState = FormWindowState.Minimized);

            MaximizeButton = btnMax;
            MinimizeButton = btnMin;
            CloseButton = btnClose;
            TitleSub = titleSub;
            UpdateBadge = _updateBadge;
            CloseHoverColor = Theme.Danger;
            ButtonHoverColor = Theme.CardHover;
            TextMutedColor = Theme.TextMuted;

            ClientSizeChanged += (_, __) =>
                btnMax.Text = WindowState == FormWindowState.Maximized ? Icons.Restore : Icons.Maximize;

            var searchWrapper = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 16, 12, 16), BackColor = Theme.Header };
            _searchPill = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Sidebar };
            _searchBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Sidebar,
                ForeColor = Theme.TextSubtle,
                Font = new Font(Theme.GlobalFont, 9),
                Location = new Point(30, 8),
                Width = 250,
                Text = Theme.SearchPlaceholder,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var searchIconLbl = new Label
            {
                Text = Icons.Search,
                Location = new Point(8, 7),
                Size = new Size(20, 20),
                ForeColor = Theme.TextSubtle,
                Font = new Font(Theme.IconFont, 9),
                UseMnemonic = false
            };
            _searchCountLbl = new Label
            {
                Text = "",
                Location = new Point(206, 7),
                Size = new Size(70, 16),
                ForeColor = Theme.AccentGlow,
                Font = new Font(Theme.GlobalFont, 7, FontStyle.Bold),
                BackColor = Theme.Sidebar,
                TextAlign = ContentAlignment.MiddleRight,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Visible = false,
                UseMnemonic = false
            };
            _searchPill.Paint += (_, e) =>
            {
                bool focused = _searchBox.Focused || (!string.Equals(_searchBox.Text, Theme.SearchPlaceholder, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(_searchBox.Text));
                using (var pen = new Pen(focused ? Theme.AccentGlow : Theme.CardBorder, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, _searchPill.Width - 1, _searchPill.Height - 1);
                if (focused)
                {
                    using (var accentPen = new Pen(Theme.Accent, 2))
                        e.Graphics.DrawLine(accentPen, 1, _searchPill.Height - 1, _searchPill.Width - 2, _searchPill.Height - 1);
                }
            };
            _searchBox.GotFocus += (_, __) =>
            {
                if (_searchBox.Text == Theme.SearchPlaceholder)
                {
                    _searchBox.Text = "";
                    _searchBox.ForeColor = Theme.TextMain;
                }
                _searchPill.Invalidate();
            };
            _searchBox.LostFocus += (_, __) =>
            {
                if (string.IsNullOrWhiteSpace(_searchBox.Text))
                {
                    _searchBox.Text = Theme.SearchPlaceholder;
                    _searchBox.ForeColor = Theme.TextSubtle;
                }
                _searchPill.Invalidate();
            };
            _searchBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    ResetSearch();
                    e.SuppressKeyPress = true;
                }
            };
            _searchBox.TextChanged += (_, __) => ApplySearchFilter();
            _searchPill.Controls.AddRange(new Control[] { searchIconLbl, _searchBox, _searchCountLbl });
            searchWrapper.Controls.Add(_searchPill);
            rightHeader.Controls.Add(searchWrapper);
            SearchPill = _searchPill;

            var centerPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Header, Padding = new Padding(12, 0, 12, 0) };
            string osCaption = SystemHelpers.GetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName")?.ToString();
            if (string.IsNullOrEmpty(osCaption) || osCaption.IndexOf("Windows 10", StringComparison.OrdinalIgnoreCase) >= 0)
                osCaption = $"Windows 11 (Build {_osBuild})";
            string localIp = GetLocalIp();
            var sysBadge = new Label
            {
                Text = $"{Environment.MachineName}  {Icons.Bullet}  IP: {localIp}  {Icons.Bullet}  {osCaption}",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.TextMuted,
                Font = new Font(Theme.GlobalFont, 8.5f),
                AutoEllipsis = true,
                UseMnemonic = false
            };
            centerPanel.Controls.Add(sysBadge);
            header.Controls.AddRange(new Control[] { centerPanel, brandPanel, rightHeader });
            brandPanel.SendToBack();
            rightHeader.SendToBack();
            centerPanel.BringToFront();
            Controls.Add(header);

            // Bottom console drawer
            _logContainer = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Theme.TerminalBg, Padding = new Padding(14, 4, 14, 8) };
            var termHeader = new Panel { Dock = DockStyle.Top, Height = 30, BackColor = Theme.TerminalBg };
            termHeader.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.CardBorder, 1))
                    e.Graphics.DrawLine(pen, 0, 0, termHeader.Width, 0);
            };
            var termTitle = new Label
            {
                Text = $"{Icons.Dot} CONSOLE OUTPUT & EXECUTION LOG",
                Location = new Point(0, 5),
                AutoSize = true,
                ForeColor = Theme.Success,
                Font = new Font(Theme.GlobalFont, 8, FontStyle.Bold),
                UseMnemonic = false
            };
            var termBtnContainer = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 390, Height = 28, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.TerminalBg };

            _btnToggleDrawer = CreateTermBtn(termBtnContainer, "EXPAND", 88, Theme.AccentGlow, (_, __) =>
            {
                if (_logContainer.Height > 40)
                {
                    _logContainer.Height = 34;
                    _btnToggleDrawer.Text = "EXPAND";
                }
                else
                {
                    _logContainer.Height = 180;
                    _btnToggleDrawer.Text = "COLLAPSE";
                }
            });
            CreateTermBtn(termBtnContainer, "EXPORT", 80, Theme.TextMain, (_, __) =>
            {
                string path = Path.Combine(SystemHelpers.GetDesktopPath(), $"AdminWorks_Log_{DateTime.Now:yyyy-MM-dd_HHmmss}.txt");
                File.WriteAllText(path, _logBox.Text, Encoding.UTF8);
                WriteLog($"Log exported to: {path}", LogLevel.Success);
            });
            CreateTermBtn(termBtnContainer, "COPY ALL", 80, Theme.TextMain, (_, __) =>
            {
                if (!string.IsNullOrWhiteSpace(_logBox.Text))
                {
                    Clipboard.SetText(_logBox.Text);
                    WriteLog("Console copied.", LogLevel.Success);
                }
            });
            CreateTermBtn(termBtnContainer, "CLEAR", 80, Theme.TextMain, (_, __) =>
            {
                _logBox.Clear();
                _logLineCount = 0;
                WriteLog("Console cleared.", LogLevel.Info);
            });

            termHeader.Controls.Add(termTitle);
            termHeader.Controls.Add(termBtnContainer);

            _logBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.ConsoleBg,
                ForeColor = Theme.TextMain,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                Font = Theme.CreateMonoFont(9f)
            };

            _logContainer.Controls.Add(termHeader);
            _logContainer.Controls.Add(_logBox);
            _logBox.BringToFront();
            Controls.Add(_logContainer);

            // Body
            var bodyPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(bodyPanel);
            header.SendToBack();
            _logContainer.SendToBack();
            bodyPanel.BringToFront();

            _sidebar = new Panel { Dock = DockStyle.Left, Width = 265, BackColor = Theme.Sidebar, AutoScroll = true };
            _sidebar.HorizontalScroll.Enabled = false;
            _sidebar.HorizontalScroll.Visible = false;
            _sidebar.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.CardBorder, 1))
                    e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
            };
            bodyPanel.Controls.Add(_sidebar);

            var contentArea = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            bodyPanel.Controls.Add(contentArea);
            _sidebar.SendToBack();
            contentArea.BringToFront();

            // Telemetry bar
            var telemetryBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 66,
                BackColor = Theme.SidebarActive,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(16, 6, 16, 6)
            };
            for (int i = 0; i < 4; i++)
                telemetryBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            telemetryBar.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.CardBorder, 1))
                    e.Graphics.DrawLine(pen, 0, telemetryBar.Height - 1, telemetryBar.Width, telemetryBar.Height - 1);
            };
            contentArea.Controls.Add(telemetryBar);

            (_statCpu, _meterCpu) = CreateStatWidget(telemetryBar, Icons.Cpu, "CPU LOAD");
            (_statRam, _meterRam) = CreateStatWidget(telemetryBar, Icons.Ram, "MEMORY USED");
            (_statDisk, _meterDisk) = CreateStatWidget(telemetryBar, Icons.Disk, "SYSTEM DRIVE (C:)");
            (_statUp, _) = CreateStatWidget(telemetryBar, Icons.Uptime, "SYSTEM UPTIME");

            _viewContainer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            EnableDoubleBuffering(_viewContainer);
            _viewContainer.SizeChanged += (_, __) => UpdateResponsiveLayout();
            contentArea.Controls.Add(_viewContainer);
            telemetryBar.SendToBack();
            _viewContainer.BringToFront();

            BuildTabsAndCards();

            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                _cpuCounter.NextValue();
            }
            catch { }
            _lastBootTime = SystemHelpers.GetLastBootTime();

            ResumeLayout(false);
            SelectTab("Maint");
            UpdateResponsiveLayout();

            KeyDown += OnFormKeyDown;

            _telemetryTimer = new Timer { Interval = 2000, Enabled = true };
            _telemetryTimer.Tick += (_, __) => UpdateTelemetry();
            UpdateTelemetry();

            FormClosing += OnMainFormClosing;
            Shown += (_, __) =>
            {
                WriteLog($"AdminWorks Pro Suite v{Program.AppVersion} (Native C# / .NET Framework 4.8) loaded and ready.", LogLevel.Success);
                Task.Run(RefreshToggleStatesAsync);
                Task.Run(CheckForUpdatesAsync);
            };
        }

        private void ApplyDwmAttributes()
        {
            try
            {
                int darkMode = 1;
                NativeMethods.DwmSetWindowAttribute(Handle, 20, ref darkMode, 4);
                int rounded = 2;
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
                int borderColor = 0x004E382E;
                NativeMethods.DwmSetWindowAttribute(Handle, 34, ref borderColor, 4);
                int backdropAttr = _osBuild >= 22621 ? 38 : 1029;
                int backdropVal = _osBuild >= 22621 ? 2 : 1;
                NativeMethods.DwmSetWindowAttribute(Handle, backdropAttr, ref backdropVal, 4);
                var margins = new NativeMethods.MARGINS(-1, -1, -1, -1);
                NativeMethods.DwmExtendFrameIntoClientArea(Handle, ref margins);
            }
            catch { }
        }

        private static Button CreateWindowBtn(Panel parent, string glyph, int x, Color hoverColor, EventHandler onClick)
        {
            var btn = new Button
            {
                Text = glyph,
                Size = new Size(42, 32),
                Location = new Point(x, 16),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Theme.TextMuted,
                Font = new Font(Theme.IconFont, 9),
                UseMnemonic = false
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += onClick;
            btn.MouseEnter += (_, __) => { btn.BackColor = hoverColor; btn.ForeColor = Color.White; };
            btn.MouseLeave += (_, __) => { btn.BackColor = Color.Transparent; btn.ForeColor = Theme.TextMuted; };
            parent.Controls.Add(btn);
            return btn;
        }

        private static Win11Button CreateTermBtn(FlowLayoutPanel parent, string text, int width, Color fg, EventHandler onClick)
        {
            var btn = new Win11Button
            {
                Text = text,
                Size = new Size(width, 24),
                Margin = new Padding(3, 1, 3, 1),
                CornerRadius = 4,
                NormalBackColor = Theme.Card,
                HoverBackColor = Theme.CardHover,
                NormalBorderColor = Theme.CardBorder,
                HoverBorderColor = Theme.AccentGlow,
                ForeColor = fg,
                Font = new Font(Theme.GlobalFont, 7.5f, FontStyle.Bold)
            };
            btn.Click += onClick;
            parent.Controls.Add(btn);
            return btn;
        }

        private static (Label valueLbl, Win11ProgressBar meter) CreateStatWidget(TableLayoutPanel parent, string iconGlyph, string title)
        {
            var p = new Win11CardPanel
            {
                Dock = DockStyle.Fill,
                BorderRadius = 6,
                Margin = new Padding(6, 4, 6, 4),
                NormalBackColor = Theme.Card,
                HoverBackColor = Theme.CardHover,
                BorderColor = Theme.CardBorder,
                HoverBorderColor = Theme.AccentGlow
            };
            var lIcon = new Label
            {
                Text = iconGlyph,
                Location = new Point(10, 8),
                Size = new Size(18, 16),
                ForeColor = Theme.AccentGlow,
                Font = new Font(Theme.IconFont, 8.5f),
                UseMnemonic = false
            };
            var lTitle = new Label
            {
                Text = title,
                Location = new Point(32, 8),
                AutoSize = true,
                ForeColor = Theme.TextMuted,
                Font = new Font(Theme.GlobalFont, 7, FontStyle.Bold),
                UseMnemonic = false
            };
            var lVal = new Label
            {
                Text = "--",
                Location = new Point(32, 24),
                AutoSize = true,
                ForeColor = Theme.TextMain,
                Font = new Font(Theme.GlobalFont, 9, FontStyle.Bold),
                UseMnemonic = false
            };
            var meter = new Win11ProgressBar
            {
                Dock = DockStyle.Bottom,
                Height = 4,
                TrackColor = Color.FromArgb(35, 44, 62),
                FillColor = Theme.Accent
            };
            p.Controls.AddRange(new Control[] { lIcon, lTitle, lVal, meter });
            parent.Controls.Add(p);
            return (lVal, meter);
        }

        private void BuildTabsAndCards()
        {
            int btnY = 8;
            foreach (var tab in _tabs)
            {
                var flow = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    AutoScroll = true,
                    BackColor = Theme.Bg,
                    Padding = new Padding(16, 10, 16, 16),
                    Visible = false,
                    WrapContents = true,
                    FlowDirection = FlowDirection.LeftToRight
                };
                EnableDoubleBuffering(flow);
                flow.HorizontalScroll.Enabled = false;
                flow.HorizontalScroll.Visible = false;
                flow.HorizontalScroll.Maximum = 0;

                EventHandler hideHScroll = (_, __) =>
                {
                    flow.HorizontalScroll.Enabled = false;
                    flow.HorizontalScroll.Visible = false;
                    flow.HorizontalScroll.Maximum = 0;
                    try { NativeMethods.ShowScrollBar(flow.Handle, 0, false); } catch { }
                };
                flow.Paint += (_, e) => hideHScroll(flow, e);
                flow.Layout += (_, e) => hideHScroll(flow, e);
                flow.HandleCreated += (_, __) =>
                {
                    try { NativeMethods.SetWindowTheme(flow.Handle, "DarkMode_Explorer", null); } catch { }
                };
                flow.MouseEnter += (_, __) => { if (flow.CanFocus) flow.Focus(); };

                var banner = new Panel
                {
                    Height = 34,
                    Width = 800,
                    BackColor = Color.Transparent,
                    Margin = new Padding(6, 6, 6, 10),
                    Tag = "Banner"
                };
                var bannerIcon = new Label
                {
                    Text = tab.Icon,
                    Location = new Point(2, 4),
                    Size = new Size(24, 24),
                    ForeColor = Theme.AccentGlow,
                    Font = new Font(Theme.IconFont, 11),
                    UseMnemonic = false
                };
                var bannerTitle = new Label
                {
                    Text = tab.Name.ToUpperInvariant(),
                    Location = new Point(28, 4),
                    AutoSize = true,
                    ForeColor = Theme.TextMain,
                    Font = new Font(Theme.GlobalFont, 10.5f, FontStyle.Bold),
                    UseMnemonic = false
                };
                var bannerDesc = new Label
                {
                    Text = $"{Icons.EmDash} {tab.Desc}",
                    Location = new Point(180, 6),
                    AutoSize = true,
                    ForeColor = Theme.TextSubtle,
                    Font = new Font(Theme.GlobalFont, 8.5f),
                    UseMnemonic = false
                };
                banner.Controls.AddRange(new Control[] { bannerIcon, bannerTitle, bannerDesc });
                banner.Layout += (_, __) => bannerDesc.Left = bannerTitle.Right + 8;
                flow.Controls.Add(banner);
                flow.SetFlowBreak(banner, true);

                foreach (var cardDef in tab.Cards)
                    AddCardToFlow(flow, cardDef);

                _viewContainer.Controls.Add(flow);
                _categoryPanels[tab.Id] = flow;

                // Sidebar item
                string tabId = tab.Id;
                var itemPanel = new Panel
                {
                    Location = new Point(8, btnY),
                    Size = new Size(248, 38),
                    BackColor = Theme.Sidebar,
                    Cursor = Cursors.Hand,
                    Tag = tabId
                };
                var indicator = new Panel
                {
                    Location = new Point(2, 9),
                    Size = new Size(3, 20),
                    BackColor = Theme.Accent,
                    Visible = false
                };
                var iconLbl = new Label
                {
                    Text = tab.Icon,
                    Location = new Point(16, 9),
                    Size = new Size(22, 20),
                    ForeColor = Theme.TextMuted,
                    Font = new Font(Theme.IconFont, 10),
                    BackColor = Color.Transparent,
                    UseMnemonic = false
                };
                var textLbl = new Label
                {
                    Text = tab.Name,
                    Location = new Point(44, 9),
                    Size = new Size(160, 20),
                    ForeColor = Theme.TextMuted,
                    Font = new Font(Theme.GlobalFont, 8.5f, FontStyle.Bold),
                    BackColor = Color.Transparent,
                    AutoEllipsis = true,
                    UseMnemonic = false
                };
                var badgeLbl = new Label
                {
                    Text = tab.Cards.Count.ToString(),
                    Location = new Point(208, 11),
                    Size = new Size(34, 16),
                    ForeColor = Theme.TextSubtle,
                    Font = new Font(Theme.GlobalFont, 7, FontStyle.Bold),
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleRight,
                    UseMnemonic = false
                };

                void OnItemEnter(object s, EventArgs e) { if (_currentTabId != tabId) itemPanel.BackColor = Theme.SidebarHover; }
                void OnItemLeave(object s, EventArgs e)
                {
                    if (_currentTabId != tabId && !itemPanel.ClientRectangle.Contains(itemPanel.PointToClient(Cursor.Position)))
                        itemPanel.BackColor = Theme.Sidebar;
                }
                EventHandler onClick = (_, __) => SelectTab(tabId);
                foreach (Control c in new Control[] { itemPanel, iconLbl, textLbl, badgeLbl })
                {
                    c.Click += onClick;
                    c.MouseEnter += OnItemEnter;
                    c.MouseLeave += OnItemLeave;
                }

                itemPanel.Controls.AddRange(new Control[] { indicator, iconLbl, textLbl, badgeLbl });
                _sidebar.Controls.Add(itemPanel);
                _sidebarItems[tabId] = new SidebarEntry
                {
                    Panel = itemPanel,
                    Indicator = indicator,
                    Icon = iconLbl,
                    Text = textLbl,
                    Badge = badgeLbl
                };
                btnY += 42;
            }
        }

        private void AddCardToFlow(FlowLayoutPanel flow, CardDef def)
        {
            var card = new Win11CardPanel
            {
                Size = new Size(320, 162),
                Margin = new Padding(6),
                BorderRadius = 8,
                NormalBackColor = Theme.Card,
                HoverBackColor = Theme.CardHover,
                BorderColor = Theme.CardBorder,
                HoverBorderColor = Theme.AccentGlow
            };

            var tagLbl = new Label
            {
                Text = def.IsToggle ? $"{def.Category.ToUpperInvariant()}  {Icons.Bullet}  TOGGLE" : def.Category.ToUpperInvariant(),
                Location = new Point(14, 10),
                AutoSize = true,
                ForeColor = Theme.AccentGlow,
                Font = new Font(Theme.GlobalFont, 7, FontStyle.Bold),
                UseMnemonic = false
            };

            var iconBox = new Panel
            {
                Location = new Point(14, 26),
                Size = new Size(22, 22),
                BackColor = Color.FromArgb(20, 96, 165, 250)
            };
            iconBox.Paint += (_, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(40, 96, 165, 250), 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, iconBox.Width - 1, iconBox.Height - 1);
            };
            iconBox.Controls.Add(new Label
            {
                Text = def.Icon,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.AccentGlow,
                Font = new Font(Theme.IconFont, 9.5f),
                UseMnemonic = false
            });

            var titleLbl = new Label
            {
                Text = def.Title,
                Location = new Point(42, 28),
                Size = new Size(264, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Theme.TextMain,
                Font = new Font(Theme.GlobalFont, 9, FontStyle.Bold),
                AutoEllipsis = true,
                UseMnemonic = false
            };
            var descLbl = new Label
            {
                Text = def.Description,
                Location = new Point(14, 54),
                Size = new Size(292, 56),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Theme.TextMuted,
                Font = new Font(Theme.GlobalFontText, 8),
                AutoEllipsis = true,
                UseMnemonic = false
            };

            card.Controls.AddRange(new Control[] { tagLbl, iconBox, titleLbl, descLbl });

            var entry = new CardEntry { Def = def, Panel = card };

            if (def.IsToggle)
            {
                var toggle = new Win11ToggleSwitch
                {
                    Location = new Point(198, 114),
                    Size = new Size(110, 26),
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                    AccentColor = Theme.Accent,
                    OffFillColor = Theme.SidebarActive,
                    OffBorderColor = Theme.CardBorder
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
                entry.Toggle = toggle;
                card.Controls.Add(toggle);
            }
            else
            {
                var btn = new Win11Button
                {
                    Text = "APPLY",
                    Size = new Size(88, 28),
                    Location = new Point(218, 114),
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                    CornerRadius = 5,
                    NormalBackColor = Theme.SidebarActive,
                    HoverBackColor = Theme.Accent,
                    NormalBorderColor = Theme.CardBorder,
                    HoverBorderColor = Theme.AccentGlow,
                    Font = new Font(Theme.GlobalFont, 7.5f, FontStyle.Bold)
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
                            btn.Text = ok ? "DONE" : "ERROR";
                            btn.NormalBackColor = ok ? Theme.Success : Theme.Danger;
                            btn.ForeColor = Color.White;
                        });
                    }
                };
                card.Controls.Add(btn);
            }

            flow.Controls.Add(card);
            _allCards.Add(entry);
        }

        private bool RunTaskAsync(string title, Action<ActionContext> action, Control triggerCtrl, Action<bool> onComplete)
        {
            if (_isExecuting)
            {
                MessageBox.Show(
                    this,
                    $"Another servicing or optimization task is currently running ({_currentRunningTask}).\nPlease wait for it to complete.",
                    "Operation in Progress",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return false;
            }

            _isExecuting = true;
            _currentRunningTask = title;
            if (triggerCtrl != null && !triggerCtrl.IsDisposed)
            {
                triggerCtrl.Enabled = false;
                if (triggerCtrl is Win11Button b)
                {
                    b.Text = "RUNNING...";
                    b.NormalBackColor = Theme.Warning;
                    b.ForeColor = Color.Black;
                }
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
                        if (triggerCtrl != null && !triggerCtrl.IsDisposed)
                            triggerCtrl.Enabled = true;
                        onComplete?.Invoke(ok);
                    }));
                }
                catch { }
            });

            return true;
        }

        private void RefreshToggleStatesAsync()
        {
            var toggles = _allCards.Where(c => c.Def.IsToggle && c.Def.CheckState != null).ToList();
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

        private void ExportProfile(Win11Button btn)
        {
            try
            {
                ExpandConsole();
                string path = Path.Combine(SystemHelpers.GetDesktopPath(), $"AdminWorks_Profile_{DateTime.Now:yyyyMMdd_HHmmss}.json");
                var data = new Dictionary<string, bool>();
                foreach (var entry in _allCards.Where(c => c.Def.IsToggle))
                {
                    bool state = false;
                    try { state = entry.Def.CheckState(); } catch { }
                    data[entry.Def.Title] = state;
                }
                string json = new JavaScriptSerializer().Serialize(data);
                File.WriteAllText(path, json, Encoding.UTF8);
                WriteLog($"Tweak profile successfully exported to: {path}", LogLevel.Success);
                btn.Text = "DONE";
                btn.NormalBackColor = Theme.Success;
                btn.ForeColor = Color.White;
            }
            catch (Exception ex)
            {
                WriteLog($"Profile export failed: {ex.Message}", LogLevel.Error);
                btn.Text = "ERROR";
                btn.NormalBackColor = Theme.Danger;
                btn.ForeColor = Color.White;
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
                ExpandConsole();
                string desk = SystemHelpers.GetDesktopPath();
                var file = new DirectoryInfo(desk)
                    .GetFiles("AdminWorks_Profile_*.json")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (file == null)
                {
                    WriteLog("No AdminWorks_Profile_*.json found on Desktop.", LogLevel.Warning);
                    return;
                }
                WriteLog($"Importing latest profile: {file.Name}...", LogLevel.Exec);
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string, bool>>(File.ReadAllText(file.FullName));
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
                    btn.Text = "DONE";
                    btn.NormalBackColor = Theme.Success;
                    btn.ForeColor = Color.White;
                    return;
                }
                btn.Enabled = false;
                btn.Text = "RUNNING...";
                btn.NormalBackColor = Theme.Warning;
                btn.ForeColor = Color.Black;
                RunImportQueue(queue, btn);
            }
            catch (Exception ex)
            {
                WriteLog($"Profile import failed: {ex.Message}", LogLevel.Error);
                btn.Enabled = true;
                btn.Text = "ERROR";
                btn.NormalBackColor = Theme.Danger;
                btn.ForeColor = Color.White;
            }
        }

        private void RunImportQueue(Queue<(CardEntry entry, bool desired)> queue, Win11Button btn)
        {
            if (queue.Count == 0)
            {
                WriteLog("Profile import complete.", LogLevel.Success);
                if (!btn.IsDisposed)
                {
                    btn.Enabled = true;
                    btn.Text = "DONE";
                    btn.NormalBackColor = Theme.Success;
                    btn.ForeColor = Color.White;
                }
                return;
            }

            var (entry, desired) = queue.Dequeue();
            WriteLog($"Applying profile: {entry.Def.Title} -> {(desired ? "ENABLED" : "DISABLED")}", LogLevel.Info);
            bool started = RunTaskAsync(entry.Def.Title, desired ? entry.Def.Enable : entry.Def.Disable, entry.Toggle, ok =>
            {
                if (ok)
                {
                    entry.IsActive = desired;
                    entry.Toggle?.SetCheckedSilently(desired);
                }
                RunImportQueue(queue, btn);
            });
            if (!started && !btn.IsDisposed)
            {
                btn.Enabled = true;
                btn.Text = "APPLY";
                btn.NormalBackColor = Theme.SidebarActive;
                btn.ForeColor = Color.White;
            }
        }

        private void SelectTab(string tabId)
        {
            _currentTabId = tabId;
            if (!string.Equals(_searchBox.Text, Theme.SearchPlaceholder, StringComparison.Ordinal))
            {
                _searchBox.Text = Theme.SearchPlaceholder;
                _searchBox.ForeColor = Theme.TextSubtle;
            }
            foreach (var kv in _categoryPanels) kv.Value.Visible = kv.Key == tabId;
            foreach (var entry in _allCards) entry.Panel.Visible = true;
            foreach (var kv in _sidebarItems)
            {
                bool active = kv.Key == tabId;
                kv.Value.Panel.BackColor = active ? Theme.SidebarActive : Theme.Sidebar;
                kv.Value.Indicator.Visible = active;
                kv.Value.Icon.ForeColor = active ? Theme.AccentGlow : Theme.TextMuted;
                kv.Value.Text.ForeColor = active ? Color.White : Theme.TextMuted;
            }
            UpdateResponsiveLayout();
        }

        private void ResetSearch()
        {
            _searchBox.Text = Theme.SearchPlaceholder;
            _searchBox.ForeColor = Theme.TextSubtle;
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
                foreach (var kv in _sidebarItems)
                {
                    int total = _tabs.First(t => t.Id == kv.Key).Cards.Count;
                    kv.Value.Badge.Text = total.ToString();
                    kv.Value.Badge.ForeColor = Theme.TextSubtle;
                    bool active = kv.Key == _currentTabId;
                    kv.Value.Panel.BackColor = active ? Theme.SidebarActive : Theme.Sidebar;
                    kv.Value.Indicator.Visible = active;
                    kv.Value.Icon.ForeColor = active ? Theme.AccentGlow : Theme.TextMuted;
                    kv.Value.Text.ForeColor = active ? Color.White : Theme.TextMuted;
                }
                UpdateResponsiveLayout();
                return;
            }

            string firstMatchTab = null;
            var counts = new Dictionary<string, int>();
            foreach (var tab in _tabs)
            {
                int matchCount = 0;
                foreach (var ctrl in _categoryPanels[tab.Id].Controls)
                {
                    var cardEntry = _allCards.FirstOrDefault(e => e.Panel == ctrl);
                    if (cardEntry == null) continue;
                    bool match =
                        cardEntry.Def.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cardEntry.Def.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cardEntry.Def.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    cardEntry.Panel.Visible = match;
                    if (match) matchCount++;
                }
                counts[tab.Id] = matchCount;
                if (matchCount > 0 && firstMatchTab == null) firstMatchTab = tab.Id;
            }

            string targetTab = _currentTabId;
            if (counts[targetTab] == 0 && firstMatchTab != null)
            {
                targetTab = firstMatchTab;
                _currentTabId = targetTab;
            }

            foreach (var kv in _categoryPanels) kv.Value.Visible = kv.Key == targetTab;
            int totalMatched = counts.Values.Sum();
            _searchCountLbl.Text = $"{totalMatched} found";
            _searchCountLbl.Visible = true;

            foreach (var kv in _sidebarItems)
            {
                int n = counts[kv.Key];
                kv.Value.Badge.Text = n.ToString();
                kv.Value.Badge.ForeColor = n > 0 ? Theme.AccentGlow : Theme.TextSubtle;
                kv.Value.Icon.ForeColor = n > 0 ? Theme.AccentGlow : Theme.TextSubtle;
                kv.Value.Text.ForeColor = n > 0 ? Color.White : Theme.TextSubtle;
                bool active = kv.Key == targetTab;
                kv.Value.Panel.BackColor = active ? Theme.SidebarActive : Theme.Sidebar;
                kv.Value.Indicator.Visible = active;
            }
            UpdateResponsiveLayout();
        }

        private void UpdateResponsiveLayout()
        {
            if (_viewContainer.ClientSize.Width <= 100) return;
            int sbWidth = Math.Max(18, SystemInformation.VerticalScrollBarWidth);
            int availWidth = Math.Max(280, _viewContainer.ClientSize.Width - 32 - sbWidth);
            int cols = Math.Min(16, Math.Max(1, availWidth / 330));
            int targetWidth = (availWidth / cols) - 12;
            if (targetWidth < 280 && cols > 1)
            {
                cols--;
                targetWidth = (availWidth / cols) - 12;
            }
            targetWidth = Math.Max(280, targetWidth);

            if (_categoryPanels.TryGetValue(_currentTabId, out var panel))
            {
                panel.SuspendLayout();
                panel.HorizontalScroll.Enabled = false;
                panel.HorizontalScroll.Visible = false;
                panel.HorizontalScroll.Maximum = 0;
                foreach (Control ctrl in panel.Controls)
                {
                    if (Equals(ctrl.Tag, "Banner")) { ctrl.Width = availWidth; ctrl.Height = 34; }
                    else if (ctrl is Win11CardPanel) ctrl.Width = targetWidth;
                }
                panel.ResumeLayout(true);
                try
                {
                    NativeMethods.SetWindowTheme(panel.Handle, "DarkMode_Explorer", null);
                    NativeMethods.ShowScrollBar(panel.Handle, 0, false);
                }
                catch { }
            }
        }

        private void ExpandConsole()
        {
            if (_logContainer.Height <= 40)
            {
                _logContainer.Height = 180;
                _btnToggleDrawer.Text = "COLLAPSE";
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
                              level == LogLevel.Error ? Theme.Danger :
                              level == LogLevel.Exec ? Theme.AccentGlow : Theme.TextMuted;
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

        private void UpdateTelemetry()
        {
            try
            {
                if (_cpuCounter != null)
                {
                    int cpu = (int)Math.Max(0, Math.Min(100, Math.Round(_cpuCounter.NextValue())));
                    _statCpu.Text = $"{cpu}% Utilization";
                    _meterCpu.Value = cpu;
                    _meterCpu.FillColor = cpu > 85 ? Theme.Danger : cpu > 60 ? Theme.Warning : Theme.Accent;
                }

                var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX)) };
                if (NativeMethods.GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
                {
                    double totGb = mem.ullTotalPhys / (1024d * 1024 * 1024);
                    double availGb = mem.ullAvailPhys / (1024d * 1024 * 1024);
                    double usedGb = totGb - availGb;
                    int pct = Math.Max(0, Math.Min(100, (int)((usedGb / totGb) * 100)));
                    _statRam.Text = $"{usedGb:0.0} / {totGb:0.0} GB";
                    _meterRam.Value = pct;
                    _meterRam.FillColor = pct > 90 ? Theme.Danger : pct > 75 ? Theme.Warning : Theme.AccentGlow;
                }

                var drive = new DriveInfo("C");
                if (drive.IsReady && drive.TotalSize > 0)
                {
                    double freeGb = drive.AvailableFreeSpace / (1024d * 1024 * 1024);
                    double totGb = drive.TotalSize / (1024d * 1024 * 1024);
                    double usedGb = totGb - freeGb;
                    int pct = Math.Max(0, Math.Min(100, (int)((usedGb / totGb) * 100)));
                    _statDisk.Text = $"{freeGb:0.0} GB Free ({totGb:0.0} GB)";
                    _meterDisk.Value = pct;
                    _meterDisk.FillColor = pct > 90 ? Theme.Danger : Theme.Success;
                }

                if (!_lastBootTime.HasValue) _lastBootTime = SystemHelpers.GetLastBootTime();
                if (_lastBootTime.HasValue)
                {
                    TimeSpan up = DateTime.Now - _lastBootTime.Value;
                    _statUp.Text = $"{up.Days}d {up.Hours}h {up.Minutes}m";
                }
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
                string cleanCur = Regex.Replace(Regex.Replace(Program.AppVersion, @"^[^\d]*", ""), @"[^\d\.]", "");
                if (!Version.TryParse(cleanLatest, out var vLatest) || !Version.TryParse(cleanCur, out var vCur)) return;

                bool hasNewer = vCur.Build < 0
                    ? new Version(vLatest.Major, vLatest.Minor) > new Version(vCur.Major, vCur.Minor)
                    : vLatest > vCur;

                if (hasNewer && !IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        _badgePro.Visible = false;
                        _updateBadge.Text = latestTag.Length <= 7 ? latestTag : "UPDATE";
                        _updateBadge.Visible = true;
                        _upTip.SetToolTip(_updateBadge, $"Update {latestTag} available on GitHub! Click to view.");
                        WriteLog($"New update available on GitHub: {latestTag}", LogLevel.Success);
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
                WriteLog("Console cleared via shortcut.", LogLevel.Info);
                e.SuppressKeyPress = true;
            }
            else if (e.Control && (e.KeyCode == Keys.Oemtilde || e.KeyCode == Keys.J))
            {
                _btnToggleDrawer.PerformClick();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape && _searchBox.Text != Theme.SearchPlaceholder)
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
                    $"A system task ({_currentRunningTask}) is currently running.\n\nClosing AdminWorks now may interrupt system changes. Exit anyway?",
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
            _cpuCounter?.Dispose();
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
