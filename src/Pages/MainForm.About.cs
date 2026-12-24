using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        Panel BuildAboutPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = false };
            aboutScrollHost = new SmoothScrollContainer { Dock = DockStyle.Fill, BackColor = Theme.Current.BgMain };
            Panel body = aboutScrollHost.Content;

            Panel cardDesc = RegisterCard(Theme.CreateCard(16));
            cardDesc.Dock = DockStyle.Top;
            cardDesc.Height = 200;

            PictureBox logo = new PictureBox
            {
                Location = new Point(16, 16),
                Size = new Size(52, 52),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Image = AppIcons.GetBrandBitmap(52)
            };
            picAboutLogo = logo;
            cardDesc.Controls.Add(logo);
            cardDesc.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Zapret Manager  v" + SelfUpdater.CurrentVersion,
                Font = new Font("Segoe UI Semibold", 13.5f),
                Location = new Point(80, 16),
                AutoSize = true
            }));
            cardDesc.Controls.Add(RegisterSecondary(new Label
            {
                Text = "GUI для Flowseal/zapret-discord-youtube",
                Font = new Font("Segoe UI", 9.2f),
                Location = new Point(81, 44),
                AutoSize = true
            }));
            Label lblAboutDesc = RegisterSecondary(new Label
            {
                Text = "Программа упрощает установку и обновление версий Zapret, изолированный подбор лучшей стратегии без разрыва сети, мониторинг пинга Discord / YouTube в реальном времени, удобное управление списками доменов и работу со службой Windows.",
                Font = new Font("Segoe UI", 9f),
                Location = new Point(16, 82),
                Size = new Size(680, 56)
            });
            cardDesc.Controls.Add(lblAboutDesc);
            cardDesc.Resize += delegate
            {
                lblAboutDesc.Width = Math.Max(S(200), cardDesc.ClientSize.Width - S(32));
            };

            LinkLabel lnkRepo = RegisterLink(new LinkLabel
            {
                Text = "Репозиторий Zapret Manager: " + SelfUpdater.RepoUrl,
                Location = new Point(16, 142),
                AutoSize = true,
                Font = new Font("Segoe UI", 9f)
            });
            lnkRepo.LinkClicked += delegate { OpenUrl(SelfUpdater.RepoUrl); };
            cardDesc.Controls.Add(lnkRepo);

            LinkLabel lnkFlow = RegisterLink(new LinkLabel
            {
                Text = "Оригинальный zapret-discord-youtube (Flowseal): " + Zapret.RepoUrl,
                Location = new Point(16, 166),
                AutoSize = true,
                Font = new Font("Segoe UI", 9f)
            });
            lnkFlow.LinkClicked += delegate { OpenUrl(Zapret.RepoUrl); };
            cardDesc.Controls.Add(lnkFlow);

            Panel spacer = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardFeedback = RegisterCard(Theme.CreateCard(16));
            cardFeedback.Dock = DockStyle.Top;
            cardFeedback.Height = 206;

            cardFeedback.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Обратная связь",
                Font = new Font("Segoe UI Semibold", 10.8f),
                Location = new Point(16, 14),
                AutoSize = true
            }));

            aboutFeedbackIcons.Clear();
            Func<GlyphKind, int, Action, string, PictureBox> addFeedbackIcon = delegate(GlyphKind kind, int y, Action onClick, string tipText)
            {
                PictureBox pb = new PictureBox
                {
                    Location = new Point(16, y),
                    Size = new Size(18, 18),
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Theme.Current.BgCard,
                    Cursor = Cursors.Hand,
                    Tag = kind,
                    Image = AppIcons.RenderGlyph(kind, 18, Theme.Current.Accent)
                };
                pb.Click += delegate { if (onClick != null) onClick(); };
                if (sidebarTip != null && !string.IsNullOrEmpty(tipText)) sidebarTip.SetToolTip(pb, tipText);
                aboutFeedbackIcons.Add(pb);
                cardFeedback.Controls.Add(pb);
                return pb;
            };

            Func<Button, string, string, Button> makeCompactCopyBtn = delegate(Button btn, string valueToCopy, string tipText)
            {
                btn.Size = new Size(28, 26);
                if (btn is ModernButton mb) { mb.LeadingGlyph = GlyphKind.Copy; mb.AccentGlyph = true; }
                if (sidebarTip != null) sidebarTip.SetToolTip(btn, tipText);
                btn.Click += delegate
                {
                    CopyTextToClipboard(valueToCopy);
                    if (btn is ModernButton mbOk)
                    {
                        mbOk.LeadingGlyph = GlyphKind.Check;
                        System.Windows.Forms.Timer resetT = new System.Windows.Forms.Timer { Interval = 1200 };
                        resetT.Tick += delegate
                        {
                            resetT.Stop();
                            resetT.Dispose();
                            if (!btn.IsDisposed) mbOk.LeadingGlyph = GlyphKind.Copy;
                        };
                        resetT.Start();
                    }
                };
                return btn;
            };

            string tgUrl = "https://t.me/younghearted";
            string issuesUrl = SelfUpdater.RepoUrl + "/issues";

            addFeedbackIcon(GlyphKind.TelegramPlane, 55, () => OpenUrl(tgUrl), "Открыть Telegram @younghearted");
            Label lblTgKey = RegisterSecondary(new Label { Text = "Telegram:", Location = new Point(42, 54), Size = new Size(142, 22), Font = new Font("Segoe UI Semibold", 9.2f), Cursor = Cursors.Hand });
            lblTgKey.Click += delegate { OpenUrl(tgUrl); };
            cardFeedback.Controls.Add(lblTgKey);
            LinkLabel lnkTg = RegisterLink(new LinkLabel { Text = "@younghearted", Location = new Point(190, 54), AutoSize = true, Font = new Font("Segoe UI", 9.5f) });
            lnkTg.LinkClicked += delegate { OpenUrl(tgUrl); };
            Button btnCopyTg = makeCompactCopyBtn(RegisterButton(Theme.CreateButton("")), "@younghearted", "Скопировать @younghearted");
            cardFeedback.Controls.Add(lnkTg);
            cardFeedback.Controls.Add(btnCopyTg);

            addFeedbackIcon(GlyphKind.DiscordMascot, 95, () => CopyTextToClipboard("beastieya"), "Скопировать тег Discord: beastieya");
            Label lblDsKey = RegisterSecondary(new Label { Text = "Discord:", Location = new Point(42, 94), Size = new Size(142, 22), Font = new Font("Segoe UI Semibold", 9.2f), Cursor = Cursors.Hand });
            lblDsKey.Click += delegate { CopyTextToClipboard("beastieya"); };
            cardFeedback.Controls.Add(lblDsKey);
            LinkLabel lnkDs = RegisterLink(new LinkLabel { Text = "beastieya", Location = new Point(190, 94), AutoSize = true, Font = new Font("Segoe UI", 9.5f) });
            lnkDs.LinkClicked += delegate { CopyTextToClipboard("beastieya"); };
            if (sidebarTip != null) sidebarTip.SetToolTip(lnkDs, "Нажмите, чтобы скопировать тег Discord");
            Button btnCopyDs = makeCompactCopyBtn(RegisterButton(Theme.CreateButton("")), "beastieya", "Скопировать beastieya");
            cardFeedback.Controls.Add(lnkDs);
            cardFeedback.Controls.Add(btnCopyDs);

            addFeedbackIcon(GlyphKind.Help, 135, () => OpenUrl(issuesUrl), "Открыть GitHub Issues");
            Label lblFaqKey = RegisterSecondary(new Label { Text = "Вопрос-ответ / Баги:", Location = new Point(42, 134), Size = new Size(142, 22), Font = new Font("Segoe UI Semibold", 9.2f), Cursor = Cursors.Hand });
            lblFaqKey.Click += delegate { OpenUrl(issuesUrl); };
            cardFeedback.Controls.Add(lblFaqKey);
            LinkLabel lnkIssues = RegisterLink(new LinkLabel { Text = "Beastiesss/ZapretManager/issues", Location = new Point(190, 134), AutoSize = true, Font = new Font("Segoe UI", 9.2f) });
            lnkIssues.LinkClicked += delegate { OpenUrl(issuesUrl); };
            cardFeedback.Controls.Add(lnkIssues);

            Label lblFeedbackNote = RegisterSecondary(new Label
            {
                Text = "Если нашли баг, есть идея по улучшению или вопрос — пишите в Telegram, Discord или создавайте тикет в GitHub Issues.",
                Location = new Point(16, 170),
                Size = new Size(680, 32),
                Font = new Font("Segoe UI", 8.5f)
            });
            cardFeedback.Controls.Add(lblFeedbackNote);

            btnCatPaw = new CatPawButton { Size = new Size(34, 30) };
            if (sidebarTip != null) sidebarTip.SetToolTip(btnCatPaw, "Потыкай лапку");

            catBox = new CatBoxControl { Size = new Size(176, 114), Visible = false };
            btnCatPaw.PawActivated += delegate { if (catBox != null) catBox.RevealBox(); };
            cardFeedback.Controls.Add(btnCatPaw);
            cardFeedback.Controls.Add(catBox);

            cardFeedback.Resize += delegate
            {
                int pad = S(14);
                btnCopyTg.Location = new Point(lnkTg.Right + S(8), S(50));
                btnCopyDs.Location = new Point(lnkDs.Right + S(8), S(90));
                btnCatPaw.Location = new Point(cardFeedback.ClientSize.Width - btnCatPaw.Width - pad, S(12));
                catBox.Location = new Point(Math.Max(S(290), cardFeedback.ClientSize.Width - catBox.Width - pad), S(48));
                lblFeedbackNote.Width = Math.Max(S(200), cardFeedback.ClientSize.Width - S(32));
            };

            Panel spacerHelp = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardHelp = RegisterCard(Theme.CreateCard(16));
            cardHelp.Dock = DockStyle.Top;
            cardHelp.Height = 96;

            Label lblHelpTitle = RegisterPrimary(new Label
            {
                Text = "Нужна помощь с настройкой?",
                Font = new Font("Segoe UI Semibold", 10.6f),
                Location = new Point(16, 16),
                AutoSize = true
            });
            Label lblHelpSub = RegisterSecondary(new Label
            {
                Text = "Все частые вопросы (YouTube, Discord, голос 5000 мс, добавление своих сайтов, игры, антивирус и 5 тем оформления) вынесены в отдельный раздел «Помощь и FAQ» с поиском и подсветкой кнопок.",
                Font = new Font("Segoe UI", 8.8f),
                Location = new Point(16, 44),
                Size = new Size(490, 38)
            });
            Button btnGoHelp = RegisterButton(Theme.CreateButton("Открыть «Помощь и FAQ»", primary: true));
            btnGoHelp.Size = new Size(204, 34);
            btnGoHelp.Click += delegate { SwitchPage(7); };

            cardHelp.Controls.Add(lblHelpTitle);
            cardHelp.Controls.Add(lblHelpSub);
            cardHelp.Controls.Add(btnGoHelp);
            cardHelp.Resize += delegate
            {
                int rightX = Math.Max(S(360), cardHelp.ClientSize.Width - btnGoHelp.Width - S(16));
                btnGoHelp.Location = new Point(rightX, S(30));
                lblHelpSub.Width = Math.Max(S(220), rightX - S(32));
            };

            body.Controls.Add(cardHelp);
            body.Controls.Add(spacerHelp);
            body.Controls.Add(cardFeedback);
            body.Controls.Add(spacer);
            body.Controls.Add(cardDesc);
            page.Controls.Add(aboutScrollHost);
            return page;
        }

        void RefreshAboutFeedbackIcons()
        {
            Color acc = Theme.Current.Accent;
            for (int i = 0; i < aboutFeedbackIcons.Count; i++)
            {
                PictureBox pb = aboutFeedbackIcons[i];
                if (pb == null || pb.IsDisposed || !(pb.Tag is GlyphKind kind)) continue;
                Image old = pb.Image;
                pb.BackColor = Theme.Current.BgCard;
                pb.Image = AppIcons.RenderGlyph(kind, 18, acc);
                if (old != null) old.Dispose();
            }
        }
    }
}
