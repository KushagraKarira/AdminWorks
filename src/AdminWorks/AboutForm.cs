using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace AdminWorks
{
    internal sealed class AboutForm : Form
    {
        public AboutForm(Action onCheckUpdates)
        {
            Text = "About AdminWorks Pro";
            Size = new Size(560, 340);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.TextMain;
            Font = Theme.NavFont;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            try
            {
                int dark = Theme.IsDark ? 1 : 0;
                NativeMethods.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                int rounded = 2;
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
            }
            catch { }

            var asmVer = Assembly.GetExecutingAssembly().GetName().Version;
            string versionText = (asmVer != null && asmVer.Revision > 0)
                ? $"v{Program.AppVersion} (Build {asmVer.Revision})"
                : $"v{Program.AppVersion}";

            var card = new Panel
            {
                Location = new Point(20, 18),
                Size = new Size(504, 224),
                BackColor = Theme.Card
            };
            card.Paint += (_, e) =>
            {
                using (var pen = new Pen(Theme.CardBorder, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };

            var iconLbl = new Label
            {
                Text = Icons.Bolt,
                Location = new Point(20, 20),
                Size = new Size(40, 40),
                Font = Theme.IconBannerFont,
                ForeColor = Theme.Accent,
                BackColor = Theme.Card,
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            var titleLbl = new Label
            {
                Text = "AdminWorks Pro",
                Location = new Point(68, 18),
                AutoSize = true,
                Font = Theme.BannerTitleFont,
                ForeColor = Theme.TextMain,
                BackColor = Theme.Card,
                UseMnemonic = false
            };

            var verLbl = new Label
            {
                Text = versionText,
                Location = new Point(70, 44),
                AutoSize = true,
                Font = Theme.SubFont,
                ForeColor = Theme.Accent,
                BackColor = Theme.Card,
                UseMnemonic = false
            };

            var descLbl = new Label
            {
                Text = "Native C# Windows 11 Administration & Optimization Suite",
                Location = new Point(22, 74),
                Size = new Size(460, 22),
                Font = Theme.CardDescFont,
                ForeColor = Theme.TextMuted,
                BackColor = Theme.Card,
                UseMnemonic = false
            };

            var divider = new Panel
            {
                Location = new Point(22, 102),
                Size = new Size(460, 1),
                BackColor = Theme.Divider
            };

            var authorRow = CreateInlineRow(22, 118, 460);
            authorRow.Controls.Add(CreateInlineText($"Made by {Program.AuthorName} (", Theme.TextMain));
            authorRow.Controls.Add(CreateLink(Program.AuthorDomain, Program.AuthorUrl));
            authorRow.Controls.Add(CreateInlineText(")", Theme.TextMain));

            var repoRow = CreateInlineRow(22, 144, 460);
            repoRow.Controls.Add(CreateInlineText("Repository: ", Theme.TextSubtle));
            repoRow.Controls.Add(CreateLink(Program.RepoUrl, Program.RepoUrl));

            var relRow = CreateInlineRow(22, 170, 460);
            relRow.Controls.Add(CreateInlineText("Releases: ", Theme.TextSubtle));
            relRow.Controls.Add(CreateLink(Program.ReleasesUrl, Program.ReleasesUrl));

            var updateNote = new Label
            {
                Text = "Updates download from GitHub Releases with SHA-256 checksum verification.",
                Location = new Point(22, 196),
                Size = new Size(460, 20),
                Font = Theme.SubFont,
                ForeColor = Theme.TextSubtle,
                BackColor = Theme.Card,
                UseMnemonic = false
            };

            card.Controls.AddRange(new Control[]
            {
                iconLbl, titleLbl, verLbl, descLbl, divider,
                authorRow, repoRow, relRow, updateNote
            });

            var btnUpdate = new Win11Button
            {
                Text = "Check for Updates",
                Size = new Size(146, 32),
                Location = new Point(20, 256),
                CornerRadius = 4,
                IsAccent = true,
                SurfaceBackColor = Theme.Bg
            };
            btnUpdate.Click += (_, __) =>
            {
                Close();
                onCheckUpdates?.Invoke();
            };

            var btnClose = new Win11Button
            {
                Text = "Close",
                Size = new Size(92, 32),
                Location = new Point(432, 256),
                CornerRadius = 4,
                SurfaceBackColor = Theme.Bg
            };
            btnClose.Click += (_, __) => Close();

            AcceptButton = btnClose;
            CancelButton = btnClose;

            Controls.AddRange(new Control[] { card, btnUpdate, btnClose });
        }

        private static FlowLayoutPanel CreateInlineRow(int x, int y, int width)
        {
            return new FlowLayoutPanel
            {
                Location = new Point(x, y),
                Size = new Size(width, 22),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Theme.Card
            };
        }

        private static Label CreateInlineText(string text, Color color)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                Font = Theme.CardDescFont,
                ForeColor = color,
                BackColor = Theme.Card,
                UseMnemonic = false
            };
        }

        private static LinkLabel CreateLink(string text, string url)
        {
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = true,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                Font = Theme.CardDescFont,
                BackColor = Theme.Card,
                LinkColor = Theme.Accent,
                ActiveLinkColor = Theme.AccentHover,
                VisitedLinkColor = Theme.Accent,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Cursor = Cursors.Hand
            };
            link.LinkClicked += (_, __) => SystemHelpers.ShellOpen(url);
            return link;
        }
    }
}
