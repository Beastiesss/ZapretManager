using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        sealed class BaseNetHeaderPanel : Panel
        {
            public BaseNetHeaderPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }
        }

        static readonly Font FontBaseNetBar = new Font("Segoe UI Semibold", 8.9f);

        static string FriendlyProbeName(ProbeTarget t)
        {
            if (t == null || string.IsNullOrEmpty(t.Name)) return "";
            switch (t.Name)
            {
                case "DiscordMain": return "Discord Сайт";
                case "DiscordGateway": return "Gateway (TCP)";
                case "DiscordCDN": return "Медиа / CDN";
                case "DiscordUpdates": return "Обновления";
                case "DiscordMediaWS": return "Голосовой WS";
                case "DiscordVoiceUDP": return "Голос (UDP)";
                case "YouTubeWeb": return "YouTube Сайт";
                case "YouTubeShort": return "youtu.be";
                case "YouTubeImage": return "Превью";
                case "YouTubeVideoRedirect": return "Видеопоток";
                default: return t.Name;
            }
        }

        SmoothTableCanvas TargetListViewFor(ProbeTarget t)
        {
            string grp = t != null ? (t.Group ?? "") : "";
            if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) return lvProbeDiscord;
            if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) return lvProbeYouTube;
            return lvProbeBase;
        }

        static List<ProbeTarget> BuildDisplayProbeTargets(IList<ProbeTarget> httpTargets, out ProbeTarget mediaWsTarget, out ProbeTarget voiceUdpTarget, DiscordVoiceEndpointInfo preloadedVoice = null)
        {
            DiscordVoiceEndpointInfo voiceEp = preloadedVoice ?? SmartWatchdog.FindRecentDiscordVoiceEndpoint();
            mediaWsTarget = new ProbeTarget
            {
                Name = "DiscordMediaWS",
                Address = voiceEp.HasMediaWss ? voiceEp.MediaWssUrl : "wss://gateway.discord.gg/?v=10&encoding=json",
                Group = "Discord"
            };
            voiceUdpTarget = new ProbeTarget
            {
                Name = "DiscordVoiceUDP",
                Address = voiceEp.HasVoiceUdp
                    ? ("UDP:" + voiceEp.VoiceIp + ":" + voiceEp.VoicePort)
                    : "STUN:stun.l.google.com:19302",
                Group = "Discord"
            };

            List<ProbeTarget> list = new List<ProbeTarget>(httpTargets != null ? httpTargets.Count + 2 : 2);
            int lastDiscordIdx = -1;
            if (httpTargets != null)
            {
                foreach (ProbeTarget t in httpTargets)
                {
                    list.Add(t);
                    if (t.Group != null && t.Group.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                        lastDiscordIdx = list.Count - 1;
                }
            }
            if (lastDiscordIdx >= 0)
            {
                list.Insert(lastDiscordIdx + 1, voiceUdpTarget);
                list.Insert(lastDiscordIdx + 1, mediaWsTarget);
            }
            else
            {
                list.Add(mediaWsTarget);
                list.Add(voiceUdpTarget);
            }
            return list;
        }

        void UpdateProbeAreaLayout()
        {
            if (probeArea == null || probeArea.IsDisposed) return;
            int ColumnsHeight = baseNetExpanded ? S(160) : S(172);
            int BarGap = S(6);
            int BarHeight = S(30);
            int BaseListGap = S(4);
            int BaseListHeight = S(104);
            int TopPad = S(8);
            int BottomPad = S(8);
            int colGap = S(8);

            int desiredHeight = baseNetExpanded
                ? (TopPad + ColumnsHeight + BarGap + BarHeight + BaseListGap + BaseListHeight + BottomPad)
                : (TopPad + ColumnsHeight + BarGap + BarHeight + BottomPad);
            if (probeArea.Height != desiredHeight)
                probeArea.Height = desiredHeight;

            int w = probeArea.ClientSize.Width;
            if (w <= 0) return;
            int minHalf = S(140);
            int half = Math.Max(minHalf, (w - colGap) / 2);
            int rightW = Math.Max(minHalf, w - half - colGap);

            if (lvProbeDiscord != null)
                lvProbeDiscord.Bounds = new Rectangle(0, TopPad, half, ColumnsHeight);
            if (lvProbeYouTube != null)
                lvProbeYouTube.Bounds = new Rectangle(half + colGap, TopPad, rightW, ColumnsHeight);
            if (pnlBaseNetBar != null)
                pnlBaseNetBar.Bounds = new Rectangle(0, TopPad + ColumnsHeight + BarGap, w, BarHeight);
            if (lvProbeBase != null)
            {
                bool wasVis = lvProbeBase.Visible;
                lvProbeBase.Visible = baseNetExpanded;
                if (baseNetExpanded)
                {
                    lvProbeBase.Bounds = new Rectangle(0, TopPad + ColumnsHeight + BarGap + BarHeight + BaseListGap, w, BaseListHeight);
                    if (!wasVis) lvProbeBase.Invalidate();
                }
            }
        }

        void PaintBaseNetBar(object sender, PaintEventArgs e)
        {
            if (pnlBaseNetBar == null || pnlBaseNetBar.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            int w = pnlBaseNetBar.Width;
            int h = pnlBaseNetBar.Height;
            if (w <= 2 || h <= 2) return;

            bool scanning = probeCts != null && baseNetDone < baseNetTotal;
            Color accentCol;
            Color fill;
            Color statusCol;
            string rightText;

            if (scanning)
            {
                Color infoCol = p.IsDark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105);
                accentCol = infoCol;
                fill = UiAnim.LerpColor(p.BgCard, infoCol, p.IsDark ? 0.16f : 0.12f);
                statusCol = p.IsDark ? Color.FromArgb(203, 213, 225) : Color.FromArgb(51, 65, 85);
                rightText = string.Format("проверка {0}/{1} (работает: {2})", baseNetDone, baseNetTotal, baseNetOk);
            }
            else if (!baseNetTested)
            {
                accentCol = p.Border;
                fill = p.BgCard;
                statusCol = p.TextSecondary;
                rightText = baseNetTotal > 0 ? string.Format("0/{0} • не проверялось", baseNetTotal) : "не проверялась";
            }
            else if (baseNetTotal > 0 && baseNetOk == baseNetTotal)
            {
                accentCol = p.Success;
                fill = UiAnim.LerpColor(p.BgCard, p.Success, p.IsDark ? 0.20f : 0.14f);
                statusCol = p.Success;
                rightText = string.Format("{0}/{1} работают", baseNetOk, baseNetTotal);
            }
            else if (baseNetOk > 0)
            {
                accentCol = p.Warning;
                fill = UiAnim.LerpColor(p.BgCard, p.Warning, p.IsDark ? 0.22f : 0.16f);
                statusCol = p.Warning;
                rightText = string.Format("{0}/{1} работают", baseNetOk, baseNetTotal);
            }
            else
            {
                accentCol = p.Danger;
                fill = UiAnim.LerpColor(p.BgCard, p.Danger, p.IsDark ? 0.22f : 0.16f);
                statusCol = p.Danger;
                rightText = string.Format("0/{0} работают", baseNetTotal);
            }

            if (baseNetHovered)
                fill = UiAnim.LerpColor(fill, p.IsDark ? Color.White : Color.Black, 0.05f);

            Color parentBg = Theme.ResolveParentBg(pnlBaseNetBar, p.BgMain);
            using (SolidBrush clr = new SolidBrush(parentBg))
                g.FillRectangle(clr, pnlBaseNetBar.ClientRectangle);

            Color borderCol = baseNetTested || scanning ? UiAnim.LerpColor(p.Border, accentCol, 0.55f) : p.Border;
            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF rect = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            float rad = Math.Min(S(6), Math.Min(rect.Width, rect.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rect, rad))
            {
                using (SolidBrush bg = new SolidBrush(fill))
                    g.FillPath(bg, gp);

                GraphicsState gs = g.Save();
                g.SetClip(gp, CombineMode.Intersect);
                using (SolidBrush stripe = new SolidBrush(accentCol))
                    g.FillRectangle(stripe, 0, 0, S(4), h);
                g.Restore(gs);

                using (Pen pen = new Pen(borderCol, 1f))
                    g.DrawPath(pen, gp);
            }

            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevOffset;

            string leftText = (baseNetExpanded ? "▾  " : "▸  ") + "Базовая сеть (DNS / Cloudflare / Google)";
            Size rightSize = TextRenderer.MeasureText(rightText, FontBaseNetBar);
            int leftX = S(12);
            int padRight = S(14);
            int gapLR = S(16);
            int leftMaxW = Math.Max(S(60), w - rightSize.Width - leftX - gapLR);
            Rectangle leftRect = new Rectangle(leftX, 0, leftMaxW, h);
            Rectangle rightRect = new Rectangle(w - rightSize.Width - padRight, 0, rightSize.Width + S(6), h);
            TextRenderer.DrawText(g, leftText, FontBaseNetBar, leftRect, p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, rightText, FontBaseNetBar, rightRect, statusCol,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        Panel BuildProbePage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel topBar = RegisterCard(Theme.CreateCard(10));
            topBar.Dock = DockStyle.Top;
            topBar.Height = 60;

            btnProbeRun = RegisterButton(Theme.CreateButton("Проверить сейчас", primary: true));
            btnProbeRun.Location = new Point(12, 13);
            btnProbeRun.Size = new Size(178, 34);
            if (btnProbeRun is ModernButton mbPrRun) mbPrRun.LeadingGlyph = GlyphKind.Pulse;
            btnProbeRun.Click += delegate { StartProbe(); };

            btnProbeCancel = RegisterButton(Theme.CreateButton("Отмена"));
            btnProbeCancel.Location = new Point(198, 13);
            btnProbeCancel.Size = new Size(108, 34);
            if (btnProbeCancel is ModernButton mbPrCan) mbPrCan.LeadingGlyph = GlyphKind.Stop;
            btnProbeCancel.Enabled = false;
            btnProbeCancel.Click += delegate { StopProbe(); };

            lblProbeSummary = RegisterPrimary(new Label
            {
                Text = "Готово к проверке",
                Font = new Font("Segoe UI Semibold", 9.5f),
                Location = new Point(318, 20),
                AutoSize = true
            });

            topBar.Controls.Add(btnProbeRun);
            topBar.Controls.Add(btnProbeCancel);
            topBar.Controls.Add(lblProbeSummary);

            Panel compareCard = RegisterCard(Theme.CreateCard(12));
            compareCard.Dock = DockStyle.Fill;

            btnCompareRun = RegisterButton(Theme.CreateButton("Протестировать стратегии", primary: true));
            btnCompareRun.Location = new Point(12, 10);
            btnCompareRun.Size = new Size(214, 32);
            if (btnCompareRun is ModernButton mbCmpRun) mbCmpRun.LeadingGlyph = GlyphKind.Sparkles;
            btnCompareRun.Click += delegate { StartSmartAutoSelect(fromWizard: false); };

            btnCompareCancel = RegisterButton(Theme.CreateButton("Остановить"));
            btnCompareCancel.Location = new Point(232, 10);
            btnCompareCancel.Size = new Size(118, 32);
            if (btnCompareCancel is ModernButton mbCmpCan) mbCmpCan.LeadingGlyph = GlyphKind.Stop;
            btnCompareCancel.Enabled = false;
            btnCompareCancel.Click += delegate { if (compareCts != null) compareCts.Cancel(); };

            btnCompareApply = RegisterButton(Theme.CreateButton("Применить выбранную", primary: true));
            btnCompareApply.Location = new Point(356, 10);
            btnCompareApply.Size = new Size(194, 32);
            if (btnCompareApply is ModernButton mbCmpApp) mbCmpApp.LeadingGlyph = GlyphKind.Check;
            btnCompareApply.Enabled = false;
            btnCompareApply.Click += delegate { ApplySelectedBenchmarkedStrategy(); };

            btnCompareStability = RegisterButton(Theme.CreateButton("Стабильность"));
            btnCompareStability.Location = new Point(556, 10);
            btnCompareStability.Size = new Size(138, 32);
            if (btnCompareStability is ModernButton mbCmpStab) mbCmpStab.LeadingGlyph = GlyphKind.ShieldCheck;
            btnCompareStability.Enabled = false;
            btnCompareStability.Click += delegate { StartSelectedStabilityTest(); };
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnCompareStability, "Проверить стабильность выбранной стратегии (6 HTTP-раундов + WebSocket + 4 UDP-пакета голоса Discord)");

            cmbCompareVersion = new ThemedComboBox
            {
                Size = new Size(236, 26),
                Font = new Font("Segoe UI", 9.2f)
            };
            cmbCompareVersion.SelectedIndexChanged += OnCompareVersionChanged;
            inputControls.Add(cmbCompareVersion);

            lvStrategies = new SmoothTableCanvas
            {
                Location = new Point(12, 52),
                Size = new Size(760, 158)
            };
            lvStrategies.AddColumn("#", 44);
            lvStrategies.AddColumn("Стратегия", 178);
            lvStrategies.AddColumn("DS", 46, isStatusDot: true);
            lvStrategies.AddColumn("Голос", 68);
            lvStrategies.AddColumn("YT", 46, isStatusDot: true);
            lvStrategies.AddColumn("Задержка", 76);
            lvStrategies.AddColumn("Стабильность", 118);
            lvStrategies.AddColumn("Состояние", 132);
            lvStrategies.SelectedIndexChanged += delegate
            {
                bool hasSel = lvStrategies.SelectedRow != null && !busy;
                btnCompareApply.Enabled = hasSel;
                if (btnCompareStability != null) btnCompareStability.Enabled = hasSel;
            };
            lvStrategies.DoubleClick += delegate { ApplySelectedBenchmarkedStrategy(); };
            lvStrategies.MouseMove += OnCompareListMouseMove;
            lvStrategies.MouseLeave += delegate { CloseCompareDetailPopup(); };
            inputControls.Add(lvStrategies);

            compareCard.Resize += delegate
            {
                int pad = S(12);
                int minX = btnCompareStability.Right + S(8);
                int topLv = btnCompareRun.Bottom + S(10);
                int cbAvail = Math.Max(S(130), Math.Min(S(236), compareCard.ClientSize.Width - minX - pad));
                cmbCompareVersion.Width = cbAvail;
                int cbY = btnCompareRun.Top + Math.Max(0, (btnCompareRun.Height - cmbCompareVersion.Height) / 2);
                cmbCompareVersion.Location = new Point(Math.Max(minX, compareCard.ClientSize.Width - cmbCompareVersion.Width - pad), cbY);
                int stratW = Math.Max(S(200), compareCard.ClientSize.Width - pad * 2);
                int stratH = Math.Max(S(80), compareCard.ClientSize.Height - topLv - pad);
                lvStrategies.Bounds = new Rectangle(pad, topLv, stratW, stratH);
            };

            compareCard.Controls.Add(btnCompareRun);
            compareCard.Controls.Add(btnCompareCancel);
            compareCard.Controls.Add(btnCompareApply);
            compareCard.Controls.Add(btnCompareStability);
            compareCard.Controls.Add(cmbCompareVersion);
            compareCard.Controls.Add(lvStrategies);

            probeArea = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            lvProbeDiscord = new SmoothTableCanvas();
            lvProbeDiscord.AddColumn("Discord", 140);
            lvProbeDiscord.AddColumn("Ping", 88);
            lvProbeDiscord.AddColumn("Статус", 190);
            lvProbeDiscord.MouseMove += OnProbeListMouseMove;
            lvProbeDiscord.MouseLeave += delegate { CloseProbeDetailPopup(); };
            inputControls.Add(lvProbeDiscord);

            lvProbeYouTube = new SmoothTableCanvas();
            lvProbeYouTube.AddColumn("YouTube", 140);
            lvProbeYouTube.AddColumn("Ping", 88);
            lvProbeYouTube.AddColumn("Статус", 190);
            lvProbeYouTube.MouseMove += OnProbeListMouseMove;
            lvProbeYouTube.MouseLeave += delegate { CloseProbeDetailPopup(); };
            inputControls.Add(lvProbeYouTube);

            pnlBaseNetBar = new BaseNetHeaderPanel { Cursor = Cursors.Hand };
            pnlBaseNetBar.Paint += PaintBaseNetBar;
            pnlBaseNetBar.MouseEnter += delegate { baseNetHovered = true; pnlBaseNetBar.Invalidate(); };
            pnlBaseNetBar.MouseLeave += delegate { baseNetHovered = false; pnlBaseNetBar.Invalidate(); };
            pnlBaseNetBar.Click += delegate
            {
                baseNetExpanded = !baseNetExpanded;
                UpdateProbeAreaLayout();
                pnlBaseNetBar.Invalidate();
            };

            lvProbeBase = new SmoothTableCanvas { Visible = false };
            lvProbeBase.AddColumn("Сервис", 165);
            lvProbeBase.AddColumn("Группа", 145);
            lvProbeBase.AddColumn("Ping", 110);
            lvProbeBase.AddColumn("Статус", 200);
            lvProbeBase.MouseMove += OnProbeListMouseMove;
            lvProbeBase.MouseLeave += delegate { CloseProbeDetailPopup(); };
            inputControls.Add(lvProbeBase);

            probeArea.Controls.Add(lvProbeDiscord);
            probeArea.Controls.Add(lvProbeYouTube);
            probeArea.Controls.Add(pnlBaseNetBar);
            probeArea.Controls.Add(lvProbeBase);
            probeArea.Resize += delegate { UpdateProbeAreaLayout(); };
            UpdateProbeAreaLayout();

            Panel sparkWrap = new Panel { Dock = DockStyle.Top, Height = 132, Padding = new Padding(0, 6, 0, 0), BackColor = Color.Transparent };
            Panel livePingBar = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Color.Transparent };
            chkLivePing = RegisterToggle(new ToggleSwitch
            {
                Text = "Проверка пинга каждые 5 секунд",
                OnMainSurface = true,
                Location = new Point(0, 1),
                Size = new Size(340, 26)
            });
            chkLivePing.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                Settings.SetBool("LivePingEnabled", chkLivePing.Checked);
                UpdateLivePingSchedule();
            };
            livePingBar.Controls.Add(chkLivePing);
            sparkline = new PingSparklineControl { Dock = DockStyle.Fill };
            sparkWrap.Controls.Add(sparkline);
            sparkWrap.Controls.Add(livePingBar);

            page.Controls.Add(compareCard);
            page.Controls.Add(probeArea);
            page.Controls.Add(sparkWrap);
            page.Controls.Add(topBar);
            return page;
        }

        void BuildProbeList(IList<ProbeTarget> targets = null, DiscordVoiceEndpointInfo preloadedVoice = null)
        {
            if (targets == null)
            {
                ProbeTarget dummyMedia, dummyVoice;
                targets = BuildDisplayProbeTargets(NetworkProbe.AllTargets(), out dummyMedia, out dummyVoice, preloadedVoice);
            }

            lvProbeDiscord.BeginUpdate();
            lvProbeYouTube.BeginUpdate();
            lvProbeBase.BeginUpdate();
            try
            {
                lvProbeDiscord.ClearItems();
                lvProbeYouTube.ClearItems();
                lvProbeBase.ClearItems();
                probeRowResults.Clear();
                probeRowPingChannels.Clear();

                foreach (ProbeTarget t in targets)
                {
                    SmoothTableCanvas dst = TargetListViewFor(t);
                    SmoothTableRow it = dst == lvProbeBase
                        ? new SmoothTableRow(FriendlyProbeName(t), t.Group ?? "", "…", "")
                        : new SmoothTableRow(FriendlyProbeName(t), "…", "");
                    it.Tag = t;
                    dst.AddRow(it);
                }
            }
            finally
            {
                lvProbeDiscord.EndUpdate();
                lvProbeYouTube.EndUpdate();
                lvProbeBase.EndUpdate();
            }

            baseNetTotal = lvProbeBase.Items.Count;
            baseNetOk = 0;
            baseNetDone = 0;
            baseNetTested = false;
            if (pnlBaseNetBar != null) pnlBaseNetBar.Invalidate();
        }

        void StartProbe()
        {
            if (probeCts != null) return;
            List<ProbeTarget> httpTargets = NetworkProbe.AllTargets();
            if (httpTargets.Count == 0) return;

            DiscordVoiceEndpointInfo voiceEp = SmartWatchdog.FindRecentDiscordVoiceEndpoint();
            ProbeTarget mediaWsTarget, voiceUdpTarget;
            List<ProbeTarget> displayTargets = BuildDisplayProbeTargets(httpTargets, out mediaWsTarget, out voiceUdpTarget, voiceEp);

            BuildProbeList(displayTargets);
            probeCts = new CancellationTokenSource();
            CancellationToken token = probeCts.Token;
            if (btnHappPing != null && !btnHappPing.IsDisposed) btnHappPing.IsSpinning = true;

            double probeStartNow = NowAnimMs;
            discordHeaderPingChannel.BeginProbe(probeStartNow);
            youtubeHeaderPingChannel.BeginProbe(probeStartNow);
            foreach (SmoothTableCanvas lv in new[] { lvProbeDiscord, lvProbeYouTube, lvProbeBase })
            {
                if (lv == null || lv.IsDisposed) continue;
                int pingIdx = lv == lvProbeBase ? 2 : 1;
                lv.BeginUpdate();
                try
                {
                    foreach (SmoothTableRow li in lv.Items)
                    {
                        PingRollChannel ch = new PingRollChannel();
                        probeRowPingChannels[li] = ch;
                        if (li.SubItems.Count > pingIdx)
                            li.SetSubItem(pingIdx, "__probing__");
                    }
                }
                finally
                {
                    lv.EndUpdate();
                }
            }
            UpdatePingPills();
            SyncSparklineAnimatedText();
            EnsurePingAnimRunning();

            btnProbeRun.Enabled = false;
            btnProbeCancel.Enabled = true;
            lblProbeSummary.Text = "Проверка… 0 / " + displayTargets.Count;
            lblProbeSummary.ForeColor = Theme.Current.TextPrimary;
            if (pnlBaseNetBar != null) pnlBaseNetBar.Invalidate();
            RefreshOutageStatusAsync(TimeSpan.FromMinutes(3));

            int total = displayTargets.Count;
            int ok = 0, done = 0;

            Action<ProbeResult> report = delegate(ProbeResult r)
            {
                if (IsDisposed) return;
                BeginUi(delegate
                {
                    if (token.IsCancellationRequested) return;
                    ApplyProbeResult(r);
                    done++;
                    if (ProbeReachable(r)) ok++;
                    lblProbeSummary.Text = "Проверка… " + done + " / " + total + "  (доступно: " + ok + ")";
                });
            };

            Task.Run(async delegate
            {
                List<ProbeResult> all = null;
                (int Replies, int Sent, long AvgMs, bool UsedFallback, bool MediaWsTested, bool MediaWsOk)? voiceSnap = null;
                try
                {
                    Task<List<ProbeResult>> httpTask = NetworkProbe.RunAsync(httpTargets, report, token);
                    Task<ProbeResult> mediaTask = Task.Run(async delegate
                    {
                        var ws = await NetworkProbe.ProbeDiscordMediaWssDirectAsync(mediaWsTarget.Address, 900, token).ConfigureAwait(false);
                        string hostIp = "";
                        try { hostIp = new Uri(mediaWsTarget.Address).Host; } catch { }
                        ProbeResult pr = new ProbeResult
                        {
                            Target = mediaWsTarget,
                            Ip = hostIp,
                            HttpOk = ws.Ok,
                            HttpMs = ws.LatencyMs,
                            Detail = ws.Ok
                                ? (!string.IsNullOrEmpty(ws.Detail) && ws.Detail.StartsWith("Голосовой TLS", StringComparison.OrdinalIgnoreCase)
                                    ? ws.Detail
                                    : (voiceEp.HasMediaWss ? "Голосовой WS OK" : "Gateway WS OK (нет лога)"))
                                : ws.Detail
                        };
                        report(pr);
                        return pr;
                    }, token);
                    Task<(ProbeResult Result, int Replies, int Sent, long AvgMs, bool UsedFallback)> voiceTask = Task.Run(async delegate
                    {
                        var udp = await NetworkProbe.ProbeDiscordVoiceUdpDirectAsync(
                            voiceEp.HasVoiceUdp ? voiceEp.VoiceIp : null,
                            voiceEp.HasVoiceUdp ? voiceEp.VoicePort : 0,
                            packets: 3,
                            delayMs: 300,
                            token: token).ConfigureAwait(false);
                        ProbeResult pr = new ProbeResult
                        {
                            Target = voiceUdpTarget,
                            Ip = voiceEp.HasVoiceUdp ? voiceEp.VoiceIp : "",
                            HttpOk = udp.Ok,
                            HttpMs = udp.AvgMs,
                            Detail = udp.UsedFallbackStun
                                ? udp.Detail
                                : string.Format("Голос UDP ({0}/{1})", udp.Replies, udp.Sent)
                        };
                        report(pr);
                        return (pr, udp.Replies, udp.Sent, udp.AvgMs, udp.UsedFallbackStun);
                    }, token);

                    await Task.WhenAll(httpTask, mediaTask, voiceTask).ConfigureAwait(false);
                    all = new List<ProbeResult>(httpTask.Result);
                    int insertAt = all.FindLastIndex(delegate(ProbeResult x)
                    {
                        return x.Target != null && x.Target.Group != null && x.Target.Group.StartsWith("Discord", StringComparison.OrdinalIgnoreCase);
                    });
                    ProbeResult mRes = mediaTask.Result;
                    var vRes = voiceTask.Result;
                    if (insertAt >= 0)
                    {
                        all.Insert(insertAt + 1, vRes.Result);
                        all.Insert(insertAt + 1, mRes);
                    }
                    else
                    {
                        all.Add(mRes);
                        all.Add(vRes.Result);
                    }
                    voiceSnap = (vRes.Replies, vRes.Sent, vRes.AvgMs, vRes.UsedFallback, voiceEp.HasMediaWss, mRes.HttpOk);
                }
                catch { all = null; }
                BeginUi(delegate { EndProbe(all, total, voiceSnap); });
            });
        }

        static long EffectivePingMs(ProbeResult r)
        {
            if (r == null) return -1;
            if (r.HttpOk && r.HttpMs > 0 && (!r.PingOk || r.PingMs <= 2))
                return r.HttpMs;
            if (r.PingOk && r.PingMs > 0)
                return r.PingMs;
            if (r.HttpOk && r.HttpMs >= 0)
                return r.HttpMs;
            return r.PingOk ? r.PingMs : -1;
        }

        void CloseProbeDetailPopup()
        {
            probeDetailLastKey = null;
            if (probeDetailPopup != null)
            {
                try { probeDetailPopup.Close(); probeDetailPopup.Dispose(); } catch { }
                probeDetailPopup = null;
            }
        }

        static void ExplainProbeDetail(string detail, out string title, out string body)
        {
            string d = (detail ?? "").Trim();
            string low = d.ToLowerInvariant();
            title = d;

            if (low.Contains("видео ok"))
                body = "Потоковый узел googlevideo.com успешно отдал тестовый фрагмент (64 КБ) — воспроизведение видео работает.";
            else if (low.Contains("видео оборв") || low.Contains("видео завис"))
                body = "Загрузка видеопотока с googlevideo.com оборвалась или зависла — возможна DPI-блокировка по размеру потока. Попробуйте другую стратегию или параметр YouTube WS.";
            else if (low.Contains("голосовой tls"))
                body = "Временный адрес голосового сервера Discord ответил по TLS (сессия из лога устарела), после чего контрольный WebSocket к Gateway успешно подключился — блокировки DPI нет.";
            else if (low.Contains("голосовой ws") || low.Contains("media ws"))
                body = "Сигнальный голосовой WebSocket Discord успешно открыт и получил Hello — текстовые и голосовые каналы подключаются.";
            else if (low.Contains("status code '404'"))
                body = "Временный голосовой маршрут *.discord.media ответил HTTP 404 (TLS прошёл чисто, сессия из лога истекла или требуется путь активного звонка). Это не обязательно блокировка DPI — проверьте основной Gateway WS.";
            else if (low.Contains("gateway ws"))
                body = "Основной шлюз Discord (wss://gateway.discord.gg) ответил корректно.";
            else if (low.Contains("голос udp"))
                body = "Реальная проверка голосового сервера Discord 74-байтным UDP-пакетом IP Discovery. 3/3 — пакеты доходят без потерь; 0/3 или частичная потеря — причина высокого пинга (5000 мс) в голосовом канале.";
            else if (low.Contains("stun"))
                body = "Запасная проверка UDP через Google STUN (используется только если локальный лог Discord ещё не содержит адресов голосового сервера).";
            else if (low.Contains("200"))
                body = "Сервер ответил успешно (200 OK). Соединение проходит свободно, блокировок нет.";
            else if (low.Contains("204"))
                body = "Сервер ответил успешно (204 No Content). Для служебных адресов проверки подключения это нормальный рабочий ответ.";
            else if (low.Contains("301") || low.Contains("302") || low.Contains("307") || low.Contains("308"))
                body = "Сервер перенаправил запрос (HTTP-редирект). Это значит, что соединение успешно дошло до сервера и обход работает.";
            else if (low.Contains("доступен (api") || low.Contains("доступен (cdn"))
                body = "Технический сервер (API/CDN/Gateway) успешно ответил после TLS-рукопожатия. На корневом адресе «/» у него нет веб-страницы, поэтому коды 403/404 для него нормальны и подтверждают, что обход работает.";
            else if (low.Contains("403"))
                body = "Сервер вернул 403 Forbidden (отказ в доступе или блокировка). Для обычной веб-страницы это считается ошибкой — попробуйте другую стратегию или проверьте настройки DNS / IPSet.";
            else if (low.Contains("404"))
                body = "Сервер вернул 404 Not Found. Для обычного сайта это означает некорректный ответ или подмену страницы — попробуйте другую стратегию.";
            else if (low.Contains("400") || low.Contains("405"))
                body = "Сервер доступен и ответил на HTTPS-запрос (400/405). Соединение установлено, обход работает.";
            else if (low.Contains("429"))
                body = "Сервер доступен, но временно ограничил частоту проверок (429 Too Many Requests). Блокировки нет.";
            else if (low.Contains("500") || low.Contains("502") || low.Contains("503") || low.Contains("504"))
                body = "Соединение дошло до сервера, но на стороне самого сервиса временная ошибка (5xx).";
            else if (low.Contains("таймаут") || low.Contains("timeout") || low.Contains("timed out"))
                body = "Сервер не ответил за отведённое время. Вероятна блокировка DPI или провайдера — попробуйте другую стратегию на вкладке «Обход».";
            else if (low.Contains("tls") || low.Contains("ssl") || low.Contains("reset") || low.Contains("сброш") || low.Contains("eof") || low.Contains("closed"))
                body = "Соединение разорвано на этапе HTTPS/TLS-рукопожатия — типичный признак DPI-блокировки.\n\nЗапустите «Протестировать стратегии» или выберите другой конфиг.";
            else if (low.Contains("dns") || low.Contains("host") || low.Contains("неизвест"))
            {
                title = "Ошибка DNS — сайт не найден";
                body = "Провайдер не выдал IP-адрес для этого сайта (или мешает старая запись в файле hosts).\n\nВыберите Cloudflare (1.1.1.1) или Google (8.8.8.8) в блоке «DNS-сервер» на вкладке «Обход», либо включите «Безопасный DNS» в настройках браузера.";
            }
            else if (low.Contains("ping") || low.Contains("пинг"))
                body = "Проверка доступности узла по протоколу ICMP (Ping).";
            else
                body = "Результат проверки подключения к узлу: " + d + ". Если строка подсвечена красным — узел недоступен, попробуйте другую стратегию.";
        }

        static bool TryGetCombinedPingMs(ProbeResult r, out long ms)
        {
            ms = -1;
            if (r == null || r.Target == null) return false;
            if (r.Target.Name == "DiscordVoiceUDP" || r.Target.Name == "DiscordMediaWS")
            {
                ms = r.HttpMs;
                return r.HttpMs >= 0;
            }
            if (r.Target.PingOnly)
            {
                ms = r.PingOk ? r.PingMs : -1;
                return r.PingOk && r.PingMs >= 0;
            }
            ms = r.HttpOk ? r.HttpMs : -1;
            return r.HttpOk && r.HttpMs >= 0;
        }

        void EnsurePingAnimRunning()
        {
            if (!IsDisposed && pingAnimTimer != null && !pingAnimTimer.Enabled)
                pingAnimTimer.Start();
        }

        void SyncSparklineAnimatedText()
        {
            if (sparkline == null || sparkline.IsDisposed) return;

            string dcText = null;
            if (discordHeaderPingChannel.IsProbing || discordHeaderPingChannel.IsRolling)
                dcText = discordHeaderPingChannel.FormatCellPing("—", "нет");
            else if (hasPingSnapshot)
            {
                if (!lastDiscordOk || lastDiscordMs < 0)
                    dcText = "нет";
                else if (discordHeaderPingChannel.State == PingChannelState.SettledOk)
                    dcText = discordHeaderPingChannel.FormatCellPing("—", "нет");
                else
                    dcText = lastDiscordMs + " мс";
            }
            bool dcLoss = hasPingSnapshot && (!lastDiscordOk || lastDiscordMs < 0) && !discordHeaderPingChannel.IsProbing;

            string ytText = null;
            if (youtubeHeaderPingChannel.IsProbing || youtubeHeaderPingChannel.IsRolling)
                ytText = youtubeHeaderPingChannel.FormatCellPing("—", "нет");
            else if (hasPingSnapshot)
            {
                if (!lastYouTubeOk || lastYouTubeMs < 0)
                    ytText = "нет";
                else if (youtubeHeaderPingChannel.State == PingChannelState.SettledOk)
                    ytText = youtubeHeaderPingChannel.FormatCellPing("—", "нет");
                else
                    ytText = lastYouTubeMs + " мс";
            }
            bool ytLoss = hasPingSnapshot && (!lastYouTubeOk || lastYouTubeMs < 0) && !youtubeHeaderPingChannel.IsProbing;

            sparkline.SetAnimatedHeaderText(dcText, dcLoss, ytText, ytLoss);
        }

        void StepPingAnimations()
        {
            if (IsDisposed)
            {
                if (pingAnimTimer != null) pingAnimTimer.Stop();
                return;
            }
            if (IsWindowDragActive) return;

            double now = NowAnimMs;
            bool anyActive = probeCts != null;

            if (discordHeaderPingChannel.IsAnimating && discordHeaderPingChannel.Step(now))
                anyActive = true;
            if (youtubeHeaderPingChannel.IsAnimating && youtubeHeaderPingChannel.Step(now))
                anyActive = true;
            if (lblPillDiscord != null && lblPillDiscord.IconAnim.NeedsAnimation(now))
            {
                lblPillDiscord.AnimNowMs = now;
                lblPillDiscord.Invalidate();
                anyActive = true;
            }
            if (lblPillYouTube != null && lblPillYouTube.IconAnim.NeedsAnimation(now))
            {
                lblPillYouTube.AnimNowMs = now;
                lblPillYouTube.Invalidate();
                anyActive = true;
            }

            foreach (KeyValuePair<SmoothTableRow, PingRollChannel> kv in probeRowPingChannels)
            {
                SmoothTableRow it = kv.Key;
                PingRollChannel ch = kv.Value;
                if (!ch.IsAnimating) continue;
                if (ch.Step(now)) anyActive = true;
                int pingIdx = (it.Owner == lvProbeBase) ? 2 : 1;
                if (it.Owner != null && !it.Owner.IsDisposed && it.SubItems.Count > pingIdx)
                {
                    string nextTxt = ch.FormatCellPing("…", "__fail__");
                    if (it.SubItems[pingIdx] != nextTxt)
                        it.SetSubItem(pingIdx, nextTxt);
                }
            }

            if (probeCts != null && pageProbe != null && pageProbe.Visible)
            {
                if (lvProbeDiscord != null && !lvProbeDiscord.IsDisposed) lvProbeDiscord.Invalidate();
                if (lvProbeYouTube != null && !lvProbeYouTube.IsDisposed) lvProbeYouTube.Invalidate();
                if (lvProbeBase != null && !lvProbeBase.IsDisposed && baseNetExpanded) lvProbeBase.Invalidate();
            }

            UpdatePingPills();
            SyncSparklineAnimatedText();

            if (!anyActive && pingAnimTimer != null)
                pingAnimTimer.Stop();
        }

        void OnProbeListMouseMove(object sender, MouseEventArgs e)
        {
            SmoothTableCanvas lv = sender as SmoothTableCanvas;
            if (lv == null || lv.IsDisposed) return;
            SmoothTableHit hit = lv.HitTest(e.Location);
            if (hit == null || hit.Row == null)
            {
                CloseProbeDetailPopup();
                CloseCompareDetailPopup();
                return;
            }

            ProbeTarget target = hit.Row.Tag as ProbeTarget;
            if (target == null)
            {
                CloseProbeDetailPopup();
                CloseCompareDetailPopup();
                return;
            }

            ProbeResult pr;
            probeRowResults.TryGetValue(hit.Row, out pr);
            string key = lv.GetHashCode() + "|" + target.Name + "|" + (pr != null ? (pr.Detail + "|" + pr.Ip + "|" + pr.HttpMs + "|" + pr.PingMs) : "pending");
            if (probeDetailLastKey == key && probeDetailPopup != null && !probeDetailPopup.IsDisposed)
                return;

            CloseProbeDetailPopup();
            CloseCompareDetailPopup();
            probeDetailLastKey = key;

            string friendly = FriendlyProbeName(target);
            string title = string.Equals(friendly, target.Name, StringComparison.OrdinalIgnoreCase)
                ? target.Name
                : (friendly + " (" + target.Name + ")");

            StringBuilder sb = new StringBuilder();
            sb.Append("• Адрес: ").Append(target.Address).Append('\n');
            sb.Append("• IP: ").Append(pr != null && !string.IsNullOrEmpty(pr.Ip) ? pr.Ip : "не определён").Append('\n');

            if (pr == null)
            {
                sb.Append("• Статус: ещё не проверялся");
            }
            else
            {
                if (target.Name == "DiscordVoiceUDP" || target.Name == "DiscordMediaWS")
                {
                    sb.Append("• Задержка: ").Append(pr.HttpMs >= 0 ? (pr.HttpMs + " мс") : "нет ответа");
                }
                else if (target.PingOnly)
                {
                    sb.Append("• ICMP Ping: ").Append(pr.PingOk ? (pr.PingMs + " мс") : "нет ответа");
                }
                else
                {
                    sb.Append("• HTTPS: ").Append(pr.HttpOk ? (pr.HttpMs + " мс") : "нет ответа");
                }

                if (!string.IsNullOrEmpty(pr.Detail))
                {
                    string detTitle, detBody;
                    ExplainProbeDetail(pr.Detail, out detTitle, out detBody);
                    sb.Append("\n• Статус: ").Append(pr.Detail).Append("\n\n").Append(detBody);
                }
            }

            probeDetailPopup = new HelpTooltipPopup(title, sb.ToString());

            Rectangle rowRect = hit.RowBounds;
            Point pt = lv.PointToScreen(new Point(Math.Max(0, rowRect.Left + 8), rowRect.Bottom + 4));
            Rectangle wa = Screen.FromControl(lv).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(pt.X, wa.Right - probeDetailPopup.Width - 8));
            int y = pt.Y;
            if (y + probeDetailPopup.Height > wa.Bottom - 8)
                y = lv.PointToScreen(new Point(rowRect.Left, rowRect.Top)).Y - probeDetailPopup.Height - 4;
            if (y < wa.Top + 8) y = wa.Top + 8;

            probeDetailPopup.ShowNoActivateAt(new Point(x, y));
        }

        void TickLivePing()
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return;
            if (!Settings.GetBool("LivePingEnabled", true)) return;
            if (livePingBusy || probeCts != null || compareCts != null || busy) return;

            List<ProbeTarget> all = NetworkProbe.AllTargets();
            List<ProbeTarget> pair = new List<ProbeTarget>(2);
            foreach (ProbeTarget t in all)
            {
                if (t.Name == "DiscordMain" || t.Name == "YouTubeWeb")
                    pair.Add(t);
            }
            if (pair.Count == 0) return;

            livePingBusy = true;
            Task.Run(async delegate
            {
                try
                {
                    List<ProbeResult> res = await NetworkProbe.QuickLivePingAsync(pair, CancellationToken.None).ConfigureAwait(false);
                    long dcMs = -1, ytMs = -1;
                    bool dcOk = false, ytOk = false;
                    foreach (ProbeResult r in res)
                    {
                        bool good = ProbeReachable(r);
                        long ms = EffectivePingMs(r);
                        if (r.Target.Name == "DiscordMain") { dcOk = good; dcMs = ms; }
                        else if (r.Target.Name == "YouTubeWeb") { ytOk = good; ytMs = ms; }
                    }
                    BeginUi(delegate
                    {
                        double nowLive = NowAnimMs;
                        hasPingSnapshot = true;
                        lastDiscordOk = dcOk;
                        lastDiscordMs = dcMs;
                        lastYouTubeOk = ytOk;
                        lastYouTubeMs = ytMs;
                        discordHeaderPingChannel.SetLiveValue(dcOk && dcMs >= 0, dcMs, nowLive);
                        youtubeHeaderPingChannel.SetLiveValue(ytOk && ytMs >= 0, ytMs, nowLive);
                        if (probeCts == null && res != null)
                        {
                            foreach (ProbeResult lr in res)
                            {
                                if (lr == null || lr.Target == null) continue;
                                SmoothTableCanvas rowLv = TargetListViewFor(lr.Target);
                                if (rowLv == null || rowLv.IsDisposed) continue;
                                SmoothTableRow matched = null;
                                foreach (SmoothTableRow li in rowLv.Items)
                                {
                                    ProbeTarget pt = li.Tag as ProbeTarget;
                                    if (pt != null && string.Equals(pt.Name, lr.Target.Name, StringComparison.OrdinalIgnoreCase))
                                    {
                                        matched = li;
                                        break;
                                    }
                                }
                                if (matched == null) continue;
                                probeRowResults[matched] = lr;
                                bool lGood = ProbeReachable(lr);
                                matched.ForeColor = lGood ? Theme.Current.Success : Theme.Current.Danger;
                                int pIdx = rowLv == lvProbeBase ? 2 : 1;
                                if (matched.SubItems.Count > pIdx + 1)
                                    matched.SetSubItem(pIdx + 1, lr.Detail ?? "");
                                long rowMs;
                                bool hasRowMs = TryGetCombinedPingMs(lr, out rowMs);
                                PingRollChannel rowCh;
                                if (!probeRowPingChannels.TryGetValue(matched, out rowCh))
                                {
                                    rowCh = new PingRollChannel();
                                    probeRowPingChannels[matched] = rowCh;
                                }
                                rowCh.SetLiveValue(hasRowMs, rowMs, nowLive);
                                if (matched.SubItems.Count > pIdx)
                                {
                                    string rowTxt = rowCh.FormatCellPing("—", "__fail__");
                                    if (matched.SubItems[pIdx] != rowTxt)
                                        matched.SetSubItem(pIdx, rowTxt);
                                }
                            }
                        }
                        UpdatePingPills();
                        if (sparkline != null) sparkline.AddSample(dcMs, dcOk, ytMs, ytOk);
                        SyncSparklineAnimatedText();
                        EnsurePingAnimRunning();
                    });
                }
                catch { }
                finally { livePingBusy = false; }
            });
        }

        void StopProbe()
        {
            if (probeCts != null) probeCts.Cancel();
        }

        static bool ProbeReachable(ProbeResult r)
        {
            return r.Target != null && (r.Target.PingOnly ? r.PingOk : r.HttpOk);
        }

        void UpdateBaseNetStats()
        {
            if (lvProbeBase == null || lvProbeBase.IsDisposed) return;
            int tot = lvProbeBase.Items.Count;
            int done = 0;
            int ok = 0;
            foreach (SmoothTableRow it in lvProbeBase.Items)
            {
                ProbeResult pr;
                if (probeRowResults.TryGetValue(it, out pr) && pr != null)
                {
                    done++;
                    if (ProbeReachable(pr)) ok++;
                }
            }
            baseNetTotal = tot;
            baseNetDone = done;
            baseNetOk = ok;
            if (done > 0) baseNetTested = true;
            if (pnlBaseNetBar != null && !pnlBaseNetBar.IsDisposed) pnlBaseNetBar.Invalidate();
        }

        void ApplyProbeResult(ProbeResult r)
        {
            if (r == null || r.Target == null) return;
            SmoothTableCanvas targetLv = TargetListViewFor(r.Target);
            if (targetLv == null || targetLv.IsDisposed) return;

            SmoothTableRow it = null;
            foreach (SmoothTableRow i in targetLv.Items)
            {
                if (ReferenceEquals(i.Tag, r.Target)) { it = i; break; }
                ProbeTarget t = i.Tag as ProbeTarget;
                if (t != null && string.Equals(t.Name, r.Target.Name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t.Address, r.Target.Address, StringComparison.OrdinalIgnoreCase))
                {
                    it = i;
                    break;
                }
            }
            if (it == null) return;

            probeRowResults[it] = r;
            double now = NowAnimMs;
            long measuredMs;
            bool hasMs = TryGetCombinedPingMs(r, out measuredMs);
            PingRollChannel ch;
            if (!probeRowPingChannels.TryGetValue(it, out ch))
            {
                ch = new PingRollChannel();
                probeRowPingChannels[it] = ch;
            }
            ch.SetRowResultFromSpinner(hasMs, measuredMs, now);
            int pingIdx = (targetLv == lvProbeBase) ? 2 : 1;
            string cellTxt = ch.FormatCellPing("—", "__fail__");
            if (it.SubItems[pingIdx] != cellTxt)
                it.SetSubItem(pingIdx, cellTxt);
            it.SetSubItem(pingIdx + 1, r.Detail ?? "");

            bool good = ProbeReachable(r);
            bool partialVoice = !good
                && string.Equals(r.Target.Name, "DiscordVoiceUDP", StringComparison.OrdinalIgnoreCase)
                && r.HttpMs >= 0;
            it.ForeColor = good ? Theme.Current.Success : (partialVoice ? Theme.Current.Warning : Theme.Current.Danger);

            if (string.Equals(r.Target.Name, "DiscordMain", StringComparison.OrdinalIgnoreCase))
            {
                hasPingSnapshot = true;
                lastDiscordOk = good;
                lastDiscordMs = EffectivePingMs(r);
                discordHeaderPingChannel.SetProbeResult(lastDiscordOk && lastDiscordMs >= 0, lastDiscordMs, now);
                UpdatePingPills();
                SyncSparklineAnimatedText();
            }
            else if (string.Equals(r.Target.Name, "YouTubeWeb", StringComparison.OrdinalIgnoreCase))
            {
                hasPingSnapshot = true;
                lastYouTubeOk = good;
                lastYouTubeMs = EffectivePingMs(r);
                youtubeHeaderPingChannel.SetProbeResult(lastYouTubeOk && lastYouTubeMs >= 0, lastYouTubeMs, now);
                UpdatePingPills();
                SyncSparklineAnimatedText();
            }

            EnsurePingAnimRunning();
            if (targetLv == lvProbeBase)
                UpdateBaseNetStats();
        }

        void EndProbe(
            List<ProbeResult> all,
            int total,
            (int Replies, int Sent, long AvgMs, bool UsedFallback, bool MediaWsTested, bool MediaWsOk)? voiceSnap = null)
        {
            if (probeCts != null) { probeCts.Dispose(); probeCts = null; }
            if (btnHappPing != null && !btnHappPing.IsDisposed) btnHappPing.IsSpinning = false;
            btnProbeRun.Enabled = true;
            btnProbeCancel.Enabled = false;

            if (all == null)
            {
                discordHeaderPingChannel.CancelProbe(hasPingSnapshot, lastDiscordOk, lastDiscordMs);
                youtubeHeaderPingChannel.CancelProbe(hasPingSnapshot, lastYouTubeOk, lastYouTubeMs);
                foreach (KeyValuePair<SmoothTableRow, PingRollChannel> kv in probeRowPingChannels)
                {
                    int pIdx = (kv.Key.Owner == lvProbeBase) ? 2 : 1;
                    if (kv.Key.Owner != null && !kv.Key.Owner.IsDisposed && kv.Key.SubItems.Count > pIdx
                        && kv.Key.SubItems[pIdx] == "__probing__")
                    {
                        kv.Value.CancelProbe();
                        kv.Key.SetSubItem(pIdx, "—");
                    }
                }
                UpdatePingPills();
                SyncSparklineAnimatedText();
                StepPingAnimations();
                lblProbeSummary.Text = "Проверка прервана";
                UpdateBaseNetStats();
                return;
            }

            int ok = 0, okDiscord = 0, nDiscord = 0, okYouTube = 0, nYouTube = 0, okGoogle = 0, nGoogle = 0;
            bool discordBad = false, googleBad = false;
            bool ytVideoPresent = false, ytVideoOk = false;
            long dcMs = -1, ytMs = -1;
            long pingSum = 0; int pingCnt = 0;
            bool dcOk = false, ytOk = false;

            foreach (ProbeResult r in all)
            {
                ApplyProbeResult(r);
                bool good = ProbeReachable(r);
                if (good)
                {
                    ok++;
                    long m = EffectivePingMs(r);
                    if (m >= 0) { pingSum += m; pingCnt++; }
                }
                string g = r.Target.Group ?? "";
                if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                {
                    nDiscord++;
                    if (good) okDiscord++;
                    if (r.Target.Name == "DiscordMain")
                    {
                        dcOk = good;
                        dcMs = EffectivePingMs(r);
                    }
                    if (r.Target.Name == "DiscordMain" || r.Target.Name == "DiscordCDN" || r.Target.Name == "DiscordVoiceUDP" || r.Target.Name == "DiscordMediaWS")
                    {
                        if (!good) discordBad = true;
                    }
                }
                else if (g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                {
                    nYouTube++;
                    nGoogle++;
                    if (good) { okYouTube++; okGoogle++; }
                    if (r.Target.Name == "YouTubeWeb")
                    {
                        ytOk = good;
                        ytMs = EffectivePingMs(r);
                    }
                    if (r.Target.Name == "YouTubeVideoRedirect")
                    {
                        ytVideoPresent = true;
                        ytVideoOk = good;
                    }
                    if (r.Target.Name == "YouTubeWeb" || r.Target.Name == "YouTubeVideoRedirect") { if (!good) googleBad = true; }
                }
                else if (g.StartsWith("Google", StringComparison.OrdinalIgnoreCase))
                {
                    nGoogle++;
                    if (good) okGoogle++;
                    if (r.Target.Name == "GoogleMain") { if (!good) googleBad = true; }
                }
            }

            string activeStrat = Settings.Get("LastStrategy", "");
            if (!string.IsNullOrEmpty(activeStrat) && Zapret.IsWinwsRunning())
            {
                long avg = pingCnt > 0 ? pingSum / pingCnt : -1;
                StrategyStats.Record(activeStrat, okYouTube, nYouTube, okDiscord, nDiscord, avg, ytVideoPresent ? (bool?)ytVideoOk : null);
                if (voiceSnap.HasValue)
                {
                    var vs = voiceSnap.Value;
                    StrategyStats.RecordVoice(activeStrat, vs.Replies, vs.Sent, vs.AvgMs, vs.UsedFallback, vs.MediaWsTested, vs.MediaWsOk);
                }
                UpdateStrategyInfo();
            }

            hasPingSnapshot = true;
            lastDiscordOk = dcOk || okDiscord > 0;
            lastDiscordMs = dcMs;
            lastYouTubeOk = ytOk || okYouTube > 0;
            lastYouTubeMs = ytMs;
            double nowEnd = NowAnimMs;
            discordHeaderPingChannel.SetProbeResult(lastDiscordOk && lastDiscordMs >= 0, lastDiscordMs, nowEnd);
            youtubeHeaderPingChannel.SetProbeResult(lastYouTubeOk && lastYouTubeMs >= 0, lastYouTubeMs, nowEnd);
            foreach (KeyValuePair<SmoothTableRow, PingRollChannel> kv in probeRowPingChannels)
            {
                if (!kv.Value.IsProbing) continue;
                kv.Value.CancelProbe();
                int pIdx = (kv.Key.Owner == lvProbeBase) ? 2 : 1;
                if (kv.Key.Owner != null && !kv.Key.Owner.IsDisposed && kv.Key.SubItems.Count > pIdx)
                    kv.Key.SetSubItem(pIdx, "—");
            }
            UpdatePingPills();
            if (sparkline != null) sparkline.AddSample(lastDiscordMs, lastDiscordOk, lastYouTubeMs, lastYouTubeOk);
            SyncSparklineAnimatedText();
            EnsurePingAnimRunning();

            ThemePalette p = Theme.Current;
            lblProbeSummary.Text = string.Format("Доступно: {0}/{1}   •   Discord: {2}/{3}   •   YouTube: {4}/{5}",
                ok, all.Count, okDiscord, nDiscord, okYouTube, nYouTube);
            lblProbeSummary.ForeColor = ok == all.Count ? p.Success : (ok == 0 ? p.Danger : p.Warning);
            baseNetTested = true;
            UpdateBaseNetStats();
            if (lvProbeDiscord != null) lvProbeDiscord.Invalidate();
            if (lvProbeYouTube != null) lvProbeYouTube.Invalidate();
            if (lvProbeBase != null) lvProbeBase.Invalidate();
            if (pnlBaseNetBar != null) pnlBaseNetBar.Invalidate();

            DateTime now = DateTime.Now;
            if (chkProbeAuto.Checked && lastProbeTotal > 0)
            {
                if (lastProbeOk > 0) NotifyIfBecameUnavailable("Discord", discordBad, now);
                NotifyIfBecameUnavailable("YouTube/Google", googleBad, now);
            }
            lastProbeOk = ok;
            lastProbeTotal = all.Count;

            List<string> dnsFailed = new List<string>();
            foreach (ProbeResult r in all)
            {
                if (ProbeReachable(r)) continue;
                string det = (r.Detail ?? "").ToLowerInvariant();
                if (det.Contains("неизвест") || det.Contains("no such host") || det.Contains("name or service not known"))
                {
                    if (r.Target != null && !string.IsNullOrEmpty(r.Target.Name))
                        dnsFailed.Add(r.Target.Name);
                }
            }
            if (dnsFailed.Count > 0 && toasts != null)
            {
                string sample = dnsFailed.Count <= 2
                    ? string.Join(", ", dnsFailed)
                    : dnsFailed[0] + ", " + dnsFailed[1] + " и др.";
                toasts.Show(
                    "Проблема с DNS (" + sample + "): провайдер не отдал IP сайта. Переключите DNS на 1.1.1.1 или 8.8.8.8.",
                    ToastKind.Warning,
                    11000,
                    "Настроить DNS",
                    delegate { ShowDnsPickerDialog(); });
            }

            EvaluateWatchdog(all);
            RefreshStatus();
        }

        void EvaluateWatchdog(List<ProbeResult> all)
        {
            if (chkWatchdog == null || !chkWatchdog.Checked) return;
            if (!Zapret.HasActiveVersion || busy || watchdogRunning || watchdogEvaluating) return;

            List<ProbeResult> snapshot = all != null ? new List<ProbeResult>(all) : new List<ProbeResult>();
            watchdogEvaluating = true;

            Task.Run(delegate
            {
                StatusInfo curStatus = null;
                WatchdogReport rep = null;
                string runningStrat = "";
                try
                {
                    curStatus = Zapret.GetStatus();
                    if (curStatus != null && curStatus.WinwsRunning)
                    {
                        OutageSnapshot extSnap = OutageMonitor.Current;
                        rep = SmartWatchdog.Evaluate(snapshot, extSnap);
                        if (rep != null && (rep.Verdict == WatchdogVerdict.BypassFailureDiscord
                            || rep.Verdict == WatchdogVerdict.BypassFailureDiscordLogs
                            || rep.Verdict == WatchdogVerdict.BypassFailureYouTube))
                        {
                            try
                            {
                                OutageSnapshot freshSnap = OutageMonitor.RefreshIfStaleAsync(TimeSpan.FromMinutes(3), CancellationToken.None).GetAwaiter().GetResult();
                                rep = SmartWatchdog.Evaluate(snapshot, freshSnap);
                            }
                            catch { }
                        }
                        runningStrat = Zapret.CurrentStrategy(curStatus);
                    }
                }
                catch { }

                if (IsDisposed) return;
                BeginUi(delegate
                {
                    watchdogEvaluating = false;
                    UpdateOutageUi();
                    if (IsDisposed) return;
                    if (curStatus == null || !curStatus.WinwsRunning || rep == null)
                    {
                        watchdogFailStreak = 0;
                        return;
                    }
                    if (chkWatchdog == null || !chkWatchdog.Checked) return;
                    if (!Zapret.HasActiveVersion || busy || watchdogRunning) return;

                    if (rep.Verdict == WatchdogVerdict.ExternalServiceOutage)
                    {
                        watchdogFailStreak = 0;
                        if ((DateTime.Now - lastExternalOutageNotify).TotalMinutes >= 30)
                        {
                            lastExternalOutageNotify = DateTime.Now;
                            Log.Write("Детектор падений: " + rep.Reason + " — рабочая стратегия сохранена, смена не требуется.", LogKind.Warn);
                            Notify(rep.Reason + ". Проблема на стороне сервиса — менять стратегию обхода не нужно.", ToastKind.Warning, 9000);
                        }
                        return;
                    }
                    if (rep.Verdict == WatchdogVerdict.InternetDown)
                    {
                        watchdogFailStreak = 0;
                        Log.Write("Детектор падений: " + rep.Reason + " — смена стратегии не предлагается.", LogKind.Info);
                        return;
                    }
                    if (rep.Verdict == WatchdogVerdict.AllHealthy)
                    {
                        watchdogFailStreak = 0;
                        return;
                    }

                    watchdogFailStreak++;
                    bool confirmedByDiscordLogs = rep.Verdict == WatchdogVerdict.BypassFailureDiscordLogs;
                    if (!confirmedByDiscordLogs && watchdogFailStreak < 2) return;
                    if ((DateTime.Now - lastWatchdogNotify).TotalMinutes < 20) return;

                    string active = !string.IsNullOrEmpty(runningStrat) ? runningStrat : Settings.Get("LastStrategy", "");
                    RunWatchdogRecoveryAsync(rep, confirmedByDiscordLogs, active);
                });
            });
        }

        void RunWatchdogRecoveryAsync(WatchdogReport rep, bool confirmedByDiscordLogs, string active)
        {
            if (busy || compareCts != null || watchdogRunning) return;
            watchdogRunning = true;
            CancelWatchdogRecovery();
            CancellationTokenSource localCts = new CancellationTokenSource();
            watchdogCts = localCts;
            CancellationToken token = localCts.Token;
            lastWatchdogNotify = DateTime.Now;
            OutageSnapshot snap = OutageMonitor.Current;
            bool spikeContext = false;
            if (snap != null)
            {
                if (rep.Verdict == WatchdogVerdict.BypassFailureYouTube && snap.YouTube != null && snap.YouTube.IsRegionalMassSpike)
                    spikeContext = true;
                else if ((rep.Verdict == WatchdogVerdict.BypassFailureDiscord || rep.Verdict == WatchdogVerdict.BypassFailureDiscordLogs)
                    && snap.Discord != null && snap.Discord.IsRegionalMassSpike)
                    spikeContext = true;
            }
            string spikeSuffix = spikeContext ? " (в РФ фиксируется массовый всплеск жалоб на сервис)" : "";
            Log.Write("Детектор падений: " + rep.Reason + spikeSuffix + " — тихий поиск рабочей стратегии…", LogKind.Warn);

            Task.Run(async delegate
            {
                if (!string.IsNullOrEmpty(active))
                {
                    StrategyStats.PenalizeStability(active, confirmedByDiscordLogs ? 40 : 25);
                    Log.Write("Детектор падений: снижена стабильность стратегии «" + active + "» из-за сбоя.", LogKind.Warn);
                    BeginUi(PopulateCompareStrategiesList);
                }
                List<string> candidates = StrategyStats.SortStrategies(Zapret.Strategies());
                List<ProbeTarget> keyTargets = KeyTargets();
                string bestFound = null;
                IsolatedPortSlot portSlot = new IsolatedPortSlot();

                try
                {
                    int tried = 0;
                    foreach (string name in candidates)
                    {
                        if (string.Equals(name, active, StringComparison.OrdinalIgnoreCase)) continue;
                        if (tried++ >= 8) break;

                        if (token.IsCancellationRequested) break;
                        try
                        {
                            var probe = await RunIsolatedStrategyProbeAsync(name, keyTargets, portSlot, 650, token).ConfigureAwait(false);
                            if (token.IsCancellationRequested || probe.Results == null) continue;
                            List<ProbeResult> res = probe.Results;
                            ProbeSummary sum = SummarizeKeyResults(res);
                            bool ytOk = sum.YouTubeVideoPresent ? sum.YouTubeVideoOk : (sum.YouTubeOkCount > 0);
                            StrategyStats.Record(
                                name,
                                sum.YouTubeOkCount,
                                sum.YouTubeTotal,
                                sum.DiscordOkCount,
                                sum.DiscordTotal,
                                sum.AvgMs,
                                ytVideoOk: sum.YouTubeVideoPresent ? (bool?)sum.YouTubeVideoOk : null);
                            if (sum.DiscordOkCount > 0 && ytOk)
                            {
                                bestFound = name;
                                break;
                            }
                        }
                        catch { }
                    }
                }
                finally
                {
                    watchdogRunning = false;
                    if (ReferenceEquals(watchdogCts, localCts))
                        watchdogCts = null;
                    try { localCts.Dispose(); } catch { }
                }

                if (token.IsCancellationRequested) return;
                if (!string.IsNullOrEmpty(bestFound))
                {
                    string suggested = bestFound;
                    BeginUi(delegate
                    {
                        pendingSuggestedStrategy = suggested;
                        Log.Write("Детектор падений предлагает переключиться на стратегию: " + suggested, LogKind.Ok);
                        if (toasts != null)
                        {
                            toasts.Show(
                                rep.Reason + " — рекомендуется переключить на «" + suggested + "».",
                                ToastKind.Warning,
                                12000,
                                "Переключить",
                                delegate { ApplyStrategyByName(suggested); });
                        }
                        tray.ShowBalloonTip(
                            12000,
                            "Zapret Manager — найден рабочий конфиг",
                            rep.Reason + "\nРекомендуется: " + suggested + "\nНажмите на это уведомление, чтобы переключиться.",
                            ToolTipIcon.Info);
                    });
                }
            });
        }

        void NotifyIfBecameUnavailable(string name, bool bad, DateTime now)
        {
            if (!bad) { trayAlerted.Remove(name); return; }
            DateTime prev;
            if (trayAlerted.TryGetValue(name, out prev) && (now - prev).TotalMinutes < 15) return;
            trayAlerted[name] = now;
            tray.ShowBalloonTip(8000, "Zapret Manager", name + ": сервисы недоступны.\nПопробуйте автоподбор стратегии.", ToolTipIcon.Warning);
        }

        sealed class IsolatedPortSlot
        {
            public int Start;
            public int End;
        }

        static async Task<(List<ProbeResult> Results, string FailedState)> RunIsolatedStrategyProbeAsync(
            string strategy,
            IList<ProbeTarget> targets,
            IsolatedPortSlot portSlot,
            int startupDelayMs,
            CancellationToken token)
        {
            const int BlockSize = 100;
            const int DefaultStart = 58200;
            const int MaxPortRetries = 3;

            int minFree = Math.Max(16, targets.Count * 2);

            for (int attempt = 0; attempt < MaxPortRetries; attempt++)
            {
                token.ThrowIfCancellationRequested();

                if (portSlot.Start <= 0 || !NetworkProbe.HasEnoughFreePorts(portSlot.Start, portSlot.End, minFree))
                {
                    int prevStart = portSlot.Start;
                    int preferred = prevStart > 0 ? prevStart + BlockSize : DefaultStart;
                    var range = NetworkProbe.FindFreePortRange(BlockSize, preferred, minFree, excludeStart: prevStart);
                    portSlot.Start = range.Start;
                    portSlot.End = range.End;
                    if (prevStart > 0 || range.Start != DefaultStart)
                    {
                        Log.Write(string.Format("Изолированный тест: выбран свободный диапазон портов {0}–{1}.",
                            portSlot.Start, portSlot.End), LogKind.Info);
                    }
                }

                Process testProc = null;
                try
                {
                    testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                    if (testProc == null)
                        return (null, "не запустился");

                    await Task.Delay(startupDelayMs, token).ConfigureAwait(false);
                    if (testProc.HasExited)
                        return (null, "завершился с ошибкой");

                    List<ProbeResult> res = await NetworkProbe.QuickIsolatedAsync(targets, portSlot.Start, portSlot.End, token).ConfigureAwait(false);
                    return (res, null);
                }
                catch (IsolatedPortExhaustedException)
                {
                    int exhaustedStart = portSlot.Start;
                    var nextRange = NetworkProbe.FindFreePortRange(BlockSize, exhaustedStart + BlockSize, minFree, excludeStart: exhaustedStart);
                    portSlot.Start = nextRange.Start;
                    portSlot.End = nextRange.End;
                    Log.Write(string.Format("Порты {0}–{1} заняты при тесте «{2}» — повтор на новом диапазоне {3}–{4}.",
                        exhaustedStart, exhaustedStart + BlockSize - 1, strategy, portSlot.Start, portSlot.End), LogKind.Warn);
                }
                finally
                {
                    Zapret.UnregisterAndKillIsolatedTestProcess(testProc);
                }
            }

            return (null, "порты заняты");
        }

        sealed class StabilityCheckResult
        {
            public int StabilityPct = -1;
            public long JitterMs = -1;
            public long AvgMs = -1;
            public int OkRounds;
            public int TotalRounds;
            public int LastOkCount;
            public bool LastDcOk;
            public bool LastYtOk;
            public bool DiscordWsOk;
            public string DiscordWsDetail;
            public bool DiscordMediaWsTested;
            public bool DiscordMediaWsOk;
            public string DiscordMediaWsDetail;
            public bool DiscordVoiceUdpOk;
            public int DiscordVoiceUdpReplies;
            public int DiscordVoiceUdpSent;
            public long DiscordVoiceUdpMs = -1;
            public bool DiscordVoiceUsedFallback;
            public string DiscordVoiceUdpDetail;
            public List<ProbeResult> LastResults;
            public string FailedState;
        }

        static async Task<StabilityCheckResult> RunStabilityCheckAsync(
            string strategy,
            IList<ProbeTarget> targets,
            IsolatedPortSlot portSlot,
            int rounds,
            int delayBetweenRoundsMs,
            Action<int, int> onRoundProgress,
            CancellationToken token)
        {
            const int BlockSize = 100;
            const int DefaultStart = 58200;
            int minFree = Math.Max(16, targets.Count * 2);

            StabilityCheckResult res = new StabilityCheckResult { TotalRounds = rounds };
            DiscordVoiceEndpointInfo voiceEp = SmartWatchdog.FindRecentDiscordVoiceEndpoint();
            List<long> roundLatencies = new List<long>(rounds);
            int okRounds = 0;
            int totalChecks = 0;
            int totalHits = 0;

            if (portSlot.Start <= 0 || !NetworkProbe.HasEnoughFreePorts(portSlot.Start, portSlot.End, minFree))
            {
                var range = NetworkProbe.FindFreePortRange(BlockSize, portSlot.Start > 0 ? portSlot.Start + BlockSize : DefaultStart, minFree, excludeStart: portSlot.Start);
                portSlot.Start = range.Start;
                portSlot.End = range.End;
            }

            Process testProc = null;
            try
            {
                testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                if (testProc == null) { res.FailedState = "не запустился"; return res; }
                await Task.Delay(700, token).ConfigureAwait(false);
                if (testProc.HasExited) { res.FailedState = "завершился с ошибкой"; return res; }

                for (int r = 0; r < rounds; r++)
                {
                    token.ThrowIfCancellationRequested();
                    if (onRoundProgress != null) onRoundProgress(r + 1, rounds);

                    List<ProbeResult> probe = null;
                    for (int portTry = 0; portTry < 2; portTry++)
                    {
                        try
                        {
                            probe = await NetworkProbe.QuickIsolatedAsync(targets, portSlot.Start, portSlot.End, token).ConfigureAwait(false);
                            break;
                        }
                        catch (IsolatedPortExhaustedException)
                        {
                            Zapret.UnregisterAndKillIsolatedTestProcess(testProc);
                            testProc = null;
                            int oldStart = portSlot.Start;
                            var next = NetworkProbe.FindFreePortRange(BlockSize, oldStart + BlockSize, minFree, excludeStart: oldStart);
                            portSlot.Start = next.Start;
                            portSlot.End = next.End;
                            Log.Write(string.Format("Тест стабильности «{0}»: переключение портов {1}–{2} -> {3}–{4}.",
                                strategy, oldStart, oldStart + BlockSize - 1, portSlot.Start, portSlot.End), LogKind.Warn);

                            testProc = Zapret.StartIsolatedTestProcess(strategy, portSlot.Start, portSlot.End);
                            if (testProc == null) { res.FailedState = "не запустился"; return res; }
                            await Task.Delay(700, token).ConfigureAwait(false);
                            if (testProc.HasExited) { res.FailedState = "завершился с ошибкой"; return res; }
                        }
                    }

                    if (probe == null)
                    {
                        res.FailedState = "порты заняты";
                        return res;
                    }

                    res.LastResults = probe;
                    int okCount = 0, dcCnt = 0, ytCnt = 0;
                    long sumMs = 0;
                    int msCount = 0;
                    foreach (ProbeResult pr in probe)
                    {
                        bool good = ProbeReachable(pr);
                        string grp = pr.Target.Group ?? "";
                        if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { if (good) dcCnt++; }
                        else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) { if (good) ytCnt++; }
                        if (good)
                        {
                            okCount++;
                            long m = EffectivePingMs(pr);
                            if (m >= 0) { sumMs += m; msCount++; }
                        }
                    }

                    res.LastOkCount = okCount;
                    res.LastDcOk = dcCnt > 0;
                    res.LastYtOk = ytCnt > 0;
                    totalChecks += targets.Count;
                    totalHits += okCount;
                    if (dcCnt > 0 && ytCnt > 0)
                    {
                        okRounds++;
                        if (msCount > 0) roundLatencies.Add(sumMs / msCount);
                    }

                    if (r + 1 < rounds && delayBetweenRoundsMs > 0)
                        await Task.Delay(delayBetweenRoundsMs, token).ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                try
                {
                    var wsCheck = await NetworkProbe.ProbeDiscordWebSocketIsolatedAsync(portSlot.Start, portSlot.End, 1200, token).ConfigureAwait(false);
                    res.DiscordWsOk = wsCheck.Ok;
                    res.DiscordWsDetail = wsCheck.Detail;
                }
                catch (IsolatedPortExhaustedException)
                {
                    res.DiscordWsOk = false;
                    res.DiscordWsDetail = "порты заняты";
                }
                totalChecks += 2;
                if (res.DiscordWsOk) totalHits += 2;

                if (voiceEp != null && voiceEp.HasMediaWss)
                {
                    res.DiscordMediaWsTested = true;
                    try
                    {
                        var mediaWs = await NetworkProbe.ProbeDiscordMediaWssIsolatedAsync(portSlot.Start, portSlot.End, voiceEp.MediaWssUrl, 1200, token).ConfigureAwait(false);
                        res.DiscordMediaWsOk = mediaWs.Ok;
                        res.DiscordMediaWsDetail = mediaWs.Detail;
                    }
                    catch (IsolatedPortExhaustedException)
                    {
                        res.DiscordMediaWsOk = false;
                        res.DiscordMediaWsDetail = "порты заняты";
                    }
                    totalChecks += 3;
                    if (res.DiscordMediaWsOk) totalHits += 3;
                }
                else
                {
                    res.DiscordMediaWsTested = false;
                    res.DiscordMediaWsOk = res.DiscordWsOk;
                    res.DiscordMediaWsDetail = "нет лога Discord";
                }

                bool hasVoiceEp = voiceEp != null && voiceEp.HasVoiceUdp;
                try
                {
                    var voiceUdp = await NetworkProbe.ProbeDiscordVoiceUdpIsolatedAsync(
                        portSlot.Start,
                        portSlot.End,
                        hasVoiceEp ? voiceEp.VoiceIp : null,
                        hasVoiceEp ? voiceEp.VoicePort : 0,
                        packets: 4,
                        delayMs: 350,
                        token: token).ConfigureAwait(false);
                    res.DiscordVoiceUdpOk = voiceUdp.Ok;
                    res.DiscordVoiceUdpReplies = voiceUdp.Replies;
                    res.DiscordVoiceUdpSent = voiceUdp.Sent;
                    res.DiscordVoiceUdpMs = voiceUdp.AvgMs;
                    res.DiscordVoiceUsedFallback = voiceUdp.UsedFallbackStun;
                    res.DiscordVoiceUdpDetail = voiceUdp.Detail;
                }
                catch (IsolatedPortExhaustedException)
                {
                    res.DiscordVoiceUdpOk = false;
                    res.DiscordVoiceUdpReplies = 0;
                    res.DiscordVoiceUdpSent = hasVoiceEp ? 4 : 1;
                    res.DiscordVoiceUdpMs = -1;
                    res.DiscordVoiceUsedFallback = !hasVoiceEp;
                    res.DiscordVoiceUdpDetail = "порты заняты";
                }

                if (!res.DiscordVoiceUsedFallback)
                {
                    totalChecks += res.DiscordVoiceUdpSent;
                    totalHits += res.DiscordVoiceUdpReplies;
                }
                else
                {
                    totalChecks += 2;
                    if (res.DiscordVoiceUdpOk) totalHits += 2;
                }
            }
            finally
            {
                Zapret.UnregisterAndKillIsolatedTestProcess(testProc);
            }

            res.OkRounds = okRounds;
            int pct = totalChecks > 0 ? (int)Math.Round(100.0 * totalHits / totalChecks) : 0;
            if (!res.DiscordWsOk && pct > 60) pct = 60;
            if (res.DiscordMediaWsTested && !res.DiscordMediaWsOk && pct > 50) pct = 50;
            if (!res.DiscordVoiceUsedFallback && res.DiscordVoiceUdpSent > 0)
            {
                if (res.DiscordVoiceUdpReplies == 0 && pct > 45) pct = 45;
                else if (res.DiscordVoiceUdpReplies < res.DiscordVoiceUdpSent && pct > 65) pct = 65;
            }
            res.StabilityPct = pct;
            if (roundLatencies.Count > 0)
            {
                long totalMs = 0;
                foreach (long v in roundLatencies) totalMs += v;
                long avg = totalMs / roundLatencies.Count;
                res.AvgMs = avg;
                if (roundLatencies.Count >= 2)
                {
                    long diffSum = 0;
                    for (int idx = 1; idx < roundLatencies.Count; idx++)
                        diffSum += Math.Abs(roundLatencies[idx] - roundLatencies[idx - 1]);
                    res.JitterMs = diffSum / (roundLatencies.Count - 1);
                }
                else
                {
                    res.JitterMs = 0;
                }
            }

            string mediaLog = res.DiscordMediaWsTested
                ? ((res.DiscordMediaWsOk ? "OK" : res.DiscordMediaWsDetail) + " [" + voiceEp.MediaWssUrl + "]")
                : "нет лога";
            string voiceLog = string.Format("{0}/{1}{2} ({3})",
                res.DiscordVoiceUdpReplies,
                res.DiscordVoiceUdpSent,
                res.DiscordVoiceUdpMs >= 0 ? " " + res.DiscordVoiceUdpMs + " мс" : "",
                res.DiscordVoiceUdpDetail);
            Log.Write(string.Format("Стабильность «{0}»: {1}% • Gateway WS: {2} • Media WS: {3} • {4}",
                strategy,
                res.StabilityPct,
                res.DiscordWsOk ? "OK" : res.DiscordWsDetail,
                mediaLog,
                voiceLog),
                res.StabilityPct >= 67 ? LogKind.Ok : LogKind.Warn);

            return res;
        }

        sealed class ProbeSummary
        {
            public int OkCount;
            public int DiscordOkCount;
            public int DiscordTotal;
            public int YouTubeOkCount;
            public int YouTubeTotal;
            public bool YouTubeVideoPresent;
            public bool YouTubeVideoOk;
            public long AvgMs = -1;
        }

        static ProbeSummary SummarizeKeyResults(IList<ProbeResult> results)
        {
            ProbeSummary s = new ProbeSummary();
            if (results == null) return s;
            long sumMs = 0;
            int msCount = 0;
            foreach (ProbeResult r in results)
            {
                if (r == null || r.Target == null) continue;
                bool good = ProbeReachable(r);
                string grp = r.Target.Group ?? "";
                if (grp.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                {
                    s.DiscordTotal++;
                    if (good) s.DiscordOkCount++;
                }
                else if (grp.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                {
                    s.YouTubeTotal++;
                    if (good) s.YouTubeOkCount++;
                    if (string.Equals(r.Target.Name, "YouTubeVideoRedirect", StringComparison.OrdinalIgnoreCase))
                    {
                        s.YouTubeVideoPresent = true;
                        s.YouTubeVideoOk = good;
                    }
                }
                if (good)
                {
                    s.OkCount++;
                    long m = EffectivePingMs(r);
                    if (m >= 0) { sumMs += m; msCount++; }
                }
            }
            if (msCount > 0) s.AvgMs = sumMs / msCount;
            return s;
        }

        static Color StrategyTierColor(int tier, bool voiceTested)
        {
            ThemePalette p = Theme.Current;
            if (tier >= 5 || (tier == 3 && !voiceTested)) return p.Success;
            if (tier >= 1) return p.Warning;
            return p.Danger;
        }

        static string FormatVoiceCell(int replies, int sent, bool usedFallback, bool mediaWsTested, bool mediaWsOk)
        {
            if (!usedFallback && sent > 0 && replies >= 0)
                return string.Format("{0}/{1}{2}", replies, sent, (mediaWsTested && !mediaWsOk) ? " !WS" : "");
            if (usedFallback && sent > 0)
                return replies > 0 ? "STUN" : "нет";
            return "—";
        }

        void StartSelectedStabilityTest()
        {
            if (busy || compareCts != null) return;
            CancelWatchdogRecovery();
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            if (lvStrategies == null || lvStrategies.SelectedRow == null)
            {
                Notify("Выберите стратегию в таблице для проверки стабильности.", ToastKind.Info);
                return;
            }

            SmoothTableRow selItem = lvStrategies.SelectedRow;
            string strategy = selItem.Tag as string;
            if (string.IsNullOrEmpty(strategy)) return;

            if (Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated())
            {
                Log.Write("Основной обход запущен без изоляции тестовых портов — для точного результата перезапустите обход.", LogKind.Warn);
                Notify("Основной обход запущен по старым правилам и может влиять на тест — нажмите «Перезапустить» на вкладке «Обход».", ToastKind.Warning);
            }

            const int Rounds = 6;
            busy = true;
            compareCts = new CancellationTokenSource();
            CancellationToken token = compareCts.Token;
            btnCompareRun.Enabled = false;
            btnSmartSelect.Enabled = false;
            btnCompareCancel.Enabled = true;
            btnCompareApply.Enabled = false;
            if (btnCompareStability != null) btnCompareStability.Enabled = false;
            if (cmbCompareVersion != null) cmbCompareVersion.Enabled = false;
            CloseCompareDetailPopup();

            Task.Run(async delegate
            {
                List<ProbeTarget> keyTargets = KeyTargets();
                IsolatedPortSlot portSlot = new IsolatedPortSlot();
                StabilityCheckResult stab = null;
                try
                {
                    stab = await RunStabilityCheckAsync(
                        strategy,
                        keyTargets,
                        portSlot,
                        Rounds,
                        800,
                        delegate(int cur, int tot)
                        {
                            BeginUi(delegate
                            {
                                SetStatusText(string.Format("Проверка стабильности «{0}»: раунд {1}/{2}…", strategy, cur, tot));
                                if (selItem.Owner != null && !selItem.Owner.IsDisposed && selItem.SubItems.Count > 7)
                                {
                                    selItem.SetSubItem(6, string.Format("раунд {0}/{1}…", cur, tot));
                                    selItem.ForeColor = Theme.Current.TextMuted;
                                }
                            });
                        },
                        token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    stab = new StabilityCheckResult { TotalRounds = Rounds, FailedState = "ошибка: " + ex.Message };
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (compareCts != null) { compareCts.Dispose(); compareCts = null; }
                        busy = false;
                        btnCompareRun.Enabled = true;
                        btnSmartSelect.Enabled = Zapret.HasActiveVersion;
                        btnCompareCancel.Enabled = false;
                        bool hasSel = lvStrategies.SelectedRow != null;
                        btnCompareApply.Enabled = hasSel;
                        if (btnCompareStability != null) btnCompareStability.Enabled = hasSel;
                        if (cmbCompareVersion != null) cmbCompareVersion.Enabled = compareVersionItems.Count > 0;

                        if (token.IsCancellationRequested)
                        {
                            SetStatusText("Проверка стабильности остановлена.");
                            return;
                        }
                        if (stab == null) return;

                        if (stab.LastResults != null)
                        {
                            lock (compareRowDetails) compareRowDetails[strategy] = stab.LastResults;
                        }

                        if (!string.IsNullOrEmpty(stab.FailedState))
                        {
                            if (selItem.Owner != null && !selItem.Owner.IsDisposed && selItem.SubItems.Count > 7)
                            {
                                selItem.SetSubItem(6, "—");
                                selItem.SetSubItem(7, stab.FailedState);
                                selItem.ForeColor = Theme.Current.Danger;
                            }
                            SetStatusText("Стабильность «" + strategy + "»: " + stab.FailedState);
                            Notify("Не удалось проверить стабильность «" + strategy + "»: " + stab.FailedState, ToastKind.Warning);
                            return;
                        }

                        string stabText = stab.JitterMs >= 0
                            ? string.Format("{0}% (±{1} мс)", stab.StabilityPct, stab.JitterMs)
                            : stab.StabilityPct + "%";

                        bool? ytVideoOk = null;
                        if (stab.LastResults != null)
                        {
                            ProbeSummary lastSum = SummarizeKeyResults(stab.LastResults);
                            if (lastSum.YouTubeVideoPresent) ytVideoOk = lastSum.YouTubeVideoOk;
                            StrategyStats.Record(
                                strategy,
                                lastSum.YouTubeOkCount,
                                lastSum.YouTubeTotal,
                                lastSum.DiscordOkCount,
                                lastSum.DiscordTotal,
                                stab.AvgMs >= 0 ? stab.AvgMs : lastSum.AvgMs,
                                ytVideoOk: ytVideoOk);
                        }

                        StrategyStats.RecordVoice(
                            strategy,
                            stab.DiscordVoiceUdpReplies,
                            stab.DiscordVoiceUdpSent,
                            stab.DiscordVoiceUdpMs,
                            stab.DiscordVoiceUsedFallback,
                            stab.DiscordMediaWsTested,
                            stab.DiscordMediaWsOk);
                        StrategyStats.RecordStability(strategy, stab.StabilityPct, stab.JitterMs, stab.AvgMs);
                        UpdateStrategyInfo();

                        bool voiceAllGood = stab.DiscordVoiceUsedFallback
                            || (stab.DiscordVoiceUdpSent > 0 && stab.DiscordVoiceUdpReplies == stab.DiscordVoiceUdpSent);
                        bool mediaAllGood = !stab.DiscordMediaWsTested || stab.DiscordMediaWsOk;
                        bool isGood = stab.StabilityPct >= 67 && voiceAllGood && mediaAllGood;
                        bool ytShownOk = ytVideoOk.HasValue ? ytVideoOk.Value : stab.LastYtOk;
                        string voiceCell = FormatVoiceCell(
                            stab.DiscordVoiceUdpReplies,
                            stab.DiscordVoiceUdpSent,
                            stab.DiscordVoiceUsedFallback,
                            stab.DiscordMediaWsTested,
                            stab.DiscordMediaWsOk);

                        string voicePart = stab.DiscordVoiceUsedFallback
                            ? ("STUN: " + (stab.DiscordVoiceUdpOk ? "OK" : "сбой"))
                            : string.Format("Голос UDP: {0}/{1}{2}",
                                stab.DiscordVoiceUdpReplies,
                                stab.DiscordVoiceUdpSent,
                                stab.DiscordVoiceUdpMs >= 0 ? " (" + stab.DiscordVoiceUdpMs + " мс)" : "");
                        string mediaPart = stab.DiscordMediaWsTested
                            ? (", Media WS: " + (stab.DiscordMediaWsOk ? "OK" : "сбой"))
                            : "";

                        if (selItem.Owner != null && !selItem.Owner.IsDisposed && selItem.SubItems.Count > 7)
                        {
                            selItem.SetSubItem(2, stab.LastDcOk ? "OK" : "нет");
                            selItem.SetSubItem(3, voiceCell);
                            selItem.SetSubItem(4, ytShownOk ? "OK" : "нет");
                            selItem.SetSubItem(5, stab.AvgMs >= 0 ? stab.AvgMs + " мс" : "—");
                            selItem.SetSubItem(6, stabText);
                            if (stab.DiscordMediaWsTested && !stab.DiscordMediaWsOk)
                                selItem.SetSubItem(7, string.Format("{0}/{1} • Сбой", stab.OkRounds, stab.TotalRounds));
                            else if (!stab.DiscordVoiceUsedFallback && stab.DiscordVoiceUdpSent > 0)
                                selItem.SetSubItem(7, string.Format("{0}/{1} • Голос {2}/{3}", stab.OkRounds, stab.TotalRounds, stab.DiscordVoiceUdpReplies, stab.DiscordVoiceUdpSent));
                            else
                                selItem.SetSubItem(7, string.Format("{0}/{1} раундов", stab.OkRounds, stab.TotalRounds));
                            selItem.ForeColor = isGood ? Theme.Current.Success : ((stab.LastDcOk || ytShownOk) ? Theme.Current.Warning : Theme.Current.Danger);
                        }

                        string summary = string.Format(
                            "«{0}»: стабильность {1} ({2}/{3} раундов, Gateway WS: {4}{5}, {6}{7})",
                            strategy, stabText, stab.OkRounds, stab.TotalRounds,
                            stab.DiscordWsOk ? "OK" : "сбой",
                            mediaPart,
                            voicePart,
                            stab.AvgMs >= 0 ? ", ср. " + stab.AvgMs + " мс" : "");
                        SetStatusText(summary);
                        Notify(summary, isGood ? ToastKind.Success : ToastKind.Warning);
                    });
                }
            });
        }

        void StartSmartAutoSelect(bool fromWizard)
        {
            if (busy || compareCts != null) return;
            CancelWatchdogRecovery();
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            List<string> all = Zapret.Strategies();
            if (all.Count == 0)
            {
                Warn("Стратегии не найдены в активной версии Zapret.");
                return;
            }

            SwitchPage(1);
            if (Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated())
            {
                Log.Write("Основной обход запущен без изоляции тестовых портов — для точного результата перезапустите обход.", LogKind.Warn);
                Notify("Основной обход запущен по старым правилам и может влиять на тест — нажмите «Перезапустить» на вкладке «Обход».", ToastKind.Warning);
            }
            busy = true;
            compareCts = new CancellationTokenSource();
            CancellationToken token = compareCts.Token;
            btnCompareRun.Enabled = false;
            btnSmartSelect.Enabled = false;
            btnCompareCancel.Enabled = true;
            btnCompareApply.Enabled = false;
            if (btnCompareStability != null) btnCompareStability.Enabled = false;
            if (cmbCompareVersion != null) cmbCompareVersion.Enabled = false;
            lock (compareRowDetails) compareRowDetails.Clear();
            CloseCompareDetailPopup();

            int totalKeyTargets = KeyTargets().Count;
            lvStrategies.BeginUpdate();
            lvStrategies.ClearItems();
            for (int k = 0; k < all.Count; k++)
            {
                SmoothTableRow initItem = new SmoothTableRow(
                    (k + 1) + ".",
                    all[k],
                    "—",
                    "—",
                    "—",
                    "—",
                    "—",
                    string.Format("0/{0} серверов", totalKeyTargets));
                initItem.Tag = all[k];
                initItem.ForeColor = Theme.Current.TextSecondary;
                lvStrategies.AddRow(initItem);
            }
            lvStrategies.EndUpdate();
            SetStatusText("Подбор стратегии…");

            Task.Run(async delegate
            {
                List<ProbeTarget> keyTargets = KeyTargets();
                List<CompareRow> rows = new List<CompareRow>();
                IsolatedPortSlot portSlot = new IsolatedPortSlot();

                try
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (token.IsCancellationRequested) break;
                        string name = all[i];
                        int rowIdx = i;
                        BeginUi(delegate
                        {
                            SetStatusText(string.Format("Тестирование ({0}/{1}): {2}", rowIdx + 1, all.Count, name));
                            if (rowIdx < lvStrategies.Items.Count)
                            {
                                SmoothTableRow live = lvStrategies.Items[rowIdx];
                                live.SetSubItem(2, "…");
                                live.SetSubItem(3, "—");
                                live.SetSubItem(4, "…");
                                live.SetSubItem(5, "…");
                                live.SetSubItem(6, "—");
                                live.SetSubItem(7, "проверка…");
                                live.ForeColor = Theme.Current.TextMuted;
                                lvStrategies.EnsureVisible(rowIdx);
                            }
                        });

                        CompareRow finishedRow = null;
                        try
                        {
                            var probe = await RunIsolatedStrategyProbeAsync(name, keyTargets, portSlot, 700, token).ConfigureAwait(false);
                            if (probe.Results == null)
                            {
                                finishedRow = new CompareRow { Name = name, State = probe.FailedState ?? "не запустился" };
                                rows.Add(finishedRow);
                                continue;
                            }

                            List<ProbeResult> res = probe.Results;
                            lock (compareRowDetails) compareRowDetails[name] = res;

                            ProbeSummary sum = SummarizeKeyResults(res);
                            bool dcOk = sum.DiscordOkCount > 0;
                            bool ytOk = sum.YouTubeVideoPresent ? sum.YouTubeVideoOk : (sum.YouTubeOkCount > 0);
                            StrategyStats.Record(
                                name,
                                sum.YouTubeOkCount,
                                sum.YouTubeTotal,
                                sum.DiscordOkCount,
                                sum.DiscordTotal,
                                sum.AvgMs,
                                ytVideoOk: sum.YouTubeVideoPresent ? (bool?)sum.YouTubeVideoOk : null);

                            finishedRow = new CompareRow
                            {
                                Name = name,
                                Ok = dcOk && ytOk,
                                DiscordOk = dcOk,
                                YouTubeOk = ytOk,
                                YouTubeVideoOk = sum.YouTubeVideoOk,
                                OkCount = sum.OkCount,
                                AvgMs = sum.AvgMs,
                                State = string.Format("{0}/{1} серверов", sum.OkCount, keyTargets.Count)
                            };
                            rows.Add(finishedRow);
                        }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex)
                        {
                            finishedRow = new CompareRow { Name = name, State = "ошибка: " + ex.Message };
                            rows.Add(finishedRow);
                        }
                        finally
                        {
                            if (finishedRow != null)
                            {
                                CompareRow rSnap = finishedRow;
                                BeginUi(delegate
                                {
                                    if (rowIdx < lvStrategies.Items.Count)
                                    {
                                        SmoothTableRow it = lvStrategies.Items[rowIdx];
                                        it.SetSubItem(2, rSnap.DiscordOk ? "OK" : "нет");
                                        it.SetSubItem(3, rSnap.VoiceText);
                                        it.SetSubItem(4, rSnap.YouTubeOk ? "OK" : "нет");
                                        it.SetSubItem(5, rSnap.AvgMs >= 0 ? rSnap.AvgMs + " мс" : "—");
                                        it.SetSubItem(6, rSnap.StabilityText);
                                        it.SetSubItem(7, rSnap.State);
                                        it.ForeColor = StrategyTierColor(rSnap.PriorityTier, rSnap.VoiceTested);
                                    }
                                });
                            }
                        }
                    }

                    if (!token.IsCancellationRequested)
                    {
                        List<CompareRow> candidates = new List<CompareRow>();
                        foreach (CompareRow r in rows)
                        {
                            if (r.Ok) candidates.Add(r);
                        }
                        if (candidates.Count == 0)
                        {
                            foreach (CompareRow r in rows)
                            {
                                if (r.DiscordOk) candidates.Add(r);
                            }
                        }
                        candidates.Sort(delegate(CompareRow a, CompareRow b)
                        {
                            int cnt = b.OkCount.CompareTo(a.OkCount);
                            if (cnt != 0) return cnt;
                            long pa = a.AvgMs < 0 ? long.MaxValue : a.AvgMs;
                            long pb = b.AvgMs < 0 ? long.MaxValue : b.AvgMs;
                            return pa.CompareTo(pb);
                        });

                        const int DeepCheckRounds = 2;
                        for (int tIdx = 0; tIdx < candidates.Count; tIdx++)
                        {
                            if (token.IsCancellationRequested) break;
                            CompareRow cand = candidates[tIdx];
                            int candNo = tIdx + 1;
                            int candTotal = candidates.Count;
                            int listIdx = all.IndexOf(cand.Name);

                            try
                            {
                                StabilityCheckResult stab = await RunStabilityCheckAsync(
                                    cand.Name,
                                    keyTargets,
                                    portSlot,
                                    DeepCheckRounds,
                                    500,
                                    delegate(int cur, int tot)
                                    {
                                        BeginUi(delegate
                                        {
                                            SetStatusText(string.Format("Проверка голоса и стабильности ({0}/{1}): {2} — раунд {3}/{4}",
                                                candNo, candTotal, cand.Name, cur, tot));
                                            if (listIdx >= 0 && listIdx < lvStrategies.Items.Count)
                                                lvStrategies.Items[listIdx].SetSubItem(6, string.Format("раунд {0}/{1}…", cur, tot));
                                        });
                                    },
                                    token).ConfigureAwait(false);

                                if (string.IsNullOrEmpty(stab.FailedState))
                                {
                                    cand.VoiceTested = !stab.DiscordVoiceUsedFallback && stab.DiscordVoiceUdpSent > 0;
                                    cand.VoiceUsedFallback = stab.DiscordVoiceUsedFallback;
                                    cand.VoiceReplies = stab.DiscordVoiceUdpReplies;
                                    cand.VoiceSent = stab.DiscordVoiceUdpSent;
                                    cand.VoiceMs = stab.DiscordVoiceUdpMs;
                                    cand.MediaWsTested = stab.DiscordMediaWsTested;
                                    cand.MediaWsOk = stab.DiscordMediaWsOk;
                                    cand.StabilityPct = stab.StabilityPct;
                                    cand.JitterMs = stab.JitterMs;
                                    if (stab.AvgMs >= 0) cand.AvgMs = stab.AvgMs;

                                    if (cand.MediaWsTested && !cand.MediaWsOk)
                                        cand.State = string.Format("{0}/{1} • Сбой", cand.OkCount, keyTargets.Count);
                                    else if (cand.VoiceTested)
                                        cand.State = string.Format("{0}/{1} • Голос {2}/{3}", cand.OkCount, keyTargets.Count, cand.VoiceReplies, cand.VoiceSent);

                                    cand.Ok = cand.VoiceTested
                                        ? (cand.PriorityTier >= 5)
                                        : (cand.DiscordOk && cand.YouTubeOk && stab.StabilityPct >= 50);

                                    StrategyStats.RecordVoice(
                                        cand.Name,
                                        cand.VoiceReplies,
                                        cand.VoiceSent,
                                        cand.VoiceMs,
                                        cand.VoiceUsedFallback,
                                        cand.MediaWsTested,
                                        cand.MediaWsOk);
                                    StrategyStats.RecordStability(cand.Name, stab.StabilityPct, stab.JitterMs, cand.AvgMs);
                                    if (stab.LastResults != null)
                                    {
                                        lock (compareRowDetails) compareRowDetails[cand.Name] = stab.LastResults;
                                    }

                                    BeginUi(delegate
                                    {
                                        if (listIdx >= 0 && listIdx < lvStrategies.Items.Count)
                                        {
                                            SmoothTableRow it = lvStrategies.Items[listIdx];
                                            it.SetSubItem(3, cand.VoiceText);
                                            it.SetSubItem(5, cand.AvgMs >= 0 ? cand.AvgMs + " мс" : "—");
                                            it.SetSubItem(6, cand.StabilityText);
                                            it.SetSubItem(7, cand.State);
                                            it.ForeColor = StrategyTierColor(cand.PriorityTier, cand.VoiceTested);
                                        }
                                    });
                                }
                            }
                            catch (OperationCanceledException) { break; }
                            catch { }
                        }
                    }

                    rows.Sort(delegate(CompareRow a, CompareRow b)
                    {
                        int tier = b.PriorityTier.CompareTo(a.PriorityTier);
                        if (tier != 0) return tier;
                        if (a.VoiceTested && b.VoiceTested)
                        {
                            int vr = b.VoiceReplies.CompareTo(a.VoiceReplies);
                            if (vr != 0) return vr;
                        }
                        int stabCmp = b.StabilityPct.CompareTo(a.StabilityPct);
                        if (stabCmp != 0) return stabCmp;
                        int cnt = b.OkCount.CompareTo(a.OkCount);
                        if (cnt != 0) return cnt;
                        long pa = a.AvgMs < 0 ? long.MaxValue : a.AvgMs;
                        long pb = b.AvgMs < 0 ? long.MaxValue : b.AvgMs;
                        int pingCmp = pa.CompareTo(pb);
                        if (pingCmp != 0) return pingCmp;
                        long ja = a.JitterMs < 0 ? long.MaxValue : a.JitterMs;
                        long jb = b.JitterMs < 0 ? long.MaxValue : b.JitterMs;
                        return ja.CompareTo(jb);
                    });
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (compareCts != null) { compareCts.Dispose(); compareCts = null; }
                        busy = false;
                        btnCompareRun.Enabled = true;
                        btnSmartSelect.Enabled = Zapret.HasActiveVersion;
                        btnCompareCancel.Enabled = false;
                        if (cmbCompareVersion != null) cmbCompareVersion.Enabled = compareVersionItems.Count > 0;

                        HashSet<string> tested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        lvStrategies.BeginUpdate();
                        lvStrategies.ClearItems();
                        int rank = 1;
                        foreach (CompareRow r in rows)
                        {
                            tested.Add(r.Name);
                            SmoothTableRow it = new SmoothTableRow(
                                rank++ + ".",
                                r.Name,
                                r.DiscordOk ? "OK" : "нет",
                                r.VoiceText,
                                r.YouTubeOk ? "OK" : "нет",
                                r.AvgMs >= 0 ? r.AvgMs + " мс" : "—",
                                r.StabilityText,
                                r.State);
                            it.Tag = r.Name;
                            it.ForeColor = StrategyTierColor(r.PriorityTier, r.VoiceTested);
                            lvStrategies.AddRow(it);
                        }
                        foreach (string rem in all)
                        {
                            if (tested.Contains(rem)) continue;
                            SmoothTableRow it = new SmoothTableRow(
                                rank++ + ".",
                                rem,
                                "—",
                                "—",
                                "—",
                                "—",
                                "—",
                                string.Format("0/{0} серверов", keyTargets.Count));
                            it.Tag = rem;
                            it.ForeColor = Theme.Current.TextSecondary;
                            lvStrategies.AddRow(it);
                        }
                        lvStrategies.EndUpdate();

                        if (rows.Count > 0)
                        {
                            lvStrategies.SelectRow(0, notify: false);
                            btnCompareApply.Enabled = true;
                            if (btnCompareStability != null) btnCompareStability.Enabled = true;
                        }

                        RefreshStrategies();
                        RefreshStatus();
                        CompareRow best = rows.Count > 0 ? rows[0] : null;
                        if (best != null && (best.PriorityTier > 0 || best.OkCount > 0) && !token.IsCancellationRequested)
                        {
                            string bestInfo = best.AvgMs >= 0 ? best.AvgMs + " мс" : "";
                            if (best.StabilityPct >= 0)
                                bestInfo += (bestInfo.Length > 0 ? " • " : "") + "стабильность " + best.StabilityText;
                            if (best.VoiceTested)
                                bestInfo += (bestInfo.Length > 0 ? " • " : "") + "голос " + best.VoiceText;
                            SetStatusText("Лучшая стратегия: " + best.Name + (bestInfo.Length > 0 ? " (" + bestInfo + ")" : ""));
                            if (Confirm("Лучшая стратегия: " + best.Name +
                                "\nDiscord: " + (best.DiscordOk ? "доступен" : "нет") +
                                "   •   Голос: " + best.VoiceText +
                                "   •   YouTube: " + (best.YouTubeOk ? "доступен" : "нет") +
                                (best.AvgMs >= 0 ? "\nСредний отклик: " + best.AvgMs + " мс" : "") +
                                "\n\nПрименить и запустить эту стратегию сейчас?"))
                            {
                                ApplyStrategyByName(best.Name);
                            }
                        }
                        else if (token.IsCancellationRequested)
                        {
                            SetStatusText("Автоподбор остановлен пользователем.");
                        }
                        else
                        {
                            SetStatusText("Автоподбор завершён — рабочая стратегия не найдена.");
                        }
                    });
                }
            });
        }

        void ApplySelectedBenchmarkedStrategy()
        {
            if (lvStrategies.SelectedRow == null) return;
            string name = lvStrategies.SelectedRow.Tag as string;
            if (!string.IsNullOrEmpty(name)) ApplyStrategyByName(name);
        }

        void ApplyStrategyByName(string name)
        {
            int idx = listStrategies.IndexOf(name);
            if (idx >= 0) listStrategies.SelectedIndex = idx;
            Settings.Set("LastStrategy", name);
            Settings.SetBool("BypassDesired", true);
            if (sparkline != null) sparkline.ResetHistory();
            RunTask(() => Zapret.StartBypass(name), "Запуск " + name);
        }

        List<ProbeTarget> KeyTargets()
        {
            List<ProbeTarget> l = new List<ProbeTarget>();
            foreach (ProbeTarget t in NetworkProbe.AllTargets())
            {
                if (string.Equals(t.Name, "YouTubeShort", StringComparison.OrdinalIgnoreCase)) continue;
                string g = t.Group ?? "";
                if (g.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)
                    || g.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase))
                    l.Add(t);
            }
            return l;
        }

        void RefreshCompareVersionCombo(List<ZapretVersionInfo> list = null)
        {
            if (cmbCompareVersion == null || cmbCompareVersion.IsDisposed) return;
            if (list == null) list = VersionManager.ListVersions();
            suppressCompareVersionEvent = true;
            try
            {
                compareVersionItems = list;
                cmbCompareVersion.Items.Clear();
                int activeIdx = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    ZapretVersionInfo v = list[i];
                    string disp = (v.DisplayName ?? "").Trim();
                    if (disp.StartsWith("zapret ", StringComparison.OrdinalIgnoreCase))
                        disp = "Zapret " + disp.Substring(7);
                    else if (!disp.StartsWith("Zapret", StringComparison.OrdinalIgnoreCase))
                        disp = "Zapret: " + disp;
                    cmbCompareVersion.Items.Add(disp);
                    if (v.IsActive) activeIdx = i;
                }
                if (cmbCompareVersion.Items.Count == 0)
                {
                    cmbCompareVersion.Items.Add("Версия не выбрана");
                    cmbCompareVersion.SelectedIndex = 0;
                    cmbCompareVersion.Enabled = false;
                }
                else
                {
                    cmbCompareVersion.Enabled = !busy && compareCts == null;
                    cmbCompareVersion.SelectedIndex = activeIdx >= 0 ? activeIdx : 0;
                }
            }
            finally
            {
                suppressCompareVersionEvent = false;
            }
        }

        void OnCompareVersionChanged(object sender, EventArgs e)
        {
            if (suppressCompareVersionEvent || busy || compareCts != null) return;
            int idx = cmbCompareVersion.SelectedIndex;
            if (idx < 0 || idx >= compareVersionItems.Count) return;
            ZapretVersionInfo v = compareVersionItems[idx];
            if (v == null || v.IsActive) return;
            try
            {
                VersionManager.SelectVersion(v);
                lock (compareRowDetails) compareRowDetails.Clear();
                CloseCompareDetailPopup();
                LoadAllUiState();
                RefreshStatus();
                SetStatusText("Активная версия: " + v.DisplayName);
                Notify("Активная версия переключена на " + v.DisplayName, ToastKind.Success);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                RefreshCompareVersionCombo();
            }
        }

        void PopulateCompareStrategiesList()
        {
            if (lvStrategies == null || lvStrategies.IsDisposed || compareCts != null) return;
            List<string> strats = Zapret.HasActiveVersion
                ? StrategyStats.SortStrategies(Zapret.Strategies())
                : new List<string>();
            int totalServers = KeyTargets().Count;
            string currentSelected = lvStrategies.SelectedRow != null ? lvStrategies.SelectedRow.Tag as string : null;

            lvStrategies.BeginUpdate();
            lvStrategies.ClearItems();
            ThemePalette p = Theme.Current;
            int selIdx = -1;
            for (int i = 0; i < strats.Count; i++)
            {
                string name = strats[i];
                StrategyStatEntry st = StrategyStats.Get(name);
                SmoothTableRow it;
                if (st != null && st.HasData)
                {
                    int tot = st.YouTubeTotal + st.DiscordTotal;
                    if (tot <= 0) tot = totalServers;
                    string stateText;
                    if (st.MediaWsTested && !st.MediaWsOk)
                        stateText = string.Format("{0}/{1} • Сбой", st.TotalOk, tot);
                    else if (st.VoiceTested)
                        stateText = string.Format("{0}/{1} • Голос {2}/{3}", st.TotalOk, tot, st.VoiceUdpReplies, st.VoiceUdpSent);
                    else
                        stateText = string.Format("{0}/{1} серверов", st.TotalOk, tot);

                    it = new SmoothTableRow(
                        (i + 1) + ".",
                        name,
                        st.DiscordWorking ? "OK" : "нет",
                        st.FormatVoice(),
                        st.YouTubeWorking ? "OK" : "нет",
                        st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—",
                        st.FormatStability(),
                        stateText);
                    it.ForeColor = StrategyTierColor(st.PriorityTier, st.VoiceTested);
                }
                else
                {
                    it = new SmoothTableRow(
                        (i + 1) + ".",
                        name,
                        "—",
                        "—",
                        "—",
                        "—",
                        "—",
                        string.Format("0/{0} серверов", totalServers));
                    it.ForeColor = p.TextSecondary;
                }
                it.Tag = name;
                if (!string.IsNullOrEmpty(currentSelected) && string.Equals(name, currentSelected, StringComparison.OrdinalIgnoreCase))
                    selIdx = i;
                lvStrategies.AddRow(it);
            }
            if (selIdx >= 0) lvStrategies.SelectRow(selIdx, notify: false);
            lvStrategies.EndUpdate();
            bool hasSelected = lvStrategies.SelectedRow != null && !busy;
            btnCompareApply.Enabled = hasSelected;
            if (btnCompareStability != null) btnCompareStability.Enabled = hasSelected;
        }

        void CloseCompareDetailPopup()
        {
            if (compareDetailPopup != null)
            {
                try { compareDetailPopup.Close(); compareDetailPopup.Dispose(); } catch { }
                compareDetailPopup = null;
            }
            compareDetailLastKey = null;
        }

        void OnCompareListMouseMove(object sender, MouseEventArgs e)
        {
            if (lvStrategies == null || lvStrategies.IsDisposed) return;
            SmoothTableHit hit = lvStrategies.HitTest(e.Location);
            if (hit == null || hit.Row == null || hit.Row.SubItems.Count < 8)
            {
                CloseCompareDetailPopup();
                return;
            }

            bool isVoiceCol = hit.ColumnIndex == 3;
            bool isStabCol = hit.ColumnIndex == 6;
            bool isStateCol = hit.ColumnIndex == 7;
            if (!isVoiceCol && !isStabCol && !isStateCol)
            {
                CloseCompareDetailPopup();
                return;
            }

            string stratName = hit.Row.Tag as string;
            string cellText = (hit.Row.SubItems[hit.ColumnIndex] ?? "").Trim();
            if (string.IsNullOrEmpty(stratName) || cellText.Length == 0)
            {
                CloseCompareDetailPopup();
                return;
            }

            string key = stratName + "|" + (isVoiceCol ? "V|" : (isStateCol ? "S|" : "B|")) + cellText;
            if (compareDetailLastKey == key && compareDetailPopup != null && !compareDetailPopup.IsDisposed)
                return;

            CloseCompareDetailPopup();
            compareDetailLastKey = key;

            List<ProbeResult> details = null;
            lock (compareRowDetails)
            {
                compareRowDetails.TryGetValue(stratName, out details);
            }

            string title = stratName + " — " + cellText;
            StringBuilder sb = new StringBuilder();
            StrategyStatEntry st = StrategyStats.Get(stratName);
            if (st != null && (st.VoiceTested || st.MediaWsTested || st.YouTubeVideoTested))
            {
                if (st.VoiceTested)
                {
                    sb.Append("• Голос UDP: ").Append(st.VoiceUdpReplies).Append('/').Append(st.VoiceUdpSent);
                    if (st.VoiceUdpMs >= 0) sb.Append(" (").Append(st.VoiceUdpMs).Append(" мс)");
                    sb.Append('\n');
                }
                if (st.MediaWsTested)
                    sb.Append("• Голосовой WS: ").Append(st.MediaWsOk ? "OK" : "сбой").Append('\n');
                if (st.YouTubeVideoTested)
                    sb.Append("• YouTube Видео: ").Append(st.YouTubeVideoOk ? "OK (поток 64 КБ)" : "недоступно").Append('\n');
                if (details != null && details.Count > 0) sb.Append('\n');
            }

            if (details != null && details.Count > 0)
            {
                foreach (ProbeResult r in details)
                {
                    if (r == null || r.Target == null) continue;
                    bool good = ProbeReachable(r);
                    long ms = EffectivePingMs(r);
                    sb.Append("• ").Append(r.Target.Name).Append(" — ");
                    if (good)
                        sb.Append(ms >= 0 ? (ms + " мс") : "OK");
                    else
                        sb.Append(string.IsNullOrWhiteSpace(r.Detail) ? "нет ответа" : r.Detail);
                    sb.Append('\n');
                }
            }
            else
            {
                if (st != null && st.HasData)
                {
                    sb.Append("Сохранённый результат (").Append(st.TestedAt.ToString("dd.MM HH:mm")).Append("):\n");
                    sb.Append("• Discord: ").Append(st.DiscordOk).Append('/').Append(st.DiscordTotal).Append('\n');
                    sb.Append("• YouTube: ").Append(st.YouTubeOk).Append('/').Append(st.YouTubeTotal).Append('\n');
                    sb.Append("• Средний пинг: ").Append(st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—").Append("\n\n");
                    sb.Append("Нажмите «Протестировать стратегии», чтобы увидеть пинг по каждому серверу.");
                }
                else
                {
                    sb.Append("Стратегия ещё не проверялась.\nПроверяемые серверы:\n");
                    foreach (ProbeTarget t in KeyTargets())
                        sb.Append("• ").Append(t.Name).Append(" — не проверен\n");
                }
            }

            string body = sb.ToString().TrimEnd('\r', '\n');
            compareDetailPopup = new HelpTooltipPopup(title, body);

            Rectangle cell = hit.CellBounds;
            Point pt = lvStrategies.PointToScreen(new Point(cell.Left, cell.Bottom + 4));
            Rectangle wa = Screen.FromControl(lvStrategies).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(pt.X, wa.Right - compareDetailPopup.Width - 8));
            int y = pt.Y;
            if (y + compareDetailPopup.Height > wa.Bottom - 8)
                y = lvStrategies.PointToScreen(new Point(cell.Left, cell.Top)).Y - compareDetailPopup.Height - 4;
            if (y < wa.Top + 8) y = wa.Top + 8;

            compareDetailPopup.ShowNoActivateAt(new Point(x, y));
        }

        ZapretVersionInfo SelectedVersionInfo()
        {
            return versionListCanvas != null ? versionListCanvas.SelectedVersion : null;
        }
    }
}
