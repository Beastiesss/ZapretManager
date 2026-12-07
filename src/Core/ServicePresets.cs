using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class ServicePreset
    {
        public string Title;
        public string[] Keywords;
        public string[] Domains;

        public bool Matches(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            string q = query.Trim();
            if (Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (Keywords != null)
            {
                foreach (string k in Keywords)
                    if (k.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            if (Domains != null)
            {
                foreach (string d in Domains)
                    if (d.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        public override string ToString()
        {
            return Title + "  (" + Domains.Length + " дом.)";
        }
    }

    public static class ServicePresets
    {
        public static readonly ServicePreset[] All = new[]
        {
            new ServicePreset
            {
                Title = "X (Twitter)",
                Keywords = new[] { "twitter", "x", "твиттер", "твитер", "твит", "икс", "х" },
                Domains = new[] { "x.com", "twitter.com", "twimg.com", "abs.twimg.com", "pbs.twimg.com", "video.twimg.com", "t.co" }
            },
            new ServicePreset
            {
                Title = "Instagram",
                Keywords = new[] { "instagram", "инстаграм", "инста", "инст", "рилс", "reels" },
                Domains = new[] { "instagram.com", "cdninstagram.com", "ig.me", "fbcdn.net" }
            },
            new ServicePreset
            {
                Title = "ChatGPT (OpenAI)",
                Keywords = new[] { "chatgpt", "openai", "gpt", "чатгпт", "чат гпт", "гпт", "опенаи", "нейросеть", "ии" },
                Domains = new[] { "chatgpt.com", "openai.com", "oaistatic.com", "oaiusercontent.com", "auth0.openai.com" }
            },
            new ServicePreset
            {
                Title = "Claude (Anthropic)",
                Keywords = new[] { "claude", "anthropic", "клод", "клауд", "антропик", "нейросеть" },
                Domains = new[] { "claude.ai", "anthropic.com" }
            },
            new ServicePreset
            {
                Title = "Gemini (Google AI)",
                Keywords = new[] { "gemini", "bard", "джемини", "гемини", "гугл ии", "нейросеть" },
                Domains = new[] { "gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com" }
            },
            new ServicePreset
            {
                Title = "Twitch",
                Keywords = new[] { "twitch", "твич", "твитч", "стрим" },
                Domains = new[] { "twitch.tv", "ttvnw.net", "jtvnw.net", "twitchcdn.net", "ext-twitch.tv" }
            },
            new ServicePreset
            {
                Title = "Spotify",
                Keywords = new[] { "spotify", "спотифай", "спотик", "музыка" },
                Domains = new[] { "spotify.com", "scdn.co", "spotifycdn.com", "spoti.fi" }
            },
            new ServicePreset
            {
                Title = "SoundCloud",
                Keywords = new[] { "soundcloud", "саундклауд", "саунд", "музыка" },
                Domains = new[] { "soundcloud.com", "sndcdn.com" }
            },
            new ServicePreset
            {
                Title = "RuTracker",
                Keywords = new[] { "rutracker", "рутрекер", "рутрэкер", "торрент", "torrent" },
                Domains = new[] { "rutracker.org", "rutracker.net", "rutracker.nl", "t-ru.org" }
            },
            new ServicePreset
            {
                Title = "Reddit",
                Keywords = new[] { "reddit", "реддит", "редит" },
                Domains = new[] { "reddit.com", "redd.it", "redditmedia.com", "redditstatic.com" }
            },
            new ServicePreset
            {
                Title = "TikTok",
                Keywords = new[] { "tiktok", "тикток", "тик ток", "тт" },
                Domains = new[] { "tiktok.com", "tiktokcdn.com", "tiktokv.com", "musical.ly" }
            },
            new ServicePreset
            {
                Title = "Netflix",
                Keywords = new[] { "netflix", "нетфликс", "кино", "сериалы" },
                Domains = new[] { "netflix.com", "nflxvideo.net", "nflxso.net", "nflximg.net", "nflxext.com" }
            },
            new ServicePreset
            {
                Title = "Facebook",
                Keywords = new[] { "facebook", "фейсбук", "фб", "meta", "мета" },
                Domains = new[] { "facebook.com", "fb.com", "fbcdn.net", "fbsbx.com", "messenger.com" }
            },
            new ServicePreset
            {
                Title = "Notion",
                Keywords = new[] { "notion", "ноушн", "ношен", "заметки" },
                Domains = new[] { "notion.so", "notion.site", "notion-static.com" }
            },
            new ServicePreset
            {
                Title = "Figma",
                Keywords = new[] { "figma", "фигма", "дизайн" },
                Domains = new[] { "figma.com", "static.figma.com" }
            },
            new ServicePreset
            {
                Title = "Canva",
                Keywords = new[] { "canva", "канва", "дизайн" },
                Domains = new[] { "canva.com", "canva.cn", "static.canva.com" }
            },
            new ServicePreset
            {
                Title = "Steam",
                Keywords = new[] { "steam", "стим", "игры", "valve" },
                Domains = new[] { "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com" }
            },
            new ServicePreset
            {
                Title = "GitHub",
                Keywords = new[] { "github", "гитхаб", "гит", "код" },
                Domains = new[] { "github.com", "githubusercontent.com", "githubassets.com", "github.io" }
            },
            new ServicePreset
            {
                Title = "Roblox",
                Keywords = new[] { "roblox", "роблокс", "игры" },
                Domains = new[] { "roblox.com", "rbxcdn.com", "rbx.com" }
            },
            new ServicePreset
            {
                Title = "Patreon",
                Keywords = new[] { "patreon", "патреон" },
                Domains = new[] { "patreon.com", "patreonusercontent.com" }
            },
            new ServicePreset
            {
                Title = "LinkedIn",
                Keywords = new[] { "linkedin", "линкедин", "линкед", "работа" },
                Domains = new[] { "linkedin.com", "licdn.com" }
            },
            new ServicePreset
            {
                Title = "Midjourney",
                Keywords = new[] { "midjourney", "миджорни", "нейросеть", "арт" },
                Domains = new[] { "midjourney.com", "cdn.midjourney.com" }
            }
        };

        public static List<ServicePreset> Search(string query)
        {
            List<ServicePreset> res = new List<ServicePreset>();
            foreach (ServicePreset p in All)
                if (p.Matches(query)) res.Add(p);
            return res;
        }

        public static string MergeDomains(string existingText, ServicePreset preset, out int addedCount)
        {
            addedCount = 0;
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string normalized = (existingText ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
            foreach (string raw in normalized.Split('\n'))
            {
                string t = raw.Trim();
                if (t.Length > 0 && !t.StartsWith("#")) existing.Add(t);
            }

            List<string> toAdd = new List<string>();
            foreach (string d in preset.Domains)
            {
                if (existing.Add(d))
                {
                    toAdd.Add(d);
                    addedCount++;
                }
            }

            if (toAdd.Count == 0) return existingText ?? "";

            StringBuilder sb = new StringBuilder();
            string trimmed = (existingText ?? "").TrimEnd();
            if (trimmed.Length > 0)
            {
                sb.AppendLine(trimmed);
                sb.AppendLine();
            }
            sb.Append("# ").AppendLine(preset.Title);
            foreach (string d in toAdd) sb.AppendLine(d);
            return sb.ToString();
        }
    }

    public sealed class ServicePresetPopup : ToolStripDropDown
    {
        readonly TextBox txtSearch;
        readonly ListBox listBox;
        readonly Action<ServicePreset> onPicked;

        public ServicePresetPopup(Action<ServicePreset> onSelect)
        {
            onPicked = onSelect;
            AutoClose = true;
            Padding = new Padding(0);
            Margin = new Padding(0);
            DropShadowEnabled = true;

            ThemePalette p = Theme.Current;

            Panel host = new Panel
            {
                Size = new Size(290, 260),
                BackColor = p.BgCard,
                Padding = new Padding(8)
            };

            txtSearch = new TextBox
            {
                Location = new Point(12, 11),
                Size = new Size(266, 20),
                BorderStyle = BorderStyle.None,
                AutoSize = false,
                BackColor = p.BgInput,
                ForeColor = p.TextPrimary,
                Font = new Font("Segoe UI", 9.2f),
                PlaceholderText = "Поиск (твиттер, инста, chatgpt…)"
            };

            listBox = new ListBox
            {
                Location = new Point(8, 40),
                Size = new Size(274, 212),
                BorderStyle = BorderStyle.None,
                BackColor = p.BgInput,
                ForeColor = p.TextPrimary,
                Font = new Font("Segoe UI", 9.2f),
                IntegralHeight = false
            };

            host.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette cur = Theme.Current;
                using (Pen pen = new Pen(cur.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, host.Width - 1, host.Height - 1);
                if (txtSearch != null && !txtSearch.IsDisposed)
                {
                    Rectangle box = txtSearch.Bounds;
                    box.Inflate(4, 3);
                    using (SolidBrush br = new SolidBrush(cur.BgInput))
                        e.Graphics.FillRectangle(br, box);
                    using (Pen bp = new Pen(cur.Border, 1f))
                        e.Graphics.DrawRectangle(bp, box);
                }
            };

            txtSearch.TextChanged += delegate { Refill(txtSearch.Text); };
            txtSearch.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down && listBox.Items.Count > 0)
                {
                    listBox.Focus();
                    if (listBox.SelectedIndex < 0) listBox.SelectedIndex = 0;
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Enter && listBox.Items.Count > 0)
                {
                    PickSelected(listBox.SelectedItem as ServicePreset ?? listBox.Items[0] as ServicePreset);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    Close();
                    e.Handled = true;
                }
            };

            listBox.Click += delegate
            {
                if (listBox.SelectedItem is ServicePreset sp) PickSelected(sp);
            };
            listBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && listBox.SelectedItem is ServicePreset sp)
                {
                    PickSelected(sp);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    Close();
                    e.Handled = true;
                }
            };

            host.Controls.Add(txtSearch);
            host.Controls.Add(listBox);

            ToolStripControlHost ctrlHost = new ToolStripControlHost(host)
            {
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                AutoSize = false,
                Size = host.Size
            };
            Items.Add(ctrlHost);

            Refill("");
            Opened += delegate
            {
                txtSearch.Focus();
                txtSearch.SelectAll();
            };
        }

        void Refill(string query)
        {
            listBox.BeginUpdate();
            listBox.Items.Clear();
            foreach (ServicePreset sp in ServicePresets.Search(query))
                listBox.Items.Add(sp);
            listBox.EndUpdate();
            if (listBox.Items.Count > 0) listBox.SelectedIndex = 0;
        }

        void PickSelected(ServicePreset sp)
        {
            if (sp == null) return;
            Close();
            if (onPicked != null) onPicked(sp);
        }
    }
}
