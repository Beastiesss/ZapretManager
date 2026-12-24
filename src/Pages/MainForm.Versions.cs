using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        sealed class VersionListCanvas : Control, ISmoothWheelConsumer
        {
            static readonly Font FontVerName = new Font("Segoe UI Semibold", 10.0f);
            static readonly Font FontVerBadge = new Font("Segoe UI Semibold", 7.9f);
            static readonly Font FontVerPath = new Font("Segoe UI", 8.4f);
            static readonly Font FontVerEmpty = new Font("Segoe UI", 9.3f);

            readonly List<ZapretVersionInfo> items = new List<ZapretVersionInfo>();
            readonly ToolTip tip;
            readonly Dictionary<long, Bitmap> glyphCache = new Dictionary<long, Bitmap>();
            readonly SmoothScrollEngine scroll = new SmoothScrollEngine();
            readonly System.Windows.Forms.Timer animTimer;
            readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
            long lastTicks;

            int selectedIdx = -1;
            int hoveredRow = -1;
            int hoveredBtn;
            string lastTip = "";

            public event Action<ZapretVersionInfo> ActivateRequested;
            public event Action<ZapretVersionInfo> OpenFolderRequested;
            public event Action<ZapretVersionInfo> ExportRequested;
            public event Action<ZapretVersionInfo> DeleteRequested;

            public ZapretVersionInfo SelectedVersion
            {
                get
                {
                    if (selectedIdx >= 0 && selectedIdx < items.Count) return items[selectedIdx];
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (items[i] != null && items[i].IsActive) return items[i];
                    }
                    return items.Count > 0 ? items[0] : null;
                }
            }

            int Sc(int px) { return Theme.Scale(this, px); }
            int RowH { get { return Sc(68); } }
            int RowGap { get { return Sc(7); } }
            int SbTrackW { get { return Sc(10); } }
            int TotalH { get { return items.Count == 0 ? 0 : (items.Count * RowH + Math.Max(0, items.Count - 1) * RowGap + Sc(8)); } }
            bool HasSb { get { return scroll.HasScrollbar; } }
            int ContentRight { get { return HasSb ? (ClientSize.Width - SbTrackW - Sc(4)) : (ClientSize.Width - Sc(2)); } }
            int ScrollY { get { return (int)Math.Round(scroll.CurrentY); } }

            public VersionListCanvas()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                TabStop = true;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.Selectable, true);
                tip = new ToolTip { InitialDelay = 200, ReshowDelay = 80, AutoPopDelay = 5000 };
                animTimer = new System.Windows.Forms.Timer { Interval = 16 };
                animTimer.Tick += delegate { StepAnim(); };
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
                Invalidate();
                if (!active) { animTimer.Stop(); clock.Stop(); }
            }

            public void SetVersions(IList<ZapretVersionInfo> list)
            {
                string prevPath = (selectedIdx >= 0 && selectedIdx < items.Count && items[selectedIdx] != null)
                    ? items[selectedIdx].Path
                    : null;
                items.Clear();
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] != null) items.Add(list[i]);
                    }
                }
                selectedIdx = -1;
                if (!string.IsNullOrEmpty(prevPath))
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (string.Equals(items[i].Path, prevPath, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedIdx = i;
                            break;
                        }
                    }
                }
                if (selectedIdx < 0 && items.Count > 0)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (items[i].IsActive) { selectedIdx = i; break; }
                    }
                    if (selectedIdx < 0) selectedIdx = 0;
                }
                scroll.SetBounds(TotalH, ClientSize.Height, clampImmediate: true);
                hoveredRow = -1;
                hoveredBtn = 0;
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = Theme.Current.BgCard;
                ClearGlyphCache();
                Invalidate();
            }

            void ClearGlyphCache()
            {
                foreach (Bitmap bmp in glyphCache.Values)
                {
                    if (bmp != null) bmp.Dispose();
                }
                glyphCache.Clear();
            }

            Bitmap GetGlyph(GlyphKind kind, int size, Color col)
            {
                long key = (((long)(int)kind) << 40) | (((long)size) << 32) | (uint)col.ToArgb();
                Bitmap bmp;
                if (!glyphCache.TryGetValue(key, out bmp))
                {
                    bmp = AppIcons.RenderGlyph(kind, size, col);
                    glyphCache[key] = bmp;
                }
                return bmp;
            }

            static string PluralStrategies(int n)
            {
                int mod100 = Math.Abs(n) % 100;
                int mod10 = mod100 % 10;
                if (mod100 >= 11 && mod100 <= 19) return n + " стратегий";
                if (mod10 == 1) return n + " стратегия";
                if (mod10 >= 2 && mod10 <= 4) return n + " стратегии";
                return n + " стратегий";
            }

            void GetRowRects(int idx, out Rectangle card, out Rectangle btnAct, out Rectangle btnDir, out Rectangle btnExp, out Rectangle btnDel)
            {
                int y = idx * (RowH + RowGap) - ScrollY + Sc(4);
                int w = Math.Max(Sc(300), ContentRight);
                card = new Rectangle(0, y, w, RowH);

                int btnSz = Sc(34);
                int gap = Sc(6);
                int by = card.Y + (card.Height - btnSz) / 2;
                int xDel = card.Right - Sc(12) - btnSz;
                int xExp = xDel - gap - btnSz;
                int xDir = xExp - gap - btnSz;
                int xAct = xDir - gap - btnSz;

                btnDel = new Rectangle(xDel, by, btnSz, btnSz);
                btnExp = new Rectangle(xExp, by, btnSz, btnSz);
                btnDir = new Rectangle(xDir, by, btnSz, btnSz);
                btnAct = new Rectangle(xAct, by, btnSz, btnSz);
            }

            int HitTest(Point pt, out int btn)
            {
                btn = 0;
                if (pt.X > ContentRight) return -1;
                int docY = pt.Y + ScrollY - Sc(4);
                if (docY < 0) return -1;
                int idx = docY / (RowH + RowGap);
                if (idx < 0 || idx >= items.Count) return -1;

                Rectangle card, bAct, bDir, bExp, bDel;
                GetRowRects(idx, out card, out bAct, out bDir, out bExp, out bDel);
                if (!card.Contains(pt)) return -1;

                if (bAct.Contains(pt)) btn = 1;
                else if (bDir.Contains(pt)) btn = 2;
                else if (bExp.Contains(pt)) btn = 3;
                else if (bDel.Contains(pt)) btn = 4;
                return idx;
            }

            void SetTip(string text)
            {
                string t = text ?? "";
                if (lastTip == t) return;
                lastTip = t;
                tip.SetToolTip(this, t);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (scroll.HasScrollbar)
                {
                    scroll.AddWheelDelta(e.Delta, RowH + RowGap);
                    EnsureAnim();
                }
                base.OnMouseWheel(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                float dpi = Theme.GetDpiFactor(this);
                if (scroll.Dragging)
                {
                    scroll.DragMove(e.Y, ClientSize.Height, dpi);
                    Invalidate();
                    return;
                }

                bool overSb = scroll.HitTestScrollbarArea(e.Location, ClientSize.Width, ClientSize.Height, dpi);
                if (overSb != scroll.Hovering)
                {
                    scroll.Hovering = overSb;
                    EnsureAnim();
                }
                int btn = 0;
                int idx = overSb ? -1 : HitTest(e.Location, out btn);
                if (idx != hoveredRow || btn != hoveredBtn)
                {
                    hoveredRow = idx;
                    hoveredBtn = btn;

                    if (overSb)
                    {
                        Cursor = Cursors.Hand;
                        SetTip("");
                    }
                    else if (idx >= 0 && idx < items.Count)
                    {
                        ZapretVersionInfo v = items[idx];
                        if (btn == 1)
                        {
                            Cursor = v.IsActive ? Cursors.Default : Cursors.Hand;
                            SetTip(v.IsActive ? "Активная сборка" : "Сделать активной");
                        }
                        else if (btn == 2)
                        {
                            Cursor = Cursors.Hand;
                            SetTip("Открыть папку сборки");
                        }
                        else if (btn == 3)
                        {
                            Cursor = Cursors.Hand;
                            SetTip("Экспортировать сборку в .zip");
                        }
                        else if (btn == 4)
                        {
                            Cursor = v.IsLocalAdjacent ? Cursors.No : Cursors.Hand;
                            SetTip(v.IsLocalAdjacent
                                ? "Локальную папку рядом с ZapretManager.exe нельзя удалить из программы"
                                : "Удалить сборку");
                        }
                        else
                        {
                            Cursor = Cursors.Default;
                            SetTip("");
                        }
                    }
                    else
                    {
                        Cursor = Cursors.Default;
                        SetTip("");
                    }
                    Invalidate();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                Focus();

                float dpi = Theme.GetDpiFactor(this);
                if (scroll.HitTestScrollbarArea(e.Location, ClientSize.Width, ClientSize.Height, dpi))
                {
                    Rectangle thumb = scroll.GetThumbRect(ClientSize.Width, ClientSize.Height, dpi);
                    if (thumb.Contains(e.Location))
                    {
                        scroll.BeginDrag(e.Y);
                        Capture = true;
                    }
                    else
                    {
                        scroll.JumpToTrackPoint(e.Y, ClientSize.Height, dpi);
                        EnsureAnim();
                    }
                    return;
                }

                int btn;
                int idx = HitTest(e.Location, out btn);
                if (idx < 0 || idx >= items.Count) return;

                selectedIdx = idx;
                ZapretVersionInfo v = items[idx];
                if (btn == 1)
                {
                    if (!v.IsActive && ActivateRequested != null) ActivateRequested(v);
                }
                else if (btn == 2)
                {
                    if (OpenFolderRequested != null) OpenFolderRequested(v);
                }
                else if (btn == 3)
                {
                    if (ExportRequested != null) ExportRequested(v);
                }
                else if (btn == 4)
                {
                    if (DeleteRequested != null) DeleteRequested(v);
                }
                Invalidate();
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (scroll.Dragging)
                {
                    scroll.EndDrag();
                    Capture = false;
                    EnsureAnim();
                }
                base.OnMouseUp(e);
            }

            protected override void OnDoubleClick(EventArgs e)
            {
                Point local = PointToClient(Control.MousePosition);
                int btn;
                int idx = HitTest(local, out btn);
                if (idx >= 0 && idx < items.Count && btn == 0)
                {
                    ZapretVersionInfo v = items[idx];
                    if (!v.IsActive && ActivateRequested != null) ActivateRequested(v);
                }
                base.OnDoubleClick(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (!scroll.Dragging)
                {
                    hoveredRow = -1;
                    hoveredBtn = 0;
                    if (scroll.Hovering) { scroll.Hovering = false; EnsureAnim(); }
                    Cursor = Cursors.Default;
                    SetTip("");
                    Invalidate();
                }
                base.OnMouseLeave(e);
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                scroll.SetBounds(TotalH, ClientSize.Height, clampImmediate: true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(p.BgCard);

                if (items.Count == 0)
                {
                    TextRenderer.DrawText(g,
                        "Установленных сборок Zapret пока нет.\nНажмите «Обновить с GitHub» выше или добавьте архив .zip.",
                        FontVerEmpty,
                        new Rectangle(Sc(12), Sc(20), Math.Max(100, ClientSize.Width - Sc(24)), Sc(68)),
                        p.TextSecondary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                    return;
                }

                SmoothingMode prevS = g.SmoothingMode;
                PixelOffsetMode prevO = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                int first = Math.Max(0, (ScrollY - Sc(4)) / (RowH + RowGap));
                int last = Math.Min(items.Count - 1, (ScrollY + ClientSize.Height + RowGap) / (RowH + RowGap));
                int gSz = Math.Max(14, Sc(17));

                for (int i = first; i <= last; i++)
                {
                    ZapretVersionInfo v = items[i];
                    Rectangle card, bAct, bDir, bExp, bDel;
                    GetRowRects(i, out card, out bAct, out bDir, out bExp, out bDel);

                    bool isActive = v.IsActive;
                    bool isHov = i == hoveredRow;
                    bool isSel = i == selectedIdx;

                    Color fill = isActive
                        ? UiAnim.LerpColor(p.BgInput, p.Success, p.IsDark ? 0.11f : 0.08f)
                        : (isHov ? p.BgHover : (isSel ? UiAnim.LerpColor(p.BgInput, p.BgSelected, 0.45f) : p.BgInput));
                    Color border = isActive
                        ? UiAnim.LerpColor(p.Border, p.Success, 0.58f)
                        : (isHov ? UiAnim.LerpColor(p.Border, p.Accent, 0.45f) : p.Border);

                    RectangleF rf = new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f);
                    using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Sc(8)))
                    {
                        using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                        if (isActive)
                        {
                            GraphicsState gs = g.Save();
                            g.SetClip(gp, CombineMode.Intersect);
                            using (SolidBrush stripe = new SolidBrush(p.Success))
                                g.FillRectangle(stripe, card.X, card.Y, Sc(4), card.Height);
                            g.Restore(gs);
                        }
                        using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, gp);
                    }

                    int leftX = card.X + Sc(14);
                    int maxTextW = Math.Max(Sc(100), bAct.Left - leftX - Sc(14));

                    string titleText = v.DisplayName ?? ("zapret " + v.Version);
                    string actText = "Активна";
                    string stratBadge = PluralStrategies(v.StrategyCount);
                    Size asz = TextRenderer.MeasureText(g, actText, FontVerBadge);
                    Size ssz = TextRenderer.MeasureText(g, stratBadge, FontVerBadge);
                    int actBadgeW = isActive ? (asz.Width + Sc(14) + Sc(6)) : 0;
                    int stratBadgeW = ssz.Width + Sc(14);
                    int maxTitleW = Math.Max(Sc(80), maxTextW - actBadgeW - stratBadgeW - Sc(10));
                    Size titleSz = TextRenderer.MeasureText(g, titleText, FontVerName, new Size(int.MaxValue, Sc(24)), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    int titleW = Math.Min(maxTitleW, titleSz.Width + Sc(4));
                    int topLineY = card.Y + Sc(11);
                    TextRenderer.DrawText(g, titleText, FontVerName,
                        new Rectangle(leftX, topLineY, titleW, Sc(23)),
                        p.TextPrimary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                    int bx = leftX + titleW + Sc(8);
                    if (isActive && bx + asz.Width + Sc(12) <= leftX + maxTextW)
                    {
                        Rectangle ab = new Rectangle(bx, topLineY + Sc(2), asz.Width + Sc(12), Sc(19));
                        using (GraphicsPath ap = Theme.CreateRoundedPath(ab, Sc(5)))
                        {
                            using (SolidBrush abr = new SolidBrush(Color.FromArgb(30, p.Success))) g.FillPath(abr, ap);
                            using (Pen apen = new Pen(Color.FromArgb(120, p.Success), 1f)) g.DrawPath(apen, ap);
                        }
                        TextRenderer.DrawText(g, actText, FontVerBadge, ab, p.Success,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        bx = ab.Right + Sc(6);
                    }

                    if (bx + ssz.Width + Sc(12) <= leftX + maxTextW)
                    {
                        Rectangle sb = new Rectangle(bx, topLineY + Sc(2), ssz.Width + Sc(12), Sc(19));
                        using (GraphicsPath sp = Theme.CreateRoundedPath(sb, Sc(5)))
                        {
                            using (SolidBrush sbr = new SolidBrush(p.IsDark ? Color.FromArgb(38, 255, 255, 255) : Color.FromArgb(18, 0, 0, 0)))
                                g.FillPath(sbr, sp);
                            using (Pen spen = new Pen(p.Border, 1f)) g.DrawPath(spen, sp);
                        }
                        TextRenderer.DrawText(g, stratBadge, FontVerBadge, sb, p.TextSecondary,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }

                    TextRenderer.DrawText(g, v.Path ?? "", FontVerPath,
                        new Rectangle(leftX, card.Y + Sc(37), maxTextW, Sc(20)),
                        p.TextMuted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                    bool hovAct = isHov && hoveredBtn == 1;
                    bool hovDir = isHov && hoveredBtn == 2;
                    bool hovExp = isHov && hoveredBtn == 3;
                    bool hovDel = isHov && hoveredBtn == 4;

                    Color actFill = isActive
                        ? Color.FromArgb(p.IsDark ? 42 : 30, p.Success)
                        : (hovAct ? Color.FromArgb(36, p.Accent) : Theme.SecondaryButtonFill(p));
                    Color actBd = isActive
                        ? p.Success
                        : (hovAct ? p.Accent : Theme.SecondaryButtonBorder(p));
                    Color actCol = isActive ? p.Success : (hovAct ? p.Accent : p.TextSecondary);
                    DrawIconButton(g, bAct, actFill, actBd, GetGlyph(isActive ? GlyphKind.Check : GlyphKind.Circle, gSz, actCol));

                    Color dirFill = hovDir ? Color.FromArgb(36, p.Accent) : Theme.SecondaryButtonFill(p);
                    Color dirBd = hovDir ? p.Accent : Theme.SecondaryButtonBorder(p);
                    Color dirCol = hovDir ? p.Accent : p.TextSecondary;
                    DrawIconButton(g, bDir, dirFill, dirBd, GetGlyph(GlyphKind.Folder, gSz, dirCol));

                    Color expFill = hovExp ? Color.FromArgb(36, p.Accent) : Theme.SecondaryButtonFill(p);
                    Color expBd = hovExp ? p.Accent : Theme.SecondaryButtonBorder(p);
                    Color expCol = hovExp ? p.Accent : p.TextSecondary;
                    DrawIconButton(g, bExp, expFill, expBd, GetGlyph(GlyphKind.Upload, gSz, expCol));

                    if (v.IsLocalAdjacent)
                    {
                        DrawIconButton(g, bDel, Theme.DisabledButtonFill(p), Theme.DisabledButtonBorder(p),
                            GetGlyph(GlyphKind.Trash, gSz, p.TextMuted));
                    }
                    else
                    {
                        Color delFill = hovDel ? p.Danger : UiAnim.LerpColor(p.BgCard, p.Danger, p.IsDark ? 0.14f : 0.08f);
                        Color delBd = hovDel ? p.Danger : UiAnim.LerpColor(p.Border, p.Danger, 0.52f);
                        Color delCol = hovDel ? Color.White : p.Danger;
                        DrawIconButton(g, bDel, delFill, delBd, GetGlyph(GlyphKind.Trash, gSz, delCol));
                    }
                }

                if (HasSb)
                    scroll.DrawScrollbar(g, ClientSize.Width, ClientSize.Height, Theme.GetDpiFactor(this), p);

                g.SmoothingMode = prevS;
                g.PixelOffsetMode = prevO;
            }

            void DrawIconButton(Graphics g, Rectangle r, Color fill, Color border, Bitmap glyph)
            {
                RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Sc(7)))
                {
                    using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, gp);
                }
                if (glyph != null)
                    g.DrawImage(glyph, r.X + (r.Width - glyph.Width) / 2, r.Y + (r.Height - glyph.Height) / 2, glyph.Width, glyph.Height);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    animTimer.Stop();
                    animTimer.Dispose();
                    tip.Dispose();
                    ClearGlyphCache();
                }
                base.Dispose(disposing);
            }
        }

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

            lblFlowsealUpdateBadge = RegisterSecondary(new Label
            {
                Text = Zapret.HasActiveVersion ? ("Активная: " + Zapret.LocalVersion) : "Версия не установлена",
                Font = new Font("Segoe UI Semibold", 8.4f),
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                TextAlign = ContentAlignment.MiddleRight
            });
            topCard.Controls.Add(lblFlowsealUpdateBadge);
            topCard.Resize += delegate
            {
                if (lblFlowsealUpdateBadge != null && !lblFlowsealUpdateBadge.IsDisposed)
                {
                    lblFlowsealUpdateBadge.Location = new Point(
                        Math.Max(S(380), topCard.ClientSize.Width - lblFlowsealUpdateBadge.PreferredWidth - S(16)),
                        S(14));
                }
            };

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
                WrapContents = false
            };

            btnVerAutoUpdate = RegisterButton(Theme.CreateButton("Обновить с GitHub", primary: true));
            btnVerAutoUpdate.Width = 186;
            btnVerAutoUpdate.Margin = new Padding(0, 0, 8, 0);
            if (btnVerAutoUpdate is ModernButton mbVerUpd) mbVerUpd.LeadingGlyph = GlyphKind.Download;
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnVerAutoUpdate, "Скачать и установить официальную сборку zapret-discord-youtube (Flowseal) напрямую с GitHub");
            btnVerAutoUpdate.Click += delegate { RunGitHubAutoUpdate(); };

            btnVerAddArchive = RegisterButton(Theme.CreateButton("Импортировать версию"));
            btnVerAddArchive.Width = 192;
            btnVerAddArchive.Margin = new Padding(0, 0, 8, 0);
            if (btnVerAddArchive is ModernButton mbVerArc) mbVerArc.LeadingGlyph = GlyphKind.Download;
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnVerAddArchive, "Импортировать версию Zapret из архива (.zip, .rar, .7z)");
            btnVerAddArchive.Click += delegate { AddVersionFromArchive(); };

            btnVerAddFolder = RegisterButton(Theme.CreateButton("Добавить папку"));
            btnVerAddFolder.Width = 158;
            btnVerAddFolder.Margin = new Padding(0, 0, 8, 0);
            if (btnVerAddFolder is ModernButton mbVerDir) mbVerDir.LeadingGlyph = GlyphKind.FolderPlus;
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
                Text = "Кнопка «Обновить с GitHub» скачивает официальный релиз сборки Flowseal напрямую с GitHub.",
                Location = new Point(14, 112),
                Size = new Size(740, 22),
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 8.5f)
            });
            topCard.Controls.Add(pbUpdate);
            topCard.Controls.Add(lblUpdateStatus);
            topCard.Resize += delegate
            {
                int w = Math.Max(S(200), topCard.ClientSize.Width - S(28));
                btnRow.Width = w;
                int leftX = pbUpdate.Visible ? S(264) : S(14);
                lblUpdateStatus.Location = new Point(leftX, S(112));
                lblUpdateStatus.Width = Math.Max(S(120), topCard.ClientSize.Width - leftX - S(14));
            };

            Panel spacerVer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent };
            Panel bottomCard = RegisterCard(Theme.CreateCard(14));
            bottomCard.Dock = DockStyle.Fill;

            Panel listHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(0, 0, 0, 6),
                BackColor = Color.Transparent
            };
            Label lblVerListHead = RegisterPrimary(new Label
            {
                Text = "Установленные сборки",
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(0, 4),
                AutoSize = true
            });
            btnVerRefresh = RegisterButton(Theme.CreateButton("Обновить список"));
            btnVerRefresh.Size = new Size(158, 28);
            btnVerRefresh.Font = new Font("Segoe UI Semibold", 8.3f);
            if (btnVerRefresh is ModernButton mbVerRef) mbVerRef.LeadingGlyph = GlyphKind.Refresh;
            btnVerRefresh.Click += delegate { RefreshVersionsList(); };
            listHeader.Controls.Add(lblVerListHead);
            listHeader.Controls.Add(btnVerRefresh);
            listHeader.Resize += delegate
            {
                btnVerRefresh.Location = new Point(Math.Max(S(200), listHeader.ClientSize.Width - btnVerRefresh.Width), 0);
            };

            versionListCanvas = new VersionListCanvas
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Current.BgCard
            };
            versionListCanvas.ActivateRequested += delegate(ZapretVersionInfo v) { ActivateVersion(v); };
            versionListCanvas.OpenFolderRequested += delegate(ZapretVersionInfo v) { if (v != null) OpenDir(v.Path); };
            versionListCanvas.ExportRequested += delegate(ZapretVersionInfo v) { ExportVersionToZip(v); };
            versionListCanvas.DeleteRequested += delegate(ZapretVersionInfo v) { DeleteVersion(v); };

            bottomCard.Controls.Add(versionListCanvas);
            bottomCard.Controls.Add(listHeader);

            page.Controls.Add(bottomCard);
            page.Controls.Add(spacerVer);
            page.Controls.Add(topCard);
            return page;
        }

        void RefreshVersionsList(List<ZapretVersionInfo> preloaded = null)
        {
            if (versionListCanvas == null) return;
            List<ZapretVersionInfo> list = preloaded ?? VersionManager.ListVersions();
            versionListCanvas.SetVersions(list);

            if (lblFlowsealUpdateBadge != null && !lblFlowsealUpdateBadge.IsDisposed)
            {
                lblFlowsealUpdateBadge.Text = Zapret.HasActiveVersion
                    ? ("Активная сборка: " + Zapret.LocalVersion)
                    : "Версия не установлена";
                lblFlowsealUpdateBadge.ForeColor = Zapret.HasActiveVersion ? Theme.Current.Success : Theme.Current.Warning;
                if (lblFlowsealUpdateBadge.Parent != null)
                {
                    lblFlowsealUpdateBadge.Location = new Point(
                        Math.Max(S(380), lblFlowsealUpdateBadge.Parent.ClientSize.Width - lblFlowsealUpdateBadge.PreferredWidth - S(16)),
                        S(14));
                }
            }
            RefreshCompareVersionCombo(list);
        }

        void ActivateVersion(ZapretVersionInfo v)
        {
            if (v == null) { Warn("Выберите версию в списке."); return; }
            if (busy || compareCts != null || updateCts != null)
            {
                Warn("Дождитесь завершения текущей операции или тестирования перед сменой версии.");
                return;
            }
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

        void DeleteVersion(ZapretVersionInfo v)
        {
            if (v == null) { Warn("Выберите версию для удаления."); return; }
            if (busy || compareCts != null || updateCts != null)
            {
                Warn("Дождитесь завершения текущей операции перед удалением версии.");
                return;
            }
            if (v.IsLocalAdjacent)
            {
                Warn("Локальную папку рядом с ZapretManager.exe нельзя удалить из программы.");
                return;
            }
            if (v.IsActive && Zapret.IsWinwsRunning())
            {
                Warn("Нельзя удалить активную версию, пока запущен обход. Сначала остановите обход.");
                return;
            }
            if (!Confirm("Удалить версию «" + v.DisplayName + "»?\n" + v.Path)) return;
            if (VersionManager.DeleteVersion(v))
            {
                LoadAllUiState();
                RefreshStatus();
                Notify("Версия удалена: " + v.DisplayName, ToastKind.Info);
            }
            else
            {
                Warn("Не удалось удалить папку версии — возможно, файлы заняты другим процессом.");
            }
        }

        void AddVersionFromArchive()
        {
            if (busy || compareCts != null || updateCts != null)
            {
                Warn("Дождитесь завершения текущей операции перед импортом версии.");
                return;
            }
            using (OpenFileDialog d = new OpenFileDialog
            {
                Title = "Выберите скачанный архив zapret-discord-youtube",
                Filter = "Архивы (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|Все файлы (*.*)|*.*"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string file = d.FileName;
                btnVerAddArchive.Enabled = false;
                btnVerAddFolder.Enabled = false;
                lblUpdateStatus.Text = "Импорт архива…";
                Task.Run(delegate
                {
                    try
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromArchive(file, s => BeginUi(() => lblUpdateStatus.Text = s));
                        BeginUi(delegate
                        {
                            VersionManager.SelectVersion(v);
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
                    finally
                    {
                        BeginUi(delegate
                        {
                            if (btnVerAddArchive != null && !btnVerAddArchive.IsDisposed) btnVerAddArchive.Enabled = true;
                            if (btnVerAddFolder != null && !btnVerAddFolder.IsDisposed) btnVerAddFolder.Enabled = true;
                        });
                    }
                });
            }
        }

        void AddVersionFromFolder()
        {
            if (busy || compareCts != null || updateCts != null)
            {
                Warn("Дождитесь завершения текущей операции перед добавлением папки.");
                return;
            }
            using (FolderBrowserDialog d = new FolderBrowserDialog
            {
                Description = "Выберите распакованную папку zapret-discord-youtube"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(d.SelectedPath)) return;
                string dir = d.SelectedPath;
                btnVerAddArchive.Enabled = false;
                btnVerAddFolder.Enabled = false;
                Task.Run(delegate
                {
                    try
                    {
                        ZapretVersionInfo v = VersionManager.ImportFromFolder(dir, copyToManaged: true);
                        BeginUi(delegate
                        {
                            VersionManager.SelectVersion(v);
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
                    finally
                    {
                        BeginUi(delegate
                        {
                            if (btnVerAddArchive != null && !btnVerAddArchive.IsDisposed) btnVerAddArchive.Enabled = true;
                            if (btnVerAddFolder != null && !btnVerAddFolder.IsDisposed) btnVerAddFolder.Enabled = true;
                        });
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
            lblUpdateStatus.Location = new Point(S(264), S(112));
            if (lblUpdateStatus.Parent != null)
                lblUpdateStatus.Width = Math.Max(S(120), lblUpdateStatus.Parent.ClientSize.Width - S(278));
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
                        if (IsDisposed || !IsHandleCreated) return;
                        try
                        {
                            Invoke((Action)delegate
                            {
                                if (IsDisposed) return;
                                reinstall = Confirm("У вас уже установлена актуальная версия (" + Zapret.LocalVersion + ").\nВсё равно скачать и переустановить " + rel.TagName + "?");
                            });
                        }
                        catch { return; }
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
                        Warn("Не удалось выполнить автообновление:\n\n" + ex.Message + "\n\nВы можете скачать .zip вручную по ссылке Flowseal выше и нажать «Импортировать версию».");
                    });
                }
                finally
                {
                    BeginUi(delegate
                    {
                        if (updateCts != null) { updateCts.Dispose(); updateCts = null; }
                        btnVerAutoUpdate.Enabled = true;
                        pbUpdate.Visible = false;
                        lblUpdateStatus.Location = new Point(S(14), S(112));
                        if (lblUpdateStatus.Parent != null)
                            lblUpdateStatus.Width = Math.Max(S(120), lblUpdateStatus.Parent.ClientSize.Width - S(28));
                    });
                }
            });
        }

        void ExportVersionToZip(ZapretVersionInfo v)
        {
            if (v == null || string.IsNullOrWhiteSpace(v.Path) || !Directory.Exists(v.Path))
            {
                Warn("Папка выбранной сборки не найдена.");
                return;
            }

            string rawName = string.IsNullOrWhiteSpace(v.Version) ? (v.DisplayName ?? "version") : v.Version;
            foreach (char bad in Path.GetInvalidFileNameChars())
                rawName = rawName.Replace(bad, '_');
            string defaultFile = "zapret-" + rawName.Trim() + ".zip";

            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "Экспорт сборки Zapret",
                Filter = "ZIP-архив (*.zip)|*.zip",
                FileName = defaultFile
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                string destFile = sfd.FileName;
                if (lblUpdateStatus != null && !lblUpdateStatus.IsDisposed)
                    lblUpdateStatus.Text = "Архивирование сборки «" + v.DisplayName + "»…";

                Task.Run(delegate
                {
                    string tmp = destFile + ".tmp";
                    try
                    {
                        if (File.Exists(tmp)) File.Delete(tmp);
                        ZipFile.CreateFromDirectory(v.Path, tmp, CompressionLevel.Optimal, includeBaseDirectory: false);
                        if (File.Exists(destFile)) File.Delete(destFile);
                        File.Move(tmp, destFile);

                        BeginUi(delegate
                        {
                            if (lblUpdateStatus != null && !lblUpdateStatus.IsDisposed)
                                lblUpdateStatus.Text = "Сборка экспортирована: " + Path.GetFileName(destFile);
                            Notify("Сборка экспортирована: " + Path.GetFileName(destFile), ToastKind.Success);
                        });
                    }
                    catch (Exception ex)
                    {
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                        BeginUi(delegate
                        {
                            if (lblUpdateStatus != null && !lblUpdateStatus.IsDisposed)
                                lblUpdateStatus.Text = "Ошибка экспорта сборки: " + ex.Message;
                            Warn("Не удалось экспортировать сборку:\n\n" + ex.Message);
                        });
                    }
                });
            }
        }
    }
}
