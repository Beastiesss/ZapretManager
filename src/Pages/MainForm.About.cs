using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        Panel BuildAboutPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = true };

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
                Text = "Программа упрощает установку и обновление версий Zapret, изолированный подбор лучшей стратегии без разрыва сети, мониторинг пинга Discord / YouTube в реальном времени, редактирование пользовательских списков доменов и работу со службой Windows.",
                Font = new Font("Segoe UI", 9f),
                Location = new Point(16, 82),
                Size = new Size(680, 56)
            });
            cardDesc.Controls.Add(lblAboutDesc);
            cardDesc.Resize += delegate
            {
                lblAboutDesc.Width = Math.Max(200, cardDesc.ClientSize.Width - 32);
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

            Panel spacerWhatsNew = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardWhatsNew = RegisterCard(Theme.CreateCard(16));
            cardWhatsNew.Dock = DockStyle.Top;
            cardWhatsNew.Height = 178;

            cardWhatsNew.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Что нового в v" + SelfUpdater.CurrentVersion,
                Font = new Font("Segoe UI Semibold", 10.8f),
                Location = new Point(16, 14),
                AutoSize = true
            }));

            (string Title, string Desc)[] whatsNewItems = new[]
            {
                ("Проверка стабильности стратегий", "подбор с проверкой стабильности 3-х лучших стратегий."),
                ("Настройка DNS", "кнопка «DNS» в разделе «Служба и система» с выбором популярных провайдеров."),
                ("Детектор конфликтов", "выборочная выгрузка отдельных сервисов/процессов."),
                ("Надёжность и оптимизация", "права администратора запрашиваются сразу при старте, проверка SHA-256 / целостности архивов с GitHub."),
                ("Трей", "статус и пинг в трее, настройки DNS.")
            };

            int wy = 46;
            foreach (var wn in whatsNewItems)
            {
                Label lblWnTitle = RegisterPrimary(new Label
                {
                    Text = "•  " + wn.Title + " —",
                    Font = new Font("Segoe UI Semibold", 9.2f),
                    Location = new Point(16, wy),
                    AutoSize = true
                });
                cardWhatsNew.Controls.Add(lblWnTitle);

                int descX = 20 + TextRenderer.MeasureText(lblWnTitle.Text, lblWnTitle.Font).Width;
                Label lblWnDesc = RegisterSecondary(new Label
                {
                    Text = wn.Desc,
                    Font = new Font("Segoe UI", 9.1f),
                    Location = new Point(descX, wy),
                    AutoSize = true
                });
                cardWhatsNew.Controls.Add(lblWnDesc);
                wy += 25;
            }

            Panel spacer = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardFeedback = RegisterCard(Theme.CreateCard(16));
            cardFeedback.Dock = DockStyle.Top;
            cardFeedback.Height = 206;

            cardFeedback.Controls.Add(RegisterPrimary(new Label
            {
                Text = "Обратная связь и Вопрос-Ответ",
                Font = new Font("Segoe UI Semibold", 10.8f),
                Location = new Point(16, 14),
                AutoSize = true
            }));

            cardFeedback.Controls.Add(RegisterSecondary(new Label { Text = "Telegram:", Location = new Point(16, 54), Size = new Size(146, 22), Font = new Font("Segoe UI Semibold", 9.2f) }));
            LinkLabel lnkTg = RegisterLink(new LinkLabel { Text = "@yafukuda", Location = new Point(166, 54), AutoSize = true, Font = new Font("Segoe UI", 9.5f) });
            lnkTg.LinkClicked += delegate { OpenUrl("https://t.me/yafukuda"); };
            Button btnCopyTg = RegisterButton(Theme.CreateButton("Скопировать"));
            btnCopyTg.Size = new Size(118, 30);
            btnCopyTg.Click += delegate { CopyTextToClipboard("@yafukuda"); };
            cardFeedback.Controls.Add(lnkTg);
            cardFeedback.Controls.Add(btnCopyTg);

            cardFeedback.Controls.Add(RegisterSecondary(new Label { Text = "Discord:", Location = new Point(16, 94), Size = new Size(146, 22), Font = new Font("Segoe UI Semibold", 9.2f) }));
            cardFeedback.Controls.Add(RegisterPrimary(new Label { Text = "beastieya", Location = new Point(166, 94), AutoSize = true, Font = new Font("Segoe UI", 9.5f) }));
            Button btnCopyDs = RegisterButton(Theme.CreateButton("Скопировать"));
            btnCopyDs.Size = new Size(118, 30);
            btnCopyDs.Click += delegate { CopyTextToClipboard("beastieya"); };
            cardFeedback.Controls.Add(btnCopyDs);

            cardFeedback.Controls.Add(RegisterSecondary(new Label { Text = "Вопрос-ответ / Баги:", Location = new Point(16, 134), Size = new Size(146, 22), Font = new Font("Segoe UI Semibold", 9.2f) }));
            string issuesUrl = SelfUpdater.RepoUrl + "/issues";
            LinkLabel lnkIssues = RegisterLink(new LinkLabel { Text = "Beastiesss/ZapretManager/issues", Location = new Point(166, 134), AutoSize = true, Font = new Font("Segoe UI", 9.2f) });
            lnkIssues.LinkClicked += delegate { OpenUrl(issuesUrl); };
            Button btnOpenIssues = RegisterButton(Theme.CreateButton("Открыть GitHub Issues", primary: true));
            btnOpenIssues.Size = new Size(180, 32);
            btnOpenIssues.Click += delegate { OpenUrl(issuesUrl); };
            cardFeedback.Controls.Add(lnkIssues);
            cardFeedback.Controls.Add(btnOpenIssues);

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
                int rightBtnX = Math.Max(420, cardFeedback.ClientSize.Width - 196);
                btnCopyTg.Location = new Point(rightBtnX, 48);
                btnCopyDs.Location = new Point(rightBtnX, 88);
                btnOpenIssues.Location = new Point(rightBtnX, 128);
                btnCatPaw.Location = new Point(rightBtnX + (btnCopyTg.Width - btnCatPaw.Width) / 2, 12);
                int boxX = Math.Max(310, rightBtnX - catBox.Width - 28);
                catBox.Location = new Point(boxX, 42);
                lblFeedbackNote.Width = Math.Max(200, cardFeedback.ClientSize.Width - 32);
            };

            Panel spacerFaq = new Panel { Dock = DockStyle.Top, Height = 12 };
            Panel cardFaq = RegisterCard(Theme.CreateCard(16));
            cardFaq.Dock = DockStyle.Top;
            cardFaq.AutoSize = true;
            cardFaq.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            cardFaq.Padding = new Padding(16, 14, 16, 14);

            Label lblFaqHead = RegisterPrimary(new Label
            {
                Text = "FAQ — Частые вопросы",
                Font = new Font("Segoe UI Semibold", 10.8f),
                Location = new Point(16, 14),
                AutoSize = true
            });
            cardFaq.Controls.Add(lblFaqHead);

            (string Q, string A)[] faqItems = new[]
            {
                (
                    "Не открывается YouTube или Discord — какую стратегию выбрать?",
                    "Нажмите «Автоподбор лучшей стратегии» на вкладке «Обход» или «Протестировать стратегии» во вкладке «Тестирование». Программа изолированно проверит все general*.bat без разрыва текущей сети и покажет рабочие варианты с пингом по каждому серверу."
                ),
                (
                    "Чем отличается «Установить службу» от обычного «Запустить»?",
                    "«Запустить» включает обход до закрытия/перезагрузки ПК. «Установить службу» регистрирует системную службу Windows (zapret), которая работает в фоне и стартует автоматически вместе с системой."
                ),
                (
                    "Зачем отключать VPN, GoodbyeDPI, Xray или системный прокси?",
                    "Два DPI-обхода или VPN с TUN-драйвером перехватывают один и тот же сетевой трафик и мешают работе WinDivert. В разделе «Служба и система» конфликтующие процессы можно выгрузить в один клик."
                ),
                (
                    "Сохранятся ли мои списки доменов при обновлении версии Zapret?",
                    "Да. При скачивании или импорте новой версии zapret-discord-youtube менеджер автоматически переносит ваши пользовательские списки list-general-user.txt и list-exclude-user.txt."
                ),
                (
                    "Почему антивирус или Windows SmartScreen может предупреждать о файле?",
                    "Исходный код полностью открыт под лицензией MIT и собирается без цифровой подписи Microsoft, а для обхода DPI используется драйвер WinDivert из официальных релизов Flowseal."
                ),
                (
                    "Как настроить цвет интерфейса и частицы фона?",
                    "Откройте «Настройки» → кнопка «Тема». В окне можно выбрать одну из 4 тем, задать любой акцентный цвет через палитру и настроить количество, прозрачность и радиус частиц для тем «Сеть»."
                )
            };

            List<Label> faqAnswerLabels = new List<Label>();
            List<Label> faqQuestionLabels = new List<Label>();
            int fy = 46;
            foreach (var item in faqItems)
            {
                Label lq = RegisterPrimary(new Label
                {
                    Text = "•  " + item.Q,
                    Font = new Font("Segoe UI Semibold", 9.3f),
                    Location = new Point(16, fy),
                    Size = new Size(680, 20),
                    AutoSize = false
                });
                Label la = RegisterSecondary(new Label
                {
                    Text = item.A,
                    Font = new Font("Segoe UI", 8.8f),
                    Location = new Point(28, fy + 22),
                    Size = new Size(668, 38),
                    AutoSize = false
                });
                cardFaq.Controls.Add(lq);
                cardFaq.Controls.Add(la);
                faqQuestionLabels.Add(lq);
                faqAnswerLabels.Add(la);
                fy += 68;
            }
            cardFaq.MinimumSize = new Size(0, fy + 8);
            cardFaq.Resize += delegate
            {
                int availW = Math.Max(260, cardFaq.ClientSize.Width - 36);
                int cy = 46;
                for (int i = 0; i < faqQuestionLabels.Count; i++)
                {
                    Label lq = faqQuestionLabels[i];
                    Label la = faqAnswerLabels[i];
                    lq.Location = new Point(16, cy);
                    lq.Width = availW;
                    Size qSz = TextRenderer.MeasureText(lq.Text, lq.Font, new Size(availW, 0), TextFormatFlags.WordBreak);
                    lq.Height = Math.Max(20, qSz.Height + 2);
                    cy += lq.Height + 2;

                    la.Location = new Point(28, cy);
                    la.Width = Math.Max(220, availW - 12);
                    Size aSz = TextRenderer.MeasureText(la.Text, la.Font, new Size(la.Width, 0), TextFormatFlags.WordBreak);
                    la.Height = Math.Max(20, aSz.Height + 4);
                    cy += la.Height + 10;
                }
                cardFaq.Height = cy + 8;
            };

            page.Controls.Add(cardFaq);
            page.Controls.Add(spacerFaq);
            page.Controls.Add(cardFeedback);
            page.Controls.Add(spacer);
            page.Controls.Add(cardWhatsNew);
            page.Controls.Add(spacerWhatsNew);
            page.Controls.Add(cardDesc);
            return page;
        }
    }
}
