using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed class StartupBootResult
    {
        public bool SelfUpdateChecked;
        public GitHubReleaseInfo PreloadedSelfUpdate;
        public bool SelfUpdateAutoAttemptFailed;
        public bool UpdateStagedRestartRequired;
        public string PreloadedCurrentReleaseNotes;
        public List<ConflictItem> PreloadedConflicts;
        public string PreloadedDnsSummary;
        public string PreloadedDnsPresetId;
        public StatusInfo PreloadedStatus;
        public List<ZapretVersionInfo> PreloadedVersions;
        public DiscordVoiceEndpointInfo PreloadedVoiceEndpoint;
    }

    public sealed class StartupSplashForm : Form
    {
        readonly StartupBootResult result = new StartupBootResult();
        readonly System.Windows.Forms.Timer animTimer;
        readonly Stopwatch clock = new Stopwatch();
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        readonly Bitmap logoBmp;
        readonly float dpiScale;

        string targetLine = "init core/";
        Color lineColor;
        long lineStartMs;
        double bootProgress = 0.08;
        double smoothProgress = 0.08;
        bool fadingOut;
        long fadeStartMs;
        bool bootStarted;
        bool ctsDisposed;

        public StartupBootResult Result { get { return result; } }

        public StartupSplashForm()
        {
            ThemePalette p = Theme.Current;
            lineColor = p.TextSecondary;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Opacity = 0.0;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            try { Icon = AppIcons.GetAppIcon(); } catch { }

            dpiScale = Theme.GetDpiFactor(this);
            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);
            ClientSize = new Size(sc(420), sc(268));
            BackColor = p.BgMain;

            logoBmp = AppIcons.GetBrandBitmap(Math.Max(64, sc(76)));

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += OnAnimTick;

            HandleCreated += delegate { Theme.ApplyTitleBar(this, p); };
            Shown += delegate
            {
                if (bootStarted) return;
                bootStarted = true;
                clock.Start();
                lineStartMs = 0;
                animTimer.Start();
                RunBootSequenceAsync();
            };
        }

        void SetStep(string text, Color color, double targetProgress, bool resetAnim = true)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) return;
                    targetLine = text ?? "";
                    lineColor = color;
                    if (resetAnim) lineStartMs = clock.ElapsedMilliseconds;
                    bootProgress = Math.Max(bootProgress, Math.Min(1.0, targetProgress));
                    Invalidate();
                });
            }
            catch { }
        }

        async void RunBootSequenceAsync()
        {
            ThemePalette p = Theme.Current;
            CancellationToken token = cts.Token;

            Task<bool> hasVerTask = Task.Run(() => Zapret.HasActiveVersion, token);
            Task<List<ConflictItem>> conflictsTask = Task.Run(() => ConflictDetector.Scan(), token);
            Task<(string Summary, string PresetId)> dnsTask = Task.Run(() =>
            {
                string id;
                string s = DnsManager.GetCurrentDnsSummary(out id);
                return (s, id);
            }, token);
            Task<DiscordVoiceEndpointInfo> voiceTask = Task.Run(() => SmartWatchdog.FindRecentDiscordVoiceEndpoint(), token);
            Task<StatusInfo> statusTask = hasVerTask.ContinueWith(_ => Zapret.GetStatus(), token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            Task<List<ZapretVersionInfo>> versionsTask = hasVerTask.ContinueWith(_ => VersionManager.ListVersions(), token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            Task warmupTask = hasVerTask.ContinueWith(_ =>
            {
                PresetManager.GetAll();
                StrategyStats.Get(Settings.Get("LastStrategy", ""));
            }, token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

            try
            {
                SetStep("init core/", p.TextSecondary, 0.16);
                await Task.Delay(150, token).ConfigureAwait(false);

                bool autoUpd = Settings.GetBool("SelfAutoUpdate", true);
                if (autoUpd)
                {
                    SetStep("check update zapretmanager/", p.TextSecondary, 0.28);
                    long t0 = clock.ElapsedMilliseconds;
                    GitHubReleaseInfo pendingRel = null;
                    using (CancellationTokenSource updCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        updCts.CancelAfter(5000);
                        try
                        {
                            GitHubReleaseInfo rel = await SelfUpdater.CheckLatestAsync(updCts.Token).ConfigureAwait(false);
                            result.SelfUpdateChecked = true;
                            if (rel != null && !string.IsNullOrEmpty(rel.CleanVersion))
                            {
                                if (VersionManager.CompareVersions(rel.CleanVersion, SelfUpdater.CurrentVersion) == 0 && !string.IsNullOrWhiteSpace(rel.ReleaseNotes))
                                    result.PreloadedCurrentReleaseNotes = rel.ReleaseNotes;
                                if (VersionManager.IsNewerVersion(rel.CleanVersion, SelfUpdater.CurrentVersion))
                                {
                                    result.PreloadedSelfUpdate = rel;
                                    pendingRel = rel;
                                    long waitRem = Math.Max(0, 180 - (clock.ElapsedMilliseconds - t0));
                                    if (waitRem > 0) await Task.Delay((int)waitRem, token).ConfigureAwait(false);
                                    SetStep("update available: " + rel.TagName, p.Accent, 0.36);
                                }
                                else
                                {
                                    long waitRem = Math.Max(0, 180 - (clock.ElapsedMilliseconds - t0));
                                    if (waitRem > 0) await Task.Delay((int)waitRem, token).ConfigureAwait(false);
                                    SetStep("last version installed", p.Success, 0.50);
                                }
                            }
                            else
                            {
                                SetStep("last version installed", p.Success, 0.50);
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            if (token.IsCancellationRequested) throw;
                            SetStep("update check skipped", p.TextMuted, 0.50);
                        }
                        catch
                        {
                            SetStep("update check skipped", p.TextMuted, 0.50);
                        }
                    }

                    if (pendingRel != null && !string.IsNullOrEmpty(pendingRel.ZipDownloadUrl))
                    {
                        await Task.Delay(280, token).ConfigureAwait(false);
                        try
                        {
                            SetStep("download " + pendingRel.TagName + " 0%", p.Accent, 0.40);
                            using (CancellationTokenSource dlCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                            {
                                dlCts.CancelAfter(TimeSpan.FromMinutes(5));
                                int lastPct = 0;
                                bool installShown = false;
                                IProgress<int> dlProgress = new Progress<int>(pct =>
                                {
                                    int clamped = Math.Max(0, Math.Min(100, pct));
                                    if (clamped > lastPct && !installShown)
                                    {
                                        lastPct = clamped;
                                        SetStep("download " + pendingRel.TagName + " " + clamped + "%", p.Accent,
                                            0.40 + (clamped / 100.0) * 0.42, resetAnim: false);
                                    }
                                });
                                Action<string> statusCb = msg =>
                                {
                                    if (!installShown && !string.IsNullOrEmpty(msg) &&
                                        !msg.StartsWith("Скачивание", StringComparison.OrdinalIgnoreCase))
                                    {
                                        installShown = true;
                                        SetStep("install " + pendingRel.TagName + "/", p.Accent, 0.90);
                                    }
                                };

                                await SelfUpdater.DownloadAndStageUpdateAsync(pendingRel, dlProgress, statusCb, dlCts.Token).ConfigureAwait(false);
                                if (!installShown)
                                {
                                    SetStep("install " + pendingRel.TagName + "/", p.Accent, 0.90);
                                    await Task.Delay(220, token).ConfigureAwait(false);
                                }
                                result.UpdateStagedRestartRequired = true;
                                SetStep("restart/", p.Success, 1.0);
                                await Task.Delay(340, token).ConfigureAwait(false);
                                BeginCloseFade();
                                return;
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            if (token.IsCancellationRequested) throw;
                            result.SelfUpdateAutoAttemptFailed = true;
                            Log.Write("Автообновление при запуске превысило таймаут — продолжен запуск текущей версии.", LogKind.Warn);
                            SetStep("update timeout, continuing", p.Warning, 0.50);
                        }
                        catch (Exception ex)
                        {
                            result.SelfUpdateAutoAttemptFailed = true;
                            Log.Write("Автообновление при запуске не удалось: " + ex.Message, LogKind.Warn);
                            SetStep("update failed, continuing", p.Warning, 0.50);
                        }
                    }

                    await Task.Delay(160, token).ConfigureAwait(false);
                }

                SetStep("check zapret core/", p.TextSecondary, 0.64);
                bool hasVer = await hasVerTask.ConfigureAwait(false);
                string verLabel = Zapret.LocalVersion;
                await Task.Delay(130, token).ConfigureAwait(false);
                if (hasVer)
                    SetStep("zapret v" + verLabel + " ready", p.Success, 0.72);
                else
                    SetStep("zapret core not configured", p.Warning, 0.72);
                await Task.Delay(140, token).ConfigureAwait(false);

                SetStep("check VPN", p.TextSecondary, 0.82);
                List<ConflictItem> conflicts = await conflictsTask.ConfigureAwait(false);
                result.PreloadedConflicts = conflicts;
                await Task.Delay(130, token).ConfigureAwait(false);
                if (conflicts.Count == 0)
                    SetStep("no VPN conflicts", p.Success, 0.90);
                else
                    SetStep("VPN conflicts: " + conflicts.Count, p.Warning, 0.90);
                await Task.Delay(140, token).ConfigureAwait(false);

                try
                {
                    var dnsRes = await dnsTask.ConfigureAwait(false);
                    result.PreloadedDnsSummary = dnsRes.Summary;
                    result.PreloadedDnsPresetId = dnsRes.PresetId;
                }
                catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; }
                catch { }

                try
                {
                    result.PreloadedStatus = await statusTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; }
                catch { }

                try
                {
                    result.PreloadedVersions = await versionsTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; }
                catch { }

                try
                {
                    result.PreloadedVoiceEndpoint = await voiceTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; }
                catch { }

                try
                {
                    await warmupTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; }
                catch { }

                SetStep("Start", p.Accent, 1.0);
                await Task.Delay(180, token).ConfigureAwait(false);

                BeginCloseFade();
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                BeginCloseFade();
            }
        }

        void BeginCloseFade()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed || fadingOut) return;
                    fadingOut = true;
                    fadeStartMs = clock.ElapsedMilliseconds;
                });
            }
            catch { }
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed) return;

            smoothProgress += (bootProgress - smoothProgress) * 0.18;
            if (fadingOut)
            {
                double t = Math.Min(1.0, (clock.ElapsedMilliseconds - fadeStartMs) / 140.0);
                Opacity = Math.Max(0.0, 1.0 - t * t);
                if (t >= 1.0)
                {
                    animTimer.Stop();
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
            }
            else if (Opacity < 1.0)
            {
                double u = Math.Min(1.0, clock.ElapsedMilliseconds / 180.0);
                double inv = 1.0 - u;
                Opacity = Math.Min(1.0, 1.0 - inv * inv * inv);
            }
            Invalidate();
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

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(p.BgMain);

            Func<int, int> sc = px => (int)Math.Round(px * dpiScale);
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            long nowMs = clock.ElapsedMilliseconds;

            int haloSize = sc(128);
            Rectangle haloRect = new Rectangle((w - haloSize) / 2, sc(24), haloSize, haloSize);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(haloRect);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    double pulse = 0.5 + 0.5 * Math.Sin(nowMs * 0.005);
                    int alpha = (int)Math.Round((p.IsDark ? 34 : 24) + pulse * 22);
                    pgb.CenterColor = Color.FromArgb(alpha, p.Accent);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, p.Accent) };
                    g.FillEllipse(pgb, haloRect);
                }
            }

            if (logoBmp != null)
            {
                int logoSz = sc(76);
                Rectangle logoRect = new Rectangle((w - logoSz) / 2, sc(50), logoSz, logoSz);
                g.DrawImage(logoBmp, logoRect);
            }

            using (Font fTitle = new Font("Segoe UI Semibold", 13.5f))
                TextRenderer.DrawText(g, "Zapret Manager", fTitle,
                    new Rectangle(sc(20), sc(136), w - sc(40), sc(28)), p.TextPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            using (Font fVer = new Font("Segoe UI", 8.6f))
                TextRenderer.DrawText(g, "v" + SelfUpdater.CurrentVersion, fVer,
                    new Rectangle(sc(20), sc(164), w - sc(40), sc(18)), p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            long lineElapsed = Math.Max(0, nowMs - lineStartMs);
            int charsVisible = Math.Min(targetLine.Length, Math.Max(1, (int)(lineElapsed / 18)));
            string typed = targetLine.Substring(0, charsVisible);
            bool showCursor = (nowMs / 360) % 2 == 0;
            string cliDisplay = "> " + typed + (showCursor ? "_" : " ");

            double transitionT = Math.Min(1.0, lineElapsed / 160.0);
            int slideY = (int)Math.Round((1.0 - transitionT) * sc(6));
            Color animColor = UiAnim.LerpColor(p.BgMain, lineColor, (float)Math.Max(0.25, transitionT));

            Rectangle cliRect = new Rectangle(sc(24), sc(200) + slideY, w - sc(48), sc(28));
            using (Font fCli = new Font("Consolas", 9.6f, FontStyle.Bold))
                TextRenderer.DrawText(g, cliDisplay, fCli, cliRect, animColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            int barH = Math.Max(2, sc(3));
            using (SolidBrush trackBr = new SolidBrush(p.IsDark ? Color.FromArgb(44, 44, 48) : Color.FromArgb(226, 226, 230)))
                g.FillRectangle(trackBr, 0, h - barH, w, barH);
            int barW = Math.Max(0, Math.Min(w, (int)Math.Round(w * smoothProgress)));
            if (barW > 0)
            {
                using (SolidBrush barBr = new SolidBrush(p.Accent))
                    g.FillRectangle(barBr, 0, h - barH, barW, barH);
            }

            using (GraphicsPath borderPath = RoundedRect(new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), 10f * dpiScale))
            using (Pen borderPen = new Pen(p.Border, Math.Max(1f, dpiScale)))
                g.DrawPath(borderPen, borderPath);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (!ctsDisposed)
                {
                    ctsDisposed = true;
                    try { cts.Cancel(); } catch { }
                    try { cts.Dispose(); } catch { }
                }
                if (animTimer != null)
                {
                    animTimer.Stop();
                    animTimer.Dispose();
                }
                if (logoBmp != null) logoBmp.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
