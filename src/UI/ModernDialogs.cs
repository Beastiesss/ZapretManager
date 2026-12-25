using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class ModernConfirmDialog : Form
    {
        public ModernConfirmDialog(string message, string title = "Zapret Manager", string yesText = "Да", string noText = "Отмена")
        {
            ThemePalette p = Theme.Current;

            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.3f);
            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            Func<int, int> sc = px => Theme.Scale(this, px);
            int width = sc(440);
            Size textSize;
            using (Font f = new Font("Segoe UI", 9.3f))
            {
                textSize = TextRenderer.MeasureText(message ?? "", f, new Size(width - sc(88), sc(320)),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            }
            int bodyH = Math.Max(sc(44), Math.Min(sc(280), textSize.Height + sc(10)));
            ClientSize = new Size(width, bodyH + sc(92));

            PictureBox pbIcon = new PictureBox
            {
                Location = new Point(sc(22), sc(22)),
                Size = new Size(sc(34), sc(34)),
                SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Color.Transparent,
                Image = AppIcons.RenderGlyph(GlyphKind.Warning, sc(26), p.Accent)
            };

            Label lblMsg = new Label
            {
                Text = message ?? "",
                Location = new Point(sc(66), sc(20)),
                Size = new Size(width - sc(86), bodyH),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9.3f)
            };

            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = sc(56),
                BackColor = p.BgSidebar,
                Padding = new Padding(sc(16), sc(11), sc(16), sc(11))
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Button btnYes = Theme.CreateButton(yesText, primary: true);
            btnYes.Size = new Size(sc(106), sc(34));
            btnYes.Location = new Point(width - sc(232), sc(11));
            btnYes.Click += delegate { DialogResult = DialogResult.Yes; Close(); };

            Button btnNo = Theme.CreateButton(noText);
            btnNo.Size = new Size(sc(106), sc(34));
            btnNo.Location = new Point(width - sc(118), sc(11));
            btnNo.Click += delegate { DialogResult = DialogResult.No; Close(); };

            footer.Controls.Add(btnYes);
            footer.Controls.Add(btnNo);

            Controls.Add(pbIcon);
            Controls.Add(lblMsg);
            Controls.Add(footer);

            AcceptButton = btnYes;
            CancelButton = btnNo;
            HandleCreated += delegate { Theme.ApplyTitleBar(this, p); };
            Theme.AttachFadeIn(this, 140);
        }

        public static bool Show(IWin32Window owner, string message, string title = "Zapret Manager")
        {
            using (ModernConfirmDialog dlg = new ModernConfirmDialog(message, title))
            {
                return dlg.ShowDialog(owner) == DialogResult.Yes;
            }
        }
    }

    public sealed class WhatsNewDialog : Form
    {
        public static readonly (string Title, string Body)[] CurrentChanges = new[]
        {
            ("Обновлённый интерфейс и плавная прокрутка 120 FPS",
             "Переработана главная панель управления, добавлена плавная прокрутка с аккуратными тонкими ползунками во всех разделах, выдвижное боковое меню с затемнением, векторные иконки на всех кнопках и выбор автозапуска в мастере настройки."),
            ("Новые «Списки доменов» с иконками и пингом",
             "Популярные сервисы оформлены карточками с переключателями, быстрым поиском, подгрузкой фирменных иконок, проверкой доступности каждого сайта и плавным перетаскиванием мышкой."),
            ("Раздел «Помощь и FAQ» с поиском и подсветкой",
             "Справочник частых проблем простым языком: введите свой вопрос, и программа подскажет решение с кнопками быстрого перехода и подсветкой нужной настройки."),
            ("Умный «Терминал» и экспорт проблем",
             "Живой поток событий с расшифровкой сетевых сбоев, нумерацией строк, цветовым выделением ошибок, простым и расширенным режимами, а также выгрузкой выбранного фрагмента лога с пояснением в ZIP, TXT или JSON."),
            ("Свои пресеты тем, цвет фона и плавные переходы",
             "Настройка цвета фона и акцента пипеткой с защитой читаемости, сохранение собственных пресетов, плавное переключение тем и цветов без мерцания, а также экспорт сборок Zapret в ZIP-архив.")
        };

        public const string BuiltInReleaseNotes =
            "## Что нового в 2.6.1.1\n" +
            "---\n" +
            "- **Новый главный экран в стиле Happ.** Слева собраны «Параметры обхода» с выбором стратегии и автоприменением настроек, справа — минималистичная кнопка включения с живым таймером работы и выбором режима (Процесс / Служба).\n" +
            "- **Барабан «Конфигурации» и быстрые действия.** Быстрый список лучших конфигураций с плавной 120 FPS прокруткой и затуханием краёв, а также анимированные кнопки «Перезапуск» и «Пинг» по бокам и объединённый «Мастер настройки».\n" +
            "- **Плавные 120 FPS переходы между вкладками.** Переключение разделов меню теперь сопровождается вертикальной прокруткой окна с мягким замедлением и без рывков.\n" +
            "- **Анимации состояния и точная проверка 4-значных версий.** Добавлены пульсирующие волны у активной кнопки включения, вращающаяся подсветка кнопок пинга и перезапуска, а также корректная работа обновлений для версий формата 2.6.1.1.";

        public static string ResolveCurrentReleaseNotes(string explicitNotes = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitNotes))
                return explicitNotes;
            string cached = SelfUpdater.TryGetCachedReleaseNotes(SelfUpdater.CurrentVersion);
            if (!string.IsNullOrWhiteSpace(cached))
                return cached;
            return BuiltInReleaseNotes;
        }

        internal static SmoothScrollContainer BuildReleaseNotesPanel(string rawMarkdown, int width, int height, ThemePalette p, Color accentCol, int maxAutoHeight = 0)
        {
            string formatted = UpdateDropdownPopup.FormatReleaseNotes(rawMarkdown);
            if (string.IsNullOrWhiteSpace(formatted))
                formatted = "Описание изменений доступно на странице релиза GitHub.";

            SmoothScrollContainer listPanel = new SmoothScrollContainer
            {
                Size = new Size(width, height),
                BackColor = p.BgCard,
                BottomPadding = 8
            };
            listPanel.RefreshTheme(p.BgCard);
            Panel content = listPanel.Content;

            Font fHead = new Font("Segoe UI Semibold", 9.3f);
            Font fBody = new Font("Segoe UI", 8.5f);
            listPanel.Disposed += delegate
            {
                fHead.Dispose();
                fBody.Dispose();
            };

            Func<int, int> sc = px => Theme.Scale(listPanel, px);
            int contentW = Math.Max(sc(140), width - sc(16));
            int cy = sc(4);
            bool firstNonEmpty = true;
            string[] lines = formatted.Split('\n');

            foreach (string rawLine in lines)
            {
                string trimmed = rawLine.Trim();
                if (trimmed.Length == 0) continue;

                if (trimmed.StartsWith("• "))
                {
                    string itemText = trimmed.Substring(2).Trim();
                    int dotSize = Math.Max(4, sc(6));
                    Panel dot = new Panel
                    {
                        Location = new Point(sc(2), cy + sc(5)),
                        Size = new Size(dotSize, dotSize),
                        BackColor = accentCol
                    };
                    dot.Paint += delegate(object s, PaintEventArgs e)
                    {
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        e.Graphics.Clear(p.BgCard);
                        using (SolidBrush br = new SolidBrush(accentCol))
                            e.Graphics.FillEllipse(br, 0, 0, Math.Max(3, dotSize - 1), Math.Max(3, dotSize - 1));
                    };

                    int itemLeft = sc(16);
                    int itemW = Math.Max(sc(80), contentW - itemLeft);
                    Size sz = TextRenderer.MeasureText(
                        itemText,
                        fBody,
                        new Size(itemW, 0),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                    int h = Math.Max(sc(18), sz.Height + sc(2));

                    Label lb = new Label
                    {
                        Text = itemText,
                        Font = fBody,
                        ForeColor = p.TextSecondary,
                        BackColor = Color.Transparent,
                        Location = new Point(itemLeft, cy),
                        Size = new Size(itemW, h)
                    };
                    lb.Click += delegate { listPanel.Focus(); };

                    content.Controls.Add(dot);
                    content.Controls.Add(lb);
                    cy += h + sc(7);
                }
                else if (firstNonEmpty || (trimmed.Length <= 64 && !trimmed.EndsWith(".")))
                {
                    int textW = Math.Max(sc(80), contentW - sc(4));
                    Size sz = TextRenderer.MeasureText(
                        trimmed,
                        fHead,
                        new Size(textW, 0),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                    int h = Math.Max(sc(20), sz.Height + sc(2));

                    Label lh = new Label
                    {
                        Text = trimmed,
                        Font = fHead,
                        ForeColor = p.TextPrimary,
                        BackColor = Color.Transparent,
                        Location = new Point(sc(2), cy),
                        Size = new Size(textW, h)
                    };
                    lh.Click += delegate { listPanel.Focus(); };

                    Panel sep = new Panel
                    {
                        Location = new Point(sc(2), cy + h + sc(4)),
                        Size = new Size(textW, Math.Max(1, sc(1))),
                        BackColor = p.Border
                    };

                    content.Controls.Add(lh);
                    content.Controls.Add(sep);
                    cy += h + sc(12);
                }
                else
                {
                    int textW = Math.Max(sc(80), contentW - sc(4));
                    Size sz = TextRenderer.MeasureText(
                        trimmed,
                        fBody,
                        new Size(textW, 0),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                    int h = Math.Max(sc(18), sz.Height + sc(2));

                    Label lb = new Label
                    {
                        Text = trimmed,
                        Font = fBody,
                        ForeColor = p.TextSecondary,
                        BackColor = Color.Transparent,
                        Location = new Point(sc(2), cy),
                        Size = new Size(textW, h)
                    };
                    lb.Click += delegate { listPanel.Focus(); };

                    content.Controls.Add(lb);
                    cy += h + sc(7);
                }

                firstNonEmpty = false;
            }

            content.Controls.Add(new Panel
            {
                Location = new Point(0, cy),
                Size = new Size(1, sc(8)),
                BackColor = Color.Transparent
            });
            int totalH = cy + sc(10);
            if (maxAutoHeight > 0)
            {
                int targetH = Math.Max(height, Math.Min(maxAutoHeight, totalH));
                listPanel.Height = targetH;
            }
            listPanel.RefreshScrollBounds();
            listPanel.Click += delegate { listPanel.Focus(); };
            return listPanel;
        }

        public WhatsNewDialog(string releaseNotesOverride = null)
        {
            ThemePalette p = Theme.Current;
            string ver = SelfUpdater.CurrentVersion;
            SuspendLayout();

            Text = "Что нового — Zapret Manager v" + ver;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            TopMost = true;
            Font = new Font("Segoe UI", 9.2f);
            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            ClientSize = new Size(560, 434);
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            PictureBox pbLogo = new PictureBox
            {
                Location = new Point(22, 18),
                Size = new Size(42, 42),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };

            Label lblTitle = new Label
            {
                Text = "Zapret Manager обновлён до v" + ver,
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Location = new Point(74, 16),
                AutoSize = true
            };

            Label lblSub = new Label
            {
                Text = "Основные нововведения и улучшения в этой версии",
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                Location = new Point(76, 42),
                AutoSize = true
            };

            Panel card = Theme.CreateCard(14);
            card.Location = new Point(20, 74);
            card.Size = new Size(520, 286);
            card.BackColor = p.BgCard;

            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = p.BgSidebar,
                Padding = new Padding(16, 11, 16, 11)
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Button btnOk = Theme.CreateButton("Отлично", primary: true);
            btnOk.Size = new Size(124, 34);
            btnOk.Location = new Point(560 - 144, 11);
            btnOk.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            footer.Controls.Add(btnOk);

            Controls.Add(pbLogo);
            Controls.Add(lblTitle);
            Controls.Add(lblSub);
            Controls.Add(card);
            Controls.Add(footer);

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            pbLogo.Image = AppIcons.GetBrandBitmap(Math.Max(42, pbLogo.Width));

            int padX = Theme.Scale(this, 10);
            int padY = Theme.Scale(this, 8);
            Panel notesPanel = BuildReleaseNotesPanel(
                ResolveCurrentReleaseNotes(releaseNotesOverride),
                Math.Max(Theme.Scale(this, 200), card.Width - padX * 2),
                Math.Max(Theme.Scale(this, 100), card.Height - padY * 2),
                p,
                p.Accent);
            notesPanel.Location = new Point(padX, padY);
            card.Controls.Add(notesPanel);

            AcceptButton = btnOk;
            CancelButton = btnOk;
            HandleCreated += delegate { Theme.ApplyTitleBar(this, p); Theme.ApplyNativeScrollbars(this, p); };
        }

        public static bool HasUnseen()
        {
            string curVer = SelfUpdater.CurrentVersion;
            string seenVer = Settings.Get("LastSeenWhatsNewVersion", "");
            return !string.Equals(seenVer, curVer, StringComparison.OrdinalIgnoreCase);
        }

        public static void MarkSeen()
        {
            Settings.Set("LastSeenWhatsNewVersion", SelfUpdater.CurrentVersion);
        }

        public static void ShowIfNeeded(Form owner, string releaseNotesOverride = null)
        {
            if (!HasUnseen())
                return;

            MarkSeen();
            using (WhatsNewDialog dlg = new WhatsNewDialog(releaseNotesOverride))
            {
                dlg.ShowDialog(owner);
            }
        }
    }

    public sealed class UpdateDropdownPopup : Form
    {
        const int PopupWidth = 392;
        const int StartHeight = 14;
        const double OpenDurationMs = 200.0;
        const double CloseDurationMs = 150.0;

        readonly int scaledPopupWidth;
        readonly int scaledStartHeight;
        readonly int targetHeight;
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch animClock = new Stopwatch();
        readonly Action onClosedCb;
        bool animOut;
        bool closing;
        bool closedNotified;

        public int ScaledPopupWidth { get { return scaledPopupWidth; } }

        public static string ExtractChangelogSection(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Replace("\r\n", "\n").Replace("\r", "\n");
            Match footerMatch = Regex.Match(
                s,
                @"(?im)(?:^[ \t]*[-*_]{3,}[ \t]*\n+)?^[ \t]*#{1,6}[ \t]*(?:Какой архив скачать|Проверка целостности|Важно перед запуском|Контрольные суммы|SHA-256)\b");
            if (footerMatch.Success)
                s = s.Substring(0, footerMatch.Index);
            s = Regex.Replace(s, @"(?m)^[ \t]*\|.*\|[ \t]*\n?", "");
            return s.Trim();
        }

        public static string FormatReleaseNotes(string raw)
        {
            string cleaned = ExtractChangelogSection(raw);
            if (string.IsNullOrWhiteSpace(cleaned)) return "";
            string s = cleaned;
            s = Regex.Replace(s, @"(?m)^[ \t]*#{1,6}[ \t]*", "");
            s = Regex.Replace(s, @"(?m)^[ \t]*([-*_]){3,}[ \t]*$", "");
            s = Regex.Replace(s, @"(?m)^[ \t]*[-*+][ \t]+", "• ");
            s = s.Replace("**", "").Replace("__", "").Replace("`", "");
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            return s.Trim();
        }

        public UpdateDropdownPopup(
            GitHubReleaseInfo pendingUpdate,
            Action onInstallOrCheck,
            Action<string> onOpenUrl,
            Action onClosedCallback,
            string currentVersionNotes = null)
        {
            ThemePalette p = Theme.Current;
            onClosedCb = onClosedCallback;
            bool hasUpdate = pendingUpdate != null;

            Color accentCol = hasUpdate ? p.Success : p.Accent;
            Color outerBorder = hasUpdate
                ? Color.FromArgb(
                    (p.Border.R + p.Success.R) / 2,
                    (p.Border.G + p.Success.G) / 2,
                    (p.Border.B + p.Success.B) / 2)
                : p.Border;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            TopMost = false;
            KeyPreview = true;
            BackColor = outerBorder;
            Font = new Font("Segoe UI", 9.0f);

            Func<int, int> sc = px => Theme.Scale(this, px);
            scaledPopupWidth = sc(PopupWidth);
            scaledStartHeight = sc(StartHeight);

            int bodyBottom;
            Panel contentRoot = new Panel
            {
                Location = new Point(sc(1), sc(1)),
                Width = scaledPopupWidth - sc(2),
                BackColor = p.BgCard
            };

            Panel stripe = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(scaledPopupWidth - sc(2), Math.Max(2, sc(3))),
                BackColor = accentCol
            };
            contentRoot.Controls.Add(stripe);

            Label lblTitle = new Label
            {
                Text = hasUpdate
                    ? ("Доступно обновление " + pendingUpdate.TagName)
                    : ("Zapret Manager v" + SelfUpdater.CurrentVersion),
                Font = new Font("Segoe UI Semibold", 10.6f),
                ForeColor = hasUpdate ? p.Success : p.TextPrimary,
                BackColor = Color.Transparent,
                Location = new Point(sc(14), sc(12)),
                Size = new Size(scaledPopupWidth - sc(30), sc(22)),
                AutoEllipsis = true
            };
            contentRoot.Controls.Add(lblTitle);

            string subText;
            if (hasUpdate)
            {
                subText = "Текущая версия: v" + SelfUpdater.CurrentVersion;
                if (pendingUpdate.PublishedAt > DateTime.MinValue)
                    subText += "  •  " + pendingUpdate.PublishedAt.ToLocalTime().ToString("dd.MM.yyyy");
            }
            else
            {
                subText = "Установлена актуальная версия • Что нового:";
            }

            Label lblSub = new Label
            {
                Text = subText,
                Font = new Font("Segoe UI", 8.4f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                Location = new Point(sc(14), sc(36)),
                Size = new Size(scaledPopupWidth - sc(30), sc(18)),
                AutoEllipsis = true
            };
            contentRoot.Controls.Add(lblSub);

            string notesRaw = hasUpdate
                ? pendingUpdate.ReleaseNotes
                : WhatsNewDialog.ResolveCurrentReleaseNotes(currentVersionNotes);
            int notesTop = sc(62);
            Panel notesPanel = WhatsNewDialog.BuildReleaseNotesPanel(
                notesRaw,
                scaledPopupWidth - sc(28),
                sc(180),
                p,
                accentCol,
                maxAutoHeight: sc(340));
            int notesH = notesPanel.Height;
            notesPanel.Location = new Point(sc(14), notesTop);
            contentRoot.Controls.Add(notesPanel);
            bodyBottom = notesTop + notesH;

            int footerY = bodyBottom + sc(10);
            int footerHeight = sc(52);
            Panel footer = new Panel
            {
                Location = new Point(0, footerY),
                Size = new Size(scaledPopupWidth - sc(2), footerHeight),
                BackColor = p.BgSidebar
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Button btnAction = Theme.CreateButton(hasUpdate ? "Обновить сейчас" : "Проверить обновления", primary: true);
            btnAction.Size = new Size(sc(176), sc(32));
            btnAction.Location = new Point(sc(14), sc(10));
            btnAction.Click += delegate
            {
                BeginClose();
                if (onInstallOrCheck != null) onInstallOrCheck();
            };

            Button btnReleases = Theme.CreateButton("Релизы на GitHub");
            btnReleases.Size = new Size(sc(166), sc(32));
            btnReleases.Location = new Point(sc(198), sc(10));
            btnReleases.Click += delegate
            {
                string targetUrl = (hasUpdate && !string.IsNullOrEmpty(pendingUpdate.HtmlUrl))
                    ? pendingUpdate.HtmlUrl
                    : SelfUpdater.ReleasesUrl;
                BeginClose();
                if (onOpenUrl != null) onOpenUrl(targetUrl);
            };

            footer.Controls.Add(btnAction);
            footer.Controls.Add(btnReleases);
            contentRoot.Controls.Add(footer);

            targetHeight = footerY + footerHeight + sc(2);
            contentRoot.Height = targetHeight - sc(2);
            Controls.Add(contentRoot);
            Size = new Size(scaledPopupWidth, scaledStartHeight);

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += OnAnimTick;

            Deactivate += delegate { BeginClose(); };
            HandleCreated += delegate { Theme.ApplyNativeScrollbars(this, p); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                    BeginClose();
            };
        }

        public void ShowAnimatedAt(Form owner, Point screenLocation)
        {
            if (owner != null)
            {
                Rectangle wa = Screen.FromControl(owner).WorkingArea;
                int margin = Theme.Scale(owner, 8);
                int x = Math.Max(wa.Left + margin, Math.Min(screenLocation.X, wa.Right - scaledPopupWidth - margin));
                int y = Math.Max(wa.Top + margin, Math.Min(screenLocation.Y, wa.Bottom - targetHeight - margin));
                Location = new Point(x, y);
            }
            else
            {
                Location = screenLocation;
            }

            closing = false;
            animOut = false;
            Size = new Size(scaledPopupWidth, scaledStartHeight);
            Opacity = 0.20;
            animClock.Restart();
            animTimer.Start();
            if (owner != null) Show(owner);
            else Show();
            Activate();
        }

        public void BeginClose()
        {
            if (closing || IsDisposed) return;
            closing = true;
            animOut = true;
            animClock.Restart();
            if (!animTimer.Enabled) animTimer.Start();
        }

        public void CloseImmediate()
        {
            closing = true;
            if (animTimer != null) animTimer.Stop();
            if (!IsDisposed) Close();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (!animOut)
            {
                double t = Math.Min(1.0, animClock.Elapsed.TotalMilliseconds / OpenDurationMs);
                double inv = 1.0 - t;
                double ease = 1.0 - inv * inv * inv;
                int h = Math.Max(scaledStartHeight, (int)Math.Round(scaledStartHeight + (targetHeight - scaledStartHeight) * ease));
                Height = h;
                Opacity = Math.Min(1.0, 0.20 + 0.80 * ease);
                if (t >= 1.0)
                {
                    animTimer.Stop();
                    Height = targetHeight;
                    Opacity = 1.0;
                }
            }
            else
            {
                double t = Math.Min(1.0, animClock.Elapsed.TotalMilliseconds / CloseDurationMs);
                double inv = 1.0 - t;
                double ease = inv * inv;
                int minH = Math.Max(4, Theme.Scale(this, 10));
                int h = Math.Max(minH, (int)Math.Round(minH + (targetHeight - minH) * ease));
                Height = h;
                Opacity = Math.Max(0.05, ease);
                if (t >= 1.0)
                {
                    animTimer.Stop();
                    Close();
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (animTimer != null) animTimer.Stop();
            if (!closedNotified)
            {
                closedNotified = true;
                if (onClosedCb != null)
                {
                    try { onClosedCb(); } catch { }
                }
            }
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animTimer != null) animTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    public sealed class HelpTooltipPopup : Form
    {
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x80;
        const int WM_MOUSEACTIVATE = 0x0021;
        const int MA_NOACTIVATE = 3;
        const int SW_SHOWNOACTIVATE = 4;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_SHOWWINDOW = 0x0040;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        static readonly Font TipTitleFont = new Font("Segoe UI Semibold", 9.3f);
        static readonly Font TipBodyFont = new Font("Segoe UI", 8.7f);

        readonly string titleText;
        readonly string bodyText;
        readonly Stopwatch fadeClock = new Stopwatch();
        System.Windows.Forms.Timer fadeTimer;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        public HelpTooltipPopup(string title, string body)
        {
            titleText = title ?? "";
            bodyText = body ?? "";

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Theme.Current.BgCard;
            Opacity = 0.0;

            Func<int, int> sc = px => Theme.Scale(this, px);
            int w = sc(340);
            int bodyH;
            using (Font bf = new Font("Segoe UI", 8.7f))
            {
                Size sz = TextRenderer.MeasureText(bodyText, bf, new Size(w - sc(32), sc(400)),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                bodyH = sz.Height;
            }
            Size = new Size(w, bodyH + sc(48));
        }

        public void ShowNoActivateAt(Point screenLocation)
        {
            Location = screenLocation;
            Opacity = 0.0;
            if (!IsHandleCreated) CreateHandle();
            SetWindowPos(Handle, HWND_TOPMOST, screenLocation.X, screenLocation.Y, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
            Invalidate();

            if (fadeTimer == null)
            {
                fadeTimer = new System.Windows.Forms.Timer { Interval = 16 };
                fadeTimer.Tick += delegate
                {
                    if (IsDisposed)
                    {
                        fadeTimer.Stop();
                        return;
                    }
                    double u = Math.Min(1.0, fadeClock.Elapsed.TotalMilliseconds / 110.0);
                    double inv = 1.0 - u;
                    Opacity = 1.0 - inv * inv * inv;
                    if (u >= 1.0)
                    {
                        Opacity = 1.0;
                        fadeTimer.Stop();
                    }
                };
            }
            fadeClock.Restart();
            fadeTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && fadeTimer != null)
            {
                fadeTimer.Stop();
                fadeTimer.Dispose();
                fadeTimer = null;
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Func<int, int> sc = px => Theme.Scale(this, px);

            using (SolidBrush bg = new SolidBrush(p.BgCard))
                g.FillRectangle(bg, ClientRectangle);
            using (SolidBrush bar = new SolidBrush(p.Accent))
                g.FillRectangle(bar, 0, 0, Math.Max(3, sc(4)), Height);
            using (Pen border = new Pen(p.Accent, 1f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            int padX = sc(16);
            TextRenderer.DrawText(g, titleText, TipTitleFont, new Rectangle(padX, sc(10), Math.Max(40, Width - sc(26)), sc(20)), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            int bodyTop = sc(32);
            TextRenderer.DrawText(g, bodyText, TipBodyFont, new Rectangle(padX, bodyTop, Math.Max(40, Width - padX * 2), Math.Max(sc(16), Height - sc(42))), p.TextSecondary,
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
        }
    }

    public sealed class HelpBadgeControl : Control
    {
        static readonly Font BadgeFont = new Font("Segoe UI Semibold", 8.5f);

        readonly string helpTitle;
        readonly string helpBody;
        bool hovered;
        HelpTooltipPopup popup;

        public HelpBadgeControl(string title, string body)
        {
            helpTitle = title ?? "";
            helpBody = body ?? "";
            int d = Theme.Scale(this, 20);
            Size = new Size(d, d);
            Cursor = Cursors.Help;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            base.ScaleControl(factor, specified);
            int d = Theme.Scale(this, 20);
            Size = new Size(d, d);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
            ShowPopup();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
            ClosePopup();
        }

        void ShowPopup()
        {
            ClosePopup();
            if (IsDisposed || !IsHandleCreated) return;

            popup = new HelpTooltipPopup(helpTitle, helpBody);
            int gap = Theme.Scale(this, 6);
            int margin = Theme.Scale(this, 8);
            Point pt = PointToScreen(new Point(0, Height + gap));
            Rectangle wa = Screen.FromControl(this).WorkingArea;

            int x = Math.Max(wa.Left + margin, Math.Min(pt.X, wa.Right - popup.Width - margin));
            int y = pt.Y;
            if (y + popup.Height > wa.Bottom - margin)
                y = PointToScreen(Point.Empty).Y - popup.Height - gap;
            if (y < wa.Top + margin)
                y = wa.Top + margin;

            popup.ShowNoActivateAt(new Point(x, y));
        }

        void ClosePopup()
        {
            if (popup != null)
            {
                try { popup.Close(); popup.Dispose(); } catch { }
                popup = null;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Theme.ResolveParentBg(this, p.BgCard));
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = hovered ? p.Accent : p.BgInput;
            Color borderCol = hovered ? p.Accent : p.Border;
            Color textCol = hovered ? Color.White : p.TextSecondary;

            int d = Math.Max(4, Math.Min(Width, Height) - 3);
            using (SolidBrush br = new SolidBrush(fill))
                g.FillEllipse(br, 1, 1, d, d);
            using (Pen pen = new Pen(borderCol, 1f))
                g.DrawEllipse(pen, 1, 1, d, d);

            TextRenderer.DrawText(g, "?", BadgeFont, new Rectangle(0, 0, Width, Height), textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClosePopup();
            base.Dispose(disposing);
        }
    }

    public sealed class ThemePickerOverlay : Form
    {
        static readonly Font FTitle = new Font("Segoe UI Semibold", 11.5f);
        static readonly Font FLabel = new Font("Segoe UI Semibold", 8.6f);
        static readonly Font FHex = new Font("Segoe UI", 8.2f);
        static readonly Font FBtnSm = new Font("Segoe UI Semibold", 8.5f);
        static readonly Font FBtnReg = new Font("Segoe UI", 8.5f);
        static readonly Font FApply = new Font("Segoe UI Semibold", 9.3f);
        static readonly Font FPanelHead = new Font("Segoe UI Semibold", 9.6f);
        static readonly Font FPanelSub = new Font("Segoe UI", 7.9f);
        static readonly Font FCardTitle = new Font("Segoe UI Semibold", 9.3f);
        static readonly Font FCardSub = new Font("Segoe UI", 8.0f);

        readonly Form ownerForm;
        readonly Action<AppThemeMode> onSelect;
        readonly Action<AppThemeMode, Color?, Color?> onSelectFull;
        readonly Bitmap blurredBackdrop;
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch clock = new Stopwatch();
        long lastTicks;

        readonly AppThemeMode initialMode;
        readonly Color? initialAccent;
        readonly Color? initialBackground;
        readonly int initialNeuralCount;
        readonly int initialNeuralOpacity;
        readonly int initialNeuralRadius;
        AppThemeMode selectedMode;
        Color? selectedAccent;
        Color? selectedBackground;
        int neuralCount;
        int neuralOpacity;
        int neuralRadius;
        int draggingSlider = -1;
        float animProgress;
        bool closing;
        int hoveredIndex = -1;
        int hoveredSwatch = -1;
        int hoveredBgSwatch = -1;
        int hoveredSlider = -1;
        bool closeHovered;
        bool applyHovered;
        bool paletteHovered;
        bool resetHovered;
        bool bgPaletteHovered;
        bool bgResetHovered;
        bool particlesResetHovered;

        readonly float dpiScale;
        readonly Rectangle dialogRect;
        readonly Rectangle closeBtnRect;
        readonly Rectangle applyBtnRect;
        readonly Rectangle paletteBarRect;
        readonly Rectangle paletteBtnRect;
        readonly Rectangle resetAccentRect;
        readonly Rectangle bgBarRect;
        readonly Rectangle bgPaletteBtnRect;
        readonly Rectangle bgResetRect;
        readonly Rectangle particlesPanelRect;
        readonly Rectangle particlesResetRect;
        readonly Rectangle[] sliderTrackRects = new Rectangle[3];
        readonly Rectangle[] cardRects = new Rectangle[5];
        readonly Rectangle[] swatchRects = new Rectangle[8];
        readonly Rectangle[] bgSwatchRects = new Rectangle[6];
        static readonly Color[] AccentPresets = new[]
        {
            Color.FromArgb(14, 165, 233),
            Color.FromArgb(99, 102, 241),
            Color.FromArgb(139, 92, 246),
            Color.FromArgb(236, 72, 153),
            Color.FromArgb(244, 63, 94),
            Color.FromArgb(249, 115, 22),
            Color.FromArgb(16, 185, 129),
            Color.FromArgb(20, 184, 166)
        };
        static readonly Color[] DarkBgPresets = new[]
        {
            Color.FromArgb(18, 18, 20),
            Color.FromArgb(15, 18, 24),
            Color.FromArgb(20, 17, 25),
            Color.FromArgb(16, 22, 20),
            Color.FromArgb(24, 19, 17),
            Color.FromArgb(26, 26, 30)
        };
        static readonly Color[] LightBgPresets = new[]
        {
            Color.FromArgb(244, 244, 245),
            Color.FromArgb(238, 242, 248),
            Color.FromArgb(244, 240, 248),
            Color.FromArgb(239, 246, 242),
            Color.FromArgb(248, 243, 238),
            Color.FromArgb(234, 234, 238)
        };
        static readonly (AppThemeMode Mode, string Title, string Sub)[] Themes = new[]
        {
            (AppThemeMode.Dark,        "Тёмная",         "Классическая тёмная"),
            (AppThemeMode.Light,       "Светлая",        "Чистая светлая"),
            (AppThemeMode.NeuralDark,  "Сеть (Тёмная)",  "Тёмная с частицами"),
            (AppThemeMode.NeuralLight, "Сеть (Светлая)", "Светлая с частицами"),
            (AppThemeMode.NewYear,     "Новогодняя",     "Снег, гирлянда, шапочка и праздник")
        };

        public ThemePickerOverlay(Form owner, Action<AppThemeMode, Color?, Color?> fullSelectCallback)
            : this(owner, (Action<AppThemeMode>)null)
        {
            onSelectFull = fullSelectCallback;
        }

        public ThemePickerOverlay(Form owner, Action<AppThemeMode> selectCallback)
        {
            ownerForm = owner;
            onSelect = selectCallback;
            initialMode = Theme.Current.Mode;
            initialAccent = Theme.CustomAccent;
            initialBackground = Theme.CustomBackground;
            selectedMode = initialMode;
            selectedAccent = initialAccent;
            selectedBackground = initialBackground;

            int tmp;
            initialNeuralCount = int.TryParse(Settings.Get("NeuralCount", "46"), out tmp) ? Math.Max(15, Math.Min(80, tmp)) : 46;
            initialNeuralOpacity = int.TryParse(Settings.Get("NeuralOpacity", "54"), out tmp) ? Math.Max(15, Math.Min(90, tmp)) : 54;
            initialNeuralRadius = int.TryParse(Settings.Get("NeuralRadius", "115"), out tmp) ? Math.Max(60, Math.Min(200, tmp)) : 115;
            neuralCount = initialNeuralCount;
            neuralOpacity = initialNeuralOpacity;
            neuralRadius = initialNeuralRadius;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            Owner = ownerForm;
            Opacity = 0.0;

            dpiScale = Theme.GetDpiFactor(ownerForm ?? (Control)this);
            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);

            Point origin = ownerForm.PointToScreen(Point.Empty);
            Size clientSz = ownerForm.ClientSize;
            Bounds = new Rectangle(origin, clientSz);

            blurredBackdrop = Theme.CaptureBlurredClientBackdrop(ownerForm);

            int dw = Math.Min(sc(792), Math.Max(sc(560), clientSz.Width - sc(36)));
            int dh = Math.Min(sc(638), Math.Max(sc(480), clientSz.Height - sc(24)));
            dw = Math.Min(dw, Math.Max(260, clientSz.Width - sc(16)));
            dh = Math.Min(dh, Math.Max(260, clientSz.Height - sc(16)));
            dialogRect = new Rectangle((clientSz.Width - dw) / 2, (clientSz.Height - dh) / 2, dw, dh);
            closeBtnRect = new Rectangle(dialogRect.Right - sc(36), dialogRect.Top + sc(12), sc(24), sc(24));
            applyBtnRect = new Rectangle(dialogRect.Left + (dw - sc(164)) / 2, dialogRect.Bottom - sc(46), sc(164), sc(34));

            int padX = sc(20), padTop = sc(48), padBottom = sc(182), gapX = sc(12), gapY = sc(10);
            int rightColW = sc(224);
            int colGap = sc(14);
            int leftW = dw - padX * 2 - rightColW - colGap;
            int totalCardsH = dh - padTop - padBottom;
            int nyCardH = Math.Max(sc(82), (int)Math.Round(totalCardsH * 0.30));
            int ch = (totalCardsH - nyCardH - gapY * 2) / 2;
            int cw = (leftW - gapX) / 2;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                cardRects[i] = new Rectangle(
                    dialogRect.Left + padX + col * (cw + gapX),
                    dialogRect.Top + padTop + row * (ch + gapY),
                    cw, ch);
            }
            cardRects[4] = new Rectangle(
                dialogRect.Left + padX,
                dialogRect.Top + padTop + 2 * (ch + gapY),
                leftW, nyCardH);

            int barY = dialogRect.Bottom - sc(174);
            paletteBarRect = new Rectangle(dialogRect.Left + padX, barY, leftW, sc(56));
            int swSize = sc(20), swGap = sc(6);
            int swStartX = paletteBarRect.Left + sc(12);
            int swY = paletteBarRect.Top + sc(27);
            for (int i = 0; i < AccentPresets.Length; i++)
                swatchRects[i] = new Rectangle(swStartX + i * (swSize + swGap), swY, swSize, swSize);
            resetAccentRect = new Rectangle(paletteBarRect.Right - sc(66), paletteBarRect.Top + sc(24), sc(56), sc(26));
            paletteBtnRect = new Rectangle(resetAccentRect.Left - sc(98), paletteBarRect.Top + sc(24), sc(92), sc(26));

            int bgBarY = paletteBarRect.Bottom + sc(6);
            bgBarRect = new Rectangle(dialogRect.Left + padX, bgBarY, leftW, sc(56));
            int bswY = bgBarRect.Top + sc(27);
            for (int i = 0; i < bgSwatchRects.Length; i++)
                bgSwatchRects[i] = new Rectangle(swStartX + i * (swSize + swGap), bswY, swSize, swSize);
            bgResetRect = new Rectangle(bgBarRect.Right - sc(66), bgBarRect.Top + sc(24), sc(56), sc(26));
            bgPaletteBtnRect = new Rectangle(bgResetRect.Left - sc(98), bgBarRect.Top + sc(24), sc(92), sc(26));

            int pLeft = dialogRect.Left + padX + leftW + colGap;
            particlesPanelRect = new Rectangle(pLeft, dialogRect.Top + padTop, rightColW, bgBarRect.Bottom - (dialogRect.Top + padTop));
            int slX = particlesPanelRect.Left + sc(14);
            int slW = particlesPanelRect.Width - sc(28);
            int slBaseY = particlesPanelRect.Top + sc(86);
            int slStep = sc(74);
            int slH = Math.Max(4, sc(6));
            for (int i = 0; i < 3; i++)
                sliderTrackRects[i] = new Rectangle(slX, slBaseY + i * slStep, slW, slH);
            particlesResetRect = new Rectangle(particlesPanelRect.Left + sc(14), particlesPanelRect.Bottom - sc(44), particlesPanelRect.Width - sc(28), sc(30));

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnim(); };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) BeginClose();
                else if (e.KeyCode == Keys.Enter) ApplyAndClose();
            };
            MouseDown += OnOverlayMouseDown;
            MouseUp += OnOverlayMouseUp;
            MouseMove += OnOverlayMouseMove;
            MouseClick += OnOverlayMouseClick;

            Shown += delegate
            {
                animProgress = 0f;
                Opacity = 0.0;
                clock.Restart();
                lastTicks = 0;
                animTimer.Start();
            };
        }

        static bool ColorsEqual(Color? a, Color? b)
        {
            if (a.HasValue != b.HasValue) return false;
            if (!a.HasValue) return true;
            return a.Value.ToArgb() == b.Value.ToArgb();
        }

        bool SelectedHasParticles()
        {
            return selectedMode == AppThemeMode.NeuralDark
                || selectedMode == AppThemeMode.NeuralLight
                || selectedMode == AppThemeMode.NewYear;
        }

        bool SelectedUsesCursorRadius()
        {
            return selectedMode == AppThemeMode.NeuralDark || selectedMode == AppThemeMode.NeuralLight;
        }

        bool HasChanges()
        {
            return selectedMode != initialMode
                || !ColorsEqual(selectedAccent, initialAccent)
                || !ColorsEqual(selectedBackground, initialBackground)
                || neuralCount != initialNeuralCount
                || neuralOpacity != initialNeuralOpacity
                || neuralRadius != initialNeuralRadius;
        }

        Color[] CurrentBgPresets()
        {
            return Theme.GetBasePalette(selectedMode).IsDark ? DarkBgPresets : LightBgPresets;
        }

        void OpenCustomBackgroundDialog()
        {
            bool isDark = Theme.GetBasePalette(selectedMode).IsDark;
            Color cur = selectedBackground ?? Theme.GetBasePalette(selectedMode).BgMain;
            using (ModernColorPickerDialog dlg = new ModernColorPickerDialog(
                this,
                cur,
                raw => Theme.SanitizeCustomBackground(raw, isDark),
                "Цвет фона (ограничено для читаемости)"))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    selectedBackground = Theme.SanitizeCustomBackground(dlg.SelectedColor, isDark);
                    Invalidate();
                }
            }
        }

        void UpdateSliderFromX(int idx, int mouseX)
        {
            if (idx < 0 || idx >= 3) return;
            Rectangle tr = sliderTrackRects[idx];
            float t = tr.Width > 0 ? (float)(mouseX - tr.Left) / tr.Width : 0f;
            t = Math.Max(0f, Math.Min(1f, t));
            if (idx == 0) neuralCount = (int)Math.Round(15 + t * (80 - 15));
            else if (idx == 1) neuralOpacity = (int)Math.Round(15 + t * (90 - 15));
            else neuralRadius = (int)Math.Round(60 + t * (200 - 60));
            Invalidate();
        }

        void OnOverlayMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || closing) return;
            if (!SelectedHasParticles()) return;
            int slHitX = Math.Max(6, (int)Math.Round(8 * dpiScale));
            int slHitY = Math.Max(10, (int)Math.Round(12 * dpiScale));
            for (int i = 0; i < 3; i++)
            {
                if (i == 2 && !SelectedUsesCursorRadius()) continue;
                Rectangle hit = Rectangle.Inflate(sliderTrackRects[i], slHitX, slHitY);
                if (hit.Contains(e.Location))
                {
                    draggingSlider = i;
                    Capture = true;
                    UpdateSliderFromX(i, e.X);
                    return;
                }
            }
        }

        void OnOverlayMouseUp(object sender, MouseEventArgs e)
        {
            if (draggingSlider >= 0)
            {
                draggingSlider = -1;
                Capture = false;
                Invalidate();
            }
        }

        void OpenCustomColorDialog()
        {
            Color cur = selectedAccent ?? Theme.DefaultAccentFor(selectedMode);
            using (ModernColorPickerDialog dlg = new ModernColorPickerDialog(this, cur))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    selectedAccent = dlg.SelectedColor;
                    Invalidate();
                }
            }
        }

        void ApplyAndClose()
        {
            if (closing) return;
            if (HasChanges())
            {
                Settings.Set("NeuralCount", neuralCount.ToString());
                Settings.Set("NeuralOpacity", neuralOpacity.ToString());
                Settings.Set("NeuralRadius", neuralRadius.ToString());
                if (onSelectFull != null)
                {
                    onSelectFull(selectedMode, selectedAccent, selectedBackground);
                }
                else
                {
                    Theme.SetTheme(selectedMode, selectedAccent, selectedBackground);
                    if (onSelect != null) onSelect(selectedMode);
                }
            }
            BeginClose();
        }

        void BeginClose()
        {
            if (closing) return;
            closing = true;
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (!animTimer.Enabled) animTimer.Start();
        }

        void StepAnim()
        {
            long now = clock.ElapsedTicks;
            double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
            lastTicks = now;
            if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 120.0;

            if (!closing)
            {
                animProgress = Math.Min(1f, animProgress + (float)(dt / 0.24));
                float ease = 1f - (1f - animProgress) * (1f - animProgress) * (1f - animProgress);
                Opacity = ease;
                if (animProgress >= 1f)
                {
                    Opacity = 1.0;
                    animTimer.Stop();
                    clock.Stop();
                }
            }
            else
            {
                animProgress = Math.Max(0f, animProgress - (float)(dt / 0.18));
                Opacity = animProgress * animProgress;
                if (animProgress <= 0.01f)
                {
                    Opacity = 0.0;
                    animTimer.Stop();
                    clock.Stop();
                    Close();
                }
            }
        }

        void OnOverlayMouseMove(object sender, MouseEventArgs e)
        {
            if (closing) return;
            if (draggingSlider >= 0)
            {
                UpdateSliderFromX(draggingSlider, e.X);
                return;
            }
            int nextHover = -1;
            for (int i = 0; i < Themes.Length; i++)
            {
                if (cardRects[i].Contains(e.Location)) { nextHover = i; break; }
            }
            int nextSwatch = -1;
            int swPad = Math.Max(2, (int)Math.Round(2 * dpiScale));
            for (int i = 0; i < swatchRects.Length; i++)
            {
                Rectangle hit = Rectangle.Inflate(swatchRects[i], swPad, swPad);
                if (hit.Contains(e.Location)) { nextSwatch = i; break; }
            }
            int nextSlider = -1;
            bool particlesActive = SelectedHasParticles();
            bool usesRad = SelectedUsesCursorRadius();
            if (particlesActive)
            {
                int slHitX = Math.Max(6, (int)Math.Round(8 * dpiScale));
                int slHitY = Math.Max(10, (int)Math.Round(12 * dpiScale));
                for (int i = 0; i < 3; i++)
                {
                    if (i == 2 && !usesRad) continue;
                    if (Rectangle.Inflate(sliderTrackRects[i], slHitX, slHitY).Contains(e.Location))
                    {
                        nextSlider = i;
                        break;
                    }
                }
            }
            int nextBgSwatch = -1;
            for (int i = 0; i < bgSwatchRects.Length; i++)
            {
                Rectangle hit = Rectangle.Inflate(bgSwatchRects[i], swPad, swPad);
                if (hit.Contains(e.Location)) { nextBgSwatch = i; break; }
            }
            bool nextClose = closeBtnRect.Contains(e.Location);
            bool nextApply = HasChanges() && applyBtnRect.Contains(e.Location);
            bool nextPal = paletteBtnRect.Contains(e.Location);
            bool nextReset = selectedAccent.HasValue && resetAccentRect.Contains(e.Location);
            bool nextBgPal = bgPaletteBtnRect.Contains(e.Location);
            bool nextBgReset = selectedBackground.HasValue && bgResetRect.Contains(e.Location);
            bool particleModified = neuralCount != 46 || neuralOpacity != 54 || (usesRad && neuralRadius != 115);
            bool nextPReset = particlesActive && particleModified && particlesResetRect.Contains(e.Location);
            if (nextHover != hoveredIndex || nextSwatch != hoveredSwatch || nextBgSwatch != hoveredBgSwatch || nextSlider != hoveredSlider
                || nextClose != closeHovered || nextApply != applyHovered || nextPal != paletteHovered
                || nextReset != resetHovered || nextBgPal != bgPaletteHovered || nextBgReset != bgResetHovered || nextPReset != particlesResetHovered)
            {
                hoveredIndex = nextHover;
                hoveredSwatch = nextSwatch;
                hoveredBgSwatch = nextBgSwatch;
                hoveredSlider = nextSlider;
                closeHovered = nextClose;
                applyHovered = nextApply;
                paletteHovered = nextPal;
                resetHovered = nextReset;
                bgPaletteHovered = nextBgPal;
                bgResetHovered = nextBgReset;
                particlesResetHovered = nextPReset;
                Cursor = (hoveredIndex >= 0 || hoveredSwatch >= 0 || hoveredBgSwatch >= 0 || hoveredSlider >= 0
                    || closeHovered || applyHovered || paletteHovered || resetHovered || bgPaletteHovered || bgResetHovered || particlesResetHovered)
                    ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        void OnOverlayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || closing) return;
            if (closeBtnRect.Contains(e.Location) || !dialogRect.Contains(e.Location))
            {
                BeginClose();
                return;
            }
            if (applyBtnRect.Contains(e.Location))
            {
                if (HasChanges()) ApplyAndClose();
                return;
            }
            if (paletteBtnRect.Contains(e.Location))
            {
                OpenCustomColorDialog();
                return;
            }
            if (resetAccentRect.Contains(e.Location))
            {
                if (selectedAccent.HasValue)
                {
                    selectedAccent = null;
                    Invalidate();
                }
                return;
            }
            if (particlesResetRect.Contains(e.Location))
            {
                bool usesRad = SelectedUsesCursorRadius();
                bool particleModified = neuralCount != 46 || neuralOpacity != 54 || (usesRad && neuralRadius != 115);
                if (SelectedHasParticles() && particleModified)
                {
                    neuralCount = 46;
                    neuralOpacity = 54;
                    if (usesRad) neuralRadius = 115;
                    Invalidate();
                }
                return;
            }
            if (bgPaletteBtnRect.Contains(e.Location))
            {
                OpenCustomBackgroundDialog();
                return;
            }
            if (bgResetRect.Contains(e.Location))
            {
                if (selectedBackground.HasValue)
                {
                    selectedBackground = null;
                    Invalidate();
                }
                return;
            }
            int swPad = Math.Max(2, (int)Math.Round(2 * dpiScale));
            Color[] bgList = CurrentBgPresets();
            for (int i = 0; i < bgSwatchRects.Length; i++)
            {
                Rectangle hit = Rectangle.Inflate(bgSwatchRects[i], swPad, swPad);
                if (hit.Contains(e.Location))
                {
                    bool isDark = Theme.GetBasePalette(selectedMode).IsDark;
                    selectedBackground = i == 0 ? (Color?)null : Theme.SanitizeCustomBackground(bgList[i], isDark);
                    Invalidate();
                    return;
                }
            }
            for (int i = 0; i < swatchRects.Length; i++)
            {
                Rectangle hit = Rectangle.Inflate(swatchRects[i], swPad, swPad);
                if (hit.Contains(e.Location))
                {
                    selectedAccent = AccentPresets[i];
                    Invalidate();
                    return;
                }
            }
            for (int i = 0; i < Themes.Length; i++)
            {
                if (cardRects[i].Contains(e.Location))
                {
                    bool prevDark = Theme.GetBasePalette(selectedMode).IsDark;
                    selectedMode = Themes[i].Mode;
                    bool nextDark = Theme.GetBasePalette(selectedMode).IsDark;
                    if (prevDark != nextDark)
                        selectedBackground = selectedBackground.HasValue ? (Color?)Theme.SanitizeCustomBackground(selectedBackground.Value, nextDark) : null;
                    Invalidate();
                    return;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            ThemePalette p = Theme.Current;
            ThemePalette previewSel = Theme.BuildPalette(selectedMode, selectedAccent, selectedBackground);
            Color activeAccent = previewSel.Accent;
            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);

            if (blurredBackdrop != null)
                g.DrawImage(blurredBackdrop, ClientRectangle);
            else
                g.Clear(p.BgMain);

            int shOff = sc(4);
            using (GraphicsPath shadowPath = RoundedRect(new RectangleF(dialogRect.X - shOff, dialogRect.Y + shOff, dialogRect.Width + shOff * 2, dialogRect.Height + shOff * 2), 14f * dpiScale))
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillPath(sh, shadowPath);

            using (GraphicsPath panelPath = RoundedRect(dialogRect, 12f * dpiScale))
            {
                using (SolidBrush bg = new SolidBrush(p.BgMain))
                    g.FillPath(bg, panelPath);
                using (Pen border = new Pen(p.Border, Math.Max(1f, 1.2f * dpiScale)))
                    g.DrawPath(border, panelPath);
            }

            TextRenderer.DrawText(g, "Выбор темы и цвета", FTitle, new Point(dialogRect.Left + sc(20), dialogRect.Top + sc(14)), p.TextPrimary);

            if (closeHovered)
            {
                using (SolidBrush hb = new SolidBrush(p.BgHover))
                    g.FillEllipse(hb, closeBtnRect);
            }
            int arm = Math.Max(4, sc(4));
            using (Pen xp = new Pen(closeHovered ? p.TextPrimary : p.TextSecondary, Math.Max(1.2f, 1.6f * dpiScale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                int xMid = closeBtnRect.X + closeBtnRect.Width / 2;
                int yMid = closeBtnRect.Y + closeBtnRect.Height / 2;
                g.DrawLine(xp, xMid - arm, yMid - arm, xMid + arm, yMid + arm);
                g.DrawLine(xp, xMid + arm, yMid - arm, xMid - arm, yMid + arm);
            }

            for (int i = 0; i < Themes.Length; i++)
                DrawThemePreviewCard(g, cardRects[i], Themes[i].Mode, selectedAccent, selectedBackground, Themes[i].Title, Themes[i].Sub, selectedMode == Themes[i].Mode, i == hoveredIndex, dpiScale);

            using (GraphicsPath barPath = RoundedRect(paletteBarRect, 9f * dpiScale))
            {
                using (SolidBrush barBg = new SolidBrush(p.BgCard))
                    g.FillPath(barBg, barPath);
                using (Pen barPen = new Pen(p.Border, 1f))
                    g.DrawPath(barPen, barPath);
            }
            TextRenderer.DrawText(g, "Акцентный цвет", FLabel, new Point(paletteBarRect.Left + sc(12), paletteBarRect.Top + sc(5)), p.TextSecondary);
            TextRenderer.DrawText(g, Theme.ToHex(activeAccent), FHex,
                new Rectangle(paletteBarRect.Right - sc(90), paletteBarRect.Top + sc(5), sc(78), sc(16)), p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);

            int swPad = Math.Max(2, sc(2));
            for (int i = 0; i < swatchRects.Length; i++)
            {
                Rectangle sr = swatchRects[i];
                Color col = AccentPresets[i];
                bool isSel = selectedAccent.HasValue
                    ? selectedAccent.Value.ToArgb() == col.ToArgb()
                    : activeAccent.ToArgb() == col.ToArgb();

                if (isSel || i == hoveredSwatch)
                {
                    Rectangle ring = Rectangle.Inflate(sr, swPad, swPad);
                    using (Pen rp = new Pen(isSel ? p.TextPrimary : p.TextSecondary, isSel ? Math.Max(1.4f, 1.8f * dpiScale) : Math.Max(1f, 1.2f * dpiScale)))
                        g.DrawEllipse(rp, ring);
                }
                using (SolidBrush sb = new SolidBrush(col))
                    g.FillEllipse(sb, sr);
            }

            using (GraphicsPath pp = RoundedRect(paletteBtnRect, 6f * dpiScale))
            {
                using (SolidBrush pb = new SolidBrush(paletteHovered ? p.BgHover : p.BgInput))
                    g.FillPath(pb, pp);
                using (Pen ppen = new Pen(paletteHovered ? activeAccent : p.Border, 1f))
                    g.DrawPath(ppen, pp);
            }
            Rectangle dotR = new Rectangle(paletteBtnRect.Left + sc(8), paletteBtnRect.Top + sc(6), sc(14), sc(14));
            using (LinearGradientBrush rgb = new LinearGradientBrush(dotR, Color.FromArgb(244, 63, 94), Color.FromArgb(14, 165, 233), 45f))
            {
                ColorBlend cb = new ColorBlend
                {
                    Positions = new[] { 0f, 0.35f, 0.7f, 1f },
                    Colors = new[] { Color.FromArgb(244, 63, 94), Color.FromArgb(245, 158, 11), Color.FromArgb(16, 185, 129), Color.FromArgb(56, 189, 248) }
                };
                rgb.InterpolationColors = cb;
                g.FillEllipse(rgb, dotR);
            }
            TextRenderer.DrawText(g, "Палитра…", FBtnSm,
                new Rectangle(paletteBtnRect.Left + sc(24), paletteBtnRect.Top, paletteBtnRect.Width - sc(28), paletteBtnRect.Height),
                p.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            bool canReset = selectedAccent.HasValue;
            using (GraphicsPath rp = RoundedRect(resetAccentRect, 6f * dpiScale))
            {
                using (SolidBrush rb = new SolidBrush(canReset && resetHovered ? p.BgHover : p.BgInput))
                    g.FillPath(rb, rp);
                using (Pen rpen = new Pen(p.Border, 1f))
                    g.DrawPath(rpen, rp);
            }
            TextRenderer.DrawText(g, "Сброс", FBtnReg, resetAccentRect, canReset ? p.TextPrimary : p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            bool selIsDark = Theme.GetBasePalette(selectedMode).IsDark;
            Color effBg = previewSel.BgMain;
            using (GraphicsPath bgBarPath = RoundedRect(bgBarRect, 9f * dpiScale))
            {
                using (SolidBrush bgBarFill = new SolidBrush(p.BgCard))
                    g.FillPath(bgBarFill, bgBarPath);
                using (Pen bgBarPen = new Pen(p.Border, 1f))
                    g.DrawPath(bgBarPen, bgBarPath);
            }
            TextRenderer.DrawText(g, "Цвет фона (ограничено для читаемости)", FLabel,
                new Point(bgBarRect.Left + sc(12), bgBarRect.Top + sc(5)), p.TextSecondary);
            TextRenderer.DrawText(g, Theme.ToHex(effBg), FHex,
                new Rectangle(bgBarRect.Right - sc(90), bgBarRect.Top + sc(5), sc(78), sc(16)), p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);

            Color[] bgPresets = CurrentBgPresets();
            for (int i = 0; i < bgSwatchRects.Length; i++)
            {
                Rectangle sr = bgSwatchRects[i];
                Color col = Theme.SanitizeCustomBackground(bgPresets[i], selIsDark);
                bool isSel = selectedBackground.HasValue
                    ? selectedBackground.Value.ToArgb() == col.ToArgb()
                    : (i == 0);

                using (SolidBrush sb = new SolidBrush(col))
                    g.FillEllipse(sb, sr);
                using (Pen edge = new Pen(isSel ? activeAccent : p.Border, isSel ? Math.Max(1.6f, 2f * dpiScale) : 1f))
                    g.DrawEllipse(edge, isSel ? Rectangle.Inflate(sr, swPad, swPad) : sr);
                if (i == hoveredBgSwatch && !isSel)
                {
                    using (Pen hp = new Pen(p.TextSecondary, 1.2f))
                        g.DrawEllipse(hp, Rectangle.Inflate(sr, swPad, swPad));
                }
            }

            using (GraphicsPath bpp = RoundedRect(bgPaletteBtnRect, 6f * dpiScale))
            {
                using (SolidBrush bpb = new SolidBrush(bgPaletteHovered ? p.BgHover : p.BgInput))
                    g.FillPath(bpb, bpp);
                using (Pen bppen = new Pen(bgPaletteHovered ? activeAccent : p.Border, 1f))
                    g.DrawPath(bppen, bpp);
            }
            Rectangle bDot = new Rectangle(bgPaletteBtnRect.Left + sc(8), bgPaletteBtnRect.Top + sc(6), sc(14), sc(14));
            using (SolidBrush bdb = new SolidBrush(effBg))
            using (Pen bdp = new Pen(p.Border, 1f))
            {
                g.FillEllipse(bdb, bDot);
                g.DrawEllipse(bdp, bDot);
            }
            TextRenderer.DrawText(g, "Палитра…", FBtnSm,
                new Rectangle(bgPaletteBtnRect.Left + sc(24), bgPaletteBtnRect.Top, bgPaletteBtnRect.Width - sc(28), bgPaletteBtnRect.Height),
                p.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            bool canBgReset = selectedBackground.HasValue;
            using (GraphicsPath brp = RoundedRect(bgResetRect, 6f * dpiScale))
            {
                using (SolidBrush brb = new SolidBrush(canBgReset && bgResetHovered ? p.BgHover : p.BgInput))
                    g.FillPath(brb, brp);
                using (Pen brpen = new Pen(p.Border, 1f))
                    g.DrawPath(brpen, brp);
            }
            TextRenderer.DrawText(g, "Сброс", FBtnReg, bgResetRect, canBgReset ? p.TextPrimary : p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            DrawParticlesPanel(g, p, activeAccent);

            bool canApply = HasChanges();
            Color btnFill = canApply
                ? (applyHovered ? previewSel.AccentHover : activeAccent)
                : (p.IsDark ? Color.FromArgb(38, 38, 41) : Color.FromArgb(236, 236, 239));
            Color btnFore = canApply ? previewSel.AccentText : p.TextMuted;
            using (GraphicsPath bp = RoundedRect(applyBtnRect, 7f * dpiScale))
            {
                using (SolidBrush bb = new SolidBrush(btnFill))
                    g.FillPath(bb, bp);
                if (!canApply)
                {
                    using (Pen bpen = new Pen(p.Border, 1f))
                        g.DrawPath(bpen, bp);
                }
            }
            TextRenderer.DrawText(g, "Применить", FApply, applyBtnRect, btnFore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void DrawParticlesPanel(Graphics g, ThemePalette p, Color activeAccent)
        {
            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);
            bool active = SelectedHasParticles();
            bool isNy = selectedMode == AppThemeMode.NewYear;
            bool usesRad = SelectedUsesCursorRadius();
            using (GraphicsPath pp = RoundedRect(particlesPanelRect, 9f * dpiScale))
            {
                using (SolidBrush bg = new SolidBrush(p.BgCard))
                    g.FillPath(bg, pp);
                using (Pen bp = new Pen(p.Border, 1f))
                    g.DrawPath(bp, pp);
            }

            TextRenderer.DrawText(g, isNy ? "Настройка снега" : "Настройка частиц", FPanelHead,
                new Point(particlesPanelRect.Left + sc(14), particlesPanelRect.Top + sc(12)),
                active ? p.TextPrimary : p.TextSecondary);

            TextRenderer.DrawText(g,
                isNy ? "Курсор не влияет на падающий снег" : (active ? "Параметры фона «Сеть»" : "Доступно для тем «Сеть»"),
                FPanelSub,
                new Point(particlesPanelRect.Left + sc(14), particlesPanelRect.Top + sc(32)), p.TextMuted);

            DrawCustomSlider(g, p, active, activeAccent, 0, isNy ? "Количество снежинок" : "Количество точек", neuralCount.ToString(), neuralCount, 15, 80);
            DrawCustomSlider(g, p, active, activeAccent, 1, isNy ? "Прозрачность снега" : "Прозрачность", neuralOpacity + "%", neuralOpacity, 15, 90);
            DrawCustomSlider(g, p, active && usesRad, activeAccent, 2, "Радиус курсора", usesRad ? (neuralRadius + " px") : "выкл", neuralRadius, 60, 200);

            bool canPReset = active && (neuralCount != 46 || neuralOpacity != 54 || (usesRad && neuralRadius != 115));
            using (GraphicsPath rp = RoundedRect(particlesResetRect, 6f * dpiScale))
            {
                using (SolidBrush rb = new SolidBrush(canPReset && particlesResetHovered ? p.BgHover : p.BgInput))
                    g.FillPath(rb, rp);
                using (Pen rpen = new Pen(p.Border, 1f))
                    g.DrawPath(rpen, rp);
            }
            TextRenderer.DrawText(g, isNy ? "Сбросить настройки" : "Сбросить частицы", FBtnSm, particlesResetRect,
                canPReset ? p.TextPrimary : p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void DrawCustomSlider(Graphics g, ThemePalette p, bool active, Color activeAccent, int idx, string label, string valText, int val, int min, int max)
        {
            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);
            Rectangle tr = sliderTrackRects[idx];
            TextRenderer.DrawText(g, label, FBtnReg, new Point(tr.Left, tr.Top - sc(22)), active ? p.TextSecondary : p.TextMuted);
            TextRenderer.DrawText(g, valText, FBtnSm,
                new Rectangle(tr.Left, tr.Top - sc(22), tr.Width, sc(18)),
                active ? p.TextPrimary : p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);

            float trR = 3f * dpiScale;
            using (GraphicsPath tp = RoundedRect(tr, trR))
            using (SolidBrush tb = new SolidBrush(p.IsDark ? Color.FromArgb(52, 52, 56) : Color.FromArgb(224, 224, 228)))
                g.FillPath(tb, tp);

            float t = (float)(val - min) / (max - min);
            t = Math.Max(0f, Math.Min(1f, t));
            int fillW = Math.Max(Math.Max(4, sc(6)), (int)Math.Round(tr.Width * t));
            Color fillCol = active ? activeAccent : p.TextMuted;
            using (GraphicsPath fp = RoundedRect(new RectangleF(tr.Left, tr.Top, fillW, tr.Height), trR))
            using (SolidBrush fb = new SolidBrush(fillCol))
                g.FillPath(fb, fp);

            float kx = tr.Left + tr.Width * t;
            float ky = tr.Top + tr.Height / 2f;
            float r = ((draggingSlider == idx || hoveredSlider == idx) ? 7.5f : 6.5f) * dpiScale;
            using (SolidBrush kb = new SolidBrush(active ? Color.White : p.BgInput))
                g.FillEllipse(kb, kx - r, ky - r, r * 2f, r * 2f);
            using (Pen kp = new Pen(fillCol, Math.Max(1.5f, 2f * dpiScale)))
                g.DrawEllipse(kp, kx - r, ky - r, r * 2f, r * 2f);
        }

        static void DrawThemePreviewCard(Graphics g, Rectangle rect, AppThemeMode mode, Color? accentOverride, Color? bgOverride, string title, string sub, bool selected, bool hovered, float dpiScale)
        {
            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);
            ThemePalette cur = Theme.Current;
            ThemePalette tp = Theme.BuildPalette(mode, accentOverride, bgOverride);
            Color hiAccent = tp.Accent;

            using (GraphicsPath cp = RoundedRect(rect, 9f * dpiScale))
            {
                using (SolidBrush bg = new SolidBrush(cur.BgCard))
                    g.FillPath(bg, cp);

                Rectangle prev = new Rectangle(rect.X + sc(8), rect.Y + sc(8), rect.Width - sc(16), rect.Height - sc(52));
                using (GraphicsPath pp = RoundedRect(prev, 6f * dpiScale))
                {
                    using (Region oldClip = g.Clip)
                    {
                        g.SetClip(pp, CombineMode.Intersect);

                    using (SolidBrush mbg = new SolidBrush(tp.BgMain))
                        g.FillRectangle(mbg, prev);

                    int sbW = Math.Max(sc(42), prev.Width / 4);
                    using (SolidBrush sbg = new SolidBrush(tp.BgSidebar))
                        g.FillRectangle(sbg, prev.X, prev.Y, sbW, prev.Height);

                    using (SolidBrush selBg = new SolidBrush(tp.BgSelected))
                        g.FillRectangle(selBg, prev.X + sc(4), prev.Y + sc(18), sbW - sc(8), sc(12));
                    using (SolidBrush acc = new SolidBrush(tp.Accent))
                        g.FillRectangle(acc, prev.X + sc(2), prev.Y + sc(20), Math.Max(2, sc(2)), sc(8));
                    using (SolidBrush line = new SolidBrush(tp.TextMuted))
                    {
                        int lineH = Math.Max(3, sc(4));
                        g.FillRectangle(line, prev.X + sc(8), prev.Y + sc(36), sbW - sc(18), lineH);
                        g.FillRectangle(line, prev.X + sc(8), prev.Y + sc(46), sbW - sc(22), lineH);
                        g.FillRectangle(line, prev.X + sc(8), prev.Y + sc(56), sbW - sc(16), lineH);
                    }

                    int rx = prev.X + sbW + sc(8);
                    int rw = prev.Right - rx - sc(8);
                    using (SolidBrush okBr = new SolidBrush(Color.FromArgb(65, tp.Success)))
                        g.FillRectangle(okBr, prev.Right - sc(46), prev.Y + sc(6), sc(38), sc(9));
                    using (SolidBrush cardBr = new SolidBrush(tp.BgCard))
                    using (Pen cardPen = new Pen(tp.Border, 1f))
                    {
                        Rectangle c1 = new Rectangle(rx, prev.Y + sc(20), rw, sc(24));
                        g.FillRectangle(cardBr, c1);
                        g.DrawRectangle(cardPen, c1);
                        using (SolidBrush accBtn = new SolidBrush(tp.Accent))
                            g.FillRectangle(accBtn, c1.Right - sc(36), c1.Y + sc(6), sc(30), sc(11));

                        Rectangle c2 = new Rectangle(rx, prev.Y + sc(50), rw, Math.Max(sc(18), prev.Bottom - prev.Y - sc(56)));
                        g.FillRectangle(cardBr, c2);
                        g.DrawRectangle(cardPen, c2);
                    }

                    if (tp.IsNewYear)
                    {
                        Color[] gCols =
                        {
                            Color.FromArgb(251, 191, 36),
                            Color.FromArgb(244, 63, 94),
                            Color.FromArgb(34, 197, 94),
                            Color.FromArgb(56, 189, 248),
                            Color.FromArgb(232, 121, 249)
                        };
                        int gx0 = prev.X + sbW + sc(6);
                        int gx1 = prev.Right - sc(6);
                        int gy = prev.Y + sc(4);
                        using (Pen wp = new Pen(Color.FromArgb(140, 56, 120, 82), Math.Max(1f, 1.1f * dpiScale)))
                            g.DrawArc(wp, gx0, gy - sc(4), Math.Max(12, gx1 - gx0), sc(9), 0, 180);
                        int bulbCount = 6;
                        for (int b = 0; b < bulbCount; b++)
                        {
                            float t = (b + 0.5f) / bulbCount;
                            float bx = gx0 + (gx1 - gx0) * t;
                            float by = gy + (float)Math.Sin(Math.PI * t) * sc(4);
                            Color bc = gCols[b % gCols.Length];
                            float br = Math.Max(1.8f, 2.2f * dpiScale);
                            using (SolidBrush halo = new SolidBrush(Color.FromArgb(75, bc)))
                                g.FillEllipse(halo, bx - br * 1.7f, by - br * 1.7f, br * 3.4f, br * 3.4f);
                            using (SolidBrush bb = new SolidBrush(bc))
                                g.FillEllipse(bb, bx - br, by - br, br * 2f, br * 2f);
                        }

                        PointF[] flakes =
                        {
                            new PointF(prev.X + prev.Width * 0.14f, prev.Y + prev.Height * 0.28f),
                            new PointF(prev.X + prev.Width * 0.34f, prev.Y + prev.Height * 0.42f),
                            new PointF(prev.X + prev.Width * 0.50f, prev.Y + prev.Height * 0.30f),
                            new PointF(prev.X + prev.Width * 0.68f, prev.Y + prev.Height * 0.46f),
                            new PointF(prev.X + prev.Width * 0.85f, prev.Y + prev.Height * 0.34f),
                            new PointF(prev.X + prev.Width * 0.42f, prev.Y + prev.Height * 0.72f),
                            new PointF(prev.X + prev.Width * 0.78f, prev.Y + prev.Height * 0.74f)
                        };
                        for (int f = 0; f < flakes.Length; f++)
                        {
                            if (f % 2 == 0)
                            {
                                UiAnim.DrawSnowflake(g, flakes[f].X, flakes[f].Y, 3.3f * dpiScale, f * 17f,
                                    Color.FromArgb(215, 240, 248, 255), Math.Max(0.8f, 0.9f * dpiScale), detailed: false);
                            }
                            else
                            {
                                float r = 1.6f * dpiScale;
                                using (SolidBrush sb = new SolidBrush(Color.FromArgb(195, Color.White)))
                                    g.FillEllipse(sb, flakes[f].X - r, flakes[f].Y - r, r * 2f, r * 2f);
                            }
                        }

                        float driftH = Math.Max(4f, sc(5));
                        using (SolidBrush db = new SolidBrush(Color.FromArgb(190, 236, 245, 255)))
                            g.FillRectangle(db, prev.X, prev.Bottom - driftH, prev.Width, driftH + 1f);
                    }
                    else if (tp.HasParticles)
                    {
                        Color ptCol = tp.IsDark ? Color.FromArgb(195, 255, 255, 255) : Color.FromArgb(165, 15, 23, 42);
                        Color lnCol = tp.IsDark ? Color.FromArgb(75, 203, 213, 225) : Color.FromArgb(65, 51, 65, 85);
                        PointF[] dots =
                        {
                            new PointF(prev.X + prev.Width * 0.22f, prev.Y + prev.Height * 0.25f),
                            new PointF(prev.X + prev.Width * 0.48f, prev.Y + prev.Height * 0.18f),
                            new PointF(prev.X + prev.Width * 0.72f, prev.Y + prev.Height * 0.36f),
                            new PointF(prev.X + prev.Width * 0.36f, prev.Y + prev.Height * 0.68f),
                            new PointF(prev.X + prev.Width * 0.64f, prev.Y + prev.Height * 0.76f),
                            new PointF(prev.X + prev.Width * 0.86f, prev.Y + prev.Height * 0.62f)
                        };
                        using (Pen lp = new Pen(lnCol, Math.Max(0.8f, 0.9f * dpiScale)))
                        {
                            g.DrawLine(lp, dots[0], dots[1]);
                            g.DrawLine(lp, dots[1], dots[2]);
                            g.DrawLine(lp, dots[0], dots[3]);
                            g.DrawLine(lp, dots[3], dots[4]);
                            g.DrawLine(lp, dots[2], dots[4]);
                            g.DrawLine(lp, dots[2], dots[5]);
                            g.DrawLine(lp, dots[4], dots[5]);
                        }
                        float dotR = 2f * dpiScale;
                        using (SolidBrush pb = new SolidBrush(ptCol))
                        {
                            foreach (PointF d in dots)
                                g.FillEllipse(pb, d.X - dotR, d.Y - dotR, dotR * 2f, dotR * 2f);
                        }
                    }

                        g.Clip = oldClip;
                    }
                    using (Pen pBorder = new Pen(tp.Border, 1f))
                        g.DrawPath(pBorder, pp);
                }

                TextRenderer.DrawText(g, title, FCardTitle, new Point(rect.X + sc(10), rect.Bottom - sc(39)), selected ? hiAccent : cur.TextPrimary);
                TextRenderer.DrawText(g, sub, FCardSub, new Point(rect.X + sc(10), rect.Bottom - sc(20)), cur.TextSecondary);

                if (selected)
                {
                    Rectangle chk = new Rectangle(rect.Right - sc(26), rect.Bottom - sc(34), sc(18), sc(18));
                    using (SolidBrush cb = new SolidBrush(hiAccent))
                        g.FillEllipse(cb, chk);
                    using (Pen wp = new Pen(tp.AccentText, Math.Max(1.4f, 1.7f * dpiScale)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        g.DrawLines(wp, new[]
                        {
                            new PointF(chk.X + 4.5f * dpiScale, chk.Y + 9.2f * dpiScale),
                            new PointF(chk.X + 7.8f * dpiScale, chk.Y + 12.5f * dpiScale),
                            new PointF(chk.X + 13.5f * dpiScale, chk.Y + 6.0f * dpiScale)
                        });
                    }
                }

                Color bCol = selected ? hiAccent : (hovered ? Color.FromArgb(180, hiAccent) : cur.Border);
                using (Pen bp = new Pen(bCol, selected ? Math.Max(1.5f, 2f * dpiScale) : Math.Max(1f, 1.1f * dpiScale)))
                    g.DrawPath(bp, cp);
            }
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
                clock.Stop();
                if (blurredBackdrop != null) blurredBackdrop.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    public sealed class ModernColorPickerDialog : Form
    {
        static readonly Font FTitle = new Font("Segoe UI Semibold", 10.5f);
        static readonly Font FRgb = new Font("Segoe UI", 8.2f);
        static readonly Font FBtn = new Font("Segoe UI Semibold", 9f);

        readonly Func<Color, Color> colorSanitizer;
        readonly string titleText;
        float hue;
        float sat;
        float val;
        int dragMode;
        bool closeHovered;
        bool cancelHovered;
        bool okHovered;
        bool suppressHex;

        Bitmap svBitmap;
        Bitmap hueBitmap;
        float svCachedHue = -1f;

        readonly float dpiScale;
        readonly Rectangle closeRect;
        readonly Rectangle svRect;
        readonly Rectangle hueRect;
        readonly Rectangle hueHitRect;
        readonly Rectangle previewRect;
        readonly Rectangle cancelRect;
        readonly Rectangle okRect;
        readonly TextBox txtHex;

        public Color SelectedColor
        {
            get
            {
                Color raw = HsvToColor(hue, sat, val);
                return colorSanitizer != null ? colorSanitizer(raw) : raw;
            }
        }

        public ModernColorPickerDialog(Form owner, Color initialColor, Func<Color, Color> sanitizer = null, string title = "Палитра цвета")
        {
            colorSanitizer = sanitizer;
            titleText = string.IsNullOrWhiteSpace(title) ? "Палитра цвета" : title;
            ColorToHsv(initialColor, out hue, out sat, out val);

            Control dpiRef = owner ?? (Control)this;
            dpiScale = Theme.GetDpiFactor(dpiRef);
            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(sc(304), sc(344));
            DoubleBuffered = true;
            KeyPreview = true;
            Owner = owner;

            closeRect = new Rectangle(ClientSize.Width - sc(36), sc(12), sc(24), sc(24));
            svRect = new Rectangle(sc(18), sc(48), sc(268), sc(162));
            hueRect = new Rectangle(sc(18), sc(222), sc(268), sc(16));
            hueHitRect = Rectangle.Inflate(hueRect, Math.Max(4, sc(4)), Math.Max(6, sc(6)));
            previewRect = new Rectangle(sc(18), sc(250), sc(44), sc(32));
            cancelRect = new Rectangle(sc(18), sc(296), sc(126), sc(32));
            okRect = new Rectangle(sc(160), sc(296), sc(126), sc(32));

            ThemePalette p = Theme.Current;
            BackColor = p.BgMain;

            txtHex = new TextBox
            {
                Location = new Point(sc(78), sc(258)),
                Size = new Size(sc(84), sc(20)),
                Font = new Font("Consolas", 9.6f, FontStyle.Bold),
                BorderStyle = BorderStyle.None,
                AutoSize = false,
                BackColor = p.BgInput,
                ForeColor = p.TextPrimary,
                MaxLength = 7,
                Text = Theme.ToHex(initialColor)
            };
            txtHex.TextChanged += OnHexChanged;
            Controls.Add(txtHex);

            BuildHueBitmap();
            RebuildSvBitmap();

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
            };
            MouseDown += OnPickerMouseDown;
            MouseMove += OnPickerMouseMove;
            MouseUp += OnPickerMouseUp;
        }

        void OnHexChanged(object sender, EventArgs e)
        {
            if (suppressHex) return;
            string s = (txtHex.Text ?? "").Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return;
            int rgb;
            if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out rgb))
                return;
            Color c = Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            ColorToHsv(c, out hue, out sat, out val);
            RebuildSvBitmap();
            Invalidate();
        }

        void SyncHexBox()
        {
            suppressHex = true;
            try { txtHex.Text = Theme.ToHex(SelectedColor); }
            finally { suppressHex = false; }
        }

        void OnPickerMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (closeRect.Contains(e.Location) || cancelRect.Contains(e.Location))
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            if (okRect.Contains(e.Location))
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            if (svRect.Contains(e.Location))
            {
                dragMode = 1;
                Capture = true;
                UpdateSvFromPoint(e.Location);
                return;
            }
            if (hueHitRect.Contains(e.Location))
            {
                dragMode = 2;
                Capture = true;
                UpdateHueFromX(e.X);
                return;
            }
        }

        void OnPickerMouseMove(object sender, MouseEventArgs e)
        {
            if (dragMode == 1) { UpdateSvFromPoint(e.Location); return; }
            if (dragMode == 2) { UpdateHueFromX(e.X); return; }

            bool nClose = closeRect.Contains(e.Location);
            bool nCancel = cancelRect.Contains(e.Location);
            bool nOk = okRect.Contains(e.Location);
            bool overTrack = svRect.Contains(e.Location) || hueHitRect.Contains(e.Location);

            if (nClose != closeHovered || nCancel != cancelHovered || nOk != okHovered)
            {
                closeHovered = nClose;
                cancelHovered = nCancel;
                okHovered = nOk;
                Invalidate();
            }
            Cursor = (nClose || nCancel || nOk || overTrack) ? Cursors.Hand : Cursors.Default;
        }

        void OnPickerMouseUp(object sender, MouseEventArgs e)
        {
            if (dragMode != 0)
            {
                dragMode = 0;
                Capture = false;
            }
        }

        void UpdateSvFromPoint(Point pt)
        {
            sat = Math.Max(0f, Math.Min(1f, (float)(pt.X - svRect.Left) / svRect.Width));
            val = Math.Max(0f, Math.Min(1f, 1f - (float)(pt.Y - svRect.Top) / svRect.Height));
            SyncHexBox();
            Invalidate();
        }

        void UpdateHueFromX(int x)
        {
            float t = Math.Max(0f, Math.Min(1f, (float)(x - hueRect.Left) / hueRect.Width));
            hue = t * 359.9f;
            RebuildSvBitmap();
            SyncHexBox();
            Invalidate();
        }

        void BuildHueBitmap()
        {
            if (hueBitmap != null) hueBitmap.Dispose();
            hueBitmap = new Bitmap(hueRect.Width, hueRect.Height, PixelFormat.Format24bppRgb);
            for (int x = 0; x < hueRect.Width; x++)
            {
                float h = (float)x / Math.Max(1, hueRect.Width - 1) * 359.9f;
                Color c = HsvToColor(h, 1f, 1f);
                for (int y = 0; y < hueRect.Height; y++)
                    hueBitmap.SetPixel(x, y, c);
            }
        }

        void RebuildSvBitmap()
        {
            if (svBitmap != null && Math.Abs(svCachedHue - hue) < 0.25f) return;
            svCachedHue = hue;
            if (svBitmap != null) svBitmap.Dispose();

            int w = svRect.Width, h = svRect.Height;
            svBitmap = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            Color pure = HsvToColor(hue, 1f, 1f);

            BitmapData bd = svBitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[stride * h];
                for (int y = 0; y < h; y++)
                {
                    float v = 1f - (float)y / Math.Max(1, h - 1);
                    int rowOff = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        float s = (float)x / Math.Max(1, w - 1);
                        float r = (1f - s + s * (pure.R / 255f)) * v;
                        float g = (1f - s + s * (pure.G / 255f)) * v;
                        float b = (1f - s + s * (pure.B / 255f)) * v;
                        int off = rowOff + x * 3;
                        buf[off] = (byte)Math.Max(0, Math.Min(255, (int)(b * 255f + 0.5f)));
                        buf[off + 1] = (byte)Math.Max(0, Math.Min(255, (int)(g * 255f + 0.5f)));
                        buf[off + 2] = (byte)Math.Max(0, Math.Min(255, (int)(r * 255f + 0.5f)));
                    }
                }
                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            }
            finally
            {
                svBitmap.UnlockBits(bd);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            ThemePalette p = Theme.Current;
            Color cur = SelectedColor;
            float r = 7f * dpiScale;
            int pad18 = (int)Math.Round(18 * dpiScale);
            int top14 = (int)Math.Round(14 * dpiScale);

            g.Clear(p.BgMain);
            using (Pen border = new Pen(p.Border, Math.Max(1f, 1.5f * dpiScale)))
                g.DrawRectangle(border, 0.5f, 0.5f, ClientSize.Width - 1.5f, ClientSize.Height - 1.5f);

            if (txtHex != null && !txtHex.IsDisposed)
            {
                Rectangle hexFrame = txtHex.Bounds;
                hexFrame.Inflate(Math.Max(2, (int)Math.Round(4 * dpiScale)), Math.Max(2, (int)Math.Round(3 * dpiScale)));
                using (SolidBrush hbg = new SolidBrush(p.BgInput))
                    g.FillRectangle(hbg, hexFrame);
                using (Pen hpen = new Pen(p.Border, 1f))
                    g.DrawRectangle(hpen, hexFrame);
            }

            TextRenderer.DrawText(g, titleText, FTitle, new Rectangle(pad18, top14, Math.Max(100, closeRect.Left - pad18 - 8), (int)Math.Round(22 * dpiScale)), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            if (closeHovered)
            {
                using (SolidBrush hb = new SolidBrush(p.BgHover))
                    g.FillEllipse(hb, closeRect);
            }
            int arm = Math.Max(4, (int)Math.Round(4 * dpiScale));
            using (Pen xp = new Pen(closeHovered ? p.TextPrimary : p.TextSecondary, Math.Max(1.2f, 1.6f * dpiScale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                int xm = closeRect.X + closeRect.Width / 2;
                int ym = closeRect.Y + closeRect.Height / 2;
                g.DrawLine(xp, xm - arm, ym - arm, xm + arm, ym + arm);
                g.DrawLine(xp, xm + arm, ym - arm, xm - arm, ym + arm);
            }

            using (GraphicsPath svPath = RoundedRect(svRect, r))
            {
                using (Region prevClip = g.Clip)
                {
                    g.SetClip(svPath, CombineMode.Intersect);
                    if (svBitmap != null) g.DrawImage(svBitmap, svRect);
                    g.Clip = prevClip;
                }
                using (Pen bp = new Pen(p.Border, 1f))
                    g.DrawPath(bp, svPath);
            }

            float cx = svRect.Left + sat * svRect.Width;
            float cy = svRect.Top + (1f - val) * svRect.Height;
            float svR1 = 6.5f * dpiScale;
            float svR2 = 5.5f * dpiScale;
            using (Pen outer = new Pen(Color.FromArgb(180, 0, 0, 0), Math.Max(1.5f, 2.2f * dpiScale)))
            using (Pen inner = new Pen(Color.White, Math.Max(1.2f, 1.8f * dpiScale)))
            {
                g.DrawEllipse(outer, cx - svR1, cy - svR1, svR1 * 2f, svR1 * 2f);
                g.DrawEllipse(inner, cx - svR2, cy - svR2, svR2 * 2f, svR2 * 2f);
            }

            using (GraphicsPath hPath = RoundedRect(hueRect, r))
            {
                using (Region prevClip = g.Clip)
                {
                    g.SetClip(hPath, CombineMode.Intersect);
                    if (hueBitmap != null) g.DrawImage(hueBitmap, hueRect);
                    g.Clip = prevClip;
                }
                using (Pen bp = new Pen(p.Border, 1f))
                    g.DrawPath(bp, hPath);
            }
            float hx = hueRect.Left + (hue / 359.9f) * hueRect.Width;
            float hy = hueRect.Top + hueRect.Height / 2f;
            float hR1 = 7f * dpiScale;
            float hR2 = 8f * dpiScale;
            using (SolidBrush hb = new SolidBrush(HsvToColor(hue, 1f, 1f)))
            using (Pen hring = new Pen(Color.White, Math.Max(1.5f, 2.2f * dpiScale)))
            using (Pen hsh = new Pen(Color.FromArgb(130, 0, 0, 0), Math.Max(1f, dpiScale)))
            {
                g.FillEllipse(hb, hx - hR1, hy - hR1, hR1 * 2f, hR1 * 2f);
                g.DrawEllipse(hring, hx - hR1, hy - hR1, hR1 * 2f, hR1 * 2f);
                g.DrawEllipse(hsh, hx - hR2, hy - hR2, hR2 * 2f, hR2 * 2f);
            }

            using (GraphicsPath prPath = RoundedRect(previewRect, r))
            {
                using (SolidBrush prBr = new SolidBrush(cur))
                    g.FillPath(prBr, prPath);
                using (Pen prPen = new Pen(p.Border, 1f))
                    g.DrawPath(prPen, prPath);
            }
            string rgbText = string.Format("RGB: {0}, {1}, {2}", cur.R, cur.G, cur.B);
            int rgbLeft = txtHex.Right + (int)Math.Round(8 * dpiScale);
            TextRenderer.DrawText(g, rgbText, FRgb,
                new Rectangle(rgbLeft, previewRect.Top, Math.Max(40, svRect.Right - rgbLeft), previewRect.Height), p.TextSecondary,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            using (GraphicsPath cp = RoundedRect(cancelRect, r))
            {
                using (SolidBrush cb = new SolidBrush(cancelHovered ? p.BgHover : p.BgCard))
                    g.FillPath(cb, cp);
                using (Pen cpen = new Pen(p.Border, 1f))
                    g.DrawPath(cpen, cp);
            }
            TextRenderer.DrawText(g, "Отмена", FBtn, cancelRect, p.TextPrimary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            float lum = (0.299f * cur.R + 0.587f * cur.G + 0.114f * cur.B) / 255f;
            Color okText = lum > 0.65f ? Color.FromArgb(24, 24, 27) : Color.White;
            Color okFill = okHovered ? ControlPaint.Light(cur, 0.1f) : cur;
            using (GraphicsPath op = RoundedRect(okRect, r))
            using (SolidBrush ob = new SolidBrush(okFill))
                g.FillPath(ob, op);
            TextRenderer.DrawText(g, "Выбрать", FBtn, okRect, okText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static Color HsvToColor(float h, float s, float v)
        {
            h = ((h % 360f) + 360f) % 360f;
            float c = v * s;
            float x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
            float m = v - c;
            float r = 0, g = 0, b = 0;
            if (h < 60f) { r = c; g = x; }
            else if (h < 120f) { r = x; g = c; }
            else if (h < 180f) { g = c; b = x; }
            else if (h < 240f) { g = x; b = c; }
            else if (h < 300f) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, (int)Math.Round((r + m) * 255f))),
                Math.Max(0, Math.Min(255, (int)Math.Round((g + m) * 255f))),
                Math.Max(0, Math.Min(255, (int)Math.Round((b + m) * 255f))));
        }

        static void ColorToHsv(Color c, out float h, out float s, out float v)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            float d = max - min;
            v = max;
            s = max <= 0.0001f ? 0f : d / max;
            if (d <= 0.0001f) h = 0f;
            else if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * (((b - r) / d) + 2f);
            else h = 60f * (((r - g) / d) + 4f);
            if (h < 0f) h += 360f;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (svBitmap != null) svBitmap.Dispose();
                if (hueBitmap != null) hueBitmap.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    public sealed class PresetDropdownPopup : Form
    {
        static readonly Font FEmpty = new Font("Segoe UI", 8.8f);
        static readonly Font FName = new Font("Segoe UI Semibold", 9.0f);
        static readonly Font FParams = new Font("Segoe UI", 7.9f);
        static readonly Font FBadge = new Font("Segoe UI Semibold", 7.6f);
        static readonly Font FDel = new Font("Segoe UI", 8.5f, FontStyle.Bold);

        const int PopupWidth = 536;
        const int StartHeight = 14;
        const double OpenDurationMs = 190.0;
        const double CloseDurationMs = 140.0;

        sealed class PresetListCanvas : Panel, ISmoothWheelConsumer
        {
            public PresetListCanvas()
            {
                DoubleBuffered = true;
                TabStop = false;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }

        readonly SmoothScrollEngine listScroll = new SmoothScrollEngine();
        readonly System.Windows.Forms.Timer scrollAnimTimer;
        readonly Stopwatch scrollClock = new Stopwatch();
        long lastScrollTicks;

        readonly int scaledPopupWidth;
        readonly int scaledStartHeight;
        readonly int rowHeight;
        readonly int headerHeight;
        readonly int footerHeight;
        readonly List<BypassPreset> items = new List<BypassPreset>();
        readonly string activeStrategyName;
        readonly Action<BypassPreset> onApplyCb;
        readonly Action<BypassPreset> onDeleteCb;
        readonly Action onWizardCb;
        readonly Action onClosedCb;
        readonly Panel contentRoot;
        readonly PresetListCanvas listCanvas;
        readonly Panel footerPanel;
        readonly Label lblHeaderTitle;
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch animClock = new Stopwatch();

        int targetHeight;
        int scrollOffset;
        int hoverIdx = -1;
        bool hoverDelete;
        int tipIdx = -1;
        HelpTooltipPopup hoverTip;
        bool animOut;
        bool closing;
        bool closedNotified;

        public int ScaledPopupWidth { get { return scaledPopupWidth; } }

        int S(int px) { return Theme.Scale(this, px); }

        public PresetDropdownPopup(
            IList<BypassPreset> presets,
            string activeStrategy,
            Action<BypassPreset> onApply,
            Action<BypassPreset> onDelete,
            Action onOpenWizard,
            Action onClosedCallback)
        {
            ThemePalette p = Theme.Current;
            if (presets != null) items.AddRange(presets);
            activeStrategyName = activeStrategy ?? "";
            onApplyCb = onApply;
            onDeleteCb = onDelete;
            onWizardCb = onOpenWizard;
            onClosedCb = onClosedCallback;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            TopMost = false;
            KeyPreview = true;
            BackColor = p.Border;
            Font = new Font("Segoe UI", 9.0f);

            scaledPopupWidth = S(PopupWidth);
            scaledStartHeight = S(StartHeight);
            headerHeight = S(38);
            rowHeight = S(48);
            footerHeight = S(46);

            contentRoot = new Panel
            {
                Location = new Point(S(1), S(1)),
                Width = scaledPopupWidth - S(2),
                BackColor = p.BgCard
            };

            Panel stripe = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(scaledPopupWidth - S(2), Math.Max(2, S(3))),
                BackColor = p.Accent
            };
            contentRoot.Controls.Add(stripe);

            lblHeaderTitle = new Label
            {
                Text = "Конфигурации (" + items.Count + ")",
                Font = new Font("Segoe UI Semibold", 9.4f),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Location = new Point(S(14), S(10)),
                Size = new Size(S(240), S(20))
            };
            Label lblHeaderHint = new Label
            {
                Text = "Наведите на строку для пингов и параметров",
                Font = new Font("Segoe UI", 8.0f),
                ForeColor = p.TextMuted,
                BackColor = Color.Transparent,
                Location = new Point(S(250), S(11)),
                Size = new Size(scaledPopupWidth - S(266), S(18)),
                TextAlign = ContentAlignment.MiddleRight
            };
            contentRoot.Controls.Add(lblHeaderTitle);
            contentRoot.Controls.Add(lblHeaderHint);

            listCanvas = new PresetListCanvas
            {
                Location = new Point(0, headerHeight),
                Width = scaledPopupWidth - S(2),
                BackColor = p.BgCard,
                Cursor = Cursors.Hand
            };
            listCanvas.Paint += OnListPaint;
            listCanvas.MouseMove += OnListMouseMove;
            listCanvas.MouseLeave += delegate
            {
                hoverIdx = -1;
                hoverDelete = false;
                HideRowTooltip();
                listCanvas.Invalidate();
            };
            listCanvas.MouseDown += OnListMouseDown;
            listCanvas.MouseUp += delegate
            {
                if (listScroll.Dragging)
                {
                    listScroll.EndDrag();
                    listCanvas.Invalidate();
                }
            };
            listCanvas.MouseCaptureChanged += delegate
            {
                if (listScroll.Dragging)
                {
                    listScroll.EndDrag();
                    listCanvas.Invalidate();
                }
            };
            contentRoot.Controls.Add(listCanvas);

            footerPanel = new Panel
            {
                Width = scaledPopupWidth - S(2),
                Height = footerHeight,
                BackColor = p.BgSidebar
            };
            footerPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border))
                    e.Graphics.DrawLine(pen, 0, 0, footerPanel.Width, 0);
            };
            Label lblFoot = new Label
            {
                Text = "Клик по строке сразу применяет стратегию и настройки",
                Font = new Font("Segoe UI", 8.0f),
                ForeColor = p.TextMuted,
                BackColor = Color.Transparent,
                Location = new Point(S(14), S(14)),
                Size = new Size(scaledPopupWidth - S(190), S(18))
            };
            Button btnWiz = Theme.CreateButton("Мастер настройки");
            btnWiz.Size = new Size(S(148), S(28));
            btnWiz.Location = new Point(scaledPopupWidth - S(164), S(9));
            btnWiz.Click += delegate
            {
                BeginClose();
                if (onWizardCb != null) onWizardCb();
            };
            footerPanel.Controls.Add(lblFoot);
            footerPanel.Controls.Add(btnWiz);
            contentRoot.Controls.Add(footerPanel);

            Controls.Add(contentRoot);
            RecalculateLayout(resizeNow: true);

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += OnAnimTick;
            scrollAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
            scrollAnimTimer.Tick += delegate
            {
                if (IsDisposed) { scrollAnimTimer.Stop(); return; }
                long now = scrollClock.ElapsedTicks;
                double dt = (double)(now - lastScrollTicks) / Stopwatch.Frequency;
                lastScrollTicks = now;
                if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 60.0;
                bool active = listScroll.Step(dt);
                scrollOffset = (int)Math.Round(listScroll.CurrentY);
                listCanvas.Invalidate();
                if (!active) { scrollAnimTimer.Stop(); scrollClock.Stop(); }
            };
            Deactivate += delegate { BeginClose(); };
            HandleCreated += delegate { Theme.ApplyNativeScrollbars(this, p); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                    BeginClose();
            };
        }

        void RecalculateLayout(bool resizeNow)
        {
            lblHeaderTitle.Text = "Конфигурации (" + items.Count + ")";
            int listH = items.Count == 0
                ? S(56)
                : Math.Min(6, items.Count) * rowHeight + S(6);
            int totalH = items.Count == 0 ? 0 : (items.Count * rowHeight + S(6));
            listScroll.SetBounds(totalH, listH, clampImmediate: true);
            scrollOffset = (int)Math.Round(listScroll.CurrentY);
            listCanvas.Height = listH;
            footerPanel.Location = new Point(0, headerHeight + listH);
            targetHeight = headerHeight + listH + footerHeight + S(2);
            contentRoot.Height = targetHeight - S(2);
            if (resizeNow)
                Size = new Size(scaledPopupWidth, scaledStartHeight);
            else if (!closing)
                Height = targetHeight;
        }

        Rectangle GetRowRect(int idx, int yStart)
        {
            int rightPad = listScroll.HasScrollbar ? S(24) : S(16);
            return new Rectangle(S(8), yStart + idx * rowHeight - scrollOffset, Math.Max(80, listCanvas.Width - rightPad), rowHeight - S(4));
        }

        Rectangle GetDeleteRect(Rectangle rowRect)
        {
            int btnSz = S(24);
            return new Rectangle(rowRect.Right - S(6) - btnSz, rowRect.Y + (rowRect.Height - btnSz) / 2, btnSz, btnSz);
        }

        void OnListMouseMove(object sender, MouseEventArgs e)
        {
            float dpi = Theme.GetDpiFactor(this);
            if (listScroll.Dragging)
            {
                listScroll.DragMove(e.Y, listCanvas.Height, dpi);
                scrollOffset = (int)Math.Round(listScroll.CurrentY);
                listCanvas.Invalidate();
                return;
            }
            if (items.Count == 0) return;
            int yStart = S(4);
            int found = -1;
            bool del = false;
            if (!listScroll.HasScrollbar || e.X < listCanvas.Width - S(14))
            {
                for (int i = 0; i < items.Count; i++)
                {
                    Rectangle rr = GetRowRect(i, yStart);
                    if (rr.Contains(e.Location))
                    {
                        found = i;
                        del = GetDeleteRect(rr).Contains(e.Location);
                        break;
                    }
                }
            }
            if (found != hoverIdx || del != hoverDelete)
            {
                hoverIdx = found;
                hoverDelete = del;
                listCanvas.Invalidate();
            }
            if (hoverIdx >= 0 && !hoverDelete)
            {
                if (tipIdx != hoverIdx)
                    ShowRowTooltip(hoverIdx, GetRowRect(hoverIdx, yStart));
            }
            else
            {
                HideRowTooltip();
            }
        }

        void OnListMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || items.Count == 0) return;
            if (listScroll.HasScrollbar)
            {
                float dpi = Theme.GetDpiFactor(this);
                if (listScroll.HitTestScrollbarArea(e.Location, listCanvas.Width, listCanvas.Height, dpi))
                {
                    Rectangle thumb = listScroll.GetThumbRect(listCanvas.Width, listCanvas.Height, dpi);
                    if (thumb.Contains(e.Location))
                    {
                        listScroll.BeginDrag(e.Y);
                        listCanvas.Capture = true;
                    }
                    else
                    {
                        listScroll.JumpToTrackPoint(e.Y, listCanvas.Height, dpi);
                        scrollOffset = (int)Math.Round(listScroll.CurrentY);
                    }
                    HideRowTooltip();
                    listCanvas.Invalidate();
                    return;
                }
            }
            int yStart = S(4);
            for (int i = 0; i < items.Count; i++)
            {
                Rectangle rr = GetRowRect(i, yStart);
                if (!rr.Contains(e.Location)) continue;
                BypassPreset chosen = items[i];
                if (GetDeleteRect(rr).Contains(e.Location))
                {
                    HideRowTooltip();
                    items.RemoveAt(i);
                    hoverIdx = -1;
                    hoverDelete = false;
                    if (onDeleteCb != null) onDeleteCb(chosen);
                    RecalculateLayout(resizeNow: false);
                    listCanvas.Invalidate();
                    return;
                }
                HideRowTooltip();
                BeginClose();
                if (onApplyCb != null) onApplyCb(chosen);
                return;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollListByDelta(e.Delta);
        }

        void ScrollListByDelta(int wheelDelta)
        {
            if (items.Count == 0 || !listScroll.HasScrollbar) return;
            listScroll.AddWheelDelta(wheelDelta, rowHeight);
            if (!scrollClock.IsRunning) { scrollClock.Restart(); lastScrollTicks = 0; }
            if (!scrollAnimTimer.Enabled) scrollAnimTimer.Start();
            HideRowTooltip();
        }

        void ShowRowTooltip(int idx, Rectangle rowRect)
        {
            if (idx < 0 || idx >= items.Count || closing || IsDisposed) return;
            HideRowTooltip();
            tipIdx = idx;
            BypassPreset pr = items[idx];
            hoverTip = new HelpTooltipPopup(pr.Name ?? pr.Strategy, pr.FullTooltipBody());
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int gap = S(8);
            Point rowScreen = listCanvas.PointToScreen(new Point(0, rowRect.Y));
            int tx = Right + gap;
            if (tx + hoverTip.Width > wa.Right - gap)
                tx = Left - hoverTip.Width - gap;
            tx = Math.Max(wa.Left + gap, Math.Min(tx, wa.Right - hoverTip.Width - gap));
            int ty = Math.Max(wa.Top + gap, Math.Min(rowScreen.Y, wa.Bottom - hoverTip.Height - gap));
            hoverTip.ShowNoActivateAt(new Point(tx, ty));
        }

        void HideRowTooltip()
        {
            tipIdx = -1;
            if (hoverTip != null)
            {
                try
                {
                    if (!hoverTip.IsDisposed) hoverTip.Close();
                    hoverTip.Dispose();
                }
                catch { }
                hoverTip = null;
            }
        }

        void OnListPaint(object sender, PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(p.BgCard);

            if (items.Count == 0)
            {
                TextRenderer.DrawText(g, "Сохранённых конфигураций пока нет — запустите мастер настройки", FEmpty,
                    listCanvas.ClientRectangle, p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                return;
            }

            int yStart = S(4);
            for (int i = 0; i < items.Count; i++)
            {
                Rectangle rr = GetRowRect(i, yStart);
                if (rr.Bottom < 0 || rr.Top > listCanvas.Height) continue;

                BypassPreset pr = items[i];
                bool isActive = !string.IsNullOrEmpty(activeStrategyName)
                    && string.Equals(pr.Strategy, activeStrategyName, StringComparison.OrdinalIgnoreCase);
                bool isHover = hoverIdx == i;

                Color fill = isHover ? p.BgHover : (isActive ? p.BgSelected : p.BgInput);
                Color border = isActive ? p.Accent : (isHover ? p.Accent : p.Border);
                using (GraphicsPath rp = Theme.CreateRoundedPath(new RectangleF(rr.X, rr.Y, rr.Width, rr.Height), S(6)))
                {
                    using (SolidBrush br = new SolidBrush(fill))
                        g.FillPath(br, rp);
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, rp);
                }

                Rectangle delRect = GetDeleteRect(rr);
                if (isHover && hoverDelete)
                {
                    using (SolidBrush db = new SolidBrush(Color.FromArgb(42, p.Danger)))
                        g.FillRectangle(db, delRect);
                }
                TextRenderer.DrawText(g, "✕", FDel, delRect,
                    isHover && hoverDelete ? p.Danger : p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                int pingW = S(52);
                Rectangle pingRect = new Rectangle(delRect.Left - S(4) - pingW, rr.Y + S(5), pingW, S(20));
                long shownPing = pr.VoiceOk && pr.VoicePingMs >= 0 ? pr.VoicePingMs : pr.AvgPingMs;
                string pingText = shownPing >= 0 ? (shownPing + " мс") : "—";
                Color pingCol = shownPing >= 0
                    ? (shownPing <= 80 ? p.Success : (shownPing <= 180 ? p.Accent : p.Warning))
                    : p.TextMuted;
                TextRenderer.DrawText(g, pingText, FBadge, pingRect, pingCol,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                int badgeX = pingRect.Left - S(6);
                badgeX = DrawMiniBadge(g, FBadge, pr.YouTubeOk ? "YT OK" : "YT —", pr.YouTubeOk ? p.Success : p.Danger, badgeX, rr.Y + S(6));
                string voiceTxt = pr.VoiceTested ? (pr.VoiceOk ? "Голос OK" : "Голос —") : "Голос ?";
                Color voiceCol = pr.VoiceTested ? (pr.VoiceOk ? p.Success : p.Danger) : p.TextMuted;
                badgeX = DrawMiniBadge(g, FBadge, voiceTxt, voiceCol, badgeX - S(4), rr.Y + S(6));
                badgeX = DrawMiniBadge(g, FBadge, pr.DiscordOk ? "DC OK" : "DC —", pr.DiscordOk ? p.Success : p.Danger, badgeX - S(4), rr.Y + S(6));

                int leftX = rr.X + S(10);
                if (isActive)
                {
                    using (SolidBrush actBr = new SolidBrush(p.Success))
                        g.FillEllipse(actBr, leftX, rr.Y + S(10), S(7), S(7));
                    leftX += S(13);
                }

                int nameW = Math.Max(S(80), badgeX - leftX - S(8));
                TextRenderer.DrawText(g, pr.Name ?? pr.Strategy, FName,
                    new Rectangle(leftX, rr.Y + S(4), nameW, S(20)), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                int subW = Math.Max(S(100), delRect.Left - (rr.X + S(10)) - S(8));
                TextRenderer.DrawText(g, pr.ParamsSummary(), FParams,
                    new Rectangle(rr.X + S(10), rr.Y + S(24), subW, S(16)), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
            if (listScroll.HasScrollbar)
                listScroll.DrawScrollbar(g, listCanvas.Width, listCanvas.Height, Theme.GetDpiFactor(this), p);
        }

        static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            GraphicsPath gp = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        int DrawMiniBadge(Graphics g, Font font, string text, Color color, int rightEdge, int y)
        {
            Size sz = TextRenderer.MeasureText(g, text, font, new Size(S(120), S(20)), TextFormatFlags.NoPadding);
            int w = sz.Width + S(10);
            int h = S(18);
            int x = rightEdge - w;
            Rectangle r = new Rectangle(x, y, w, h);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(26, color)))
            using (Pen pen = new Pen(Color.FromArgb(95, color), 1f))
            {
                g.FillRectangle(bg, r);
                g.DrawRectangle(pen, r);
            }
            TextRenderer.DrawText(g, text, font, r, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return x;
        }

        public void ShowAnimatedAt(Form owner, Point screenLocation)
        {
            if (owner != null)
            {
                Rectangle wa = Screen.FromControl(owner).WorkingArea;
                int margin = S(8);
                int x = Math.Max(wa.Left + margin, Math.Min(screenLocation.X, wa.Right - scaledPopupWidth - margin));
                int y = Math.Max(wa.Top + margin, Math.Min(screenLocation.Y, wa.Bottom - targetHeight - margin));
                Location = new Point(x, y);
            }
            else
            {
                Location = screenLocation;
            }

            closing = false;
            animOut = false;
            Size = new Size(scaledPopupWidth, scaledStartHeight);
            Opacity = 0.20;
            animClock.Restart();
            animTimer.Start();
            if (owner != null) Show(owner);
            else Show();
            Activate();
        }

        public void BeginClose()
        {
            HideRowTooltip();
            if (closing || IsDisposed) return;
            closing = true;
            animOut = true;
            animClock.Restart();
            if (!animTimer.Enabled) animTimer.Start();
        }

        public void CloseImmediate()
        {
            HideRowTooltip();
            closing = true;
            if (animTimer != null) animTimer.Stop();
            if (!IsDisposed) Close();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (!animOut)
            {
                double t = Math.Min(1.0, animClock.Elapsed.TotalMilliseconds / OpenDurationMs);
                double inv = 1.0 - t;
                double ease = 1.0 - inv * inv * inv;
                int h = Math.Max(scaledStartHeight, (int)Math.Round(scaledStartHeight + (targetHeight - scaledStartHeight) * ease));
                Height = h;
                Opacity = Math.Min(1.0, 0.20 + 0.80 * ease);
                if (t >= 1.0)
                {
                    animTimer.Stop();
                    Height = targetHeight;
                    Opacity = 1.0;
                }
            }
            else
            {
                double t = Math.Min(1.0, animClock.Elapsed.TotalMilliseconds / CloseDurationMs);
                double inv = 1.0 - t;
                double ease = inv * inv;
                int minH = Math.Max(4, S(10));
                int h = Math.Max(minH, (int)Math.Round(minH + (targetHeight - minH) * ease));
                Height = h;
                Opacity = Math.Max(0.05, ease);
                if (t >= 1.0)
                {
                    animTimer.Stop();
                    Close();
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            HideRowTooltip();
            if (animTimer != null) animTimer.Stop();
            if (!closedNotified)
            {
                closedNotified = true;
                if (onClosedCb != null)
                {
                    try { onClosedCb(); } catch { }
                }
            }
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                HideRowTooltip();
                if (animTimer != null) animTimer.Dispose();
                if (scrollAnimTimer != null) { scrollAnimTimer.Stop(); scrollAnimTimer.Dispose(); }
                scrollClock.Stop();
            }
            base.Dispose(disposing);
        }
    }

    public sealed class DnsPickerDialog : Form
    {
        public DnsPreset SelectedPreset { get; private set; }
        readonly List<(DnsPreset Preset, Panel Card)> cards = new List<(DnsPreset, Panel)>();

        public DnsPickerDialog()
        {
            ThemePalette p = Theme.Current;
            SuspendLayout();

            Text = "Настройка DNS";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(536, 448);
            BackColor = p.BgMain;
            ForeColor = p.TextPrimary;
            Font = new Font("Segoe UI", 9.2f);
            DoubleBuffered = true;
            try { Icon = AppIcons.GetAppIcon(); } catch { }
            HandleCreated += delegate { Theme.ApplyTitleBar(this, Theme.Current); };

            Label lblTitle = new Label
            {
                Text = "Выбор DNS-провайдера",
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Location = new Point(20, 16),
                AutoSize = true
            };

            string detectedId;
            string currentSummary = DnsManager.GetCurrentDnsSummary(out detectedId);
            Label lblCurrent = new Label
            {
                Text = "Сейчас: " + currentSummary,
                Font = new Font("Segoe UI", 8.6f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                Location = new Point(20, 46),
                Size = new Size(496, 20),
                AutoEllipsis = true
            };

            Controls.Add(lblTitle);
            Controls.Add(lblCurrent);

            int y = 76;
            foreach (DnsPreset preset in DnsManager.Presets)
            {
                DnsPreset captured = preset;
                bool isSel = string.Equals(preset.Id, detectedId, StringComparison.OrdinalIgnoreCase);

                Panel card = new Panel
                {
                    Location = new Point(20, y),
                    Size = new Size(496, 56),
                    BackColor = isSel ? p.BgSelected : p.BgCard,
                    Cursor = Cursors.Hand
                };
                card.Paint += delegate(object s, PaintEventArgs e)
                {
                    Graphics g = e.Graphics;
                    using (SolidBrush clr = new SolidBrush(p.BgMain))
                        g.FillRectangle(clr, card.ClientRectangle);

                    bool active = SelectedPreset == captured;
                    Color fill = active ? p.BgSelected : p.BgCard;
                    Color border = active ? p.Accent : p.Border;

                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    RectangleF rect = new RectangleF(0.5f, 0.5f, card.Width - 1f, card.Height - 1f);
                    float rad = Theme.Scale(card, 8);
                    using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
                    {
                        using (SolidBrush br = new SolidBrush(fill))
                            g.FillPath(br, gp);
                        using (Pen pen = new Pen(border, active ? 1.8f : 1f))
                            g.DrawPath(pen, gp);
                    }

                    int rSz = Theme.Scale(card, 16);
                    int rx = Theme.Scale(card, 13);
                    int ry = (card.Height - rSz) / 2;
                    if (active)
                    {
                        using (SolidBrush rbg = new SolidBrush(p.BgInput))
                            g.FillEllipse(rbg, rx, ry, rSz, rSz);
                        using (Pen rp = new Pen(p.Accent, Math.Max(1.6f, 1.8f * Theme.GetDpiFactor(card))))
                            g.DrawEllipse(rp, rx + 0.5f, ry + 0.5f, rSz - 1f, rSz - 1f);
                        int dotSz = Math.Max(6, Theme.Scale(card, 8));
                        float dx = rx + (rSz - dotSz) / 2f;
                        float dy = ry + (rSz - dotSz) / 2f;
                        using (SolidBrush db = new SolidBrush(p.Accent))
                            g.FillEllipse(db, dx, dy, dotSz, dotSz);
                    }
                    else
                    {
                        using (SolidBrush rbg = new SolidBrush(p.BgInput))
                            g.FillEllipse(rbg, rx, ry, rSz, rSz);
                        using (Pen rp = new Pen(Theme.SecondaryButtonBorder(p), 1.4f))
                            g.DrawEllipse(rp, rx + 0.5f, ry + 0.5f, rSz - 1f, rSz - 1f);
                    }
                };

                Label lName = new Label
                {
                    Text = preset.Name,
                    Font = new Font("Segoe UI Semibold", 9.5f),
                    ForeColor = p.TextPrimary,
                    BackColor = Color.Transparent,
                    Location = new Point(38, 8),
                    Size = new Size(206, 20),
                    AutoEllipsis = true,
                    Cursor = Cursors.Hand
                };

                Label lIps = new Label
                {
                    Text = preset.ServersLabel,
                    Font = new Font("Consolas", 8.5f),
                    ForeColor = p.Accent,
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleRight,
                    Location = new Point(244, 8),
                    Size = new Size(240, 18),
                    Cursor = Cursors.Hand
                };

                Label lDesc = new Label
                {
                    Text = preset.Description,
                    Font = new Font("Segoe UI", 8.4f),
                    ForeColor = p.TextSecondary,
                    BackColor = Color.Transparent,
                    Location = new Point(38, 30),
                    Size = new Size(444, 18),
                    AutoEllipsis = true,
                    Cursor = Cursors.Hand
                };

                Action selectThis = delegate
                {
                    SelectedPreset = captured;
                    foreach (var entry in cards)
                    {
                        entry.Card.BackColor = entry.Preset == captured ? p.BgSelected : p.BgCard;
                        entry.Card.Invalidate();
                    }
                };

                card.Click += delegate { selectThis(); };
                lName.Click += delegate { selectThis(); };
                lIps.Click += delegate { selectThis(); };
                lDesc.Click += delegate { selectThis(); };

                card.Controls.Add(lName);
                card.Controls.Add(lIps);
                card.Controls.Add(lDesc);
                Controls.Add(card);
                cards.Add((captured, card));

                if (isSel) SelectedPreset = captured;
                y += 62;
            }

            if (SelectedPreset == null && cards.Count > 0)
            {
                SelectedPreset = cards[0].Preset;
                cards[0].Card.BackColor = p.BgSelected;
                cards[0].Card.Invalidate();
            }

            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = p.BgSidebar
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(p.Border, 1f))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Button btnCancel = Theme.CreateButton("Отмена");
            btnCancel.Size = new Size(104, 34);
            btnCancel.Location = new Point(282, 11);
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            Button btnApply = Theme.CreateButton("Применить", primary: true);
            btnApply.Size = new Size(124, 34);
            btnApply.Location = new Point(392, 11);
            btnApply.Click += delegate { DialogResult = DialogResult.OK; Close(); };

            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnApply);
            Controls.Add(footer);

            AcceptButton = btnApply;
            CancelButton = btnCancel;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            Theme.AttachFadeIn(this, 140);
        }
    }

    public sealed class ActionDropdownItem
    {
        public string Title;
        public string Subtitle;
        public GlyphKind Icon;
        public bool HasIcon;
        public bool Checked;
        public bool Danger;
        public bool Enabled = true;
        public Action OnClick;
    }

    public sealed class ModernActionDropdown : Form
    {
        static readonly Font FTitle = new Font("Segoe UI Semibold", 8.9f);
        static readonly Font FSub = new Font("Segoe UI", 7.6f);
        static readonly Font FCheck = new Font("Segoe UI Semibold", 9.0f);

        readonly List<ActionDropdownItem> items = new List<ActionDropdownItem>();
        readonly float dpiScale;
        int hoverIdx = -1;

        public ModernActionDropdown(IList<ActionDropdownItem> menuItems, int widthPx, float scale)
        {
            dpiScale = scale > 0.5f ? scale : 1f;
            if (menuItems != null)
            {
                for (int i = 0; i < menuItems.Count; i++)
                {
                    if (menuItems[i] != null) items.Add(menuItems[i]);
                }
            }

            ThemePalette p = Theme.Current;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = p.BgCard;
            DoubleBuffered = true;
            KeyPreview = true;
            TopMost = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            int totalH = S(8);
            for (int i = 0; i < items.Count; i++)
                totalH += string.IsNullOrEmpty(items[i].Subtitle) ? S(36) : S(48);
            int popW = Math.Max(S(210), widthPx);
            Size = new Size(popW, Math.Max(S(44), totalH));

            MouseMove += OnMenuMouseMove;
            MouseLeave += delegate { if (hoverIdx != -1) { hoverIdx = -1; Invalidate(); } };
            MouseDown += OnMenuMouseDown;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
            Deactivate += delegate { if (!IsDisposed) Close(); };
        }

        int S(int v)
        {
            return (int)Math.Round(v * dpiScale);
        }

        Rectangle GetItemRect(int idx)
        {
            int y = S(4);
            for (int i = 0; i < idx; i++)
                y += string.IsNullOrEmpty(items[i].Subtitle) ? S(36) : S(48);
            int h = string.IsNullOrEmpty(items[idx].Subtitle) ? S(36) : S(48);
            return new Rectangle(S(5), y, Math.Max(S(100), ClientSize.Width - S(10)), h - S(2));
        }

        int HitTest(Point pt)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (GetItemRect(i).Contains(pt)) return i;
            }
            return -1;
        }

        void OnMenuMouseMove(object sender, MouseEventArgs e)
        {
            int idx = HitTest(e.Location);
            if (idx >= 0 && !items[idx].Enabled) idx = -1;
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            if (idx != hoverIdx)
            {
                hoverIdx = idx;
                Invalidate();
            }
        }

        void OnMenuMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int idx = HitTest(e.Location);
            if (idx < 0 || idx >= items.Count || !items[idx].Enabled) return;
            Action cb = items[idx].OnClick;
            Close();
            if (cb != null) cb();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(p.BgCard);

            for (int i = 0; i < items.Count; i++)
            {
                ActionDropdownItem it = items[i];
                Rectangle rr = GetItemRect(i);
                bool isHover = hoverIdx == i && it.Enabled;

                if (isHover)
                {
                    Color hFill = it.Danger ? Color.FromArgb(32, p.Danger) : p.BgHover;
                    Color hBorder = it.Danger ? p.Danger : p.Accent;
                    using (GraphicsPath gp = Theme.CreateRoundedPath(new RectangleF(rr.X, rr.Y, rr.Width, rr.Height), S(6)))
                    {
                        using (SolidBrush br = new SolidBrush(hFill)) g.FillPath(br, gp);
                        using (Pen pen = new Pen(hBorder, 1f)) g.DrawPath(pen, gp);
                    }
                }

                Color titleCol = !it.Enabled ? p.TextMuted : (it.Danger ? p.Danger : p.TextPrimary);
                Color iconCol = !it.Enabled ? p.TextMuted : (it.Danger ? p.Danger : (isHover || it.Checked ? p.Accent : p.TextSecondary));
                int x = rr.X + S(10);

                if (it.HasIcon)
                {
                    int iconSz = S(16);
                    using (Bitmap bmp = AppIcons.RenderGlyph(it.Icon, iconSz, iconCol))
                    {
                        if (bmp != null)
                            g.DrawImage(bmp, new Rectangle(x, rr.Y + (rr.Height - iconSz) / 2, iconSz, iconSz));
                    }
                    x += iconSz + S(10);
                }

                int rightEdge = rr.Right - S(8);
                if (it.Checked)
                {
                    Rectangle chkRect = new Rectangle(rr.Right - S(26), rr.Y, S(20), rr.Height);
                    TextRenderer.DrawText(g, "✓", FCheck, chkRect, p.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    rightEdge = chkRect.Left - S(4);
                }

                int textW = Math.Max(S(60), rightEdge - x);
                if (string.IsNullOrEmpty(it.Subtitle))
                {
                    TextRenderer.DrawText(g, it.Title ?? "", FTitle,
                        new Rectangle(x, rr.Y, textW, rr.Height), titleCol,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                else
                {
                    TextRenderer.DrawText(g, it.Title ?? "", FTitle,
                        new Rectangle(x, rr.Y + S(5), textW, S(19)), titleCol,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, it.Subtitle, FSub,
                        new Rectangle(x, rr.Y + S(23), textW, S(16)), p.TextMuted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }

            using (Pen pen = new Pen(p.Border, 1f))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        public void ShowAtAnchor(Control anchor, bool alignRight = false)
        {
            if (anchor == null || anchor.IsDisposed) return;
            Rectangle wa = Screen.FromControl(anchor).WorkingArea;
            Point below = anchor.PointToScreen(new Point(alignRight ? (anchor.Width - Width) : 0, anchor.Height + S(4)));
            int x = Math.Max(wa.Left + S(6), Math.Min(below.X, wa.Right - Width - S(6)));
            int y = below.Y;
            if (y + Height > wa.Bottom - S(6))
            {
                Point above = anchor.PointToScreen(new Point(0, -Height - S(4)));
                if (above.Y >= wa.Top + S(6)) y = above.Y;
                else y = Math.Max(wa.Top + S(6), wa.Bottom - Height - S(6));
            }
            Location = new Point(x, y);
            Show();
            Focus();
        }
    }

    public sealed class StrategyDropdownPopup : Form
    {
        static readonly Font FTitle = new Font("Segoe UI Semibold", 9.0f);
        static readonly Font FSub = new Font("Segoe UI", 7.8f);
        static readonly Font FRowName = new Font("Segoe UI Semibold", 9.0f);
        static readonly Font FRowMeta = new Font("Segoe UI", 7.8f);
        static readonly Font FBadge = new Font("Segoe UI Semibold", 7.8f);
        static readonly Font FEmpty = new Font("Segoe UI", 8.6f);

        readonly List<string> allItems = new List<string>();
        readonly List<string> filteredItems = new List<string>();
        readonly string activeName;
        readonly Action<string> onSelect;
        readonly SmoothScrollEngine scroll = new SmoothScrollEngine();
        readonly System.Windows.Forms.Timer animTimer;
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        readonly TextBox txtSearch;
        readonly Button btnWorking;
        readonly StrategyPopupCanvas listCanvas;
        bool workingOnly;
        long lastTicks;
        int hoverIdx = -1;
        float dpiScale = 1f;

        sealed class StrategyPopupCanvas : Control
        {
            public StrategyPopupCanvas()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }

        public static List<string> FilterAndSortStrategies(IList<string> strategies, string query, bool workingOnly)
        {
            List<string> sorted = strategies != null ? StrategyStats.SortStrategies(strategies) : new List<string>();
            string q = (query ?? "").Trim();
            List<string> result = new List<string>();
            for (int i = 0; i < sorted.Count; i++)
            {
                string s = sorted[i];
                if (string.IsNullOrEmpty(s)) continue;
                if (q.Length > 0 && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (workingOnly)
                {
                    StrategyStatEntry st = StrategyStats.Get(s);
                    if (st == null || !st.HasData || (!st.DiscordWorking && !st.YouTubeWorking))
                        continue;
                }
                result.Add(s);
            }
            return result;
        }

        public StrategyDropdownPopup(IList<string> strategies, string activeStrategy, int widthPx, float scale, Action<string> onSelect)
        {
            dpiScale = scale > 0.5f ? scale : 1f;
            activeName = activeStrategy ?? "";
            this.onSelect = onSelect;
            if (strategies != null)
                allItems.AddRange(StrategyStats.SortStrategies(strategies));

            ThemePalette p = Theme.Current;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = p.BgCard;
            DoubleBuffered = true;
            KeyPreview = true;
            TopMost = true;

            int rowH = S(46);
            int maxVisRows = 7;
            int headerH = S(32);
            int filterH = S(36);
            int listH = Math.Max(rowH * 2, Math.Min(allItems.Count, maxVisRows) * rowH + S(8));
            int popW = Math.Max(S(320), widthPx);
            Size = new Size(popW, headerH + filterH + listH + S(6));

            Panel header = new Panel { Dock = DockStyle.Top, Height = headerH, BackColor = p.BgSidebar };
            Label lblTitle = new Label
            {
                Text = "Выбор стратегии",
                Font = FTitle,
                ForeColor = p.TextPrimary,
                AutoSize = true,
                Location = new Point(S(12), S(7))
            };
            Label lblHint = new Label
            {
                Text = "Лучшие сверху",
                Font = FSub,
                ForeColor = p.TextMuted,
                AutoSize = true,
                Location = new Point(popW - S(98), S(9))
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblHint);
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            header.Resize += delegate
            {
                lblHint.Location = new Point(Math.Max(lblTitle.Right + S(8), header.Width - lblHint.PreferredWidth - S(12)), S(9));
            };

            Panel filterBar = new Panel { Dock = DockStyle.Top, Height = filterH, BackColor = p.BgCard };
            Rectangle searchBox = new Rectangle(S(10), S(6), Math.Max(S(120), popW - S(104)), S(24));
            txtSearch = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = p.BgInput,
                ForeColor = p.TextPrimary,
                Font = new Font("Segoe UI", 8.6f),
                Location = new Point(searchBox.X + S(8), searchBox.Y + S(5)),
                Size = new Size(Math.Max(S(80), searchBox.Width - S(16)), S(16))
            };
            Theme.SetCueBanner(txtSearch, "Поиск стратегии…");
            txtSearch.TextChanged += delegate { RebuildFilter(); };

            btnWorking = Theme.CreateButton("Рабочие");
            btnWorking.Font = new Font("Segoe UI Semibold", 7.8f);
            btnWorking.Bounds = new Rectangle(popW - S(86), S(6), S(76), S(24));
            btnWorking.Click += delegate
            {
                workingOnly = !workingOnly;
                btnWorking.Tag = workingOnly ? "primary" : "secondary";
                Theme.StyleButton(btnWorking, Theme.Current);
                RebuildFilter();
            };

            filterBar.Controls.Add(txtSearch);
            filterBar.Controls.Add(btnWorking);
            filterBar.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette cp = Theme.Current;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rf = new RectangleF(searchBox.X + 0.5f, searchBox.Y + 0.5f, searchBox.Width - 1f, searchBox.Height - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, S(5)))
                {
                    using (SolidBrush br = new SolidBrush(cp.BgInput)) e.Graphics.FillPath(br, gp);
                    using (Pen pen = new Pen(cp.Border, 1f)) e.Graphics.DrawPath(pen, gp);
                }
                using (Pen sep = new Pen(cp.Border, 1f))
                    e.Graphics.DrawLine(sep, 0, filterBar.Height - 1, filterBar.Width, filterBar.Height - 1);
            };

            listCanvas = new StrategyPopupCanvas
            {
                Dock = DockStyle.Fill,
                BackColor = p.BgCard,
                Cursor = Cursors.Hand
            };
            listCanvas.Paint += OnListPaint;
            listCanvas.MouseMove += OnListMouseMove;
            listCanvas.MouseLeave += delegate
            {
                hoverIdx = -1;
                if (!scroll.Dragging && scroll.Hovering) scroll.Hovering = false;
                listCanvas.Invalidate();
            };
            listCanvas.MouseDown += OnListMouseDown;
            listCanvas.MouseUp += delegate
            {
                if (scroll.Dragging)
                {
                    scroll.EndDrag();
                    listCanvas.Capture = false;
                    EnsureAnim();
                }
            };
            listCanvas.MouseWheel += delegate(object s, MouseEventArgs e)
            {
                if (scroll.HasScrollbar)
                {
                    scroll.AddWheelDelta(e.Delta, S(46) * 2);
                    EnsureAnim();
                }
            };

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnim(); };

            Controls.Add(listCanvas);
            Controls.Add(filterBar);
            Controls.Add(header);

            Padding = new Padding(1);
            Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
            Deactivate += delegate { if (!IsDisposed) Close(); };

            RebuildFilter();
        }

        int S(int v)
        {
            return (int)Math.Round(v * dpiScale);
        }

        void RebuildFilter()
        {
            filteredItems.Clear();
            filteredItems.AddRange(FilterAndSortStrategies(allItems, txtSearch != null ? txtSearch.Text : "", workingOnly));
            hoverIdx = -1;
            scroll.Reset();
            SyncScrollBounds();
            if (listCanvas != null && !listCanvas.IsDisposed) listCanvas.Invalidate();
        }

        void SyncScrollBounds()
        {
            if (listCanvas == null || listCanvas.IsDisposed) return;
            int totalH = filteredItems.Count * S(46) + S(8);
            scroll.SetBounds(totalH, listCanvas.ClientSize.Height, clampImmediate: true);
        }

        void EnsureAnim()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (!animTimer.Enabled) animTimer.Start();
        }

        void StepAnim()
        {
            if (IsDisposed) { animTimer.Stop(); return; }
            long now = clock.ElapsedTicks;
            double dt = (double)(now - lastTicks) / System.Diagnostics.Stopwatch.Frequency;
            lastTicks = now;
            if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 60.0;
            bool active = scroll.Step(dt);
            if (listCanvas != null && !listCanvas.IsDisposed) listCanvas.Invalidate();
            if (!active) { animTimer.Stop(); clock.Stop(); }
        }

        Rectangle GetRowRect(int i)
        {
            int rowH = S(46);
            int rightPad = scroll.HasScrollbar ? S(14) : S(6);
            int y = S(4) + i * rowH - (int)Math.Round(scroll.CurrentY);
            return new Rectangle(S(6), y, Math.Max(S(100), listCanvas.ClientSize.Width - S(6) - rightPad), rowH - S(4));
        }

        int HitTestRow(Point pt)
        {
            for (int i = 0; i < filteredItems.Count; i++)
            {
                Rectangle rr = GetRowRect(i);
                if (rr.Contains(pt)) return i;
            }
            return -1;
        }

        void OnListMouseMove(object sender, MouseEventArgs e)
        {
            if (scroll.Dragging)
            {
                scroll.DragMove(e.Y, listCanvas.ClientSize.Height, dpiScale);
                listCanvas.Invalidate();
                return;
            }
            bool overSb = scroll.HitTestScrollbarArea(e.Location, listCanvas.ClientSize.Width, listCanvas.ClientSize.Height, dpiScale);
            if (overSb != scroll.Hovering)
            {
                scroll.Hovering = overSb;
                EnsureAnim();
            }
            int idx = overSb ? -1 : HitTestRow(e.Location);
            if (idx != hoverIdx)
            {
                hoverIdx = idx;
                listCanvas.Invalidate();
            }
        }

        void OnListMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (scroll.HitTestScrollbarArea(e.Location, listCanvas.ClientSize.Width, listCanvas.ClientSize.Height, dpiScale))
            {
                Rectangle thumb = scroll.GetThumbRect(listCanvas.ClientSize.Width, listCanvas.ClientSize.Height, dpiScale);
                if (thumb.Contains(e.Location))
                {
                    scroll.BeginDrag(e.Y);
                    listCanvas.Capture = true;
                }
                else
                {
                    scroll.JumpToTrackPoint(e.Y, listCanvas.ClientSize.Height, dpiScale);
                    EnsureAnim();
                }
                return;
            }
            int idx = HitTestRow(e.Location);
            if (idx >= 0 && idx < filteredItems.Count)
            {
                string chosen = filteredItems[idx];
                Close();
                if (onSelect != null) onSelect(chosen);
            }
        }

        void OnListPaint(object sender, PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(p.BgCard);

            if (filteredItems.Count == 0)
            {
                TextRenderer.DrawText(g, "Стратегии не найдены", FEmpty,
                    listCanvas.ClientRectangle, p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                return;
            }

            for (int i = 0; i < filteredItems.Count; i++)
            {
                Rectangle rr = GetRowRect(i);
                if (rr.Bottom < 0 || rr.Top > listCanvas.ClientSize.Height) continue;

                string name = filteredItems[i];
                bool isActive = !string.IsNullOrEmpty(activeName) && string.Equals(name, activeName, StringComparison.OrdinalIgnoreCase);
                bool isHover = hoverIdx == i;
                StrategyStatEntry st = StrategyStats.Get(name);

                Color fill = isHover ? p.BgHover : (isActive ? p.BgSelected : p.BgInput);
                Color border = isActive ? p.Accent : (isHover ? p.Accent : p.Border);
                using (GraphicsPath rp = Theme.CreateRoundedPath(new RectangleF(rr.X, rr.Y, rr.Width, rr.Height), S(6)))
                {
                    using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, rp);
                    using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, rp);
                }

                if (isActive)
                {
                    using (SolidBrush bar = new SolidBrush(p.Accent))
                        g.FillRectangle(bar, rr.X + 1, rr.Y + S(5), S(3), rr.Height - S(10));
                }

                Color dotCol = p.TextMuted;
                if (st != null && st.HasData)
                {
                    if (st.DiscordWorking && st.YouTubeWorking) dotCol = p.Success;
                    else if (st.DiscordWorking || st.YouTubeWorking) dotCol = p.Warning;
                    else dotCol = p.Danger;
                }
                int dotSz = Math.Max(6, S(8));
                using (SolidBrush dbr = new SolidBrush(dotCol))
                    g.FillEllipse(dbr, rr.X + S(11), rr.Y + (rr.Height - dotSz) / 2, dotSz, dotSz);

                int pingW = S(58);
                Rectangle pingRect = new Rectangle(rr.Right - pingW - S(8), rr.Y + S(4), pingW, S(18));
                string pingText = (st != null && st.HasData && st.AvgPingMs >= 0) ? (st.AvgPingMs + " мс") : "—";
                Color pingCol = (st != null && st.HasData && st.AvgPingMs >= 0)
                    ? (st.AvgPingMs <= 80 ? p.Success : (st.AvgPingMs <= 180 ? p.Accent : p.Warning))
                    : p.TextMuted;
                TextRenderer.DrawText(g, pingText, FBadge, pingRect, pingCol,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                int stabW = S(58);
                Rectangle stabRect = new Rectangle(rr.Right - stabW - S(8), rr.Y + S(21), stabW, S(16));
                string stabText = (st != null && st.HasData) ? st.FormatStability() : "";
                if (!string.IsNullOrEmpty(stabText))
                {
                    TextRenderer.DrawText(g, stabText, FRowMeta, stabRect, p.TextMuted,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }

                int textX = rr.X + S(26);
                int textW = Math.Max(S(60), pingRect.Left - textX - S(6));
                TextRenderer.DrawText(g, name, FRowName,
                    new Rectangle(textX, rr.Y + S(4), textW, S(19)), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                string meta = "Ещё не проверялась";
                if (st != null && st.HasData)
                {
                    meta = "DS " + (st.DiscordWorking ? "✓" : "✕")
                        + "  •  Voice " + (st.VoiceTested ? (st.VoiceUdpMs >= 0 ? (st.VoiceUdpMs + " мс") : st.FormatVoice()) : "—")
                        + "  •  YT " + (st.YouTubeWorking ? "✓" : "✕");
                }
                TextRenderer.DrawText(g, meta, FRowMeta,
                    new Rectangle(textX, rr.Y + S(22), textW, S(16)), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }

            if (scroll.HasScrollbar)
                scroll.DrawScrollbar(g, listCanvas.ClientSize.Width, listCanvas.ClientSize.Height, dpiScale, p);
        }

        public void ShowAtAnchor(Control anchor)
        {
            if (anchor == null || anchor.IsDisposed) return;
            Rectangle wa = Screen.FromControl(anchor).WorkingArea;
            Point below = anchor.PointToScreen(new Point(0, anchor.Height + S(4)));
            int x = Math.Max(wa.Left + S(6), Math.Min(below.X, wa.Right - Width - S(6)));
            int y = below.Y;
            if (y + Height > wa.Bottom - S(6))
            {
                Point above = anchor.PointToScreen(new Point(0, -Height - S(4)));
                if (above.Y >= wa.Top + S(6)) y = above.Y;
                else y = Math.Max(wa.Top + S(6), wa.Bottom - Height - S(6));
            }
            Location = new Point(x, y);
            Show();
            SyncScrollBounds();
            if (txtSearch != null && !txtSearch.IsDisposed) txtSearch.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
