using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdminWorks
{
    internal sealed class StartupItem
    {
        public string Name { get; set; }
        public string Command { get; set; }
        public string Scope { get; set; }
        public bool IsFolderItem { get; set; }
        public RegistryHive Hive { get; set; }
        public string RunSubKey { get; set; }
        public string ApprovedSubKey { get; set; }
        public string FilePath { get; set; }
        public bool Enabled { get; set; }
    }

    internal sealed class StartupManagerForm : Form
    {
        private readonly ListView _listView;
        private readonly Win11Button _btnToggle;
        private readonly Win11Button _btnDelete;
        private readonly List<StartupItem> _items = new List<StartupItem>();

        public StartupManagerForm()
        {
            Text = "Startup Apps Manager";
            Size = new Size(860, 520);
            MinimumSize = new Size(680, 380);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.TextMain;
            Font = Theme.NavFont;

            try
            {
                int dark = Theme.IsDark ? 1 : 0;
                NativeMethods.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                int rounded = 2;
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
            }
            catch { }

            var header = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Theme.Bg, Padding = new Padding(18, 12, 18, 6) };
            header.Controls.Add(new Label
            {
                Text = "Startup Apps",
                Location = new Point(18, 8),
                AutoSize = true,
                Font = Theme.BannerTitleFont,
                ForeColor = Theme.TextMain
            });
            header.Controls.Add(new Label
            {
                Text = "Toggle Run-key entries via Windows StartupApproved flags (non-destructive) or remove items.",
                Location = new Point(20, 34),
                AutoSize = true,
                Font = Theme.SubFont,
                ForeColor = Theme.TextSubtle
            });

            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                MultiSelect = false,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.CardDescFont
            };
            _listView.Columns.Add("Name", 190);
            _listView.Columns.Add("Scope", 110);
            _listView.Columns.Add("Status", 80);
            _listView.Columns.Add("Command / Path", 430);
            _listView.HandleCreated += (_, __) =>
            {
                try { NativeMethods.SetWindowTheme(_listView.Handle, Theme.IsDark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
            };
            _listView.SelectedIndexChanged += (_, __) => UpdateButtons();

            var listHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 4, 18, 8), BackColor = Theme.Bg };
            listHost.Controls.Add(_listView);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Theme.Bg, Padding = new Padding(18, 10, 18, 12) };
            var btnRefresh = new Win11Button { Text = "Refresh", Size = new Size(88, 30), Location = new Point(18, 10), SurfaceBackColor = Theme.Bg };
            btnRefresh.Click += (_, __) => LoadItems();

            _btnToggle = new Win11Button { Text = "Toggle", Size = new Size(110, 30), Location = new Point(114, 10), SurfaceBackColor = Theme.Bg, Enabled = false };
            _btnToggle.Click += (_, __) => ToggleSelected();

            _btnDelete = new Win11Button { Text = "Delete", Size = new Size(88, 30), Location = new Point(232, 10), SurfaceBackColor = Theme.Bg, Enabled = false };
            _btnDelete.Click += (_, __) => DeleteSelected();

            var btnClose = new Win11Button { Text = "Close", Size = new Size(88, 30), Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(footer.Width - 106, 10), SurfaceBackColor = Theme.Bg };
            btnClose.Click += (_, __) => Close();
            footer.SizeChanged += (_, __) => btnClose.Left = footer.ClientSize.Width - btnClose.Width - 18;

            footer.Controls.AddRange(new Control[] { btnRefresh, _btnToggle, _btnDelete, btnClose });

            Controls.Add(listHost);
            Controls.Add(header);
            Controls.Add(footer);

            LoadItems();
        }

        private void LoadItems()
        {
            _items.Clear();
            _listView.Items.Clear();

            LoadRegistryRun(RegistryHive.CurrentUser, "Current User",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            LoadRegistryRun(RegistryHive.LocalMachine, "All Users",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            LoadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "User Folder",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder");
            LoadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Common Folder",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder");

            foreach (var item in _items)
            {
                var lvi = new ListViewItem(item.Name) { Tag = item };
                lvi.SubItems.Add(item.Scope);
                lvi.SubItems.Add(item.Enabled ? "Enabled" : "Disabled");
                lvi.SubItems.Add(item.Command);
                lvi.ForeColor = item.Enabled ? Theme.TextMain : Theme.TextSubtle;
                _listView.Items.Add(lvi);
            }
            UpdateButtons();
        }

        private void LoadRegistryRun(RegistryHive hive, string scope, string runKey, string approvedKey)
        {
            try
            {
                using (var baseKey = SystemHelpers.OpenBaseKey(hive))
                using (var key = baseKey.OpenSubKey(runKey, false))
                {
                    if (key == null) return;
                    foreach (string name in key.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(name)) continue;
                        string cmd = key.GetValue(name)?.ToString() ?? string.Empty;
                        bool enabled = IsApprovedEnabled(hive, approvedKey, name);
                        _items.Add(new StartupItem
                        {
                            Name = name,
                            Command = cmd,
                            Scope = scope,
                            Hive = hive,
                            RunSubKey = runKey,
                            ApprovedSubKey = approvedKey,
                            Enabled = enabled
                        });
                    }
                }
            }
            catch { }
        }

        private void LoadStartupFolder(string folder, string scope, string approvedKey)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            try
            {
                foreach (string file in Directory.GetFiles(folder))
                {
                    string name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    bool enabled = IsApprovedEnabled(scope == "User Folder" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, approvedKey, name);
                    _items.Add(new StartupItem
                    {
                        Name = name,
                        Command = file,
                        Scope = scope,
                        IsFolderItem = true,
                        Hive = scope == "User Folder" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine,
                        ApprovedSubKey = approvedKey,
                        FilePath = file,
                        Enabled = enabled
                    });
                }
            }
            catch { }
        }

        private static bool IsApprovedEnabled(RegistryHive hive, string approvedKey, string name)
        {
            object raw = SystemHelpers.GetRegValue(hive, approvedKey, name);
            if (raw is byte[] bytes && bytes.Length >= 1)
                return bytes[0] % 2 == 0; // 0x02/0x06 enabled, 0x03/0x07 disabled
            return true;
        }

        private void ToggleSelected()
        {
            if (_listView.SelectedItems.Count == 0) return;
            var item = (StartupItem)_listView.SelectedItems[0].Tag;
            bool nextEnabled = !item.Enabled;
            byte[] data = new byte[12];
            data[0] = (byte)(nextEnabled ? 0x02 : 0x03);
            if (!nextEnabled)
                BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);

            try
            {
                SystemHelpers.SetRegValue(item.Hive, item.ApprovedSubKey, item.Name, data, RegistryValueKind.Binary);
                LoadItems();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not update startup state: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void DeleteSelected()
        {
            if (_listView.SelectedItems.Count == 0) return;
            var item = (StartupItem)_listView.SelectedItems[0].Tag;
            var confirm = MessageBox.Show(this, $"Remove startup entry '{item.Name}' ({item.Scope})?", "Confirm Delete",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;

            try
            {
                if (item.IsFolderItem)
                {
                    if (File.Exists(item.FilePath)) File.Delete(item.FilePath);
                }
                else
                {
                    SystemHelpers.DeleteRegValue(item.Hive, item.RunSubKey, item.Name);
                }
                SystemHelpers.DeleteRegValue(item.Hive, item.ApprovedSubKey, item.Name);
                LoadItems();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not delete startup entry: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateButtons()
        {
            bool hasSel = _listView.SelectedItems.Count > 0;
            _btnToggle.Enabled = hasSel;
            _btnDelete.Enabled = hasSel;
            if (hasSel)
            {
                var item = (StartupItem)_listView.SelectedItems[0].Tag;
                _btnToggle.Text = item.Enabled ? "Disable" : "Enable";
            }
            else
            {
                _btnToggle.Text = "Toggle";
            }
        }
    }
}
