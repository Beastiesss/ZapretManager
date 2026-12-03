using System;
using System.Drawing;
using System.Windows.Forms;

namespace ZapretManager
{
    /// <summary>
    /// Кастомный диалог подтверждения («Да / Отмена») в стиле текущей темы приложения,
    /// полностью заменяющий стандартный системный Windows MessageBox.
    /// </summary>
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

            int width = 440;
            Size textSize;
            using (Font f = new Font("Segoe UI", 9.3f))
            {
                textSize = TextRenderer.MeasureText(message ?? "", f, new Size(width - 88, 320),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            }
            int bodyH = Math.Max(44, Math.Min(280, textSize.Height + 10));
            ClientSize = new Size(width, bodyH + 92);

            PictureBox pbIcon = new PictureBox
            {
                Location = new Point(22, 22),
                Size = new Size(34, 34),
                SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Color.Transparent,
                Image = AppIcons.RenderGlyph(GlyphKind.Warning, 26, p.Accent)
            };

            Label lblMsg = new Label
            {
                Text = message ?? "",
                Location = new Point(66, 20),
                Size = new Size(width - 86, bodyH),
                ForeColor = p.TextPrimary,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9.3f)
            };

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

            Button btnYes = Theme.CreateButton(yesText, primary: true);
            btnYes.Size = new Size(106, 34);
            btnYes.Location = new Point(width - 232, 11);
            btnYes.Click += delegate { DialogResult = DialogResult.Yes; Close(); };

            Button btnNo = Theme.CreateButton(noText);
            btnNo.Size = new Size(106, 34);
            btnNo.Location = new Point(width - 118, 11);
            btnNo.Click += delegate { DialogResult = DialogResult.No; Close(); };

            footer.Controls.Add(btnYes);
            footer.Controls.Add(btnNo);

            Controls.Add(pbIcon);
            Controls.Add(lblMsg);
            Controls.Add(footer);

            AcceptButton = btnYes;
            CancelButton = btnNo;
            HandleCreated += delegate { Theme.ApplyTitleBar(this, p); };
        }

        public static bool Show(IWin32Window owner, string message, string title = "Zapret Manager")
        {
            using (ModernConfirmDialog dlg = new ModernConfirmDialog(message, title))
            {
                return dlg.ShowDialog(owner) == DialogResult.Yes;
            }
        }
    }
}
