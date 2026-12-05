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
        Panel BuildListsPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            lblListsHint = RegisterSecondary(new Label
            {
                Text = "Вписывайте по одному домену на строку (например: discord.com, youtube.com). При обновлении версии Zapret эти списки автоматически переносятся в новую версию. После сохранения перезапустите обход.",
                Dock = DockStyle.Top,
                Height = 38,
                Font = new Font("Segoe UI", 8.8f)
            });

            TableLayoutPanel split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 6, 0, 0)
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Panel cardGen = RegisterCard(Theme.CreateCard(12));
            cardGen.Dock = DockStyle.Fill;
            cardGen.Margin = new Padding(0, 0, 8, 0);
            Label lblGen = RegisterPrimary(new Label
            {
                Text = "Сайты для обхода (list-general-user.txt)",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 28
            });
            Panel genFoot = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 8, 0, 0) };
            btnSaveGeneralUser = RegisterButton(Theme.CreateButton("Сохранить список", primary: true));
            btnSaveGeneralUser.Location = new Point(0, 8);
            btnSaveGeneralUser.Size = new Size(152, 32);
            btnSaveGeneralUser.Click += delegate
            {
                if (ProfileManager.SaveUserList(ProfileManager.GeneralUserList, txtGeneralUser.Text))
                    SetStatusText("Сохранён list-general-user.txt — перезапустите обход для применения");
            };

            Button btnAddPreset = RegisterButton(Theme.CreateButton("Добавить сервис ▾"));
            btnAddPreset.Location = new Point(160, 8);
            btnAddPreset.Size = new Size(162, 32);
            btnAddPreset.Click += delegate
            {
                ServicePresetPopup popup = new ServicePresetPopup(preset =>
                {
                    int added;
                    txtGeneralUser.Text = ServicePresets.MergeDomains(txtGeneralUser.Text, preset, out added);
                    if (added > 0)
                    {
                        ProfileManager.SaveUserList(ProfileManager.GeneralUserList, txtGeneralUser.Text);
                        SetStatusText("Успешно — перезапустите обход");
                        Notify("Успешно — перезапустите обход", ToastKind.Success);
                    }
                    else
                    {
                        SetStatusText("Успешно — домены уже в списке");
                        Notify("Успешно — домены уже в списке", ToastKind.Success);
                    }
                });
                popup.Show(btnAddPreset, new Point(0, btnAddPreset.Height + 2));
            };

            genFoot.Controls.Add(btnSaveGeneralUser);
            genFoot.Controls.Add(btnAddPreset);

            txtGeneralUser = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.5f),
                BorderStyle = BorderStyle.FixedSingle
            };
            inputControls.Add(txtGeneralUser);
            cardGen.Controls.Add(txtGeneralUser);
            cardGen.Controls.Add(lblGen);
            cardGen.Controls.Add(genFoot);

            Panel cardExc = RegisterCard(Theme.CreateCard(12));
            cardExc.Dock = DockStyle.Fill;
            cardExc.Margin = new Padding(8, 0, 0, 0);
            Label lblExc = RegisterPrimary(new Label
            {
                Text = "Исключения из обхода (list-exclude-user.txt)",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 28
            });
            Panel excFoot = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 8, 0, 0) };
            btnSaveExcludeUser = RegisterButton(Theme.CreateButton("Сохранить исключения", primary: true));
            btnSaveExcludeUser.Size = new Size(180, 32);
            btnSaveExcludeUser.Click += delegate
            {
                if (ProfileManager.SaveUserList(ProfileManager.ExcludeUserList, txtExcludeUser.Text))
                    SetStatusText("Сохранён list-exclude-user.txt — перезапустите обход для применения");
            };
            excFoot.Controls.Add(btnSaveExcludeUser);

            txtExcludeUser = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.5f),
                BorderStyle = BorderStyle.FixedSingle
            };
            inputControls.Add(txtExcludeUser);
            cardExc.Controls.Add(txtExcludeUser);
            cardExc.Controls.Add(lblExc);
            cardExc.Controls.Add(excFoot);

            split.Controls.Add(cardGen, 0, 0);
            split.Controls.Add(cardExc, 1, 0);

            page.Controls.Add(split);
            page.Controls.Add(lblListsHint);
            return page;
        }

        void LoadUserListsIntoUi()
        {
            if (txtGeneralUser == null || txtExcludeUser == null) return;
            txtGeneralUser.Text = ProfileManager.ReadUserList(ProfileManager.GeneralUserList);
            txtExcludeUser.Text = ProfileManager.ReadUserList(ProfileManager.ExcludeUserList);
        }
    }
}
