using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public static class ConfigDrumMath
    {
        public static float ComputeDrumItemOpacity(float itemCenterY, float viewHeight, float fadeBandPx)
        {
            if (viewHeight <= 1f || fadeBandPx <= 1f) return 1f;
            float distTop = itemCenterY;
            float distBot = viewHeight - itemCenterY;
            float edgeDist = Math.Min(distTop, distBot);
            if (edgeDist >= fadeBandPx) return 1f;
            if (edgeDist <= 0f) return 0f;
            float t = edgeDist / fadeBandPx;
            return t * t * (3f - 2f * t);
        }

        public static float ComputeMaxScroll(int itemCount, int rowHeight, int visibleHeight, int topPeekPx)
        {
            if (itemCount <= 0 || rowHeight <= 0) return 0f;
            float total = topPeekPx * 2f + itemCount * (float)rowHeight;
            return Math.Max(0f, total - visibleHeight);
        }
    }

    public sealed partial class MainForm : Form
    {
        static readonly Font FontPresetTitle = new Font("Segoe UI Semibold", 8.8f);
        static readonly Font FontPresetBody = new Font("Segoe UI", 8.4f);
        static readonly Font FontPresetBold = new Font("Segoe UI Semibold", 8.5f);
        static readonly Font FontPresetMini = new Font("Segoe UI Semibold", 7.6f);
        static readonly Font FontStratColHeader = new Font("Segoe UI Semibold", 8.0f);
        static readonly Font FontStratItem = new Font("Segoe UI", 9.0f, FontStyle.Regular);
        static readonly Font FontStratItemBold = new Font("Segoe UI", 9.0f, FontStyle.Bold);
        static readonly Font FontStratMetricSemi = new Font("Segoe UI Semibold", 8.2f);
        static readonly Font FontStratMetricReg = new Font("Segoe UI", 8.2f);
        static readonly Font FontStratUnprov = new Font("Segoe UI", 8.0f);

        sealed class StrategyListCanvas : Control, ISmoothWheelConsumer
        {
            readonly List<string> items = new List<string>();
            readonly SmoothScrollEngine scroll = new SmoothScrollEngine();
            readonly System.Windows.Forms.Timer animTimer;
            readonly Stopwatch clock = new Stopwatch();
            long lastTicks;
            int itemHeight = 25;
            int selectedIndex = -1;
            int updateDepth;

            public List<string> Items { get { return items; } }
            public int ItemHeight
            {
                get { return itemHeight; }
                set { itemHeight = Math.Max(18, value); SyncScrollBounds(); Invalidate(); }
            }
            public int SelectedIndex
            {
                get { return selectedIndex; }
                set
                {
                    int clamped = (value >= 0 && value < items.Count) ? value : -1;
                    if (clamped == selectedIndex) return;
                    selectedIndex = clamped;
                    if (clamped >= 0) EnsureVisible(clamped);
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
            public string SelectedItem
            {
                get { return (selectedIndex >= 0 && selectedIndex < items.Count) ? items[selectedIndex] : null; }
            }
            public int ContentRight
            {
                get { return scroll.HasScrollbar ? Math.Max(60, ClientSize.Width - Theme.Scale(this, 10)) : ClientSize.Width; }
            }

            public event EventHandler SelectedIndexChanged;
            public Action<Graphics, Rectangle, int, string, bool> DrawRow;

            public StrategyListCanvas()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                TabStop = true;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.Selectable, true);

                animTimer = new System.Windows.Forms.Timer { Interval = 16 };
                animTimer.Tick += delegate { StepAnim(); };
            }

            public void BeginUpdate() { updateDepth++; }

            public void EndUpdate()
            {
                if (updateDepth > 0) updateDepth--;
                if (updateDepth == 0)
                {
                    SyncScrollBounds();
                    Invalidate();
                }
            }

            public void SetItems(IList<string> values)
            {
                items.Clear();
                if (values != null)
                {
                    for (int i = 0; i < values.Count; i++)
                    {
                        if (values[i] != null) items.Add(values[i]);
                    }
                }
                if (selectedIndex >= items.Count) selectedIndex = items.Count - 1;
                scroll.Reset();
                if (updateDepth == 0)
                {
                    SyncScrollBounds();
                    Invalidate();
                }
            }

            public int IndexOf(string value)
            {
                return items.IndexOf(value);
            }

            public int IndexFromPoint(Point pt)
            {
                if (pt.X < 0 || pt.X > ContentRight || pt.Y < 0 || pt.Y > ClientSize.Height) return -1;
                int docY = pt.Y + (int)Math.Round(scroll.CurrentY);
                if (docY < 0) return -1;
                int idx = docY / Math.Max(1, itemHeight);
                return (idx >= 0 && idx < items.Count) ? idx : -1;
            }

            public Rectangle GetItemRectangle(int idx)
            {
                int y = idx * itemHeight - (int)Math.Round(scroll.CurrentY);
                return new Rectangle(0, y, ContentRight, itemHeight);
            }

            public void EnsureVisible(int idx)
            {
                if (idx < 0 || idx >= items.Count) return;
                SyncScrollBounds();
                int top = idx * itemHeight;
                int bot = top + itemHeight;
                if (top < scroll.TargetY) scroll.ScrollTo(top, immediate: false);
                else if (bot > scroll.TargetY + ClientSize.Height) scroll.ScrollTo(bot - ClientSize.Height, immediate: false);
                EnsureAnim();
            }

            void SyncScrollBounds()
            {
                scroll.SetBounds(items.Count * itemHeight + Theme.Scale(this, 4), ClientSize.Height, clampImmediate: false);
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
                double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
                lastTicks = now;
                if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 60.0;
                bool active = scroll.Step(dt);
                Invalidate();
                if (!active) { animTimer.Stop(); clock.Stop(); }
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                SyncScrollBounds();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (scroll.HasScrollbar)
                {
                    scroll.AddWheelDelta(e.Delta, itemHeight * 3);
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
                    Cursor = overSb ? Cursors.Hand : Cursors.Default;
                    EnsureAnim();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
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
                    int idx = IndexFromPoint(e.Location);
                    if (idx >= 0) SelectedIndex = idx;
                }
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

            protected override void OnMouseLeave(EventArgs e)
            {
                if (!scroll.Dragging && scroll.Hovering)
                {
                    scroll.Hovering = false;
                    Cursor = Cursors.Default;
                    EnsureAnim();
                }
                base.OnMouseLeave(e);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (items.Count > 0)
                {
                    if (e.KeyCode == Keys.Down)
                    {
                        SelectedIndex = selectedIndex < 0 ? 0 : Math.Min(items.Count - 1, selectedIndex + 1);
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Keys.Up)
                    {
                        SelectedIndex = selectedIndex < 0 ? 0 : Math.Max(0, selectedIndex - 1);
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Keys.PageDown)
                    {
                        scroll.ScrollTo(scroll.TargetY + Math.Max(itemHeight, ClientSize.Height - itemHeight));
                        EnsureAnim();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Keys.PageUp)
                    {
                        scroll.ScrollTo(scroll.TargetY - Math.Max(itemHeight, ClientSize.Height - itemHeight));
                        EnsureAnim();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Keys.Home)
                    {
                        scroll.ScrollTo(0f);
                        EnsureAnim();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Keys.End)
                    {
                        scroll.ScrollTo(scroll.MaxScroll);
                        EnsureAnim();
                        e.Handled = true;
                    }
                }
                base.OnKeyDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(p.BgInput);

                if (items.Count == 0 || DrawRow == null) return;
                float sy = scroll.CurrentY;
                int first = Math.Max(0, (int)Math.Floor(sy / Math.Max(1, itemHeight)));
                int last = Math.Min(items.Count - 1, (int)Math.Ceiling((sy + ClientSize.Height) / Math.Max(1, itemHeight)));
                int rowW = ContentRight;

                for (int i = first; i <= last; i++)
                {
                    int y = i * itemHeight - (int)Math.Round(sy);
                    Rectangle bounds = new Rectangle(0, y, rowW, itemHeight);
                    DrawRow(g, bounds, i, items[i], i == selectedIndex);
                }

                if (scroll.HasScrollbar)
                    scroll.DrawScrollbar(g, ClientSize.Width, ClientSize.Height, Theme.GetDpiFactor(this), p);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    animTimer.Stop();
                    animTimer.Dispose();
                    clock.Stop();
                }
                base.Dispose(disposing);
            }
        }

        sealed class BufferedFlowLayoutPanel : FlowLayoutPanel
        {
            public BufferedFlowLayoutPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        sealed class HappStagePanel : Panel
        {
            public Func<int, int, Bitmap> BuildBackground;
            Bitmap cachedBg;
            string cachedKey = "";
            bool stateRunning;

            public bool StateRunning
            {
                get { return stateRunning; }
                set { if (value != stateRunning) { stateRunning = value; InvalidateBg(); } }
            }

            public HappStagePanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            public void InvalidateBg()
            {
                cachedKey = "";
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 4 || h <= 4) { e.Graphics.Clear(p.BgMain); return; }

                string key = w + "x" + h + "|" + p.Mode + "|" + p.BgMain.ToArgb() + "|" + p.Accent.ToArgb() + "|" + p.IsDark + "|" + stateRunning;
                if (cachedBg == null || cachedKey != key)
                {
                    if (cachedBg != null) { cachedBg.Dispose(); cachedBg = null; }
                    if (BuildBackground != null) cachedBg = BuildBackground(w, h);
                    cachedKey = key;
                }

                if (cachedBg != null) e.Graphics.DrawImageUnscaled(cachedBg, 0, 0);
                else e.Graphics.Clear(p.BgMain);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && cachedBg != null) { cachedBg.Dispose(); cachedBg = null; }
                base.Dispose(disposing);
            }
        }

        sealed class StrategyTriggerPanel : Panel
        {
            public StrategyTriggerPanel()
            {
                DoubleBuffered = true;
                TabStop = false;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }

        sealed class HappModePillPanel : Panel
        {
            public HappModePillPanel()
            {
                DoubleBuffered = true;
                TabStop = false;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }

        sealed class HappSplitButton : Control
        {
            static readonly Font FLabel = new Font("Segoe UI Semibold", 9.2f);
            static readonly Font FChev = new Font("Segoe UI Semibold", 9.0f);
            bool hoverLeft;
            bool hoverRight;
            bool pressLeft;
            bool pressRight;
            bool dropOpen;

            public string LabelText = "Мастер настройки";
            public GlyphKind LeadingGlyph = GlyphKind.RouteSplit;
            public event EventHandler LeftClick;
            public event EventHandler DropClick;

            public bool DropOpen
            {
                get { return dropOpen; }
                set { if (value != dropOpen) { dropOpen = value; Invalidate(); } }
            }

            public HappSplitButton()
            {
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                Size = new Size(280, 42);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            int DropWidth()
            {
                return Theme.Scale(this, 40);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                int splitX = Math.Max(40, Width - DropWidth());
                bool hL = Enabled && e.X < splitX;
                bool hR = Enabled && e.X >= splitX;
                if (hL != hoverLeft || hR != hoverRight)
                {
                    hoverLeft = hL;
                    hoverRight = hR;
                    Invalidate();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                hoverLeft = false;
                hoverRight = false;
                pressLeft = false;
                pressRight = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (Enabled && e.Button == MouseButtons.Left)
                {
                    int splitX = Math.Max(40, Width - DropWidth());
                    pressLeft = e.X < splitX;
                    pressRight = e.X >= splitX;
                    Invalidate();
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool fireL = pressLeft && hoverLeft;
                bool fireR = pressRight && hoverRight;
                pressLeft = false;
                pressRight = false;
                Invalidate();
                if (Enabled && e.Button == MouseButtons.Left)
                {
                    if (fireR && DropClick != null) DropClick(this, EventArgs.Empty);
                    else if (fireL && LeftClick != null) LeftClick(this, EventArgs.Empty);
                }
                base.OnMouseUp(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 12 || h <= 10) return;

                float rad = Math.Min(Theme.Scale(this, 8), h / 2f);
                int dropW = Math.Min(w / 3, DropWidth());
                int splitX = w - dropW;

                Color baseCol = Enabled ? p.Accent : Theme.DisabledButtonFill(p);
                Color leftCol = pressLeft ? UiAnim.LerpColor(baseCol, Color.Black, 0.22f)
                    : (hoverLeft ? UiAnim.LerpColor(baseCol, Color.White, 0.14f) : baseCol);
                Color rightCol = pressRight ? UiAnim.LerpColor(baseCol, Color.Black, 0.25f)
                    : ((hoverRight || dropOpen) ? UiAnim.LerpColor(baseCol, Color.White, 0.18f) : baseCol);
                Color fgCol = Enabled ? p.AccentText : p.TextMuted;

                RectangleF full = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(full, rad))
                {
                    Region prev = g.Clip;
                    g.SetClip(gp);
                    using (SolidBrush lb = new SolidBrush(leftCol))
                        g.FillRectangle(lb, 0, 0, splitX, h);
                    using (SolidBrush rb = new SolidBrush(rightCol))
                        g.FillRectangle(rb, splitX, 0, dropW, h);
                    using (Pen sep = new Pen(Color.FromArgb(Enabled ? 72 : 40, fgCol), 1f))
                        g.DrawLine(sep, splitX + 0.5f, Theme.Scale(this, 8), splitX + 0.5f, h - Theme.Scale(this, 8));
                    g.Clip = prev;
                    prev.Dispose();

                    if (!Enabled)
                    {
                        using (Pen bp = new Pen(Theme.DisabledButtonBorder(p), 1f))
                            g.DrawPath(bp, gp);
                    }
                }

                int iconSz = Theme.Scale(this, 16);
                Size txtSz = TextRenderer.MeasureText(g, LabelText, FLabel, new Size(splitX, h), TextFormatFlags.NoPadding);
                int totalContentW = iconSz + Theme.Scale(this, 8) + txtSz.Width;
                int startX = Math.Max(Theme.Scale(this, 10), (splitX - totalContentW) / 2);
                using (Bitmap bmp = AppIcons.RenderGlyph(LeadingGlyph, iconSz, fgCol))
                {
                    if (bmp != null)
                        g.DrawImage(bmp, new Rectangle(startX, (h - iconSz) / 2, iconSz, iconSz));
                }
                TextRenderer.DrawText(g, LabelText, FLabel,
                    new Rectangle(startX + iconSz + Theme.Scale(this, 8), 0, Math.Max(20, splitX - startX - iconSz - Theme.Scale(this, 12)), h),
                    fgCol, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                string chev = dropOpen ? "▴" : "▾";
                TextRenderer.DrawText(g, chev, FChev, new Rectangle(splitX, 0, dropW, h), fgCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        sealed class HappOrbCaptionPanel : Panel
        {
            public HappOrbCaptionPanel()
            {
                DoubleBuffered = true;
                TabStop = false;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }

        sealed class HappSideOrbButton : Control
        {
            static readonly Font FCap = new Font("Segoe UI", 8.0f);
            readonly Stopwatch animClock = new Stopwatch();
            object pumpToken;
            long lastAnimTicks;
            bool hovered;
            bool pressed;
            bool isSpinning;
            float spinAngle;
            float hoverT;
            float activeT;

            public GlyphKind Glyph = GlyphKind.Refresh;
            public string CaptionText = "";
            public bool RotateGlyphWhenSpinning { get; set; }

            public bool IsSpinning
            {
                get { return isSpinning; }
                set
                {
                    if (value == isSpinning) return;
                    isSpinning = value;
                    if (isSpinning) spinAngle = 0f;
                    EnsureAnim();
                    Invalidate();
                }
            }

            public HappSideOrbButton()
            {
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                Size = new Size(80, 78);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            void EnsureAnim()
            {
                if (IsDisposed || !IsHandleCreated) return;
                if (!animClock.IsRunning) { animClock.Restart(); lastAnimTicks = 0; }
                if (pumpToken == null)
                    pumpToken = HighFreqFramePump.Subscribe(this, StepAnim, 120.0);
            }

            void StopAnim()
            {
                if (pumpToken != null)
                {
                    HighFreqFramePump.Unsubscribe(pumpToken);
                    pumpToken = null;
                }
                animClock.Stop();
            }

            void StepAnim()
            {
                if (IsDisposed || !Visible || UiAnim.IsWindowDragging)
                {
                    StopAnim();
                    return;
                }
                long now = animClock.ElapsedTicks;
                double dt = lastAnimTicks > 0 ? (double)(now - lastAnimTicks) / Stopwatch.Frequency : (1.0 / 120.0);
                lastAnimTicks = now;
                if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 120.0;

                bool keep = false;
                float k = (float)(1.0 - Math.Exp(-14.0 * dt));

                float targetHover = hovered ? 1f : 0f;
                if (Math.Abs(hoverT - targetHover) > 0.01f) { hoverT += (targetHover - hoverT) * k; keep = true; }
                else hoverT = targetHover;

                float targetActive = isSpinning ? 1f : 0f;
                if (Math.Abs(activeT - targetActive) > 0.01f) { activeT += (targetActive - activeT) * k; keep = true; }
                else activeT = targetActive;

                if (isSpinning)
                {
                    spinAngle = (spinAngle + 330f * (float)dt) % 360f;
                    keep = true;
                }

                Invalidate();
                if (!keep) StopAnim();
            }

            protected override void OnVisibleChanged(EventArgs e)
            {
                base.OnVisibleChanged(e);
                if (Visible && (isSpinning || Math.Abs(hoverT - (hovered ? 1f : 0f)) > 0.01f || Math.Abs(activeT - (isSpinning ? 1f : 0f)) > 0.01f))
                    EnsureAnim();
            }

            protected override void OnMouseEnter(EventArgs e) { hovered = true; EnsureAnim(); Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; EnsureAnim(); Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { if (Enabled && e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
            protected override void OnEnabledChanged(EventArgs e) { Cursor = (Enabled || isSpinning) ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Theme.ResolveParentBg(this, p.BgMain));

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 20 || h <= 20) return;

                bool lit = isSpinning || activeT > 0.02f;
                bool activeOrEnabled = Enabled || lit;

                int circleD = Math.Min(Theme.Scale(this, 52), Math.Min(w - Theme.Scale(this, 8), h - Theme.Scale(this, 24)));
                float pulseScale = isSpinning && !RotateGlyphWhenSpinning
                    ? (1f + 0.04f * (float)Math.Sin(spinAngle * Math.PI / 90.0))
                    : 1f;
                float scale = (pressed ? 0.94f : (1f + hoverT * 0.03f)) * pulseScale;
                float drawD = circleD * scale;
                float cx = w * 0.5f;
                float cy = circleD * 0.5f + Theme.Scale(this, 6);
                RectangleF cr = new RectangleF(cx - drawD * 0.5f, cy - drawD * 0.5f, drawD, drawD);

                if (activeT > 0.02f)
                {
                    float haloR = circleD * 0.70f;
                    using (GraphicsPath hp = new GraphicsPath())
                    {
                        hp.AddEllipse(cx - haloR, cy - haloR, haloR * 2f, haloR * 2f);
                        using (PathGradientBrush pgb = new PathGradientBrush(hp))
                        {
                            pgb.CenterColor = Color.FromArgb((int)Math.Round(56f * activeT), p.Accent);
                            pgb.SurroundColors = new[] { Color.FromArgb(0, p.Accent) };
                            g.FillPath(pgb, hp);
                        }
                    }
                }

                Color baseFill = !activeOrEnabled ? Theme.DisabledButtonFill(p) : p.BgCard;
                float tintAmt = Math.Max(hoverT * (p.IsDark ? 0.14f : 0.08f), activeT * (p.IsDark ? 0.22f : 0.14f));
                Color fill = tintAmt > 0.01f ? UiAnim.LerpColor(baseFill, p.Accent, tintAmt) : baseFill;
                Color bd = !activeOrEnabled ? Theme.DisabledButtonBorder(p)
                    : (lit ? Color.FromArgb(85, p.Accent) : UiAnim.LerpColor(p.Border, p.Accent, hoverT));
                Color iconCol = !activeOrEnabled ? p.TextMuted
                    : (lit ? p.Accent : UiAnim.LerpColor(p.TextPrimary, p.Accent, hoverT));

                using (SolidBrush br = new SolidBrush(fill))
                    g.FillEllipse(br, cr);
                using (Pen pen = new Pen(bd, (hoverT > 0.2f || lit) && activeOrEnabled ? 1.5f : 1.2f))
                    g.DrawEllipse(pen, cr);

                if (lit)
                {
                    float arcW = Math.Max(2.0f, Theme.Scale(this, 2) * 1.1f);
                    using (Pen ap = new Pen(Color.FromArgb((int)Math.Round(255f * Math.Min(1f, activeT + (isSpinning ? 0.2f : 0f))), p.Accent), arcW) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        float sweep = 215f;
                        g.DrawArc(ap, cr, spinAngle, sweep);
                        double headRad = (spinAngle + sweep) * Math.PI / 180.0;
                        float r = drawD * 0.5f;
                        float hx = cx + (float)Math.Cos(headRad) * r;
                        float hy = cy + (float)Math.Sin(headRad) * r;
                        float dotR = Math.Max(2.0f, arcW * 0.85f);
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round(255f * Math.Min(1f, activeT)), p.Accent)))
                            g.FillEllipse(hb, hx - dotR, hy - dotR, dotR * 2f, dotR * 2f);
                    }
                }

                int iconSz = Theme.Scale(this, 20);
                using (Bitmap bmp = AppIcons.RenderGlyph(Glyph, iconSz, iconCol))
                {
                    if (bmp != null)
                    {
                        if (RotateGlyphWhenSpinning)
                        {
                            float deg = isSpinning ? spinAngle : (hoverT * 52f);
                            GraphicsState gs = g.Save();
                            g.TranslateTransform(cx, cy);
                            if (Math.Abs(deg) > 0.1f) g.RotateTransform(deg);
                            g.DrawImage(bmp, new Rectangle(-iconSz / 2, -iconSz / 2, iconSz, iconSz));
                            g.Restore(gs);
                        }
                        else
                        {
                            float gScale = isSpinning ? (1f + 0.06f * (float)Math.Sin(spinAngle * Math.PI / 90.0)) : 1f;
                            int drawSz = Math.Max(8, (int)Math.Round(iconSz * gScale));
                            g.DrawImage(bmp, new Rectangle((int)Math.Round(cx - drawSz * 0.5f), (int)Math.Round(cy - drawSz * 0.5f), drawSz, drawSz));
                        }
                    }
                }

                if (!string.IsNullOrEmpty(CaptionText))
                {
                    int capY = (int)Math.Round(cy + circleD * 0.5f) + Theme.Scale(this, 5);
                    Rectangle capRect = new Rectangle(0, capY, w, Math.Max(Theme.Scale(this, 16), h - capY));
                    Color capCol = !activeOrEnabled ? p.TextMuted
                        : (lit ? p.TextPrimary : (hoverT > 0.3f ? p.TextPrimary : p.TextSecondary));
                    TextRenderer.DrawText(g, CaptionText, FCap, capRect, capCol,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) StopAnim();
                base.Dispose(disposing);
            }
        }

        sealed class ConfigDrumControl : Control, ISmoothWheelConsumer
        {
            static readonly Font FName = new Font("Segoe UI Semibold", 8.6f);
            static readonly Font FPing = new Font("Segoe UI Semibold", 7.8f);
            static readonly Font FDel = new Font("Segoe UI", 8.2f);
            static readonly Font FEmpty = new Font("Segoe UI", 8.2f);

            readonly List<BypassPreset> items = new List<BypassPreset>();
            readonly SmoothScrollEngine scroll = new SmoothScrollEngine();
            readonly Stopwatch clock = new Stopwatch();
            object pumpToken;
            long lastTicks;
            string activeId = "";
            int hoverIdx = -1;
            bool hoverDelete;
            bool draggingList;
            bool dragMoved;
            int dragStartY;
            float dragStartScroll;

            public event Action<BypassPreset> PresetClicked;
            public event Action<BypassPreset> PresetDeleteClicked;
            public event Action<BypassPreset> PresetHovered;

            public ConfigDrumControl()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            int S(int v) { return Theme.Scale(this, v); }
            int RowH { get { return Math.Max(28, S(36)); } }
            int PeekH { get { return Math.Max(10, S(16)); } }

            public void SetItems(IList<BypassPreset> source, string activePresetId)
            {
                items.Clear();
                if (source != null)
                {
                    for (int i = 0; i < source.Count; i++)
                    {
                        if (source[i] != null) items.Add(source[i]);
                    }
                }
                activeId = activePresetId ?? "";
                hoverIdx = -1;
                hoverDelete = false;
                SyncBounds();
                Invalidate();
            }

            void SyncBounds()
            {
                int totalH = items.Count > 0 ? (PeekH * 2 + items.Count * RowH) : ClientSize.Height;
                scroll.SetBounds(totalH, ClientSize.Height, clampImmediate: true);
            }

            void EnsureAnim()
            {
                if (IsDisposed || !IsHandleCreated) return;
                if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
                if (pumpToken == null)
                    pumpToken = HighFreqFramePump.Subscribe(this, StepAnim, 120.0);
            }

            void StopAnim()
            {
                if (pumpToken != null)
                {
                    HighFreqFramePump.Unsubscribe(pumpToken);
                    pumpToken = null;
                }
                clock.Stop();
            }

            void StepAnim()
            {
                if (IsDisposed || !Visible)
                {
                    StopAnim();
                    return;
                }
                long now = clock.ElapsedTicks;
                double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
                lastTicks = now;
                if (dt <= 0.0 || dt > 0.08) dt = 1.0 / 120.0;
                bool active = scroll.Step(dt);
                Invalidate();
                if (!active) StopAnim();
            }

            Rectangle GetRowRect(int i)
            {
                int rh = RowH;
                int peek = PeekH;
                int y = peek + i * rh - (int)Math.Round(scroll.CurrentY);
                float centerY = y + rh * 0.5f;
                float op = ConfigDrumMath.ComputeDrumItemOpacity(centerY, ClientSize.Height, S(28));
                int inset = (int)Math.Round((1f - op) * S(7));
                int rightMargin = S(6) + inset;
                int leftMargin = S(2) + inset;
                return new Rectangle(leftMargin, y + S(2), Math.Max(S(80), ClientSize.Width - leftMargin - rightMargin), rh - S(4));
            }

            Rectangle GetDeleteRect(Rectangle rr)
            {
                int dw = S(22);
                return new Rectangle(rr.Right - dw - S(3), rr.Y, dw, rr.Height);
            }

            int HitTestIndex(Point pt, out bool onDelete)
            {
                onDelete = false;
                if (items.Count == 0) return -1;
                for (int i = 0; i < items.Count; i++)
                {
                    Rectangle rr = GetRowRect(i);
                    if (rr.Bottom < S(4) || rr.Top > ClientSize.Height - S(4)) continue;
                    if (rr.Contains(pt))
                    {
                        onDelete = GetDeleteRect(rr).Contains(pt);
                        return i;
                    }
                }
                return -1;
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                SyncBounds();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (hoverIdx >= 0)
                {
                    hoverIdx = -1;
                    hoverDelete = false;
                    if (PresetHovered != null) PresetHovered(null);
                }
                if (scroll.HasScrollbar)
                {
                    scroll.AddWheelDelta(e.Delta, RowH * 2);
                    EnsureAnim();
                }
                base.OnMouseWheel(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && items.Count > 0)
                {
                    draggingList = true;
                    dragMoved = false;
                    dragStartY = e.Y;
                    dragStartScroll = scroll.TargetY;
                    Capture = true;
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (draggingList)
                {
                    int dy = e.Y - dragStartY;
                    if (Math.Abs(dy) > S(4)) dragMoved = true;
                    if (dragMoved && scroll.HasScrollbar)
                    {
                        scroll.ScrollTo(dragStartScroll - dy, immediate: true);
                        Invalidate();
                        return;
                    }
                }
                bool onDel;
                int idx = HitTestIndex(e.Location, out onDel);
                if (idx != hoverIdx || onDel != hoverDelete)
                {
                    hoverIdx = idx;
                    hoverDelete = onDel;
                    Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
                    if (PresetHovered != null)
                        PresetHovered(idx >= 0 && idx < items.Count ? items[idx] : null);
                    Invalidate();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (draggingList)
                {
                    draggingList = false;
                    Capture = false;
                    if (!dragMoved && e.Button == MouseButtons.Left)
                    {
                        bool onDel;
                        int idx = HitTestIndex(e.Location, out onDel);
                        if (idx >= 0 && idx < items.Count)
                        {
                            BypassPreset pr = items[idx];
                            if (onDel)
                            {
                                if (PresetDeleteClicked != null) PresetDeleteClicked(pr);
                            }
                            else
                            {
                                if (PresetClicked != null) PresetClicked(pr);
                            }
                        }
                    }
                }
                base.OnMouseUp(e);
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                draggingList = false;
                base.OnMouseCaptureChanged(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (!draggingList)
                {
                    if (hoverIdx != -1)
                    {
                        hoverIdx = -1;
                        hoverDelete = false;
                        if (PresetHovered != null) PresetHovered(null);
                        Invalidate();
                    }
                }
                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Color bgMain = Theme.ResolveParentBg(this, p.BgMain);
                g.Clear(bgMain);

                int w = ClientSize.Width;
                int h = ClientSize.Height;
                if (w <= 20 || h <= 20) return;

                if (items.Count == 0)
                {
                    TextRenderer.DrawText(g, "Конфигураций нет — запустите мастер", FEmpty,
                        new Rectangle(0, 0, w, h), p.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    return;
                }

                for (int i = 0; i < items.Count; i++)
                {
                    Rectangle rr = GetRowRect(i);
                    if (rr.Bottom < 0 || rr.Top > h) continue;

                    BypassPreset pr = items[i];
                    bool isActive = !string.IsNullOrEmpty(activeId)
                        && string.Equals(pr.Id, activeId, StringComparison.OrdinalIgnoreCase);
                    bool isHover = hoverIdx == i;

                    Color fill = isActive ? p.BgSelected : (isHover ? p.BgHover : (p.IsDark ? Color.FromArgb(26, 28, 36) : p.BgCard));
                    Color bd = isActive ? p.Accent : (isHover ? p.Accent : p.Border);

                    using (GraphicsPath gp = Theme.CreateRoundedPath(new RectangleF(rr.X + 0.5f, rr.Y + 0.5f, rr.Width - 1f, rr.Height - 1f), S(7)))
                    {
                        using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                        using (Pen pen = new Pen(bd, 1f)) g.DrawPath(pen, gp);
                    }

                    if (isActive)
                    {
                        using (SolidBrush bar = new SolidBrush(p.Accent))
                            g.FillRectangle(bar, rr.X + 1, rr.Y + S(6), S(3), rr.Height - S(12));
                    }

                    Color dotCol = pr.Verified ? p.Success : p.Warning;
                    int dotSz = Math.Max(5, S(7));
                    using (SolidBrush dbr = new SolidBrush(dotCol))
                        g.FillEllipse(dbr, rr.X + S(10), rr.Y + (rr.Height - dotSz) / 2, dotSz, dotSz);

                    int rightEdge = rr.Right - S(8);
                    if (isHover)
                    {
                        Rectangle delRect = GetDeleteRect(rr);
                        TextRenderer.DrawText(g, "✕", FDel, delRect,
                            hoverDelete ? p.Danger : p.TextMuted,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        rightEdge = delRect.Left - S(2);
                    }

                    long shownPing = pr.VoiceOk && pr.VoicePingMs >= 0 ? pr.VoicePingMs : pr.AvgPingMs;
                    string pingTxt = shownPing >= 0 ? (shownPing + " мс") : "—";
                    Color pingCol = shownPing >= 0
                        ? (shownPing <= 80 ? p.Success : (shownPing <= 180 ? p.Accent : p.Warning))
                        : p.TextMuted;
                    int pingW = S(46);
                    Rectangle pingRect = new Rectangle(rightEdge - pingW, rr.Y, pingW, rr.Height);
                    TextRenderer.DrawText(g, pingTxt, FPing, pingRect, pingCol,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                    int textX = rr.X + S(23);
                    int textW = Math.Max(S(40), pingRect.Left - textX - S(4));
                    TextRenderer.DrawText(g, pr.Name ?? pr.Strategy, FName,
                        new Rectangle(textX, rr.Y, textW, rr.Height),
                        isActive ? p.TextPrimary : (isHover ? p.TextPrimary : p.TextSecondary),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

                int fadeH = Math.Min(S(24), h / 3);
                if (fadeH > 2)
                {
                    using (LinearGradientBrush topFade = new LinearGradientBrush(
                        new Rectangle(0, 0, w, fadeH),
                        Color.FromArgb(255, bgMain),
                        Color.FromArgb(0, bgMain),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(topFade, 0, 0, w, fadeH);
                    }
                    using (LinearGradientBrush botFade = new LinearGradientBrush(
                        new Rectangle(0, h - fadeH, w, fadeH),
                        Color.FromArgb(0, bgMain),
                        Color.FromArgb(255, bgMain),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(botFade, 0, h - fadeH, w, fadeH);
                    }
                }

                if (scroll.HasScrollbar)
                {
                    float frac = scroll.MaxScroll > 0.01f ? (scroll.CurrentY / scroll.MaxScroll) : 0f;
                    int trackH = Math.Max(S(20), h - fadeH * 2);
                    int thumbH = Math.Max(S(16), (int)Math.Round(trackH * (h / (float)(PeekH * 2 + items.Count * RowH))));
                    int thumbY = fadeH + (int)Math.Round(frac * (trackH - thumbH));
                    int thumbW = Math.Max(2, S(3));
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(hoverIdx >= 0 || draggingList ? 140 : 65, p.Accent)))
                        g.FillRectangle(sb, w - thumbW - 1, thumbY, thumbW, thumbH);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) StopAnim();
                base.Dispose(disposing);
            }
        }

        static readonly Font FontOrbCaptionStatus = new Font("Segoe UI Semibold", 9.6f);
        static readonly Font FontOrbCaptionTimer = new Font("Consolas", 10.2f);
        static readonly Font FontDrumHeader = new Font("Segoe UI Semibold", 8.2f);

        HappStagePanel happStage;
        HappOrbCaptionPanel pnlOrbCaption;
        HappSideOrbButton btnHappRestart;
        HappSideOrbButton btnHappPing;
        Label lblConfigDrumHeader;
        ConfigDrumControl configDrum;
        StrategyTriggerPanel pnlStrategyTrigger;
        HappModePillPanel pnlHappModePill;
        HappSplitButton happWizardSplitBtn;
        StrategyDropdownPopup strategyDropdown;
        ModernActionDropdown activeActionDropdown;
        System.Windows.Forms.Timer happUptimeTimer;
        DateTime bypassStartedAtUtc = DateTime.MinValue;
        bool lastKnownRunningForTimer;
        bool strategyTriggerHovered;
        bool happModeHovered;
        bool happModeIsService;
        bool happServiceInstalled;
        string happServiceState = "";
        int happUptimeQuerySeq;

        Bitmap RenderHappStageBg(int w, int h)
        {
            ThemePalette p = Theme.Current;
            Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
                g.Clear(p.BgMain);
            return bmp;
        }

        void CloseHappPopups()
        {
            if (strategyDropdown != null)
            {
                try { if (!strategyDropdown.IsDisposed) strategyDropdown.Close(); } catch { }
                strategyDropdown = null;
                if (pnlStrategyTrigger != null && !pnlStrategyTrigger.IsDisposed) pnlStrategyTrigger.Invalidate();
            }
            if (activeActionDropdown != null)
            {
                try { if (!activeActionDropdown.IsDisposed) activeActionDropdown.Close(); } catch { }
                activeActionDropdown = null;
                if (happWizardSplitBtn != null && !happWizardSplitBtn.IsDisposed) happWizardSplitBtn.DropOpen = false;
                if (pnlHappModePill != null && !pnlHappModePill.IsDisposed) pnlHappModePill.Invalidate();
            }
        }

        void RefreshHappTheme()
        {
            if (happStage != null && !happStage.IsDisposed) happStage.InvalidateBg();
            if (btnHeroPower != null && !btnHeroPower.IsDisposed) btnHeroPower.Invalidate();
            if (pnlOrbCaption != null && !pnlOrbCaption.IsDisposed) pnlOrbCaption.Invalidate();
            if (btnHappRestart != null && !btnHappRestart.IsDisposed) btnHappRestart.Invalidate();
            if (btnHappPing != null && !btnHappPing.IsDisposed) btnHappPing.Invalidate();
            if (lblConfigDrumHeader != null && !lblConfigDrumHeader.IsDisposed)
                lblConfigDrumHeader.ForeColor = Theme.Current.TextMuted;
            if (configDrum != null && !configDrum.IsDisposed) configDrum.Invalidate();
            if (pnlStrategyTrigger != null && !pnlStrategyTrigger.IsDisposed) pnlStrategyTrigger.Invalidate();
            if (pnlHappModePill != null && !pnlHappModePill.IsDisposed) pnlHappModePill.Invalidate();
            if (happWizardSplitBtn != null && !happWizardSplitBtn.IsDisposed) happWizardSplitBtn.Invalidate();
            if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed) pnlPresetTrigger.Invalidate();
        }

        string FormatUptimeText()
        {
            if (bypassStartedAtUtc == DateTime.MinValue) return "00:00:00";
            TimeSpan ts = DateTime.UtcNow - bypassStartedAtUtc;
            if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
            int totalHours = (int)ts.TotalHours;
            return string.Format("{0:00}:{1:00}:{2:00}", totalHours, ts.Minutes, ts.Seconds);
        }

        void SyncHappUptimeTick()
        {
            if (btnHeroPower == null || btnHeroPower.IsDisposed || !lastKnownRunningForTimer || !Visible)
            {
                if (happUptimeTimer != null) happUptimeTimer.Stop();
                return;
            }
            btnHeroPower.OrbTimerText = FormatUptimeText();
            if (pnlOrbCaption != null && !pnlOrbCaption.IsDisposed) pnlOrbCaption.Invalidate();
        }

        void OnPaintOrbCaption(object sender, PaintEventArgs e)
        {
            if (pnlOrbCaption == null || pnlOrbCaption.IsDisposed || btnHeroPower == null) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Theme.ResolveParentBg(pnlOrbCaption, p.BgMain));

            int w = pnlOrbCaption.ClientSize.Width;
            int h = pnlOrbCaption.ClientSize.Height;
            if (w <= 20 || h <= 10) return;

            string status = btnHeroPower.OrbStatusText ?? "";
            string timer = btnHeroPower.OrbTimerText ?? "";
            Color stCol = lastKnownRunningForTimer ? p.Accent
                : (btnHeroPower.State == TrayIconState.Busy ? p.Accent : p.TextSecondary);

            if (!string.IsNullOrEmpty(timer))
            {
                TextRenderer.DrawText(g, status, FontOrbCaptionStatus,
                    new Rectangle(0, 0, w, S(21)), stCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, timer, FontOrbCaptionTimer,
                    new Rectangle(0, S(22), w, Math.Max(S(18), h - S(22))), p.TextSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else
            {
                TextRenderer.DrawText(g, status, FontOrbCaptionStatus,
                    new Rectangle(0, 0, w, S(24)), stCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        void QueryWinwsStartTimeAsync()
        {
            int seq = Interlocked.Increment(ref happUptimeQuerySeq);
            Task.Run(delegate
            {
                DateTime foundUtc = DateTime.MinValue;
                foreach (string procName in new[] { "winws2", "winws" })
                {
                    try
                    {
                        Process[] procs = Process.GetProcessesByName(procName);
                        foreach (Process pr in procs)
                        {
                            try
                            {
                                DateTime stUtc = pr.StartTime.ToUniversalTime();
                                if (foundUtc == DateTime.MinValue || stUtc < foundUtc)
                                    foundUtc = stUtc;
                            }
                            catch { }
                            finally { pr.Dispose(); }
                        }
                    }
                    catch { }
                }
                if (foundUtc == DateTime.MinValue) foundUtc = DateTime.UtcNow;
                BeginUi(delegate
                {
                    if (IsDisposed || seq != happUptimeQuerySeq || !lastKnownRunningForTimer) return;
                    bypassStartedAtUtc = foundUtc;
                    SyncHappUptimeTick();
                });
            });
        }

        void UpdateHappBypassVisuals(StatusInfo st, string strategy)
        {
            bool running = st != null && st.WinwsRunning;
            happModeIsService = st != null && st.ServiceInstalled;
            happServiceInstalled = st != null && st.ServiceInstalled;
            happServiceState = st != null ? (st.ServiceState ?? "") : "";

            if (happStage != null && !happStage.IsDisposed) happStage.StateRunning = running;

            if (btnHeroPower != null && !btnHeroPower.IsDisposed)
            {
                if (busy)
                {
                    btnHeroPower.OrbStatusText = running ? "ПРОВЕРКА…" : "ЗАПУСК…";
                }
                else if (!Zapret.HasActiveVersion)
                {
                    btnHeroPower.OrbStatusText = "НЕТ ВЕРСИИ";
                    btnHeroPower.OrbTimerText = "";
                }
                else if (running)
                {
                    btnHeroPower.OrbStatusText = "ВКЛЮЧЕНО";
                    if (!lastKnownRunningForTimer || bypassStartedAtUtc == DateTime.MinValue)
                    {
                        bypassStartedAtUtc = DateTime.UtcNow;
                        QueryWinwsStartTimeAsync();
                    }
                    btnHeroPower.OrbTimerText = FormatUptimeText();
                    if (Visible && happUptimeTimer != null && !happUptimeTimer.Enabled)
                        happUptimeTimer.Start();
                }
                else
                {
                    btnHeroPower.OrbStatusText = "ВЫКЛЮЧЕНО";
                    btnHeroPower.OrbTimerText = "";
                    bypassStartedAtUtc = DateTime.MinValue;
                    if (happUptimeTimer != null) happUptimeTimer.Stop();
                }
            }

            lastKnownRunningForTimer = running;
            bool svcOrProc = running || (st != null && (st.ServiceInstalled || string.Equals(st.ServiceState, "Running", StringComparison.OrdinalIgnoreCase)));
            if (btnHappRestart != null && !btnHappRestart.IsDisposed)
            {
                btnHappRestart.Enabled = Zapret.HasActiveVersion && !busy && svcOrProc;
                if (!busy) btnHappRestart.IsSpinning = false;
            }
            if (btnHappPing != null && !btnHappPing.IsDisposed)
            {
                btnHappPing.Enabled = !busy;
                btnHappPing.IsSpinning = probeCts != null;
            }
            if (pnlOrbCaption != null && !pnlOrbCaption.IsDisposed)
                pnlOrbCaption.Invalidate();
            if (happWizardSplitBtn != null && !happWizardSplitBtn.IsDisposed)
                happWizardSplitBtn.Enabled = !busy;
            if (pnlStrategyTrigger != null && !pnlStrategyTrigger.IsDisposed)
                pnlStrategyTrigger.Invalidate();
            if (pnlHappModePill != null && !pnlHappModePill.IsDisposed)
                pnlHappModePill.Invalidate();
        }

        string GetActiveStrategyNameForUi()
        {
            if (listStrategies != null && listStrategies.SelectedItem is string sel && sel.Length > 0)
                return sel;
            return Settings.Get("LastStrategy", "");
        }

        void OnPaintHappModePill(object sender, PaintEventArgs e)
        {
            if (pnlHappModePill == null || pnlHappModePill.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.ResolveParentBg(pnlHappModePill, p.BgMain));

            int w = pnlHappModePill.ClientSize.Width;
            int h = pnlHappModePill.ClientSize.Height;
            if (w <= 16 || h <= 10) return;

            bool open = activeActionDropdown != null && !activeActionDropdown.IsDisposed && activeActionDropdown.Tag as string == "mode";
            Color fill = (happModeHovered || open) ? p.BgHover : (p.IsDark ? Color.FromArgb(30, 32, 42) : p.BgCard);
            Color bd = (happModeHovered || open) ? p.Accent : p.Border;

            RectangleF rf = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(S(7), h / 2f)))
            {
                using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                using (Pen pen = new Pen(bd, 1f)) g.DrawPath(pen, gp);
            }

            string prefix = happModeIsService ? "Служба" : "Процесс";
            string suffix = happModeIsService ? "Windows" : "winws";
            int padX = S(10);
            Size prefSz = TextRenderer.MeasureText(g, prefix, FontPresetBold, new Size(w, h), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, prefix, FontPresetBold,
                new Rectangle(padX, 0, prefSz.Width + S(2), h),
                happModeIsService ? p.Accent : p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int sufX = padX + prefSz.Width + S(4);
            string rest = "— " + suffix;
            TextRenderer.DrawText(g, rest, FontPresetBody,
                new Rectangle(sufX, 0, Math.Max(20, w - sufX - S(22)), h), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(g, open ? "▴" : "▾", FontPresetBold,
                new Rectangle(w - S(22), 0, S(18), h),
                (happModeHovered || open) ? p.Accent : p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void OnPaintStrategyTrigger(object sender, PaintEventArgs e)
        {
            if (pnlStrategyTrigger == null || pnlStrategyTrigger.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.ResolveParentBg(pnlStrategyTrigger, p.BgCard));

            int w = pnlStrategyTrigger.ClientSize.Width;
            int h = pnlStrategyTrigger.ClientSize.Height;
            if (w <= 24 || h <= 16) return;

            bool open = strategyDropdown != null && !strategyDropdown.IsDisposed;
            Color fill = open ? p.BgSelected : (strategyTriggerHovered ? p.BgHover : p.BgInput);
            Color bd = (open || strategyTriggerHovered) ? p.Accent : p.Border;

            RectangleF rf = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(S(9), h / 2f)))
            {
                using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                using (Pen pen = new Pen(bd, 1f)) g.DrawPath(pen, gp);
            }

            string name = GetActiveStrategyNameForUi();
            StrategyStatEntry st = !string.IsNullOrEmpty(name) ? StrategyStats.Get(name) : null;

            Color dotCol = p.TextMuted;
            if (st != null && st.HasData)
            {
                if (st.DiscordWorking && st.YouTubeWorking) dotCol = p.Success;
                else if (st.DiscordWorking || st.YouTubeWorking) dotCol = p.Warning;
                else dotCol = p.Danger;
            }
            int dotSz = Math.Max(7, S(9));
            using (SolidBrush dbr = new SolidBrush(dotCol))
                g.FillEllipse(dbr, S(13), (h - dotSz) / 2, dotSz, dotSz);

            int chevW = S(26);
            Rectangle chevRect = new Rectangle(w - chevW - S(6), 0, chevW, h);
            TextRenderer.DrawText(g, open ? "▴" : "▾", FontPresetBold, chevRect,
                (open || strategyTriggerHovered) ? p.Accent : p.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int textX = S(30);
            int textW = Math.Max(S(60), chevRect.Left - textX - S(4));
            string title = !string.IsNullOrEmpty(name) ? name : "Выберите стратегию";
            TextRenderer.DrawText(g, title, FontStratItemBold,
                new Rectangle(textX, S(6), textW, S(20)), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            string meta = !Zapret.HasActiveVersion ? "Добавьте сборку во вкладке «Версии»"
                : (st != null && st.HasData
                    ? ("DS " + (st.DiscordWorking ? "✓" : "✕")
                        + "  •  Voice " + (st.VoiceTested ? (st.VoiceUdpMs >= 0 ? (st.VoiceUdpMs + " мс") : st.FormatVoice()) : "—")
                        + "  •  YT " + (st.YouTubeWorking ? "✓" : "✕")
                        + (st.AvgPingMs >= 0 ? ("  •  " + st.AvgPingMs + " мс") : ""))
                    : "Ещё не проверялась • лучшие сверху");
            TextRenderer.DrawText(g, meta, FontPresetMini,
                new Rectangle(textX, S(26), textW, S(16)), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        void ToggleStrategyDropdown()
        {
            if (strategyDropdown != null && !strategyDropdown.IsDisposed)
            {
                CloseHappPopups();
                return;
            }
            ClosePresetTooltip();
            ClosePresetDropdown(immediate: true);
            CloseHappPopups();

            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                return;
            }

            List<string> source = allLoadedStrategies.Count > 0 ? allLoadedStrategies : Zapret.Strategies();
            string cur = GetActiveStrategyNameForUi();
            int popW = Math.Max(S(330), pnlStrategyTrigger != null ? pnlStrategyTrigger.Width : S(330));
            strategyDropdown = new StrategyDropdownPopup(source, cur, popW, Theme.GetDpiFactor(this), OnStrategyPickedFromDropdown);
            strategyDropdown.FormClosed += delegate
            {
                strategyDropdown = null;
                if (pnlStrategyTrigger != null && !pnlStrategyTrigger.IsDisposed) pnlStrategyTrigger.Invalidate();
            };
            strategyDropdown.ShowAtAnchor(pnlStrategyTrigger);
            if (pnlStrategyTrigger != null && !pnlStrategyTrigger.IsDisposed) pnlStrategyTrigger.Invalidate();
        }

        void OnStrategyPickedFromDropdown(string chosen)
        {
            if (string.IsNullOrEmpty(chosen)) return;
            if (listStrategies != null && !listStrategies.IsDisposed)
            {
                int idx = listStrategies.IndexOf(chosen);
                if (idx >= 0) listStrategies.SelectedIndex = idx;
            }
            Settings.Set("LastStrategy", chosen);
            RefreshPresetsStrip();
            if (pnlStrategyTrigger != null && !pnlStrategyTrigger.IsDisposed) pnlStrategyTrigger.Invalidate();

            if (lastKnownRunningForTimer || Zapret.IsWinwsRunning())
            {
                Settings.SetBool("BypassDesired", true);
                if (sparkline != null) sparkline.ResetHistory();
                RunTask(() => Zapret.StartBypass(chosen), "Переключение на " + chosen);
            }
            else
            {
                SetStatusText("Выбрана стратегия: " + chosen);
            }
        }

        void ShowHappModeMenu()
        {
            if (activeActionDropdown != null && !activeActionDropdown.IsDisposed && activeActionDropdown.Tag as string == "mode")
            {
                CloseHappPopups();
                return;
            }
            ClosePresetTooltip();
            ClosePresetDropdown(immediate: true);
            CloseHappPopups();

            bool hasVer = Zapret.HasActiveVersion;
            string curStrat = GetActiveStrategyNameForUi();
            List<ActionDropdownItem> menuItems = new List<ActionDropdownItem>
            {
                new ActionDropdownItem
                {
                    Title = "Процесс • winws",
                    Subtitle = "Работает пока открыта программа",
                    Icon = GlyphKind.Play,
                    HasIcon = true,
                    Checked = !happModeIsService,
                    Enabled = !busy,
                    OnClick = delegate
                    {
                        if (happModeIsService)
                        {
                            if (!Confirm("Удалить службу Windows и перейти в обычный режим процесса?")) return;
                            RunTask(delegate
                            {
                                Zapret.RemoveServices();
                                if (hasVer && !string.IsNullOrEmpty(curStrat))
                                    return Zapret.StartBypass(curStrat);
                                return true;
                            }, "Переход в режим процесса");
                        }
                    }
                },
                new ActionDropdownItem
                {
                    Title = "Служба • Windows",
                    Subtitle = "Автозапуск обхода вместе с ПК",
                    Icon = GlyphKind.ShieldCheck,
                    HasIcon = true,
                    Checked = happModeIsService,
                    Enabled = hasVer && !busy && !string.IsNullOrEmpty(curStrat),
                    OnClick = delegate
                    {
                        if (!string.IsNullOrEmpty(curStrat))
                        {
                            Settings.SetBool("BypassDesired", true);
                            RunTask(() => Zapret.InstallService(curStrat), "Установка службы");
                        }
                    }
                }
            };

            if (happServiceInstalled)
            {
                menuItems.Add(new ActionDropdownItem
                {
                    Title = "Удалить службу",
                    Subtitle = string.IsNullOrEmpty(happServiceState) ? "Выгрузить WinDivert" : ("Статус: " + happServiceState),
                    Icon = GlyphKind.Trash,
                    HasIcon = true,
                    Danger = true,
                    Enabled = !busy,
                    OnClick = delegate
                    {
                        if (Confirm("Удалить службу zapret и выгрузить WinDivert?"))
                        {
                            Settings.SetBool("BypassDesired", false);
                            RunTask(() => { Zapret.RemoveServices(); return true; }, "Удаление службы");
                        }
                    }
                });
            }

            activeActionDropdown = new ModernActionDropdown(menuItems, S(258), Theme.GetDpiFactor(this)) { Tag = "mode" };
            activeActionDropdown.FormClosed += delegate
            {
                activeActionDropdown = null;
                if (pnlHappModePill != null && !pnlHappModePill.IsDisposed) pnlHappModePill.Invalidate();
            };
            activeActionDropdown.ShowAtAnchor(pnlHappModePill, alignRight: true);
            if (pnlHappModePill != null && !pnlHappModePill.IsDisposed) pnlHappModePill.Invalidate();
        }

        void ShowHappWizardMenu()
        {
            if (activeActionDropdown != null && !activeActionDropdown.IsDisposed && activeActionDropdown.Tag as string == "wizard")
            {
                CloseHappPopups();
                return;
            }
            ClosePresetTooltip();
            ClosePresetDropdown(immediate: true);
            CloseHappPopups();

            bool hasVer = Zapret.HasActiveVersion;
            bool hasStrat = !string.IsNullOrEmpty(GetActiveStrategyNameForUi());
            List<ActionDropdownItem> menuItems = new List<ActionDropdownItem>
            {
                new ActionDropdownItem
                {
                    Title = "Автоподбор стратегии",
                    Subtitle = "Найдёт лучшую рабочую без разрыва сети",
                    Icon = GlyphKind.Sparkles,
                    HasIcon = true,
                    Enabled = hasVer && !busy,
                    OnClick = delegate { StartSmartAutoSelect(fromWizard: false); }
                },
                new ActionDropdownItem
                {
                    Title = "Подбор параметров",
                    Subtitle = "IPSet, YouTube WS и Fake-пакеты",
                    Icon = GlyphKind.Wrench,
                    HasIcon = true,
                    Enabled = hasVer && !busy && hasStrat,
                    OnClick = delegate { StartParameterTuning(); }
                }
            };

            int menuW = Math.Max(S(260), happWizardSplitBtn != null ? happWizardSplitBtn.Width : S(260));
            activeActionDropdown = new ModernActionDropdown(menuItems, menuW, Theme.GetDpiFactor(this)) { Tag = "wizard" };
            activeActionDropdown.FormClosed += delegate
            {
                activeActionDropdown = null;
                if (happWizardSplitBtn != null && !happWizardSplitBtn.IsDisposed) happWizardSplitBtn.DropOpen = false;
            };
            if (happWizardSplitBtn != null) happWizardSplitBtn.DropOpen = true;
            activeActionDropdown.ShowAtAnchor(happWizardSplitBtn, alignRight: false);
        }

        void ApplyGameFilterSilent()
        {
            if (!Zapret.HasActiveVersion) return;
            string mode = CurrentUiGameMode();
            string tcp = Zapret.ValidateRange(txtTcp != null ? txtTcp.Text : "1024-65535");
            string udp = Zapret.ValidateRange(txtUdp != null ? txtUdp.Text : "1024-65535");
            if (tcp == null || udp == null) return;
            GameFilter gf = Zapret.LoadGameFilter();
            gf.Mode = mode;
            gf.TcpRange = tcp;
            gf.UdpRange = udp;
            try
            {
                Zapret.SaveGameFilter(gf);
                savedGameMode = gf.Mode;
                savedGameTcp = gf.TcpRange;
                savedGameUdp = gf.UdpRange;
                UpdateFilterApplyButtons();
                RefreshPresetsStrip();
                Notify("Игровой фильтр сохранён (" + gf.Mode + ").", ToastKind.Success);
            }
            catch (Exception ex)
            {
                Log.Write("Ошибка сохранения: " + ex.Message, LogKind.Err);
            }
        }

        Panel BuildBypassPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = false, Particles = particles };
            page.SuspendLayout();

            lblHeroStatus = new Label { Text = "Обход выключен", Visible = false };
            lblHeroDetail = new Label { Text = "", Visible = false };
            btnStart = new Button { Visible = false };
            btnStop = new Button { Visible = false };
            btnInstall = new Button { Visible = false };
            btnRemove = new Button { Visible = false };
            btnSmartSelect = new Button { Visible = false };
            btnTuneParamsStub = new Button { Visible = false };
            btnParamsApplyAll = new Button { Visible = false };
            btnParamsCancelAll = new Button { Visible = false };
            lblParamsDirtyBadge = new Label { Visible = false };
            lblStrategyPath = new Label { Visible = false };
            txtStrategySearch = new TextBox { Visible = false };
            btnStratWorkingOnly = new Button { Visible = false };
            stratWorkingOnly = false;
            pnlStratCols = new BaseNetHeaderPanel { Visible = false };

            btnHeroWizard = new Button { Text = "Мастер настройки", Visible = false };
            btnHeroWizard.Click += delegate
            {
                ClosePresetTooltip();
                ClosePresetDropdown(immediate: true);
                CloseHappPopups();
                ShowOnboardingOverlay(autoRun: false);
            };

            listStrategies = new StrategyListCanvas
            {
                Visible = false,
                ItemHeight = 25,
                DrawRow = DrawStrategyListRow
            };
            listStrategies.SelectedIndexChanged += delegate
            {
                UpdateStrategyInfo();
                RefreshPresetsStrip();
                if (pnlStrategyTrigger != null && !pnlStrategyTrigger.IsDisposed) pnlStrategyTrigger.Invalidate();
            };

            happUptimeTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            happUptimeTimer.Tick += delegate { SyncHappUptimeTick(); };

            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0),
                BackColor = Color.Transparent
            };
            grid.SuspendLayout();
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            paramsCard = RegisterCard(Theme.CreateCard(14));
            paramsCard.Dock = DockStyle.Fill;
            paramsCard.Margin = new Padding(0, 0, 10, 0);

            Panel paramsHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 28,
                BackColor = Color.Transparent
            };
            Label lblParamsTitle = RegisterPrimary(new Label
            {
                Text = "Параметры обхода",
                Font = new Font("Segoe UI Semibold", 10.6f),
                Location = new Point(0, 1),
                AutoSize = true
            });
            paramsHeader.Controls.Add(lblParamsTitle);

            presetsStrip = new Panel { Visible = false };
            pnlPresetTrigger = new PresetTriggerPanel { Visible = false };
            presetTriggerHovered = false;

            pnlStrategyTrigger = new StrategyTriggerPanel
            {
                Dock = DockStyle.Top,
                Height = 48,
                BackColor = Theme.Current.BgCard
            };
            pnlStrategyTrigger.Paint += OnPaintStrategyTrigger;
            pnlStrategyTrigger.MouseEnter += delegate { strategyTriggerHovered = true; pnlStrategyTrigger.Invalidate(); };
            pnlStrategyTrigger.MouseLeave += delegate { strategyTriggerHovered = false; pnlStrategyTrigger.Invalidate(); };
            pnlStrategyTrigger.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ToggleStrategyDropdown();
            };

            Panel spacerUnderPresets = new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Color.Transparent };

            pnlParamsBody = new SmoothScrollContainer
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Current.BgCard,
                BottomPadding = 8
            };

            Action<Panel, bool> attachSubDivider = (sub, drawBottom) =>
            {
                if (!drawBottom) return;
                sub.Paint += delegate(object s, PaintEventArgs e)
                {
                    using (Pen sep = new Pen(Theme.Current.Border, 1f))
                        e.Graphics.DrawLine(sep, 0, sub.Height - 1, sub.Width, sub.Height - 1);
                };
            };

            pnlSubFake = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = Color.Transparent };
            attachSubDivider(pnlSubFake, true);
            Label lblFakeTitle = RegisterPrimary(new Label { Text = "Fake-пакеты", Font = new Font("Segoe UI Semibold", 9.2f), Location = new Point(0, 6), AutoSize = true });
            HelpBadgeControl badgeFake = new HelpBadgeControl(
                "Fake-пакеты",
                "Фейковые QUIC/UDP-пакеты, которые отправляются перед реальным трафиком, чтобы сбить DPI провайдера с толку при установке голосового соединения в Discord и онлайн-играх.")
            { Location = new Point(100, 5) };
            btnResetSubFake = null;
            cmbFakeDiscord = new ThemedComboBox { Location = new Point(98, 28), Width = 260 };
            cmbFakeDiscord.SelectedIndexChanged += delegate { if (!suppressSettingEvents) ApplyFakes(); };
            inputControls.Add(cmbFakeDiscord);
            cmbFakeGame = new ThemedComboBox { Location = new Point(98, 56), Width = 260 };
            cmbFakeGame.SelectedIndexChanged += delegate { if (!suppressSettingEvents) ApplyFakes(); };
            inputControls.Add(cmbFakeGame);
            pnlSubFake.Controls.Add(lblFakeTitle);
            pnlSubFake.Controls.Add(badgeFake);
            pnlSubFake.Controls.Add(RegisterSecondary(new Label { Text = "Discord UDP:", Location = new Point(0, 31), AutoSize = true, Font = new Font("Segoe UI", 8.6f) }));
            pnlSubFake.Controls.Add(cmbFakeDiscord);
            pnlSubFake.Controls.Add(RegisterSecondary(new Label { Text = "Game UDP:", Location = new Point(0, 59), AutoSize = true, Font = new Font("Segoe UI", 8.6f) }));
            pnlSubFake.Controls.Add(cmbFakeGame);
            pnlSubFake.Resize += delegate
            {
                badgeFake.Location = new Point(lblFakeTitle.Right + S(6), Math.Max(0, lblFakeTitle.Top - S(1)));
                int cbW = Math.Max(S(140), pnlSubFake.ClientSize.Width - cmbFakeDiscord.Left - S(2));
                cmbFakeDiscord.Width = cbW;
                cmbFakeGame.Width = cbW;
            };

            pnlSubGame = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = Color.Transparent };
            attachSubDivider(pnlSubGame, true);
            Label lblGameTitle = RegisterPrimary(new Label { Text = "Игровой фильтр портов", Font = new Font("Segoe UI Semibold", 9.2f), Location = new Point(0, 6), AutoSize = true });
            HelpBadgeControl badgeGame = new HelpBadgeControl(
                "Игровой фильтр портов",
                "Расширяет обход DPI на дополнительные диапазоны TCP и UDP портов (по умолчанию 1024–65535), используемые в онлайн-играх и лаунчерах.")
            { Location = new Point(160, 5) };
            btnResetSubGame = null;
            segGameMode = new SegmentedControl
            {
                Items = new[] { "Выкл", "TCP + UDP", "TCP", "UDP" },
                Location = new Point(0, 28),
                Size = new Size(340, 24)
            };
            segGameMode.SelectedIndexChanged += delegate
            {
                UpdateGamePortBoxesEnabled();
                if (!suppressSettingEvents) ApplyGameFilterSilent();
            };
            Label lblTcp = RegisterSecondary(new Label { Text = "TCP:", Location = new Point(0, 60), AutoSize = true, Font = new Font("Segoe UI", 8.5f) });
            txtTcp = new TextBox { Location = new Point(38, 59), Width = 104, Height = 19, Text = "1024-65535", BorderStyle = BorderStyle.None, AutoSize = false };
            txtTcp.Leave += delegate { if (!suppressSettingEvents && !string.Equals(txtTcp.Text.Replace(" ", ""), savedGameTcp, StringComparison.Ordinal)) ApplyGameFilter(); };
            txtTcp.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && !suppressSettingEvents) { e.SuppressKeyPress = true; ApplyGameFilter(); } };
            inputControls.Add(txtTcp);
            Label lblUdp = RegisterSecondary(new Label { Text = "UDP:", Location = new Point(162, 60), AutoSize = true, Font = new Font("Segoe UI", 8.5f) });
            txtUdp = new TextBox { Location = new Point(200, 59), Width = 104, Height = 19, Text = "1024-65535", BorderStyle = BorderStyle.None, AutoSize = false };
            txtUdp.Leave += delegate { if (!suppressSettingEvents && !string.Equals(txtUdp.Text.Replace(" ", ""), savedGameUdp, StringComparison.Ordinal)) ApplyGameFilter(); };
            txtUdp.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && !suppressSettingEvents) { e.SuppressKeyPress = true; ApplyGameFilter(); } };
            inputControls.Add(txtUdp);
            pnlSubGame.Controls.Add(lblGameTitle);
            pnlSubGame.Controls.Add(badgeGame);
            pnlSubGame.Controls.Add(segGameMode);
            pnlSubGame.Controls.Add(lblTcp);
            pnlSubGame.Controls.Add(txtTcp);
            pnlSubGame.Controls.Add(lblUdp);
            pnlSubGame.Controls.Add(txtUdp);
            pnlSubGame.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette cur = Theme.Current;
                Graphics g = e.Graphics;
                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float rad = S(5);
                foreach (TextBox tb in new[] { txtTcp, txtUdp })
                {
                    if (tb == null || tb.IsDisposed) continue;
                    Rectangle box = tb.Bounds;
                    box.Inflate(S(5), S(2));
                    RectangleF rf = new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1f, box.Height - 1f);
                    using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(rad, Math.Min(rf.Width, rf.Height) / 2f)))
                    {
                        using (SolidBrush br = new SolidBrush(tb.Enabled ? cur.BgInput : Theme.DisabledButtonFill(cur)))
                            g.FillPath(br, gp);
                        using (Pen pen = new Pen(tb.Enabled ? Theme.SecondaryButtonBorder(cur) : Theme.DisabledButtonBorder(cur), 1f))
                            g.DrawPath(pen, gp);
                    }
                }
                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;
            };
            pnlSubGame.Resize += delegate
            {
                badgeGame.Location = new Point(lblGameTitle.Right + S(6), Math.Max(0, lblGameTitle.Top - S(1)));
                int w = Math.Max(S(240), pnlSubGame.ClientSize.Width - S(2));
                segGameMode.Width = w;
                int halfBox = Math.Max(S(80), (w - S(96)) / 2);
                txtTcp.Bounds = new Rectangle(S(38), S(59), halfBox, S(19));
                lblUdp.Location = new Point(txtTcp.Right + S(16), S(60));
                txtUdp.Bounds = new Rectangle(lblUdp.Right + S(6), S(59), Math.Max(S(80), w - (lblUdp.Right + S(10))), S(19));
                pnlSubGame.Invalidate();
            };

            pnlSubIpset = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Color.Transparent };
            attachSubDivider(pnlSubIpset, true);
            Label lblIpsetTitle = RegisterPrimary(new Label { Text = "IPSet-фильтр", Font = new Font("Segoe UI Semibold", 9.2f), Location = new Point(0, 6), AutoSize = true });
            HelpBadgeControl badgeIpset = new HelpBadgeControl(
                "IPSet-фильтр",
                "Управляет фильтрацией трафика по спискам IP-адресов:\n• loaded — только из списка ipset-all.txt;\n• none — только по доменам;\n• any — ко всем IP-адресам.")
            { Location = new Point(100, 5) };
            btnResetSubIpset = null;
            cmbIpset = new ThemedComboBox { Location = new Point(0, 29), Width = 220 };
            cmbIpset.Items.AddRange(new object[] { "loaded — только из списка", "none — не фильтровать", "any — фильтровать всё" });
            cmbIpset.SelectedIndexChanged += delegate { if (!suppressSettingEvents) ApplyIpset(); };
            inputControls.Add(cmbIpset);
            btnIpsetUpdate = RegisterButton(Theme.CreateButton("Обновить с GitHub"));
            btnIpsetUpdate.Size = new Size(134, 24);
            btnIpsetUpdate.Font = new Font("Segoe UI Semibold", 8.0f);
            btnIpsetUpdate.Click += delegate { RunTask(Zapret.UpdateIpset, "Обновление IPSet"); };
            pnlSubIpset.Controls.Add(lblIpsetTitle);
            pnlSubIpset.Controls.Add(badgeIpset);
            pnlSubIpset.Controls.Add(cmbIpset);
            pnlSubIpset.Controls.Add(btnIpsetUpdate);
            pnlSubIpset.Resize += delegate
            {
                badgeIpset.Location = new Point(lblIpsetTitle.Right + S(6), Math.Max(0, lblIpsetTitle.Top - S(1)));
                int w = pnlSubIpset.ClientSize.Width;
                int updW = S(136);
                btnIpsetUpdate.Bounds = new Rectangle(Math.Max(S(150), w - updW), S(29), updW, S(24));
                cmbIpset.Width = Math.Max(S(130), btnIpsetUpdate.Left - S(8));
            };

            pnlSubYtWs = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Color.Transparent };
            attachSubDivider(pnlSubYtWs, true);
            Label lblYtWsTitle = RegisterPrimary(new Label { Text = "YouTube WS", Font = new Font("Segoe UI Semibold", 9.2f), Location = new Point(0, 6), AutoSize = true });
            HelpBadgeControl badgeYtWs = new HelpBadgeControl(
                "YouTube WS (Window Size для googlevideo.com)",
                "Настройка обхода замедления и блокировки видеопотока YouTube (googlevideo.com) в zapret-discord-youtube 2.0+:\n• disabled — отключён;\n• ws-fake — фейки + multidisorder;\n• ws-disorder — по умолчанию;\n• ws-disorder2 — альтернативное разбиение.")
            { Location = new Point(100, 5) };
            btnResetSubYtWs = null;
            cmbYoutubeWs = new ThemedComboBox { Location = new Point(0, 29), Width = 320 };
            cmbYoutubeWs.Items.AddRange(new object[]
            {
                "1. disabled — отключён",
                "2. ws-fake — фейки + multidisorder",
                "3. ws-disorder — по умолчанию",
                "4. ws-disorder2 — альтернативный"
            });
            cmbYoutubeWs.SelectedIndexChanged += delegate { if (!suppressSettingEvents) ApplyYoutubeWs(); };
            inputControls.Add(cmbYoutubeWs);
            lblYoutubeWsStatus = RegisterSecondary(new Label
            {
                Text = "Текущий режим: [ws-disorder]",
                Location = new Point(0, 56),
                Size = new Size(320, 17),
                Font = new Font("Segoe UI", 8.1f),
                AutoEllipsis = true
            });
            pnlSubYtWs.Controls.Add(lblYtWsTitle);
            pnlSubYtWs.Controls.Add(badgeYtWs);
            pnlSubYtWs.Controls.Add(cmbYoutubeWs);
            pnlSubYtWs.Controls.Add(lblYoutubeWsStatus);
            pnlSubYtWs.Resize += delegate
            {
                badgeYtWs.Location = new Point(lblYtWsTitle.Right + S(6), Math.Max(0, lblYtWsTitle.Top - S(1)));
                int cw = Math.Max(S(180), pnlSubYtWs.ClientSize.Width - S(2));
                cmbYoutubeWs.Width = cw;
                lblYoutubeWsStatus.Width = cw;
            };

            pnlSubDns = new Panel { Dock = DockStyle.Top, Height = 74, BackColor = Color.Transparent };
            Label lblDnsTitle = RegisterPrimary(new Label { Text = "DNS-сервер", Font = new Font("Segoe UI Semibold", 9.2f), Location = new Point(0, 6), AutoSize = true });
            HelpBadgeControl badgeDns = new HelpBadgeControl(
                "DNS-сервер",
                "Переключает DNS-сервер активного сетевого адаптера Windows (Ethernet / Wi-Fi) и очищает кэш DNS.\nПомогает при ошибке «Этот хост неизвестен».")
            { Location = new Point(100, 5) };
            btnResetSubDns = null;
            cmbDnsPreset = new ThemedComboBox { Location = new Point(0, 29), Width = 320 };
            foreach (DnsPreset pr in DnsManager.Presets)
                cmbDnsPreset.Items.Add(pr.IsAuto ? pr.Name : (pr.Name + " (" + pr.Primary + ")"));
            if (cmbDnsPreset.Items.Count > 0) cmbDnsPreset.SelectedIndex = 0;
            cmbDnsPreset.SelectedIndexChanged += delegate { if (!suppressSettingEvents) ApplyDnsFromCard(); };
            inputControls.Add(cmbDnsPreset);
            lblDnsStatus = RegisterSecondary(new Label
            {
                Text = "Текущий DNS: …",
                Location = new Point(0, 56),
                Size = new Size(320, 17),
                Font = new Font("Segoe UI", 8.1f),
                AutoEllipsis = true
            });
            pnlSubDns.Controls.Add(lblDnsTitle);
            pnlSubDns.Controls.Add(badgeDns);
            pnlSubDns.Controls.Add(cmbDnsPreset);
            pnlSubDns.Controls.Add(lblDnsStatus);
            pnlSubDns.Resize += delegate
            {
                badgeDns.Location = new Point(lblDnsTitle.Right + S(6), Math.Max(0, lblDnsTitle.Top - S(1)));
                int cw = Math.Max(S(180), pnlSubDns.ClientSize.Width - S(2));
                cmbDnsPreset.Width = cw;
                lblDnsStatus.Width = cw;
            };

            pnlParamsBody.Content.Controls.Add(pnlSubDns);
            pnlParamsBody.Content.Controls.Add(pnlSubYtWs);
            pnlParamsBody.Content.Controls.Add(pnlSubIpset);
            pnlParamsBody.Content.Controls.Add(pnlSubGame);
            pnlParamsBody.Content.Controls.Add(pnlSubFake);
            pnlParamsBody.RefreshScrollBounds();

            paramsCard.Controls.Add(pnlParamsBody);
            paramsCard.Controls.Add(spacerUnderPresets);
            paramsCard.Controls.Add(pnlStrategyTrigger);
            paramsCard.Controls.Add(paramsHeader);

            happStage = new HappStagePanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0)
            };
            happStage.BuildBackground = RenderHappStageBg;

            pnlHappModePill = new HappModePillPanel
            {
                Size = new Size(176, 32),
                BackColor = Theme.Current.BgMain
            };
            pnlHappModePill.Paint += OnPaintHappModePill;
            pnlHappModePill.MouseEnter += delegate { happModeHovered = true; pnlHappModePill.Invalidate(); };
            pnlHappModePill.MouseLeave += delegate { happModeHovered = false; pnlHappModePill.Invalidate(); };
            pnlHappModePill.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ShowHappModeMenu();
            };

            btnHeroPower = new AnimatedPowerButton
            {
                OrbMode = true,
                OrbStatusText = "ВЫКЛЮЧЕНО",
                OrbTimerText = "",
                Size = new Size(176, 176)
            };
            btnHeroPower.Click += delegate { ToggleBypassQuick(); };

            pnlOrbCaption = new HappOrbCaptionPanel
            {
                Size = new Size(220, 44),
                BackColor = Theme.Current.BgMain
            };
            pnlOrbCaption.Paint += OnPaintOrbCaption;

            lblConfigDrumHeader = new Label
            {
                Text = "Конфигурации",
                Font = FontDrumHeader,
                ForeColor = Theme.Current.TextMuted,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.BottomLeft
            };

            configDrum = new ConfigDrumControl
            {
                Size = new Size(328, 140),
                BackColor = Theme.Current.BgMain
            };
            configDrum.PresetClicked += pr =>
            {
                ClosePresetTooltip();
                ApplyBypassPresetFromChip(pr);
            };
            configDrum.PresetDeleteClicked += pr =>
            {
                ClosePresetTooltip();
                if (Confirm("Удалить конфигурацию «" + (pr.Name ?? pr.Strategy) + "»?"))
                {
                    PresetManager.Remove(pr.Id);
                    RefreshPresetsStrip();
                }
            };
            configDrum.PresetHovered += pr =>
            {
                if (pr != null) ShowPresetTooltip(configDrum, pr);
                else ClosePresetTooltip();
            };

            btnRestart = new Button { Visible = false };

            btnHappRestart = new HappSideOrbButton
            {
                Glyph = GlyphKind.Refresh,
                CaptionText = "Перезапуск",
                RotateGlyphWhenSpinning = true,
                Size = new Size(84, 84),
                BackColor = Theme.Current.BgMain
            };
            btnHappRestart.Click += delegate
            {
                if (!busy && Zapret.HasActiveVersion) btnHappRestart.IsSpinning = true;
                RunTask(Zapret.Restart, "Перезапуск обхода");
            };
            if (sidebarTip != null) sidebarTip.SetToolTip(btnHappRestart, "Перезапустить обход");

            btnHappPing = new HappSideOrbButton
            {
                Glyph = GlyphKind.Pulse,
                CaptionText = "Пинг",
                Size = new Size(84, 84),
                BackColor = Theme.Current.BgMain
            };
            btnHappPing.Click += delegate { StartProbe(); };
            if (sidebarTip != null) sidebarTip.SetToolTip(btnHappPing, "Проверить пинг Discord и YouTube");

            happWizardSplitBtn = new HappSplitButton
            {
                LabelText = "Мастер настройки",
                LeadingGlyph = GlyphKind.RouteSplit,
                Size = new Size(328, 42)
            };
            happWizardSplitBtn.LeftClick += delegate
            {
                ClosePresetTooltip();
                ClosePresetDropdown(immediate: true);
                CloseHappPopups();
                ShowOnboardingOverlay(autoRun: false);
            };
            happWizardSplitBtn.DropClick += delegate { ShowHappWizardMenu(); };
            if (sidebarTip != null) sidebarTip.SetToolTip(happWizardSplitBtn, "Запустить мастер настройки или открыть автоподбор");

            happStage.Controls.Add(pnlHappModePill);
            happStage.Controls.Add(btnHeroPower);
            happStage.Controls.Add(btnHappRestart);
            happStage.Controls.Add(btnHappPing);
            happStage.Controls.Add(pnlOrbCaption);
            happStage.Controls.Add(lblConfigDrumHeader);
            happStage.Controls.Add(configDrum);
            happStage.Controls.Add(happWizardSplitBtn);

            Action layoutHappStage = delegate
            {
                int w = happStage.ClientSize.Width;
                int h = happStage.ClientSize.Height;
                if (w <= 40 || h <= 40) return;

                int modeW = S(178);
                int modeH = S(32);
                pnlHappModePill.Bounds = new Rectangle(Math.Max(S(12), w - modeW - S(16)), S(14), modeW, modeH);

                int rowW = Math.Max(S(240), Math.Min(S(344), w - S(40)));
                int rowX = (w - rowW) / 2;
                int splitH = S(42);
                int gapBottom = S(12);
                int bottomPad = S(20);
                int drumH = Math.Max(S(116), Math.Min(S(140), (int)(h * 0.25f)));
                int hdrH = S(18);
                int hdrGap = S(4);

                int splitY = Math.Max(S(340), h - bottomPad - splitH);
                int drumY = splitY - gapBottom - drumH;
                int hdrY = drumY - hdrGap - hdrH;

                int capH = S(42);
                int capGap = S(6);
                int sideW = S(84);
                int sideH = S(84);
                int orbTopMin = modeH + S(20);
                int groupAvail = Math.Max(S(160), hdrY - orbTopMin - S(10));
                int maxOrbByWidth = Math.Max(S(122), w - sideW * 2 - S(52));
                int orbSz = Math.Max(S(122), Math.Min(S(180), Math.Min(groupAvail - capH - capGap, maxOrbByWidth)));
                int groupH = orbSz + capGap + capH;
                int orbY = orbTopMin + Math.Max(0, (hdrY - orbTopMin - groupH) / 2);
                int orbX = (w - orbSz) / 2;

                btnHeroPower.Bounds = new Rectangle(orbX, orbY, orbSz, orbSz);
                int sideGap = Math.Max(S(10), Math.Min(S(30), (w - orbSz - sideW * 2) / 4));
                int sideCircleCenterY = orbY + orbSz / 2;
                int sideY = sideCircleCenterY - S(32);
                btnHappRestart.Bounds = new Rectangle(Math.Max(S(8), orbX - sideGap - sideW), sideY, sideW, sideH);
                btnHappPing.Bounds = new Rectangle(Math.Min(w - sideW - S(8), orbX + orbSz + sideGap), sideY, sideW, sideH);

                pnlOrbCaption.Bounds = new Rectangle((w - rowW) / 2, orbY + orbSz + capGap, rowW, capH);
                lblConfigDrumHeader.Bounds = new Rectangle(rowX + S(4), hdrY, rowW - S(8), hdrH);
                configDrum.Bounds = new Rectangle(rowX, drumY, rowW, drumH);
                happWizardSplitBtn.Bounds = new Rectangle(rowX, splitY, rowW, splitH);
            };
            happStage.Resize += delegate { layoutHappStage(); };
            layoutHappStage();

            grid.Controls.Add(paramsCard, 0, 0);
            grid.Controls.Add(happStage, 1, 0);
            grid.ResumeLayout(false);

            page.Controls.Add(grid);
            page.ResumeLayout(false);
            return page;
        }

        sealed class PresetTriggerPanel : Panel
        {
            public PresetTriggerPanel()
            {
                DoubleBuffered = true;
                TabStop = false;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }

        BypassPreset GetDisplayPreset()
        {
            if (cachedPresets.Count == 0) return null;
            string activeId = PresetManager.GetActivePresetId();
            if (!string.IsNullOrEmpty(activeId))
            {
                foreach (BypassPreset p in cachedPresets)
                {
                    if (string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase))
                        return p;
                }
            }
            return cachedPresets[0];
        }

        void OnPaintPresetTrigger(object sender, PaintEventArgs e)
        {
            if (pnlPresetTrigger == null || pnlPresetTrigger.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(p.BgCard);

            int w = pnlPresetTrigger.ClientSize.Width;
            int h = pnlPresetTrigger.ClientSize.Height;
            if (w <= 20 || h <= 12) return;

            bool isOpen = presetDropdown != null && !presetDropdown.IsDisposed;
            Color bg = isOpen ? p.BgSelected : (presetTriggerHovered ? p.BgHover : p.BgInput);
            Color bd = isOpen || presetTriggerHovered ? p.Accent : p.Border;

            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            RectangleF box = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            float rad = Math.Min(S(6), Math.Min(box.Width, box.Height) / 2f);
            using (GraphicsPath gp = Theme.CreateRoundedPath(box, rad))
            {
                using (SolidBrush br = new SolidBrush(bg))
                    g.FillPath(br, gp);
                using (Pen pen = new Pen(bd, 1f))
                    g.DrawPath(pen, gp);
            }
            g.PixelOffsetMode = prevOffset;

            BypassPreset shown = GetDisplayPreset();
            string activeId = PresetManager.GetActivePresetId();
            bool hasActive = shown != null && !string.IsNullOrEmpty(activeId)
                && string.Equals(shown.Id, activeId, StringComparison.OrdinalIgnoreCase);

            string currentStrat = lastKnownRunningForTimer
                ? Settings.Get("LastStrategy", "")
                : (listStrategies != null && listStrategies.SelectedItem != null
                    ? (listStrategies.SelectedItem as string ?? "")
                    : Settings.Get("LastStrategy", ""));
            string curIpsetKey = savedIpsetIndex == 0 ? "loaded" : (savedIpsetIndex == 1 ? "none" : "any");
            string curYtKey = (savedYoutubeWsIndex >= 0 && savedYoutubeWsIndex < Zapret.YoutubeWsModes.Length)
                ? Zapret.YoutubeWsModes[savedYoutubeWsIndex]
                : "";
            PresetSyncState syncState = hasActive
                ? PresetManager.EvaluateSyncState(shown, currentStrat, curIpsetKey, curYtKey, savedFakeDiscord, savedFakeGame, Zapret.IsV2)
                : PresetSyncState.None;

            int dotSz = Math.Max(5, S(7));
            int dotY = (h - dotSz) / 2;
            Color dotCol;
            if (shown == null) dotCol = p.TextMuted;
            else if (syncState == PresetSyncState.ExactMatch) dotCol = p.Success;
            else if (syncState == PresetSyncState.ModifiedParams) dotCol = p.Warning;
            else dotCol = p.TextMuted;
            using (SolidBrush dbr = new SolidBrush(dotCol))
                g.FillEllipse(dbr, S(10), dotY, dotSz, dotSz);

            int leftX = S(24);
            string titleText = cachedPresets.Count > 0
                ? ("Конфигурации (" + cachedPresets.Count + ")")
                : "Конфигурации";

            Size tSz = TextRenderer.MeasureText(g, titleText, FontPresetTitle, new Size(w, h), TextFormatFlags.NoPadding);
            int tW = Math.Min(tSz.Width + S(4), S(160));
            TextRenderer.DrawText(g, titleText, FontPresetTitle,
                new Rectangle(leftX, 0, tW, h), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            leftX += tW + S(10);

            string chev = isOpen ? "▴" : "▾";
            int chevW = S(22);
            Rectangle chevRect = new Rectangle(w - chevW - S(6), 0, chevW, h);
            TextRenderer.DrawText(g, chev, FontPresetBold, chevRect,
                isOpen || presetTriggerHovered ? p.Accent : p.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int valueW = Math.Max(S(40), chevRect.Left - S(6) - leftX);
            string valueText = shown != null ? (shown.Name ?? shown.Strategy) : "Не выбрана";
            Color valueCol = (shown != null && syncState == PresetSyncState.ExactMatch) ? p.Accent : p.TextSecondary;
            TextRenderer.DrawText(g, valueText, FontPresetBody,
                new Rectangle(leftX, 0, valueW, h), valueCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        void ClosePresetTooltip()
        {
            if (presetTooltipPopup != null)
            {
                try { presetTooltipPopup.Close(); presetTooltipPopup.Dispose(); } catch { }
                presetTooltipPopup = null;
            }
        }

        void ShowPresetTooltip(Control anchor, BypassPreset preset)
        {
            if (preset == null || anchor == null || anchor.IsDisposed || !anchor.IsHandleCreated)
                return;
            if (presetTooltipPopup != null && !presetTooltipPopup.IsDisposed)
                return;

            presetTooltipPopup = new HelpTooltipPopup("Пресет: " + (preset.Name ?? preset.Strategy), preset.FullTooltipBody());

            int gap = S(6);
            int margin = S(8);
            Point pt = anchor.PointToScreen(new Point(0, anchor.Height + gap));
            Rectangle wa = Screen.FromControl(anchor).WorkingArea;
            int x = Math.Max(wa.Left + margin, Math.Min(pt.X, wa.Right - presetTooltipPopup.Width - margin));
            int y = pt.Y;
            if (y + presetTooltipPopup.Height > wa.Bottom - margin)
                y = anchor.PointToScreen(Point.Empty).Y - presetTooltipPopup.Height - gap;
            if (y < wa.Top + margin)
                y = wa.Top + margin;

            presetTooltipPopup.ShowNoActivateAt(new Point(x, y));
        }

        void ClosePresetDropdown(bool immediate)
        {
            CloseHappPopups();
            if (presetDropdown == null || presetDropdown.IsDisposed) return;
            if (immediate) presetDropdown.CloseImmediate();
            else presetDropdown.BeginClose();
        }

        void TogglePresetDropdown()
        {
            if (presetDropdown != null && !presetDropdown.IsDisposed)
            {
                ClosePresetDropdown(immediate: false);
                return;
            }

            long elapsedMs = (DateTime.UtcNow.Ticks - presetDropdownClosedAt) / TimeSpan.TicksPerMillisecond;
            if (elapsedMs >= 0 && elapsedMs < 180)
                return;

            ClosePresetTooltip();
            CloseBypassStrategyPopup();
            CloseUpdateDropdown(immediate: true);

            List<BypassPreset> list = PresetManager.GetAll();
            cachedPresets.Clear();
            cachedPresets.AddRange(list);

            string activeStrategy = "";
            BypassPreset active = GetDisplayPreset();
            string activeId = PresetManager.GetActivePresetId();
            if (active != null && !string.IsNullOrEmpty(activeId)
                && string.Equals(active.Id, activeId, StringComparison.OrdinalIgnoreCase))
            {
                activeStrategy = active.Strategy ?? "";
            }

            presetDropdown = new PresetDropdownPopup(
                list,
                activeStrategy,
                chosen => ApplyBypassPresetFromChip(chosen),
                deleted =>
                {
                    if (deleted != null) PresetManager.Remove(deleted.Id);
                    RefreshPresetsStrip();
                },
                () => ShowOnboardingOverlay(autoRun: false),
                () =>
                {
                    presetDropdownClosedAt = DateTime.UtcNow.Ticks;
                    presetDropdown = null;
                    if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed)
                        pnlPresetTrigger.Invalidate();
                });

            if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed && pnlPresetTrigger.IsHandleCreated)
            {
                Point screenPt = pnlPresetTrigger.PointToScreen(new Point(0, pnlPresetTrigger.Height + S(4)));
                presetDropdown.ShowAnimatedAt(this, screenPt);
                pnlPresetTrigger.Invalidate();
            }
        }

        void ApplyBypassPresetFromChip(BypassPreset preset)
        {
            if (preset == null || busy) return;
            ClosePresetTooltip();
            ClosePresetDropdown(immediate: true);
            busy = true;
            SetStatusText("Применение конфигурации: " + preset.Strategy + "…");
            Task.Run(delegate
            {
                string msg = "";
                bool ok = false;
                try { ok = PresetManager.ApplyPreset(preset, out msg); }
                catch (Exception ex) { msg = "Ошибка применения конфигурации: " + ex.Message; }

                BeginUi(delegate
                {
                    busy = false;
                    LoadAllUiState();
                    RefreshStatus();
                    SetStatusText(ok ? ("Конфигурация активна: " + preset.Strategy) : "Ошибка запуска конфигурации");
                    Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                    if (ok) StartProbe();
                });
            });
        }

        void RefreshPresetsStrip()
        {
            ClosePresetTooltip();
            cachedPresets.Clear();
            cachedPresets.AddRange(PresetManager.GetAll());

            if (lblConfigDrumHeader != null && !lblConfigDrumHeader.IsDisposed)
            {
                lblConfigDrumHeader.Text = cachedPresets.Count > 0
                    ? ("Конфигурации (" + cachedPresets.Count + ")")
                    : "Конфигурации";
                lblConfigDrumHeader.ForeColor = Theme.Current.TextMuted;
            }
            if (configDrum != null && !configDrum.IsDisposed)
            {
                configDrum.BackColor = Theme.Current.BgMain;
                configDrum.SetItems(cachedPresets, PresetManager.GetActivePresetId());
            }
            if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed)
            {
                pnlPresetTrigger.BackColor = Theme.Current.BgCard;
                pnlPresetTrigger.Invalidate();
            }
        }

        const int StratColDcW = 28;
        const int StratColVoiceW = 42;
        const int StratColYtW = 28;
        const int StratColPingW = 48;
        const int StratColStabW = 42;
        const int StratColPadRight = 6;

        static void ComputeStratColX(
            int rightEdge, int wDc, int wVoice, int wYt, int wPing, int wStab,
            out int xDc, out int xVoice, out int xYt, out int xPing, out int xStab)
        {
            xStab = rightEdge - wStab;
            xPing = xStab - wPing;
            xYt = xPing - wYt;
            xVoice = xYt - wVoice;
            xDc = xVoice - wDc;
        }

        void OnPaintStrategyColsHeader(object sender, PaintEventArgs e)
        {
            if (pnlStratCols == null || pnlStratCols.IsDisposed) return;
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            int w = pnlStratCols.Width;
            int h = pnlStratCols.Height;
            if (w <= 2 || h <= 2) return;

            using (SolidBrush bg = new SolidBrush(p.BgSidebar))
                g.FillRectangle(bg, 0, 0, w, h);
            using (Pen borderPen = new Pen(p.Border))
                g.DrawLine(borderPen, 0, h - 1, w - 1, h - 1);

            int contentW = (listStrategies != null && !listStrategies.IsDisposed && listStrategies.ContentRight > 0)
                ? listStrategies.ContentRight
                : w;
            int wDc = S(StratColDcW);
            int wVoice = S(StratColVoiceW);
            int wYt = S(StratColYtW);
            int wPing = S(StratColPingW);
            int wStab = S(StratColStabW);
            int rightEdge = Math.Max(S(200), contentW - S(StratColPadRight));
            int xDc, xVoice, xYt, xPing, xStab;
            ComputeStratColX(rightEdge, wDc, wVoice, wYt, wPing, wStab, out xDc, out xVoice, out xYt, out xPing, out xStab);

            int nameX = S(22);
            int nameW = Math.Max(S(40), xDc - nameX - S(2));
            TextRenderer.DrawText(g, "Конфиг", FontStratColHeader, new Rectangle(nameX, 0, nameW, h - 1), p.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "DS", FontStratColHeader, new Rectangle(xDc, 0, wDc, h - 1), p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "Голос", FontStratColHeader, new Rectangle(xVoice, 0, wVoice, h - 1), p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "YT", FontStratColHeader, new Rectangle(xYt, 0, wYt, h - 1), p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "Пинг", FontStratColHeader, new Rectangle(xPing, 0, wPing, h - 1), p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "Стаб.", FontStratColHeader, new Rectangle(xStab, 0, wStab, h - 1), p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        void DrawStrategyListRow(Graphics g, Rectangle bounds, int index, string name, bool selected)
        {
            if (listStrategies == null || bounds.Width <= 0) return;

            name = name ?? "";
            ThemePalette p = Theme.Current;
            bool hovered = !selected && index == hoveredStrategyIdx;

            Color bg = selected ? p.BgSelected : (hovered ? p.BgHover : p.BgInput);
            using (SolidBrush br = new SolidBrush(bg))
                g.FillRectangle(br, bounds);

            if (selected)
            {
                using (SolidBrush acc = new SolidBrush(p.Accent))
                    g.FillRectangle(acc, bounds.Left, bounds.Top, S(3), bounds.Height);
            }

            StrategyStatEntry st = StrategyStats.Get(name);
            bool hasData = st != null && st.HasData;

            int dotSz = S(7);
            int dotX = bounds.Left + S(9);
            int dotY = bounds.Top + (bounds.Height - dotSz) / 2;
            SmoothingMode prevSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!hasData)
            {
                using (Pen pen = new Pen(p.TextMuted, 1.3f))
                    g.DrawEllipse(pen, dotX, dotY, dotSz, dotSz);
            }
            else
            {
                using (SolidBrush dotBr = new SolidBrush(StrategyTierColor(st.PriorityTier, st.VoiceTested)))
                    g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
            }
            g.SmoothingMode = prevSmooth;

            int wDc = S(StratColDcW);
            int wVoice = S(StratColVoiceW);
            int wYt = S(StratColYtW);
            int wPing = S(StratColPingW);
            int wStab = S(StratColStabW);
            int rightEdge = bounds.Right - S(StratColPadRight);
            int xDc, xVoice, xYt, xPing, xStab;
            ComputeStratColX(rightEdge, wDc, wVoice, wYt, wPing, wStab, out xDc, out xVoice, out xYt, out xPing, out xStab);

            int nameX = bounds.Left + S(22);
            int unprovW = S(92);
            int nameRight = hasData ? xDc : (rightEdge - unprovW);
            int nameW = Math.Max(S(40), nameRight - nameX - S(4));
            Rectangle nameRect = new Rectangle(nameX, bounds.Top, nameW, bounds.Height);
            Color nameCol = hasData ? p.TextPrimary : p.TextSecondary;
            TextRenderer.DrawText(g, name, selected ? FontStratItemBold : FontStratItem, nameRect, nameCol, bg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (hasData)
            {
                int stDot = S(8);
                float dcX = xDc + (wDc - stDot) / 2f;
                float ytX = xYt + (wYt - stDot) / 2f;
                float stY = bounds.Top + (bounds.Height - stDot) / 2f;

                SmoothingMode prevStSmooth = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color dcCol = st.DiscordWorking ? p.Success : p.Danger;
                using (SolidBrush dcBr = new SolidBrush(dcCol))
                    g.FillEllipse(dcBr, dcX, stY, stDot, stDot);

                Color ytCol = st.YouTubeWorking ? p.Success : p.Danger;
                using (SolidBrush ytBr = new SolidBrush(ytCol))
                    g.FillEllipse(ytBr, ytX, stY, stDot, stDot);
                g.SmoothingMode = prevStSmooth;

                Color voiceCol;
                if (st.VoicePerfect) voiceCol = p.Success;
                else if (st.VoiceWorking) voiceCol = p.Warning;
                else if (st.VoiceTested && !st.VoiceWorking) voiceCol = p.Danger;
                else if (st.VoiceUsedFallback && st.VoiceUdpSent > 0) voiceCol = st.VoiceUdpReplies > 0 ? p.Success : p.Danger;
                else voiceCol = p.TextMuted;

                TextRenderer.DrawText(g, st.FormatVoice(), FontStratMetricSemi,
                    new Rectangle(xVoice, bounds.Top, wVoice, bounds.Height), voiceCol, bg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                string pingTxt = st.AvgPingMs >= 0 ? (st.AvgPingMs + " мс") : "—";
                TextRenderer.DrawText(g, pingTxt, FontStratMetricReg,
                    new Rectangle(xPing, bounds.Top, wPing, bounds.Height), p.TextSecondary, bg,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                Color stabCol;
                if (st.StabilityPct < 0) stabCol = p.TextMuted;
                else if (st.StabilityPct >= 67) stabCol = p.Success;
                else if (st.StabilityPct >= 50) stabCol = p.Warning;
                else stabCol = p.Danger;

                string stabTxt = st.StabilityPct >= 0 ? (st.StabilityPct + "%") : "—";
                TextRenderer.DrawText(g, stabTxt, FontStratMetricSemi,
                    new Rectangle(xStab, bounds.Top, wStab, bounds.Height), stabCol, bg,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            else
            {
                int unw = S(90);
                TextRenderer.DrawText(g, "не проверен", FontStratUnprov,
                    new Rectangle(rightEdge - unw, bounds.Top, unw, bounds.Height), p.TextMuted, bg,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }

        void ClearStrategyListHover()
        {
            int prev = hoveredStrategyIdx;
            if (prev < 0) return;
            hoveredStrategyIdx = -1;
            if (listStrategies != null && !listStrategies.IsDisposed && prev < listStrategies.Items.Count)
            {
                try { listStrategies.Invalidate(listStrategies.GetItemRectangle(prev)); } catch { }
            }
        }

        void CloseBypassStrategyPopup()
        {
            if (bypassStrategyPopupTimer != null)
                bypassStrategyPopupTimer.Stop();
            pendingStrategyPopupIdx = -1;
            bypassStrategyPopupKey = null;
            if (bypassStrategyPopup != null)
            {
                try { bypassStrategyPopup.Close(); bypassStrategyPopup.Dispose(); } catch { }
                bypassStrategyPopup = null;
            }
        }

        void OnStrategyListMouseMove(object sender, MouseEventArgs e)
        {
            if (listStrategies == null || listStrategies.IsDisposed) return;
            int idx = listStrategies.IndexFromPoint(e.Location);
            if (idx < 0 || idx >= listStrategies.Items.Count)
            {
                ClearStrategyListHover();
                CloseBypassStrategyPopup();
                return;
            }

            Rectangle rowRect;
            try { rowRect = listStrategies.GetItemRectangle(idx); }
            catch
            {
                ClearStrategyListHover();
                CloseBypassStrategyPopup();
                return;
            }
            if (!rowRect.Contains(e.Location))
            {
                ClearStrategyListHover();
                CloseBypassStrategyPopup();
                return;
            }

            if (idx != hoveredStrategyIdx)
            {
                int prev = hoveredStrategyIdx;
                hoveredStrategyIdx = idx;
                if (prev >= 0 && prev < listStrategies.Items.Count)
                {
                    try { listStrategies.Invalidate(listStrategies.GetItemRectangle(prev)); } catch { }
                }
                listStrategies.Invalidate(rowRect);
            }

            if (idx == pendingStrategyPopupIdx)
                return;

            if (bypassStrategyPopup != null)
            {
                try { bypassStrategyPopup.Close(); bypassStrategyPopup.Dispose(); } catch { }
                bypassStrategyPopup = null;
                bypassStrategyPopupKey = null;
            }
            pendingStrategyPopupIdx = idx;
            pendingStrategyPopupRect = rowRect;
            if (bypassStrategyPopupTimer == null)
            {
                bypassStrategyPopupTimer = new System.Windows.Forms.Timer { Interval = 240 };
                bypassStrategyPopupTimer.Tick += OnBypassStrategyPopupTimerTick;
            }
            bypassStrategyPopupTimer.Stop();
            bypassStrategyPopupTimer.Start();
        }

        void OnBypassStrategyPopupTimerTick(object sender, EventArgs e)
        {
            if (bypassStrategyPopupTimer != null) bypassStrategyPopupTimer.Stop();
            if (IsDisposed || listStrategies == null || listStrategies.IsDisposed || !listStrategies.Visible || IsWindowDragActive)
                return;

            int idx = pendingStrategyPopupIdx;
            if (idx < 0 || idx >= listStrategies.Items.Count) return;

            Point curLocal = listStrategies.PointToClient(Control.MousePosition);
            if (!listStrategies.ClientRectangle.Contains(curLocal)) return;
            int curIdx = listStrategies.IndexFromPoint(curLocal);
            if (curIdx != idx) return;

            Rectangle rowRect = pendingStrategyPopupRect;
            try { rowRect = listStrategies.GetItemRectangle(idx); } catch { }
            ShowBypassStrategyPopupForRow(idx, rowRect);
        }

        void ShowBypassStrategyPopupForRow(int idx, Rectangle rowRect)
        {
            if (listStrategies == null || listStrategies.IsDisposed || idx < 0 || idx >= listStrategies.Items.Count)
                return;
            string name = listStrategies.Items[idx] as string;
            if (string.IsNullOrEmpty(name))
            {
                CloseBypassStrategyPopup();
                return;
            }

            StrategyStatEntry st = StrategyStats.Get(name);
            string key = name + "|" + (st != null ? (st.TestedAt.Ticks + "|" + st.StabilityPct + "|" + st.VoiceUdpReplies + "|" + st.TotalOk) : "untested");
            if (bypassStrategyPopupKey == key && bypassStrategyPopup != null && !bypassStrategyPopup.IsDisposed)
                return;

            if (bypassStrategyPopup != null)
            {
                try { bypassStrategyPopup.Close(); bypassStrategyPopup.Dispose(); } catch { }
                bypassStrategyPopup = null;
            }
            bypassStrategyPopupKey = key;

            StringBuilder sb = new StringBuilder();
            if (st != null && st.HasData)
            {
                sb.Append("• Discord: ").Append(st.DiscordWorking ? "OK" : "нет")
                  .Append(" (").Append(st.DiscordOk).Append('/').Append(st.DiscordTotal).Append(")\n");

                if (st.VoiceTested)
                {
                    sb.Append("• Голос UDP: ").Append(st.FormatVoice());
                    if (st.VoiceUdpMs >= 0) sb.Append(" (").Append(st.VoiceUdpMs).Append(" мс)");
                    sb.Append('\n');
                }
                else
                {
                    sb.Append("• Голос UDP: ").Append(st.FormatVoice()).Append('\n');
                }

                if (st.MediaWsTested)
                    sb.Append("• Media WS: ").Append(st.MediaWsOk ? "OK" : "сбой").Append('\n');

                sb.Append("• YouTube: ").Append(st.YouTubeWorking ? "OK" : "нет")
                  .Append(" (").Append(st.YouTubeOk).Append('/').Append(st.YouTubeTotal).Append(')');
                if (st.YouTubeVideoTested)
                    sb.Append(st.YouTubeVideoOk ? " — видео OK" : " — видео недоступно");
                sb.Append('\n');

                sb.Append("• Средний пинг: ").Append(st.AvgPingMs >= 0 ? st.AvgPingMs + " мс" : "—").Append('\n');
                sb.Append("• Стабильность: ").Append(st.FormatStability()).Append('\n');
                sb.Append("• Проверено: ").Append(st.TestedAt.ToString("dd.MM HH:mm"));

                List<ProbeResult> details = null;
                lock (compareRowDetails)
                {
                    compareRowDetails.TryGetValue(name, out details);
                }
                if (details != null && details.Count > 0)
                {
                    sb.Append("\n\nСерверы:");
                    foreach (ProbeResult r in details)
                    {
                        if (r == null || r.Target == null) continue;
                        bool good = ProbeReachable(r);
                        long ms = EffectivePingMs(r);
                        sb.Append("\n• ").Append(FriendlyProbeName(r.Target)).Append(" — ");
                        if (good)
                            sb.Append(ms >= 0 ? (ms + " мс") : "OK");
                        else
                            sb.Append(string.IsNullOrWhiteSpace(r.Detail) ? "нет ответа" : r.Detail);
                    }
                }
            }
            else
            {
                sb.Append("Стратегия ещё не проверялась.\nНажмите «Автоподбор» или «Протестировать стратегии» на вкладке «Тестирование».");
            }

            bypassStrategyPopup = new HelpTooltipPopup(name, sb.ToString());

            Point pt = listStrategies.PointToScreen(new Point(rowRect.Right + 6, rowRect.Top));
            Rectangle wa = Screen.FromControl(listStrategies).WorkingArea;
            int x = pt.X;
            int y = pt.Y;
            if (x + bypassStrategyPopup.Width > wa.Right - 8)
                x = Math.Max(wa.Left + 8, Math.Min(listStrategies.PointToScreen(new Point(rowRect.Left + 12, rowRect.Top)).X, wa.Right - bypassStrategyPopup.Width - 8));
            if (y + bypassStrategyPopup.Height > wa.Bottom - 8)
                y = Math.Max(wa.Top + 8, wa.Bottom - bypassStrategyPopup.Height - 8);
            if (y < wa.Top + 8) y = wa.Top + 8;

            bypassStrategyPopup.ShowNoActivateAt(new Point(x, y));
        }

        void UpdateGamePortBoxesEnabled()
        {
            if (segGameMode == null) return;
            int idx = segGameMode.SelectedIndex;
            bool tcpOn = idx == 1 || idx == 2;
            bool udpOn = idx == 1 || idx == 3;
            if (txtTcp != null) txtTcp.Enabled = tcpOn;
            if (txtUdp != null) txtUdp.Enabled = udpOn;
            if (pnlSubGame != null) pnlSubGame.Invalidate();
        }

        void RefreshStrategies()
        {
            List<string> sorted = StrategyStats.SortStrategies(Zapret.Strategies());
            allLoadedStrategies.Clear();
            allLoadedStrategies.AddRange(sorted);
            ApplyStrategyFilter();
        }

        void ApplyStrategyFilter()
        {
            if (listStrategies == null || listStrategies.IsDisposed) return;
            string prev = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
            string query = txtStrategySearch != null ? (txtStrategySearch.Text ?? "").Trim() : "";
            string activeRunning = Settings.Get("LastStrategy", "");

            hoveredStrategyIdx = -1;
            List<string> filtered = new List<string>();
            foreach (string s in allLoadedStrategies)
            {
                if (query.Length > 0 && s.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (stratWorkingOnly && !string.Equals(s, activeRunning, StringComparison.OrdinalIgnoreCase))
                {
                    StrategyStatEntry st = StrategyStats.Get(s);
                    if (st == null || !st.HasData || (!st.DiscordWorking && !st.YouTubeWorking))
                        continue;
                }
                filtered.Add(s);
            }
            listStrategies.BeginUpdate();
            listStrategies.SetItems(filtered);
            listStrategies.EndUpdate();
            int idx = listStrategies.IndexOf(prev);
            if (idx < 0 && listStrategies.Items.Count > 0) idx = 0;
            if (idx >= 0) listStrategies.SelectedIndex = idx;
            UpdateStrategyInfo();
            if (pnlStratCols != null) pnlStratCols.Invalidate();
        }

        void UpdateStrategyInfo()
        {
            if (lblStrategyPath == null || listStrategies == null) return;
            string s = listStrategies.SelectedItem as string;
            if (s == null)
            {
                lblStrategyPath.Text = "Стратегии не найдены";
                return;
            }
            int totalKey = KeyTargets().Count;
            StrategyStatEntry st = StrategyStats.Get(s);
            if (st != null && st.HasData)
            {
                int tot = st.YouTubeTotal + st.DiscordTotal;
                if (tot <= 0) tot = totalKey;
                lblStrategyPath.Text = string.Format(
                    "{0}.bat  •  DS: {1}  •  Голос: {2}  •  YT: {3}\nСерверов: {4}/{5}  •  Пинг: {6}  •  Стаб.: {7}  •  {8}",
                    s,
                    st.DiscordWorking ? "OK" : "нет",
                    st.FormatVoice(),
                    st.YouTubeWorking ? "OK" : "нет",
                    st.TotalOk,
                    tot,
                    st.AvgPingMs >= 0 ? (st.AvgPingMs + " мс") : "—",
                    st.FormatStability(),
                    st.TestedAt.ToString("dd.MM HH:mm"));
            }
            else
            {
                lblStrategyPath.Text = s + ".bat  •  ещё не проверялась\nЗапустите «Автоподбор» или «Тестирование» для оценки Discord, голоса и YouTube.";
            }
            listStrategies.Invalidate();
            if (pnlStratCols != null) pnlStratCols.Invalidate();
        }

        void StartParameterTuning()
        {
            if (busy || compareCts != null) return;
            CancelWatchdogRecovery();
            if (!Zapret.HasActiveVersion)
            {
                Warn("Сначала добавьте или скачайте версию Zapret на вкладке «Версии Zapret».");
                SwitchPage(3);
                return;
            }
            string strategy = listStrategies.SelectedItem as string;
            if (string.IsNullOrEmpty(strategy))
            {
                Warn("Выберите стратегию в списке слева.");
                return;
            }

            if (Zapret.IsWinwsRunning() && !Zapret.IsMainBypassIsolated())
            {
                Log.Write("Основной обход запущен без изоляции тестовых портов — для точного результата перезапустите обход.", LogKind.Warn);
                Notify("Основной обход запущен по старым правилам и может влиять на тест — нажмите «Перезапустить» на вкладке «Обход».", ToastKind.Warning);
            }

            using (ParamTuningDialog dlg = new ParamTuningDialog(strategy, NetworkProbe.AllTargets()))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    LoadAllUiState();
                    bool wasRunning = Zapret.IsWinwsRunning();
                    if (wasRunning)
                    {
                        RunTask(Zapret.Restart, "Перезапуск с подобранными параметрами");
                    }
                    else
                    {
                        Notify("Параметры применены (IPSet: " + (dlg.BestIpset ?? "—") +
                            (string.IsNullOrEmpty(dlg.BestYoutubeWs) ? "" : ", YouTube WS: " + dlg.BestYoutubeWs) +
                            (string.IsNullOrEmpty(dlg.BestDiscordFake) ? "" : ", Discord UDP: " + dlg.BestDiscordFake) + ").",
                            ToastKind.Success);
                    }
                }
            }
        }

        void StartSelectedStrategy()
        {
            string strat = listStrategies.SelectedItem as string ?? Settings.Get("LastStrategy", "");
            if (string.IsNullOrEmpty(strat))
            {
                Warn("Выберите стратегию в списке.");
                return;
            }
            Settings.Set("LastStrategy", strat);
            Settings.SetBool("BypassDesired", true);
            if (sparkline != null) sparkline.ResetHistory();
            RefreshPresetsStrip();
            RunTask(() => Zapret.StartBypass(strat), "Запуск " + strat);
        }

        string CurrentUiGameMode()
        {
            if (segGameMode == null) return "disabled";
            switch (segGameMode.SelectedIndex)
            {
                case 1: return "all";
                case 2: return "tcp";
                case 3: return "udp";
                default: return "disabled";
            }
        }

        int CountDirtyFilters(out bool fakeDirty, out bool gameDirty, out bool ipsetDirty, out bool wsDirty, out bool dnsDirty)
        {
            bool hasVer = Zapret.HasActiveVersion;
            bool isV2 = hasVer && Zapret.IsV2;

            string curD = cmbFakeDiscord != null ? (cmbFakeDiscord.SelectedItem as string ?? "") : "";
            string curG = cmbFakeGame != null ? (cmbFakeGame.SelectedItem as string ?? "") : "";
            fakeDirty = hasVer && (cmbFakeDiscord.Items.Count > 0 || cmbFakeGame.Items.Count > 0)
                && (!string.Equals(curD, savedFakeDiscord, StringComparison.Ordinal)
                 || !string.Equals(curG, savedFakeGame, StringComparison.Ordinal));

            string curTcp = txtTcp != null ? txtTcp.Text.Replace(" ", "") : "";
            string curUdp = txtUdp != null ? txtUdp.Text.Replace(" ", "") : "";
            gameDirty = hasVer && (
                !string.Equals(CurrentUiGameMode(), savedGameMode, StringComparison.Ordinal)
                || !string.Equals(curTcp, savedGameTcp, StringComparison.Ordinal)
                || !string.Equals(curUdp, savedGameUdp, StringComparison.Ordinal));

            int curIpset = cmbIpset != null ? cmbIpset.SelectedIndex : 1;
            ipsetDirty = hasVer && curIpset >= 0 && curIpset != savedIpsetIndex;

            int curWs = cmbYoutubeWs != null ? cmbYoutubeWs.SelectedIndex : 2;
            wsDirty = isV2 && curWs >= 0 && curWs != savedYoutubeWsIndex;

            int curDns = cmbDnsPreset != null ? cmbDnsPreset.SelectedIndex : 0;
            dnsDirty = curDns >= 0 && curDns != savedDnsIndex;

            int count = 0;
            if (fakeDirty) count++;
            if (gameDirty) count++;
            if (ipsetDirty) count++;
            if (wsDirty) count++;
            if (dnsDirty) count++;
            return count;
        }

        void UpdateFilterApplyButtons()
        {
            bool hasVer = Zapret.HasActiveVersion;
            bool isV2 = hasVer && Zapret.IsV2;

            bool fakeDirty, gameDirty, ipsetDirty, wsDirty, dnsDirty;
            int dirtyCount = CountDirtyFilters(out fakeDirty, out gameDirty, out ipsetDirty, out wsDirty, out dnsDirty);

            if (btnResetSubFake != null) btnResetSubFake.Enabled = hasVer && (cmbFakeDiscord.Items.Count > 0 || cmbFakeGame.Items.Count > 0);
            if (btnResetSubGame != null) btnResetSubGame.Enabled = hasVer;
            if (btnResetSubIpset != null) btnResetSubIpset.Enabled = hasVer;
            if (btnResetSubYtWs != null) btnResetSubYtWs.Enabled = isV2;
            if (btnResetSubDns != null) btnResetSubDns.Enabled = true;

            if (btnParamsApplyAll != null)
            {
                btnParamsApplyAll.Enabled = dirtyCount > 0;
                btnParamsApplyAll.Text = dirtyCount > 0
                    ? ("Применить изменения (" + dirtyCount + ")")
                    : "Применить изменения";
            }
            if (btnParamsCancelAll != null)
                btnParamsCancelAll.Enabled = dirtyCount > 0;
            if (lblParamsDirtyBadge != null)
            {
                lblParamsDirtyBadge.Visible = dirtyCount > 0;
                lblParamsDirtyBadge.Text = dirtyCount > 0 ? ("Изменено: " + dirtyCount) : "";
                lblParamsDirtyBadge.ForeColor = Theme.Current.Accent;
                if (lblParamsDirtyBadge.Parent != null)
                {
                    lblParamsDirtyBadge.Location = new Point(
                        Math.Max(S(140), lblParamsDirtyBadge.Parent.ClientSize.Width - lblParamsDirtyBadge.PreferredWidth - S(2)),
                        S(4));
                }
            }
            UpdateGamePortBoxesEnabled();
        }

        void ApplyAllDirtyFilters()
        {
            bool fakeDirty, gameDirty, ipsetDirty, wsDirty, dnsDirty;
            int count = CountDirtyFilters(out fakeDirty, out gameDirty, out ipsetDirty, out wsDirty, out dnsDirty);
            if (count == 0) return;

            if (fakeDirty) ApplyFakes();
            if (gameDirty) ApplyGameFilter();
            if (ipsetDirty) ApplyIpset();
            if (wsDirty) ApplyYoutubeWs();
            if (dnsDirty) ApplyDnsFromCard();
            UpdateFilterApplyButtons();
            RefreshPresetsStrip();
            if (!dnsDirty && btnParamsApplyAll != null)
                FlashApplySuccess(btnParamsApplyAll, "✓ Применено", "Применить изменения");
        }

        void RevertAllDirtyFilters()
        {
            suppressSettingEvents = true;
            try
            {
                if (cmbFakeDiscord != null && !string.IsNullOrEmpty(savedFakeDiscord))
                {
                    int idx = cmbFakeDiscord.Items.IndexOf(savedFakeDiscord);
                    if (idx >= 0) cmbFakeDiscord.SelectedIndex = idx;
                }
                if (cmbFakeGame != null && !string.IsNullOrEmpty(savedFakeGame))
                {
                    int idx = cmbFakeGame.Items.IndexOf(savedFakeGame);
                    if (idx >= 0) cmbFakeGame.SelectedIndex = idx;
                }
                if (segGameMode != null)
                    segGameMode.SelectedIndex = savedGameMode == "all" ? 1 : savedGameMode == "tcp" ? 2 : savedGameMode == "udp" ? 3 : 0;
                if (txtTcp != null) txtTcp.Text = savedGameTcp;
                if (txtUdp != null) txtUdp.Text = savedGameUdp;
                if (cmbIpset != null && savedIpsetIndex >= 0 && savedIpsetIndex < cmbIpset.Items.Count)
                    cmbIpset.SelectedIndex = savedIpsetIndex;
                if (cmbYoutubeWs != null && savedYoutubeWsIndex >= 0 && savedYoutubeWsIndex < cmbYoutubeWs.Items.Count)
                    cmbYoutubeWs.SelectedIndex = savedYoutubeWsIndex;
                if (cmbDnsPreset != null && savedDnsIndex >= 0 && savedDnsIndex < cmbDnsPreset.Items.Count)
                    cmbDnsPreset.SelectedIndex = savedDnsIndex;
            }
            finally
            {
                suppressSettingEvents = false;
            }
            UpdateFilterApplyButtons();
        }

        void ApplyDnsCardState(string summary, string detectedId)
        {
            int idx = 0;
            for (int i = 0; i < DnsManager.Presets.Length; i++)
            {
                if (string.Equals(DnsManager.Presets[i].Id, detectedId, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            savedDnsIndex = idx;
            bool prevSuppress = suppressSettingEvents;
            suppressSettingEvents = true;
            try
            {
                if (cmbDnsPreset != null && idx >= 0 && idx < cmbDnsPreset.Items.Count)
                    cmbDnsPreset.SelectedIndex = idx;
                if (lblDnsStatus != null)
                    lblDnsStatus.Text = "Сейчас: " + (summary ?? "…");
            }
            finally
            {
                suppressSettingEvents = prevSuppress;
            }
            UpdateFilterApplyButtons();
        }

        void RefreshDnsCardState(string preloadedSummary = null, string preloadedDetectedId = null)
        {
            int seq = Interlocked.Increment(ref dnsRefreshSeq);
            if (preloadedSummary != null)
            {
                ApplyDnsCardState(preloadedSummary, preloadedDetectedId ?? "auto");
                return;
            }

            Task.Run(delegate
            {
                string detectedId;
                string summary = DnsManager.GetCurrentDnsSummary(out detectedId);
                if (IsDisposed) return;
                BeginUi(delegate
                {
                    if (IsDisposed || seq != dnsRefreshSeq) return;
                    ApplyDnsCardState(summary, detectedId);
                });
            });
        }

        void ApplyDnsFromCard()
        {
            if (cmbDnsPreset == null || cmbDnsPreset.SelectedIndex < 0 || cmbDnsPreset.SelectedIndex >= DnsManager.Presets.Length)
                return;
            DnsPreset chosen = DnsManager.Presets[cmbDnsPreset.SelectedIndex];
            if (btnResetSubDns != null) btnResetSubDns.Enabled = false;
            SetStatusText("Применение DNS: " + chosen.Name + "…");
            Task.Run(delegate
            {
                string msg;
                bool ok = DnsManager.ApplyPreset(chosen, out msg);
                BeginUi(delegate
                {
                    RefreshDnsCardState();
                    SetStatusText(ok ? "DNS обновлён" : "Ошибка настройки DNS");
                    if (ok && btnParamsApplyAll != null) FlashApplySuccess(btnParamsApplyAll, "✓ Применено", "Применить изменения");
                    Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                });
            });
        }

        void ResetDnsFromCard()
        {
            DnsPreset autoPreset = DnsManager.Presets[0];
            if (btnResetSubDns != null) btnResetSubDns.Enabled = false;
            SetStatusText("Сброс DNS на Авто (DHCP)…");
            Task.Run(delegate
            {
                string msg;
                bool ok = DnsManager.ApplyPreset(autoPreset, out msg);
                BeginUi(delegate
                {
                    RefreshDnsCardState();
                    SetStatusText(ok ? "DNS сброшен на Авто" : "Ошибка сброса DNS");
                    Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                });
            });
        }

        void FlashApplySuccess(Button btn, string flashText = "✓ Применено", string revertText = "Применить")
        {
            if (btn == null || btn.IsDisposed) return;
            btn.Text = flashText;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1400 };
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (!btn.IsDisposed) btn.Text = revertText;
            };
            t.Start();
        }

        void ApplyFakes()
        {
            string d = cmbFakeDiscord.SelectedItem as string;
            string g = cmbFakeGame.SelectedItem as string;
            if (d == null || g == null) return;
            bool ok = Zapret.ApplyFakePair("ACTIVE_DISCORD_UDP.bin", d, "ACTIVE_GAME_UDP.bin", g);
            if (ok)
            {
                savedFakeDiscord = d;
                savedFakeGame = g;
                UpdateFilterApplyButtons();
                RefreshPresetsStrip();
                Log.Write("Fake-файлы применены. Перезапустите обход.", LogKind.Info);
                Notify("Fake-пакеты применены. Перезапустите обход для вступления в силу.", ToastKind.Success);
            }
            else
            {
                Notify("Не удалось применить Fake-пакеты — прежние файлы сохранены.", ToastKind.Warning);
            }
        }

        void ResetFakes()
        {
            if (!Zapret.HasActiveVersion || cmbFakeDiscord.Items.Count == 0 || cmbFakeGame.Items.Count == 0) return;
            int idx = cmbFakeDiscord.Items.IndexOf("quic_initial_www_google_com");
            if (idx < 0) idx = 0;
            int gIdx = cmbFakeGame.Items.IndexOf("quic_initial_www_google_com");
            if (gIdx < 0) gIdx = 0;

            suppressSettingEvents = true;
            cmbFakeDiscord.SelectedIndex = idx;
            cmbFakeGame.SelectedIndex = gIdx;
            suppressSettingEvents = false;

            string d = cmbFakeDiscord.SelectedItem as string;
            string g = cmbFakeGame.SelectedItem as string;
            if (d != null && g != null && Zapret.ApplyFakePair("ACTIVE_DISCORD_UDP.bin", d, "ACTIVE_GAME_UDP.bin", g))
            {
                savedFakeDiscord = d;
                savedFakeGame = g;
                UpdateFilterApplyButtons();
                RefreshPresetsStrip();
                FlashApplySuccess(btnResetSubFake, "✓", "↺");
                Notify("Fake-пакеты сброшены на значения по умолчанию. Перезапустите обход.", ToastKind.Success);
            }
        }

        void ApplyGameFilter()
        {
            string mode = CurrentUiGameMode();
            string tcp = Zapret.ValidateRange(txtTcp.Text);
            string udp = Zapret.ValidateRange(txtUdp.Text);
            if ((mode == "all" || mode == "tcp") && tcp == null) { Warn("Неверный диапазон TCP."); return; }
            if ((mode == "all" || mode == "udp") && udp == null) { Warn("Неверный диапазон UDP."); return; }
            GameFilter g = Zapret.LoadGameFilter();
            g.Mode = mode;
            if (tcp != null) g.TcpRange = tcp;
            if (udp != null) g.UdpRange = udp;
            try
            {
                Zapret.SaveGameFilter(g);
                suppressSettingEvents = true;
                txtTcp.Text = g.TcpRange;
                txtUdp.Text = g.UdpRange;
                suppressSettingEvents = false;
                savedGameMode = g.Mode;
                savedGameTcp = g.TcpRange;
                savedGameUdp = g.UdpRange;
                UpdateFilterApplyButtons();
                Log.Write("Игровой фильтр сохранён: " + g.Mode + ", TCP " + g.TcpRange + ", UDP " + g.UdpRange, LogKind.Ok);
                Notify("Игровой фильтр сохранён (" + g.Mode + ").", ToastKind.Success);
            }
            catch (Exception ex) { Log.Write("Ошибка сохранения: " + ex.Message, LogKind.Err); }
        }

        void ResetGameFilter()
        {
            if (!Zapret.HasActiveVersion) return;
            GameFilter g = new GameFilter { Mode = "disabled", TcpRange = "1024-65535", UdpRange = "1024-65535" };
            try
            {
                Zapret.SaveGameFilter(g);
                suppressSettingEvents = true;
                if (segGameMode != null) segGameMode.SelectedIndex = 0;
                txtTcp.Text = g.TcpRange;
                txtUdp.Text = g.UdpRange;
                suppressSettingEvents = false;

                savedGameMode = g.Mode;
                savedGameTcp = g.TcpRange;
                savedGameUdp = g.UdpRange;
                UpdateFilterApplyButtons();
                FlashApplySuccess(btnResetSubGame, "✓", "↺");
                Log.Write("Игровой фильтр сброшен: disabled, TCP 1024-65535, UDP 1024-65535", LogKind.Ok);
                Notify("Игровой фильтр сброшен (disabled). Перезапустите обход.", ToastKind.Success);
            }
            catch (Exception ex) { Log.Write("Ошибка сброса: " + ex.Message, LogKind.Err); }
        }

        void ApplyIpset()
        {
            int idx = cmbIpset.SelectedIndex;
            string status = idx == 0 ? "loaded" : idx == 1 ? "none" : "any";
            if (Zapret.SetIpset(status))
            {
                savedIpsetIndex = idx;
                UpdateFilterApplyButtons();
                RefreshPresetsStrip();
                Log.Write("Режим IPSet изменён. Перезапустите обход.", LogKind.Info);
                Notify("Режим IPSet («" + status + "») применён.", ToastKind.Success);
            }
        }

        void ResetIpset()
        {
            if (!Zapret.HasActiveVersion) return;
            suppressSettingEvents = true;
            cmbIpset.SelectedIndex = 1;
            suppressSettingEvents = false;
            if (Zapret.SetIpset("none"))
            {
                savedIpsetIndex = 1;
                UpdateFilterApplyButtons();
                RefreshPresetsStrip();
                FlashApplySuccess(btnResetSubIpset, "✓", "↺");
                Notify("IPSet-фильтр сброшен (none — не фильтровать). Перезапустите обход.", ToastKind.Success);
            }
        }

        void ApplyYoutubeWs()
        {
            if (!Zapret.IsV2) return;
            int idx = cmbYoutubeWs != null ? cmbYoutubeWs.SelectedIndex : 2;
            if (idx < 0 || idx >= Zapret.YoutubeWsModes.Length) idx = 2;
            string mode = Zapret.YoutubeWsModes[idx];
            if (Zapret.SaveYoutubeWsMode(mode))
            {
                savedYoutubeWsIndex = idx;
                if (lblYoutubeWsStatus != null)
                    lblYoutubeWsStatus.Text = "Текущий режим: [" + mode + "]";
                UpdateFilterApplyButtons();
                RefreshPresetsStrip();
                Notify("Режим YouTube WS («" + mode + "») применён. Перезапустите обход.", ToastKind.Success);
            }
        }

        void ResetYoutubeWs()
        {
            if (!Zapret.IsV2) return;
            const string defMode = "ws-disorder";
            const int defIdx = 2;
            suppressSettingEvents = true;
            if (cmbYoutubeWs != null) cmbYoutubeWs.SelectedIndex = defIdx;
            suppressSettingEvents = false;
            if (Zapret.SaveYoutubeWsMode(defMode))
            {
                savedYoutubeWsIndex = defIdx;
                if (lblYoutubeWsStatus != null)
                    lblYoutubeWsStatus.Text = "Текущий режим: [" + defMode + "]";
                UpdateFilterApplyButtons();
                RefreshPresetsStrip();
                FlashApplySuccess(btnResetSubYtWs, "✓", "↺");
                Notify("Режим YouTube WS сброшен (ws-disorder). Перезапустите обход.", ToastKind.Success);
            }
        }
    }
}
