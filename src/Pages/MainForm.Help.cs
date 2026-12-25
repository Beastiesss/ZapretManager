using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class FaqActionLink
    {
        public string Label;
        public GlyphKind PageIcon;
        public Action Navigate;
    }

    sealed class FaqActionButton : Control
    {
        static readonly Font BtnFont = new Font("Segoe UI Semibold", 9.0f);
        static readonly Font ArrowFont = new Font("Segoe UI Semibold", 9.4f);

        readonly string label;
        readonly GlyphKind icon;
        bool hovered;
        bool pressed;
        Bitmap cachedGlyph;
        int cachedSize;
        int cachedArgb;

        public FaqActionButton(string text, GlyphKind pageIcon)
        {
            label = text ?? "";
            icon = pageIcon;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            TabStop = false;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);

            int textW = TextRenderer.MeasureText(label, BtnFont, Size.Empty, TextFormatFlags.SingleLine).Width;
            int padW = textW + Theme.Scale(this, 68);
            Size = new Size(Math.Max(Theme.Scale(this, 120), padW), Theme.Scale(this, 32));
            Margin = new Padding(0, Theme.Scale(this, 3), Theme.Scale(this, 8), Theme.Scale(this, 5));

            MouseEnter += delegate { hovered = true; Invalidate(); };
            MouseLeave += delegate { hovered = false; pressed = false; Invalidate(); };
            MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } };
            MouseUp += delegate { if (pressed) { pressed = false; Invalidate(); } };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Theme.ResolveParentBg(this, p.BgCard));
            if (Width < 12 || Height < 12) return;

            SmoothingMode prevS = g.SmoothingMode;
            PixelOffsetMode prevO = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color fill = pressed
                ? UiAnim.LerpColor(p.BgInput, p.Accent, p.IsDark ? 0.30f : 0.22f)
                : (hovered
                    ? UiAnim.LerpColor(p.BgInput, p.Accent, p.IsDark ? 0.22f : 0.14f)
                    : UiAnim.LerpColor(p.BgInput, p.Accent, p.IsDark ? 0.10f : 0.06f));
            Color border = hovered
                ? p.Accent
                : UiAnim.LerpColor(p.Border, p.Accent, p.IsDark ? 0.50f : 0.42f);

            RectangleF rf = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(Theme.Scale(this, 7), rf.Height * 0.5f)))
            {
                using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, gp);
            }

            int gSz = Math.Max(13, Theme.Scale(this, 15));
            int argb = p.Accent.ToArgb();
            if (cachedGlyph == null || cachedSize != gSz || cachedArgb != argb)
            {
                if (cachedGlyph != null) cachedGlyph.Dispose();
                cachedGlyph = AppIcons.RenderGlyph(icon, gSz, p.Accent);
                cachedSize = gSz;
                cachedArgb = argb;
            }
            int ix = Theme.Scale(this, 10);
            int iy = (Height - gSz) / 2;
            g.DrawImage(cachedGlyph, ix, iy, gSz, gSz);

            int arrowW = Theme.Scale(this, 16);
            int arrowX = Width - arrowW - Theme.Scale(this, 8);
            int tx = ix + gSz + Theme.Scale(this, 7);
            int tw = Math.Max(20, arrowX - tx - Theme.Scale(this, 4));
            TextRenderer.DrawText(g, label, BtnFont,
                new Rectangle(tx, 0, tw, Height),
                hovered ? p.TextPrimary : (p.IsDark ? Color.FromArgb(228, 232, 238) : p.TextPrimary),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "↗", ArrowFont,
                new Rectangle(arrowX, 0, arrowW, Height),
                p.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            g.SmoothingMode = prevS;
            g.PixelOffsetMode = prevO;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && cachedGlyph != null)
            {
                cachedGlyph.Dispose();
                cachedGlyph = null;
            }
            base.Dispose(disposing);
        }
    }

    public sealed class FaqArticle
    {
        public string Id;
        public string Category;
        public GlyphKind Icon;
        public string[] Keywords;
        public string Problem;
        public string Solution;
        public List<FaqActionLink> Actions = new List<FaqActionLink>();
    }

    public static class FaqMatcher
    {
        public static bool Matches(string query, string categoryFilter, string articleCategory, string problem, string solution, string[] keywords)
        {
            if (!string.IsNullOrWhiteSpace(categoryFilter) && !string.Equals(categoryFilter, "Все", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(articleCategory, categoryFilter, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            if (string.IsNullOrWhiteSpace(query)) return true;

            string[] tokens = query.Trim().Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawTok in tokens)
            {
                string tok = rawTok.Trim();
                bool hit = false;
                if (!string.IsNullOrEmpty(articleCategory) && articleCategory.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                else if (!string.IsNullOrEmpty(problem) && problem.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                else if (!string.IsNullOrEmpty(solution) && solution.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                else if (keywords != null)
                {
                    foreach (string kw in keywords)
                    {
                        if (!string.IsNullOrEmpty(kw) && kw.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hit = true;
                            break;
                        }
                    }
                }
                if (!hit) return false;
            }
            return true;
        }
    }

    public sealed partial class MainForm : Form
    {
        static readonly Font FontFaqCat = new Font("Segoe UI Semibold", 8.8f);
        static readonly Font FontFaqProblem = new Font("Segoe UI Semibold", 11.0f);
        static readonly Font FontFaqSolution = new Font("Segoe UI", 10.0f);
        static readonly Font FontFaqLink = new Font("Segoe UI Semibold", 9.5f);
        static readonly Font FontFaqSearch = new Font("Segoe UI", 10.0f);
        static readonly Font FontFaqChip = new Font("Segoe UI Semibold", 9.0f);
        static readonly Font FontFaqHead = new Font("Segoe UI Semibold", 10.6f);
        static readonly Font FontFaqEmpty = new Font("Segoe UI", 10.0f);

        static readonly string[] FaqCategories = new[]
        {
            "Все", "YouTube", "Discord", "Свои сайты", "Игры", "Конфликты", "Система", "Оформление"
        };

        int lastHelpLayoutWidth = -1;
        readonly List<Bitmap> helpIconBitmaps = new List<Bitmap>();

        List<FaqArticle> BuildFaqArticles()
        {
            return new List<FaqArticle>
            {
                new FaqArticle
                {
                    Id = "yt",
                    Category = "YouTube",
                    Icon = GlyphKind.YouTubePlay,
                    Keywords = new[] { "youtube", "ютуб", "ютюб", "видео", "ролик", "черный экран", "тормозит", "замедление", "googlevideo" },
                    Problem = "Не открывается YouTube или видео бесконечно крутится",
                    Solution = "1. Нажмите «Автоподбор лучшей стратегии» — программа сама проверит все варианты, не обрывая интернет, и выберет рабочий.\n" +
                               "2. Если сайт открывается, но само видео не грузится, в блоке «Параметры обхода» переключите режим YouTube WS (попробуйте ws-fake или ws-disorder2), нажмите «Применить изменения» и перезапустите обход.\n" +
                               "3. Проверить именно видеопоток можно кнопкой «Проверить сейчас» во вкладке «Тестирование».",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Автоподбор лучшей стратегии", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => happWizardSplitBtn) },
                        new FaqActionLink { Label = "Параметр YouTube WS", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => pnlSubYtWs) },
                        new FaqActionLink { Label = "Проверить в «Тестировании»", PageIcon = GlyphKind.Pulse, Navigate = () => NavigateAndHighlight(1, () => btnProbeRun) }
                    }
                },
                new FaqArticle
                {
                    Id = "discord",
                    Category = "Discord",
                    Icon = GlyphKind.DiscordMascot,
                    Keywords = new[] { "discord", "дискорд", "дс", "голос", "войс", "rtc", "5000", "пинг", "микрофон", "звонок", "сервер" },
                    Problem = "Не подключается Discord, висит «Подключение к RTC» или пинг голоса 5000 мс",
                    Solution = "1. Запустите «Автоподбор лучшей стратегии» — программа отдельно тестирует сайт Discord, Голосовой WS и реальный голосовой UDP-сервер.\n" +
                               "2. Если чат работает, а голос не подключается — нажмите «Подбор параметров» (он переберёт IPSet и Fake-пакеты именно для вашей стратегии) либо поменяйте Discord UDP в «Fake-пакеты».\n" +
                               "3. Если Discord всё равно «залип», полностью перезапустите его или очистите кэш во вкладке «Служба и система».",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Подбор параметров", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => happWizardSplitBtn) },
                        new FaqActionLink { Label = "Fake-пакеты (Discord UDP)", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => pnlSubFake) },
                        new FaqActionLink { Label = "Инструменты Discord", PageIcon = GlyphKind.Service, Navigate = () => NavigateAndHighlight(4, () => cardTools) }
                    }
                },
                new FaqArticle
                {
                    Id = "add-site",
                    Category = "Свои сайты",
                    Icon = GlyphKind.GlobePlus,
                    Keywords = new[] { "сайт", "сервис", "домен", "список", "добавить", "twitch", "instagram", "twitter", "chatgpt", "spotify", "не открывается", "найти домен", "f12" },
                    Problem = "Не открывается конкретный сайт или сервис — как найти его домен и добавить?",
                    Solution = "1. Сначала откройте «Списки доменов» и поищите сервис по названию — популярные сайты (Twitch, Instagram, X/Twitter, ChatGPT, Spotify, Reddit и др.) уже встроены. Просто включите тумблер справа.\n" +
                               "2. Если сайта нет в списке — скопируйте адрес из верхней строки браузера (например, https://site.com/page — программа сама очистит лишнее до site.com), нажмите «+ Добавить», впишите название и вставьте домен.\n" +
                               "3. Если сайт открывается, но картинки или видео на нём не грузятся:\n" +
                               "   • Откройте сайт в браузере и нажмите клавишу F12 (откроется панель разработчика).\n" +
                               "   • Перейдите на вкладку Network («Сеть») и обновите страницу (F5).\n" +
                               "   • Найдите строки красного цвета (ошибка загрузки), посмотрите их домен (колонка Domain или начало ссылки) и добавьте этот домен через запятую.\n" +
                               "4. После добавления обязательно нажмите «Перезапустить» на вкладке «Обход».",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Открыть «Списки доменов» (+ Добавить)", PageIcon = GlyphKind.Globe, Navigate = () => NavigateAndHighlight(2, () => btnListsAdd, () => { if (segListsTab != null) segListsTab.SelectedIndex = 0; }) },
                        new FaqActionLink { Label = "Перезапустить обход", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => btnHappRestart) }
                    }
                },
                new FaqArticle
                {
                    Id = "exclude",
                    Category = "Свои сайты",
                    Icon = GlyphKind.RouteSplit,
                    Keywords = new[] { "банк", "сбер", "тинькофф", "тбанк", "госуслуги", "яндекс", "ozon", "российский", "исключение", "не грузит рф" },
                    Problem = "Перестал открываться российский сайт, банк, Госуслуги или рабочий портал",
                    Solution = "1. Откройте «Списки доменов» → переключитесь на вкладку «Исключения».\n" +
                               "2. Включите нужный тумблер (Госуслуги, Сбербанк, Т-Банк, Яндекс, VK и др.) либо добавьте нужный домен кнопкой «+ Добавить».\n" +
                               "3. На вкладке «Обход» нажмите «Перезапустить».",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Открыть «Исключения»", PageIcon = GlyphKind.Globe, Navigate = () => NavigateAndHighlight(2, () => btnListsAdd, () => { if (segListsTab != null) segListsTab.SelectedIndex = 1; }) },
                        new FaqActionLink { Label = "Перезапустить обход", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => btnHappRestart) }
                    }
                },
                new FaqArticle
                {
                    Id = "games",
                    Category = "Игры",
                    Icon = GlyphKind.Gamepad,
                    Keywords = new[] { "игра", "игры", "матч", "лобби", "порты", "roblox", "steam", "valorant", "ea", "epic", "udp", "tcp" },
                    Problem = "Не заходит в онлайн-игру, лобби или голосовой чат внутри игры",
                    Solution = "1. В блоке «Параметры обхода» включите «Игровой фильтр портов» (режим «TCP + UDP»), нажмите «Применить изменения» и перезапустите обход.\n" +
                               "2. Если не помогло — попробуйте переключить IPSet-фильтр на «any — фильтровать всё» и выбрать другой пакет Game UDP в разделе «Fake-пакеты».",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Игровой фильтр портов", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => pnlSubGame) },
                        new FaqActionLink { Label = "IPSet-фильтр", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => pnlSubIpset) },
                        new FaqActionLink { Label = "Fake-пакеты (Game UDP)", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => pnlSubFake) }
                    }
                },
                new FaqArticle
                {
                    Id = "conflicts",
                    Category = "Конфликты",
                    Icon = GlyphKind.Warning,
                    Keywords = new[] { "vpn", "впн", "happ", "xray", "goodbyedpi", "прокси", "конфликт", "windivert", "не работает" },
                    Problem = "Обход включён, но ничего не работает — конфликт с VPN, Happ, Xray или GoodbyeDPI",
                    Solution = "Два VPN/DPI-обхода или системный прокси перехватывают один и тот же сетевой трафик и мешают друг другу. Откройте «Служба и система», нажмите «Проверить конфликты» и выгрузите мешающие программы или отключите системный прокси перед запуском Zapret Manager.",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Открыть «Конфликты»", PageIcon = GlyphKind.Service, Navigate = () => NavigateAndHighlight(4, () => cardConflicts) }
                    }
                },
                new FaqArticle
                {
                    Id = "service-autostart",
                    Category = "Система",
                    Icon = GlyphKind.Service,
                    Keywords = new[] { "служба", "автозапуск", "перезагрузка", "трей", "windows", "фон", "запустить" },
                    Problem = "В чём разница между «Запустить» и «Установить службу» и как включить автозапуск?",
                    Solution = "• «Запустить» — работает до закрытия программы или перезагрузки ПК.\n" +
                               "• «Установить службу» — устанавливает фоновую службу Windows (zapret), которая автоматически включает обход при старте системы.\n" +
                               "• Чтобы сама оболочка Zapret Manager тоже запускалась с Windows в трее, включите соответствующий тумблер в «Настройках».",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Режим службы (автозапуск)", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => pnlHappModePill) },
                        new FaqActionLink { Label = "Автозапуск в «Настройках»", PageIcon = GlyphKind.Settings, Navigate = () => NavigateAndHighlight(5, () => chkAutostart) }
                    }
                },
                new FaqArticle
                {
                    Id = "presets-wizard",
                    Category = "Система",
                    Icon = GlyphKind.Sparkles,
                    Keywords = new[] { "пресет", "мастер", "настройка", "новичок", "первый запуск", "сохранить" },
                    Problem = "С чего начать новичку? Что такое «Мастер настройки» и «Пресеты»?",
                    Solution = "Если вы только открыли программу — нажмите «Мастер настройки». Он за один проход найдёт рабочую стратегию, подберёт параметры (IPSet, YouTube WS, Fake-пакеты) и сохранит результат в «Пресеты». В будущем между сохранёнными связками можно переключаться в один клик.",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Кнопка «Мастер настройки»", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => happWizardSplitBtn) },
                        new FaqActionLink { Label = "Строка «Конфигурации»", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => configDrum) }
                    }
                },
                new FaqArticle
                {
                    Id = "sudden-stop",
                    Category = "YouTube",
                    Icon = GlyphKind.Radar,
                    Keywords = new[] { "перестал", "сломалось", "раньше работало", "сбой", "провайдер", "детектор", "watchdog" },
                    Problem = "Всё работало, а потом резко перестало открываться",
                    Solution = "1. Проверьте статус в верхней шапке: если висит баннер о массовом сбое Discord/YouTube — проблема на стороне самого сервиса, менять стратегию не нужно.\n" +
                               "2. Если внешнего сбоя нет — провайдер мог поменять фильтрацию. Нажмите «Автоподбор лучшей стратегии» и включите «Детектор падений» в настройках.",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Проверить доступность", PageIcon = GlyphKind.Pulse, Navigate = () => NavigateAndHighlight(1, () => btnProbeRun) },
                        new FaqActionLink { Label = "Автоподбор стратегии", PageIcon = GlyphKind.Shield, Navigate = () => NavigateAndHighlight(0, () => happWizardSplitBtn) },
                        new FaqActionLink { Label = "Детектор падений", PageIcon = GlyphKind.Settings, Navigate = () => NavigateAndHighlight(5, () => chkWatchdog) }
                    }
                },
                new FaqArticle
                {
                    Id = "antivirus",
                    Category = "Система",
                    Icon = GlyphKind.ShieldCheck,
                    Keywords = new[] { "антивирус", "защитник", "defender", "smartscreen", "вирус", "троян", "опасность", "microsoft" },
                    Problem = "Антивирус или Windows SmartScreen предупреждает о файле",
                    Solution = "Это частая реакция на программы без платной цифровой подписи Microsoft и на сетевой драйвер WinDivert (он нужен для работы обхода). Исходный код Zapret Manager полностью открыт (MIT), релизы собираются публично через GitHub Actions с SHA-256 и проверкой VirusTotal. Скачивайте сборки Flowseal только из официального репозитория.",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Открыть «Версии Zapret»", PageIcon = GlyphKind.Package, Navigate = () => NavigateAndHighlight(3, () => btnVerAutoUpdate) }
                    }
                },
                new FaqArticle
                {
                    Id = "updates",
                    Category = "Система",
                    Icon = GlyphKind.Refresh,
                    Keywords = new[] { "обновить", "обновление", "версия", "flowseal", "новая", "перенос", "списки" },
                    Problem = "Как обновить Zapret или сам Zapret Manager и сохранятся ли мои списки?",
                    Solution = "Да, ваши списки доменов и настройки фильтров переносятся автоматически при обновлении. Для обновления самого менеджера нажмите на кнопку версии в правом верхнем углу (при появлении обновления там пульсирует стрелочка вверх). Для обновления сборок Flowseal используйте «Версии Zapret».",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Обновить Flowseal с GitHub", PageIcon = GlyphKind.Package, Navigate = () => NavigateAndHighlight(3, () => btnVerAutoUpdate) },
                        new FaqActionLink { Label = "Кнопка версии в шапке", PageIcon = GlyphKind.Refresh, Navigate = () => NavigateAndHighlight(0, () => btnHeaderUpdate) }
                    }
                },
                new FaqArticle
                {
                    Id = "themes",
                    Category = "Оформление",
                    Icon = GlyphKind.Palette,
                    Keywords = new[] { "тема", "цвет", "акцент", "новогодняя", "снег", "гирлянда", "частицы", "светлая", "темная" },
                    Problem = "Как сменить тему оформления (включая Новогоднюю), цвет акцента и снег?",
                    Solution = "Откройте «Настройки» — там доступны все 5 тем (Тёмная, Светлая, Сеть Тёмная, Сеть Светлая и Новогодняя с гирляндой и снегом), быстрый выбор акцентного цвета и кнопка расширенной настройки частиц и палитры.",
                    Actions = new List<FaqActionLink>
                    {
                        new FaqActionLink { Label = "Открыть выбор темы", PageIcon = GlyphKind.Settings, Navigate = () => NavigateAndHighlight(5, () => btnOpenThemePicker) }
                    }
                }
            };
        }

        Panel BuildHelpPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel topCard = RegisterCard(Theme.CreateCard(12));
            topCard.Dock = DockStyle.Top;
            topCard.Height = 116;

            Label lblHead = RegisterPrimary(new Label
            {
                Text = "Поиск решения проблемы",
                Font = FontFaqHead,
                Location = new Point(14, 10),
                AutoSize = true
            });
            topCard.Controls.Add(lblHead);

            Panel searchFrame = new Panel { Location = new Point(14, 38), Size = new Size(700, 34), BackColor = Theme.Current.BgInput };
            txtHelpSearch = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = FontFaqSearch,
                AutoSize = false
            };
            Theme.SetCueBanner(txtHelpSearch, "Опишите проблему: ютуб, голос 5000, добавить сайт, игра, впн, антивирус…");
            txtHelpSearch.TextChanged += delegate
            {
                if (pnlHelpArticles != null) pnlHelpArticles.ResetScroll();
                RenderHelpArticles();
            };
            inputControls.Add(txtHelpSearch);
            searchFrame.Controls.Add(txtHelpSearch);
            searchFrame.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Theme.ResolveParentBg(searchFrame, p.BgCard));
                SmoothingMode prevS = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rf = new RectangleF(0.5f, 0.5f, searchFrame.Width - 1f, searchFrame.Height - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(S(7), rf.Height / 2f)))
                {
                    using (SolidBrush br = new SolidBrush(p.BgInput)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(p.Border, 1f)) g.DrawPath(pen, gp);
                }
                g.SmoothingMode = prevS;
            };
            searchFrame.Resize += delegate
            {
                int tbH = Math.Min(searchFrame.Height - S(6), Math.Max(S(18), txtHelpSearch.PreferredHeight));
                txtHelpSearch.Bounds = new Rectangle(S(12), (searchFrame.Height - tbH) / 2, Math.Max(S(80), searchFrame.Width - S(24)), tbH);
                searchFrame.Invalidate();
            };
            topCard.Controls.Add(searchFrame);

            FlowLayoutPanel catRow = new FlowLayoutPanel
            {
                Location = new Point(14, 79),
                Size = new Size(740, 30),
                WrapContents = false,
                AutoScroll = false,
                BackColor = Color.Transparent
            };
            helpCategoryButtons.Clear();
            foreach (string cat in FaqCategories)
            {
                string captured = cat;
                Button chip = RegisterButton(Theme.CreateButton(cat, primary: cat == "Все"));
                chip.Height = 28;
                chip.Width = Math.Max(64, TextRenderer.MeasureText(cat, FontFaqChip).Width + 24);
                chip.Font = FontFaqChip;
                chip.Margin = new Padding(0, 0, 6, 0);
                chip.Click += delegate
                {
                    helpCategoryFilter = captured;
                    if (pnlHelpArticles != null) pnlHelpArticles.ResetScroll();
                    RefreshHelpTheme();
                    RenderHelpArticles();
                };
                helpCategoryButtons.Add(chip);
                catRow.Controls.Add(chip);
            }
            topCard.Controls.Add(catRow);
            topCard.Resize += delegate
            {
                int w = Math.Max(S(240), topCard.ClientSize.Width - S(28));
                searchFrame.Width = w;
                catRow.Width = w;
            };

            Panel spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Color.Transparent };

            pnlHelpArticles = new SmoothScrollContainer
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Current.BgMain,
                BottomPadding = 10
            };
            pnlHelpArticles.Resize += delegate
            {
                if (Math.Abs(pnlHelpArticles.ClientSize.Width - lastHelpLayoutWidth) >= 12)
                    RenderHelpArticles();
            };

            page.Controls.Add(pnlHelpArticles);
            page.Controls.Add(spacer);
            page.Controls.Add(topCard);

            RenderHelpArticles();
            return page;
        }

        void RefreshHelpTheme()
        {
            ThemePalette p = Theme.Current;
            foreach (Button chip in helpCategoryButtons)
            {
                if (chip == null || chip.IsDisposed) continue;
                chip.Tag = string.Equals(chip.Text, helpCategoryFilter, StringComparison.OrdinalIgnoreCase) ? "primary" : "secondary";
                Theme.StyleButton(chip, p);
            }
            if (pnlHelpArticles != null)
            {
                pnlHelpArticles.RefreshTheme(p.BgMain);
                if (pnlHelpArticles.Visible)
                    RenderHelpArticles();
            }
        }

        void DisposeHelpIcons()
        {
            for (int i = 0; i < helpIconBitmaps.Count; i++)
            {
                if (helpIconBitmaps[i] != null) helpIconBitmaps[i].Dispose();
            }
            helpIconBitmaps.Clear();
        }

        void RenderHelpArticles()
        {
            if (pnlHelpArticles == null || pnlHelpArticles.IsDisposed) return;
            helpArticlesThemeGen = appliedThemeGeneration;
            ThemePalette p = Theme.Current;
            string query = txtHelpSearch != null ? (txtHelpSearch.Text ?? "").Trim() : "";
            List<FaqArticle> articles = BuildFaqArticles();

            List<FaqArticle> filtered = new List<FaqArticle>();
            foreach (FaqArticle a in articles)
            {
                if (FaqMatcher.Matches(query, helpCategoryFilter, a.Category, a.Problem, a.Solution, a.Keywords))
                    filtered.Add(a);
            }

            lastHelpLayoutWidth = pnlHelpArticles.ClientSize.Width;
            Panel body = pnlHelpArticles.Content;

            body.SuspendLayout();
            try
            {
                while (body.Controls.Count > 0)
                {
                    Control old = body.Controls[0];
                    body.Controls.RemoveAt(0);
                    old.Dispose();
                }
                DisposeHelpIcons();

                int cardW = Math.Max(S(320), pnlHelpArticles.ClientSize.Width - S(16));
                int y = S(2);

                if (filtered.Count == 0)
                {
                    Label empty = new Label
                    {
                        Text = "По запросу ничего не найдено.\nПопробуйте написать проще: «ютуб», «голос», «сайт», «игра», «впн», «антивирус» или «тема».",
                        ForeColor = p.TextSecondary,
                        Font = FontFaqEmpty,
                        Bounds = new Rectangle(0, S(24), cardW, S(72)),
                        TextAlign = ContentAlignment.MiddleCenter
                    };
                    body.Controls.Add(empty);
                    pnlHelpArticles.RefreshScrollBounds();
                    return;
                }

                int iconBoxSz = S(40);
                int glyphSz = S(22);

                foreach (FaqArticle art in filtered)
                {
                    Panel card = Theme.CreateCard(12);
                    card.BackColor = p.BgCard;

                    int padL = S(16);
                    int textX = padL + iconBoxSz + S(14);
                    int innerW = Math.Max(S(200), cardW - textX - S(16));
                    int cy = S(14);

                    Bitmap glyphBmp = AppIcons.RenderGlyph(art.Icon, glyphSz, p.Accent);
                    helpIconBitmaps.Add(glyphBmp);
                    Panel iconBadge = new BufferedPanel
                    {
                        Bounds = new Rectangle(padL, cy, iconBoxSz, iconBoxSz),
                        BackColor = p.BgCard
                    };
                    Bitmap capturedBmp = glyphBmp;
                    iconBadge.Paint += delegate(object s, PaintEventArgs e)
                    {
                        Graphics g = e.Graphics;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        RectangleF rf = new RectangleF(0.5f, 0.5f, iconBadge.Width - 1f, iconBadge.Height - 1f);
                        using (GraphicsPath gp = Theme.CreateRoundedPath(rf, S(10)))
                        {
                            using (SolidBrush br = new SolidBrush(Color.FromArgb(p.IsDark ? 36 : 26, p.Accent)))
                                g.FillPath(br, gp);
                            using (Pen pen = new Pen(Color.FromArgb(p.IsDark ? 115 : 95, p.Accent), 1f))
                                g.DrawPath(pen, gp);
                        }
                        if (capturedBmp != null)
                        {
                            g.DrawImage(capturedBmp,
                                (iconBadge.Width - capturedBmp.Width) / 2,
                                (iconBadge.Height - capturedBmp.Height) / 2,
                                capturedBmp.Width,
                                capturedBmp.Height);
                        }
                    };
                    card.Controls.Add(iconBadge);

                    Label lblCat = new Label
                    {
                        Text = art.Category,
                        Font = FontFaqCat,
                        ForeColor = p.Accent,
                        BackColor = Color.FromArgb(26, p.Accent),
                        AutoSize = true,
                        Padding = new Padding(7, 2, 7, 2),
                        Location = new Point(textX, cy)
                    };
                    card.Controls.Add(lblCat);
                    cy += lblCat.PreferredHeight + S(6);

                    string probTxt = art.Problem;
                    Size probSz = TextRenderer.MeasureText(probTxt, FontFaqProblem, new Size(innerW, 0), TextFormatFlags.WordBreak);
                    Label lblProb = new Label
                    {
                        Text = probTxt,
                        Font = FontFaqProblem,
                        ForeColor = p.TextPrimary,
                        BackColor = p.BgCard,
                        Bounds = new Rectangle(textX, cy, innerW, Math.Max(S(24), probSz.Height + S(4)))
                    };
                    card.Controls.Add(lblProb);
                    cy += lblProb.Height + S(6);

                    string solTxt = art.Solution;
                    Size solSz = TextRenderer.MeasureText(solTxt, FontFaqSolution, new Size(innerW, 0), TextFormatFlags.WordBreak);
                    Label lblSol = new Label
                    {
                        Text = solTxt,
                        Font = FontFaqSolution,
                        ForeColor = p.TextSecondary,
                        BackColor = p.BgCard,
                        Bounds = new Rectangle(textX, cy, innerW, Math.Max(S(24), solSz.Height + S(6)))
                    };
                    card.Controls.Add(lblSol);
                    cy += lblSol.Height + S(10);

                    if (art.Actions != null && art.Actions.Count > 0)
                    {
                        FlowLayoutPanel actions = new FlowLayoutPanel
                        {
                            Location = new Point(textX, cy),
                            Size = new Size(innerW, S(32)),
                            WrapContents = true,
                            AutoSize = true,
                            MaximumSize = new Size(innerW, 0),
                            BackColor = p.BgCard
                        };
                        foreach (FaqActionLink act in art.Actions)
                        {
                            FaqActionLink captured = act;
                            FaqActionButton btn = new FaqActionButton(act.Label, act.PageIcon);
                            btn.Click += delegate
                            {
                                if (captured.Navigate != null) captured.Navigate();
                            };
                            actions.Controls.Add(btn);
                        }
                        card.Controls.Add(actions);
                        cy += actions.PreferredSize.Height + S(10);
                    }

                    card.Bounds = new Rectangle(0, y, cardW, Math.Max(iconBoxSz + S(28), cy + S(6)));
                    body.Controls.Add(card);
                    y += card.Height + S(10);
                }
            }
            finally
            {
                body.ResumeLayout(true);
                pnlHelpArticles.RefreshScrollBounds();
            }
        }
    }
}
