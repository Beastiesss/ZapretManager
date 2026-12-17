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
        Panel BuildVersionsPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel topCard = RegisterCard(Theme.CreateCard(14));
            topCard.Dock = DockStyle.Top;
            topCard.Height = 148;

            Label lblFlowsealTitle = RegisterPrimary(new Label
            {
                Text = "Оригинальный zapret-discord-youtube от Flowseal",
                Font = new Font("Segoe UI Semibold", 10.5f),
                Location = new Point(14, 12),
                AutoSize = true
            });
            topCard.Controls.Add(lblFlowsealTitle);

            string flowsealHelpTitle = "Только официальные релизы Flowseal";
            string flowsealHelpBody = "Устанавливайте ТОЛЬКО оригинальные релизы из официального репозитория Flowseal (github.com/Flowseal/zapret-discord-youtube/releases) или через «Обновить с GitHub».\n\nНе скачивайте архивы со сторонних сайтов и из поисковиков — высок риск установить поддельную сборку с вредоносным кодом.";
            topCard.Controls.Add(new HelpBadgeControl(flowsealHelpTitle, flowsealHelpBody)
            {
                Location = new Point(lblFlowsealTitle.Left + lblFlowsealTitle.PreferredSize.Width + 8, lblFlowsealTitle.Top - 1)
            });

            lnkFlowseal = new LinkLabel
            {
                Text = Zapret.ReleasesUrl,
                Location = new Point(14, 36),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.2f)
            };
            lnkFlowseal.LinkClicked += delegate { OpenUrl(Zapret.ReleasesUrl); };
            topCard.Controls.Add(lnkFlowseal);

            FlowLayoutPanel btnRow = new FlowLayoutPanel
            {
                Location = new Point(14, 66),
                Size = new Size(760, 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                WrapContents = false
            };

            btnVerAutoUpdate = RegisterButton(Theme.CreateButton("Обновить с GitHub", primary: true));
            btnVerAutoUpdate.Width = 168;
            btnVerAutoUpdate.Margin = new Padding(0, 0, 8, 0);
            btnVerAutoUpdate.Click += delegate { RunGitHubAutoUpdate(); };

            btnVerAddArchive = RegisterButton(Theme.CreateButton("Добавить версию (архив .zip)"));
            btnVerAddArchive.Width = 210;
            btnVerAddArchive.Margin = new Padding(0, 0, 8, 0);
            btnVerAddArchive.Click += delegate { AddVersionFromArchive(); };

            btnVerAddFolder = RegisterButton(Theme.CreateButton("Добавить папку"));
            btnVerAddFolder.Width = 138;
            btnVerAddFolder.Margin = new Padding(0, 0, 8, 0);
            btnVerAddFolder.Click += delegate { AddVersionFromFolder(); };

            btnRow.Controls.Add(btnVerAutoUpdate);
            btnRow.Controls.Add(btnVerAddArchive);
            btnRow.Controls.Add(btnVerAddFolder);
            topCard.Controls.Add(btnRow);

            pbUpdate = new ThemedProgressBar
            {
                Location = new Point(14, 115),
                Size = new Size(240, 12),
                Visible = false
            };
            lblUpdateStatus = RegisterSecondary(new Label
            {
                Text = "",
                Location = new Point(14, 112),
                Size = new Size(740, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Segoe UI", 8.5f)
            });
            topCard.Controls.Add(pbUpdate);
            topCard.Controls.Add(lblUpdateStatus);

            Panel spacerVer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent };
            Panel bottomCard = RegisterCard(Theme.CreateCard(14));
            bottomCard.Dock = DockStyle.Fill;

            Label lblVerListHead = RegisterPrimary(new Label
            {
                Text = "Установленные сборки",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 26
            });

            Panel listWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 8), BackColor = Color.Transparent };
            lvVersions = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                BorderStyle = BorderStyle.None,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            lvVersions.Columns.Add("Версия", 210);
            lvVersions.Columns.Add("Стратегий", 85);
            lvVersions.Columns.Add("Статус", 100);
            lvVersions.Columns.Add("Путь", 380);
            lvVersions.DoubleClick += delegate { ActivateSelectedVersion(); };
            Theme.ConfigureThemedListView(lvVersions);
            inputControls.Add(lvVersions);
            listWrap.Controls.Add(lvVersions);

            FlowLayoutPanel foot = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                Padding = new Padding(0, 6, 0, 0),
                BackColor = Theme.Current.BgCard
            };
            btnVerActivate = RegisterButton(Theme.CreateButton("Сделать активной", primary: true));
            btnVerActivate.Width = 160;
            btnVerActivate.Margin = new Padding(0, 0, 8, 0);
            btnVerActivate.Click += delegate { ActivateSelectedVersion(); };

            btnVerOpenDir = RegisterButton(Theme.CreateButton("Открыть папку"));
            btnVerOpenDir.Width = 135;
            btnVerOpenDir.Margin = new Padding(0, 0, 8, 0);
            btnVerOpenDir.Click += delegate
            {
                ZapretVersionInfo v = SelectedVersionInfo();
                if (v != null) OpenDir(v.Path);
            };

            btnVerDelete = RegisterButton(Theme.CreateButton("Удалить версию"));
            btnVerDelete.Width = 140;
            btnVerDelete.Margin = new Padding(0, 0, 8, 0);
            btnVerDelete.Click += delegate { DeleteSelectedVersion(); };

            btnVerRefresh = RegisterButton(Theme.CreateButton("Обновить список"));
            btnVerRefresh.Width = 140;
            btnVerRefresh.Click += delegate { RefreshVersionsList(); };

            foot.Controls.Add(btnVerActivate);
            foot.Controls.Add(btnVerOpenDir);
            foot.Controls.Add(btnVerDelete);
            foot.Controls.Add(btnVerRefresh);

            bottomCard.Controls.Add(listWrap);
            bottomCard.Controls.Add(lblVerListHead);
            bottomCard.Controls.Add(foot);
            bottomCard.Resize += delegate { foot.BackColor = Theme.Current.BgCard; };

            page.Controls.Add(bottomCard);
            page.Controls.Add(spacerVer);
            page.Controls.Add(topCard);
            return page;
        }

        void RefreshVersionsList(List<ZapretVersionInfo> preloaded = null)
        {
            if (lvVersions == null) return;
            List<ZapretVersionInfo> list = preloaded ?? VersionManager.ListVersions();
            lvVersions.BeginUpdate();
            lvVersions.Items.Clear();
            foreach (ZapretVersionInfo v in list)
            {
                ListViewItem it = new ListViewItem(new string[]
                {
                    v.DisplayName,
                    v.StrategyCount.ToString(),
                    v.IsActive ? "Активна" : "—",
                    v.Path
                });
                it.Tag = v;
                it.ForeColor = v.IsActive ? Theme.Current.Success : Theme.Current.TextPrimary;
                lvVersions.Items.Add(it);
            }
            lvVersions.EndUpdate();
            RefreshCompareVersionCombo(list);
        }

        void ActivateSelectedVersion()
        {
            ZapretVersionInfo v = SelectedVersionInfo();
            if (v == null) { Warn("Выберите версию в списке."); return; }
            try
            {
                VersionManager.SelectVersion(v);
                LoadAllUiState();
                RefreshStatus();
                SetStatusText("Активная версия: " + v.DisplayName);
                Notify("Активная версия переключена на " + v.DisplayName, ToastKind.Success);
            }
            catch (Exception ex) { Warn(ex.Message); }
        }

        void DeleteSelectedVersion()
        {
            ZapretVersionInfo v = SelectedVersionInfo();
            if (v == null) { Warn("Выберите версию для удаления."); return; }
            if (v.IsLocalAdjacent)
            {
                Warn("Локальную папку рядом с ZapretManager.exe нельзя удалить из программы.");
                return;
            }
            if (!Confirm("Удалить версию «" + v.DisplayName + "»?\n" + v.Path)) return;
            if (VersionManager.DeleteVersion(v))
            {
                LoadAllUiState();
                RefreshStatus();
            }
        }

        void AddVersionFromArchive()
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Title = "Выберите скачанный архив zapret-discord-youtube",
                Filter = "Архивы (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|Все файлы (*.*)|*.*"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string file = d.FileName;
                lblUpdateStatus.Text = "Импорт архива…";
                Task.Run(delegate
                {
                    try
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromArchive(file, s => BeginUi(() => lblUpdateStatus.Text = s));
                        VersionManager.SelectVersion(v);
                        BeginUi(delegate
                        {
                            lblUpdateStatus.Text = "Добавлена и активирована версия: " + v.DisplayName;
                            LoadAllUiState();
                            RefreshStrategies();
                        RefreshStatus();
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginUi(delegate
                        {
                            lblUpdateStatus.Text = "Ошибка импорта: " + ex.Message;
                            Warn("Не удалось добавить версию:\n\n" + ex.Message);
                        });
                    }
                });
            }
        }

        void AddVersionFromFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog
            {
                Description = "Выберите распакованную папку zapret-discord-youtube"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string dir = d.SelectedPath;
                Task.Run(delegate
                {
                    try
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromFolder(dir, copyToManaged: true);
                        VersionManager.SelectVersion(v);
                        BeginUi(delegate
                        {
                            lblUpdateStatus.Text = "Добавлена и активирована версия: " + v.DisplayName;
                            LoadAllUiState();
                            RefreshStrategies();
                        RefreshStatus();
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginUi(delegate { Warn("Не удалось добавить папку:\n\n" + ex.Message); });
                    }
                });
            }
        }

        void RunGitHubAutoUpdate()
        {
            if (updateCts != null) return;
            updateCts = new CancellationTokenSource();
            CancellationToken token = updateCts.Token;

            btnVerAutoUpdate.Enabled = false;
            pbUpdate.Value = 0;
            pbUpdate.Visible = true;
            lblUpdateStatus.Location = new Point(264, 112);
            lblUpdateStatus.Text = "Проверка последнего релиза Flowseal на GitHub…";

            Progress<int> prog = new Progress<int>(pct =>
            {
                if (!IsDisposed) pbUpdate.Value = Math.Max(0, Math.Min(100, pct));
            });

            Task.Run(async delegate
            {
                try
                {
                    GitHubReleaseInfo rel = await VersionManager.GetLatestReleaseAsync(token).ConfigureAwait(false);
                    bool newer = VersionManager.IsNewerVersion(rel.CleanVersion, Zapret.LocalVersion);
                    if (!newer && Zapret.HasActiveVersion)
                    {
                        bool reinstall = false;
                        Invoke((Action)delegate
                        {
                            reinstall = Confirm("У вас уже установлена актуальная версия (" + Zapret.LocalVersion + ").\nВсё равно скачать и переустановить " + rel.TagName + "?");
                        });
                        if (!reinstall)
                        {
                            BeginUi(() => lblUpdateStatus.Text = "Установлена актуальная версия: " + Zapret.LocalVersion);
                            return;
                        }
                    }

                    ZapretVersionInfo installed = await VersionManager.DownloadAndInstallLatestAsync(
                        prog,
                        msg => BeginUi(() => lblUpdateStatus.Text = msg),
                        token).ConfigureAwait(false);

                    BeginUi(delegate
                    {
                        lblUpdateStatus.Text = "Установлена и активирована версия " + installed.Version + " (списки и фильтры перенесены).";
                        LoadAllUiState();
                        RefreshStrategies();
                        RefreshStatus();
                    });
                }
                catch (Exception ex)
                {
                    Log.Write("Ошибка автообновления: " + ex.Message, LogKind.Err);
                    BeginUi(delegate
                    {
                        lblUpdateStatus.Text = "Ошибка автообновления: " + ex.Message;
                        Warn("Не удалось выполнить автообновление:\n\n" + ex.Message + "\n\nВы можете скачать .zip вручную по ссылке Flowseal выше и нажать «Добавить версию».");
                    });
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (updateCts != null) { updateCts.Dispose(); updateCts = null; }
                        btnVerAutoUpdate.Enabled = true;
                        pbUpdate.Visible = false;
                        lblUpdateStatus.Location = new Point(14, 112);
                    });
                }
            });
        }
    }
}
