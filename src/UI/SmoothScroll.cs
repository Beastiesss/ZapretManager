using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ZapretManager
{
    public interface ISmoothWheelConsumer { }

    internal static class ScrollTimerPrecision
    {
        [DllImport("winmm.dll")]
        static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll")]
        static extern uint timeEndPeriod(uint uPeriod);

        static readonly object gate = new object();
        static int refCount;

        public static void Acquire()
        {
            lock (gate)
            {
                if (refCount == 0)
                {
                    try { timeBeginPeriod(1); } catch { }
                }
                refCount++;
            }
        }

        public static void Release()
        {
            lock (gate)
            {
                if (refCount <= 0) return;
                refCount--;
                if (refCount == 0)
                {
                    try { timeEndPeriod(1); } catch { }
                }
            }
        }
    }

    internal static class HighFreqFramePump
    {
        sealed class Subscriber
        {
            public Control Target;
            public Action Tick;
            public double IntervalMs;
            public double LastTickMs;
            public int InFlight;
            public volatile bool Removed;
        }

        static readonly object gate = new object();
        static readonly List<Subscriber> subscribers = new List<Subscriber>();
        static readonly ManualResetEventSlim wakeEvent = new ManualResetEventSlim(false);
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static Thread pumpThread;

        static void EnsureThreadLocked()
        {
            if (pumpThread != null && pumpThread.IsAlive) return;
            pumpThread = new Thread(PumpLoop)
            {
                IsBackground = true,
                Name = "ZM_HighFreqFramePump",
                Priority = ThreadPriority.AboveNormal
            };
            pumpThread.Start();
        }

        public static object Subscribe(Control target, Action onTick, double targetFps = 120.0)
        {
            if (target == null || onTick == null) return null;
            double fps = Math.Max(15.0, Math.Min(240.0, targetFps));
            Subscriber sub = new Subscriber
            {
                Target = target,
                Tick = onTick,
                IntervalMs = 1000.0 / fps,
                LastTickMs = clock.Elapsed.TotalMilliseconds - (1000.0 / fps)
            };

            lock (gate)
            {
                if (subscribers.Count == 0)
                    ScrollTimerPrecision.Acquire();
                subscribers.Add(sub);
                EnsureThreadLocked();
                wakeEvent.Set();
            }
            return sub;
        }

        public static void Unsubscribe(object token)
        {
            Subscriber sub = token as Subscriber;
            if (sub == null) return;
            lock (gate)
            {
                if (sub.Removed) return;
                sub.Removed = true;
                if (subscribers.Remove(sub) && subscribers.Count == 0)
                {
                    wakeEvent.Reset();
                    ScrollTimerPrecision.Release();
                }
            }
        }

        static void PumpLoop()
        {
            double nextWakeMs = clock.Elapsed.TotalMilliseconds;

            while (true)
            {
                Subscriber[] snapshot;
                double minPeriodMs = 1000.0 / 60.0;
                lock (gate)
                {
                    for (int i = subscribers.Count - 1; i >= 0; i--)
                    {
                        Subscriber s = subscribers[i];
                        if (s.Removed || s.Target == null || s.Target.IsDisposed)
                        {
                            s.Removed = true;
                            subscribers.RemoveAt(i);
                            ScrollTimerPrecision.Release();
                        }
                    }

                    if (subscribers.Count == 0)
                    {
                        wakeEvent.Reset();
                        snapshot = null;
                    }
                    else
                    {
                        snapshot = subscribers.ToArray();
                        double fastest = 100.0;
                        for (int i = 0; i < snapshot.Length; i++)
                        {
                            if (snapshot[i].IntervalMs < fastest)
                                fastest = snapshot[i].IntervalMs;
                        }
                        minPeriodMs = Math.Max(1000.0 / 120.0, fastest);
                    }
                }

                if (snapshot == null)
                {
                    wakeEvent.Wait();
                    nextWakeMs = clock.Elapsed.TotalMilliseconds;
                    continue;
                }

                double nowMs = clock.Elapsed.TotalMilliseconds;
                for (int i = 0; i < snapshot.Length; i++)
                {
                    Subscriber sub = snapshot[i];
                    if (sub.Removed) continue;
                    double tol = Math.Min(1.2, sub.IntervalMs * 0.12);
                    if (nowMs - sub.LastTickMs < sub.IntervalMs - tol) continue;

                    Control tgt = sub.Target;
                    if (tgt == null || tgt.IsDisposed || !tgt.IsHandleCreated)
                        continue;

                    if (Interlocked.CompareExchange(ref sub.InFlight, 1, 0) != 0)
                        continue;

                    sub.LastTickMs = (nowMs - sub.LastTickMs > sub.IntervalMs * 2.0) ? nowMs : (sub.LastTickMs + sub.IntervalMs);
                    Subscriber captured = sub;
                    try
                    {
                        tgt.BeginInvoke((Action)delegate
                        {
                            try
                            {
                                if (!captured.Removed && !captured.Target.IsDisposed)
                                    captured.Tick();
                            }
                            catch { }
                            finally
                            {
                                Interlocked.Exchange(ref captured.InFlight, 0);
                            }
                        });
                    }
                    catch
                    {
                        Interlocked.Exchange(ref captured.InFlight, 0);
                    }
                }

                nextWakeMs += minPeriodMs;
                double afterMs = clock.Elapsed.TotalMilliseconds;
                if (nextWakeMs < afterMs - minPeriodMs)
                    nextWakeMs = afterMs + minPeriodMs;

                double remainMs = nextWakeMs - afterMs;
                if (remainMs > 2.2)
                    Thread.Sleep((int)Math.Floor(remainMs - 2.0));
                else if (remainMs > 0.2)
                    Thread.Sleep(0);
                else
                    Thread.Yield();
            }
        }
    }

    sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    public sealed class SmoothScrollEngine
    {
        float currentY;
        float targetY;
        float widthT;
        int contentHeight;
        int viewportHeight;

        public bool Hovering { get; set; }
        public bool Dragging { get; private set; }
        int dragStartMouseY;
        float dragStartScrollY;
        long lastWheelTicks;
        int lastWheelDir;
        float momentumBoost = 1f;

        public float CurrentY { get { return currentY; } }
        public float TargetY { get { return targetY; } }
        public float ThumbWidthT { get { return widthT; } }
        public int ContentHeight { get { return contentHeight; } }
        public int ViewportHeight { get { return viewportHeight; } }
        public int MaxScroll { get { return Math.Max(0, contentHeight - viewportHeight); } }
        public bool HasScrollbar { get { return MaxScroll > 0 && viewportHeight > 20; } }

        public void SetBounds(int contentH, int viewportH, bool clampImmediate = false)
        {
            contentHeight = Math.Max(0, contentH);
            viewportHeight = Math.Max(0, viewportH);
            Clamp(clampImmediate);
        }

        public void Reset()
        {
            currentY = 0f;
            targetY = 0f;
            Dragging = false;
        }

        public void Clamp(bool immediate = false)
        {
            int max = MaxScroll;
            if (targetY < 0f) targetY = 0f;
            else if (targetY > max) targetY = max;
            if (immediate)
            {
                currentY = targetY;
            }
            else
            {
                if (currentY < 0f) currentY = 0f;
                else if (currentY > max) currentY = max;
            }
        }

        public void AddWheelDelta(int wheelDelta, int stepPerNotch)
        {
            int max = MaxScroll;
            if (max <= 0 || wheelDelta == 0) return;

            int dir = wheelDelta > 0 ? 1 : -1;
            long nowTicks = Stopwatch.GetTimestamp();
            double elapsedMs = lastWheelTicks > 0 ? (nowTicks - lastWheelTicks) * 1000.0 / Stopwatch.Frequency : 9999.0;
            lastWheelTicks = nowTicks;

            if (dir == lastWheelDir && elapsedMs <= 140.0)
                momentumBoost = Math.Min(1.45f, momentumBoost + 0.14f);
            else
                momentumBoost = 1f;
            lastWheelDir = dir;

            float delta = (wheelDelta / 120f) * Math.Max(16, stepPerNotch) * momentumBoost;
            targetY = Math.Max(0f, Math.Min(max, targetY - delta));
        }

        public void ScrollTo(float y, bool immediate = false)
        {
            int max = MaxScroll;
            targetY = Math.Max(0f, Math.Min(max, y));
            if (immediate)
                currentY = targetY;
        }

        public void OffsetScrollImmediate(float deltaY)
        {
            int max = MaxScroll;
            currentY = Math.Max(0f, Math.Min(max, currentY + deltaY));
            targetY = Math.Max(0f, Math.Min(max, targetY + deltaY));
        }

        public bool Step(double dtSec)
        {
            if (dtSec <= 0.0) return false;
            if (dtSec > 0.05) dtSec = 0.05;

            bool active = false;
            float diff = targetY - currentY;
            if (Math.Abs(diff) > 0.12f)
            {
                float k = (float)(1.0 - Math.Exp(-11.0 * dtSec));
                currentY += diff * k;
                active = true;
            }
            else if (Math.Abs(diff) > 0f)
            {
                currentY = targetY;
            }

            float targetW = (Hovering || Dragging) ? 1f : 0f;
            float wDiff = targetW - widthT;
            if (Math.Abs(wDiff) > 0.01f)
            {
                float kw = (float)(1.0 - Math.Exp(-18.0 * dtSec));
                widthT += wDiff * kw;
                active = true;
            }
            else if (Math.Abs(wDiff) > 0f)
            {
                widthT = targetW;
            }

            return active;
        }

        public Rectangle GetThumbRect(int viewW, int viewH, float dpi, int topInset = 0)
        {
            int max = MaxScroll;
            int effH = Math.Max(0, viewH - topInset);
            if (max <= 0 || effH < 20) return Rectangle.Empty;

            float thumbW = (4f + 2f * Math.Max(0f, Math.Min(1f, widthT))) * dpi;
            float rightPad = 3f * dpi;
            float vPad = 4f * dpi;
            float availH = Math.Max(12f, effH - vPad * 2f);
            float ratio = (float)effH / Math.Max(1f, contentHeight);
            float thumbH = Math.Max(28f * dpi, availH * ratio);
            if (thumbH > availH) thumbH = availH;
            float travel = Math.Max(1f, availH - thumbH);
            float posRatio = Math.Max(0f, Math.Min(1f, currentY / Math.Max(1f, max)));
            float x = viewW - rightPad - thumbW;
            float y = topInset + vPad + travel * posRatio;
            return Rectangle.Round(new RectangleF(x, y, Math.Max(3f, thumbW), thumbH));
        }

        public bool HitTestScrollbarArea(Point pt, int viewW, int viewH, float dpi, int topInset = 0)
        {
            if (!HasScrollbar) return false;
            int hitW = Math.Max(10, (int)Math.Round(12f * dpi));
            return pt.X >= viewW - hitW && pt.X <= viewW && pt.Y >= topInset && pt.Y <= viewH;
        }

        public void BeginDrag(int mouseY)
        {
            Dragging = true;
            dragStartMouseY = mouseY;
            dragStartScrollY = currentY;
        }

        public void DragMove(int mouseY, int viewH, float dpi, int topInset = 0)
        {
            if (!Dragging) return;
            int max = MaxScroll;
            if (max <= 0) return;
            int effH = Math.Max(1, viewH - topInset);
            float vPad = 4f * dpi;
            float availH = Math.Max(12f, effH - vPad * 2f);
            float ratio = (float)effH / Math.Max(1f, contentHeight);
            float thumbH = Math.Max(28f * dpi, availH * ratio);
            float travel = Math.Max(1f, availH - thumbH);
            float dy = mouseY - dragStartMouseY;
            float next = dragStartScrollY + dy * (max / travel);
            ScrollTo(next, immediate: true);
        }

        public void JumpToTrackPoint(int mouseY, int viewH, float dpi, int topInset = 0)
        {
            int max = MaxScroll;
            if (max <= 0) return;
            int effH = Math.Max(1, viewH - topInset);
            float vPad = 4f * dpi;
            float availH = Math.Max(12f, effH - vPad * 2f);
            float ratio = (float)effH / Math.Max(1f, contentHeight);
            float thumbH = Math.Max(28f * dpi, availH * ratio);
            float travel = Math.Max(1f, availH - thumbH);
            float pos = (mouseY - topInset - vPad - thumbH * 0.5f) / travel;
            ScrollTo(Math.Max(0f, Math.Min(1f, pos)) * max, immediate: false);
        }

        public void EndDrag()
        {
            Dragging = false;
        }

        public void DrawScrollbar(Graphics g, int viewW, int viewH, float dpi, ThemePalette p, int topInset = 0)
        {
            if (!HasScrollbar || p == null) return;
            Rectangle thumb = GetThumbRect(viewW, viewH, dpi, topInset);
            if (thumb.IsEmpty || thumb.Width < 2 || thumb.Height < 2) return;

            Color col;
            if (Dragging)
                col = Color.FromArgb(228, p.Accent);
            else if (Hovering)
                col = Color.FromArgb(172, p.TextSecondary);
            else
                col = Color.FromArgb(p.IsDark ? 98 : 92, p.TextMuted);

            SmoothingMode prevS = g.SmoothingMode;
            PixelOffsetMode prevO = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (GraphicsPath gp = Theme.CreateRoundedPath(thumb, thumb.Width * 0.5f))
            using (SolidBrush br = new SolidBrush(col))
                g.FillPath(br, gp);
            g.SmoothingMode = prevS;
            g.PixelOffsetMode = prevO;
        }
    }

    public sealed class SlimScrollBarStrip : Control
    {
        readonly SmoothScrollEngine engine;
        public event Action ScrollChanged;
        public event Action AnimationTickRequested;

        public Color TrackBackColor { get; set; }

        public SlimScrollBarStrip(SmoothScrollEngine scrollEngine)
        {
            engine = scrollEngine;
            DoubleBuffered = true;
            TabStop = false;
            Width = 11;
            Cursor = Cursors.Default;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (engine.HasScrollbar)
            {
                engine.Hovering = true;
                Cursor = Cursors.Hand;
                if (AnimationTickRequested != null) AnimationTickRequested();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!engine.Dragging)
            {
                engine.Hovering = false;
                Cursor = Cursors.Default;
                if (AnimationTickRequested != null) AnimationTickRequested();
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !engine.HasScrollbar) return;
            float dpi = Theme.GetDpiFactor(this);
            Rectangle thumb = engine.GetThumbRect(ClientSize.Width, ClientSize.Height, dpi);
            if (thumb.Contains(e.Location))
            {
                engine.BeginDrag(e.Y);
                Capture = true;
            }
            else
            {
                engine.JumpToTrackPoint(e.Y, ClientSize.Height, dpi);
                if (AnimationTickRequested != null) AnimationTickRequested();
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (engine.Dragging)
            {
                engine.DragMove(e.Y, ClientSize.Height, Theme.GetDpiFactor(this));
                if (ScrollChanged != null) ScrollChanged();
                Invalidate();
            }
            else
            {
                bool hov = engine.HasScrollbar;
                if (hov != engine.Hovering)
                {
                    engine.Hovering = hov;
                    Cursor = hov ? Cursors.Hand : Cursors.Default;
                    if (AnimationTickRequested != null) AnimationTickRequested();
                    Invalidate();
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (engine.Dragging)
            {
                engine.EndDrag();
                Capture = false;
                if (!ClientRectangle.Contains(e.Location))
                {
                    engine.Hovering = false;
                    Cursor = Cursors.Default;
                }
                if (AnimationTickRequested != null) AnimationTickRequested();
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Color bg = (TrackBackColor != Color.Empty && TrackBackColor != Color.Transparent)
                ? TrackBackColor
                : Theme.ResolveParentBg(this, p.BgMain);
            e.Graphics.Clear(bg);
            if (engine.HasScrollbar)
                engine.DrawScrollbar(e.Graphics, ClientSize.Width, ClientSize.Height, Theme.GetDpiFactor(this), p);
        }
    }

    public sealed class SmoothScrollContainer : Panel, ISmoothWheelConsumer, IMessageFilter
    {
        const int WM_MOUSEWHEEL = 0x020A;

        readonly Panel viewport;
        readonly Panel content;
        readonly SlimScrollBarStrip scrollStrip;
        readonly SmoothScrollEngine engine = new SmoothScrollEngine();
        object pumpToken;
        readonly Stopwatch clock = new Stopwatch();
        long lastTicks;
        bool filterAttached;
        bool updatingBounds;

        public Panel Content { get { return content; } }
        public SmoothScrollEngine ScrollEngine { get { return engine; } }
        public int BottomPadding { get; set; } = 8;

        public SmoothScrollContainer()
        {
            DoubleBuffered = true;
            AutoScroll = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            viewport = new BufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            content = new BufferedPanel
            {
                Location = new Point(0, 0),
                Width = 400,
                Height = 200,
                BackColor = Color.Transparent
            };
            content.ControlAdded += delegate(object s, ControlEventArgs e)
            {
                HookChildLayout(e.Control);
                RefreshScrollBounds();
            };
            content.ControlRemoved += delegate { RefreshScrollBounds(); };
            content.Layout += delegate { RefreshScrollBounds(); };
            viewport.Controls.Add(content);

            scrollStrip = new SlimScrollBarStrip(engine)
            {
                Dock = DockStyle.Right,
                Width = 11,
                Visible = false
            };
            scrollStrip.ScrollChanged += ApplyScrollPosition;
            scrollStrip.AnimationTickRequested += EnsureAnim;

            Controls.Add(viewport);
            Controls.Add(scrollStrip);

            viewport.Resize += delegate { RefreshScrollBounds(); };
            HandleCreated += delegate { AttachFilter(); RefreshScrollBounds(); };
            HandleDestroyed += delegate { DetachFilter(); StopPump(); };
            VisibleChanged += delegate { if (Visible) RefreshScrollBounds(); };
        }

        void HookChildLayout(Control c)
        {
            if (c == null) return;
            c.SizeChanged += delegate { RefreshScrollBounds(); };
            c.VisibleChanged += delegate { RefreshScrollBounds(); };
        }

        void AttachFilter()
        {
            if (filterAttached || IsDisposed) return;
            filterAttached = true;
            Application.AddMessageFilter(this);
        }

        void DetachFilter()
        {
            if (!filterAttached) return;
            filterAttached = false;
            try { Application.RemoveMessageFilter(this); } catch { }
        }

        public void RefreshTheme(Color bg)
        {
            BackColor = bg;
            viewport.BackColor = bg;
            content.BackColor = bg;
            scrollStrip.TrackBackColor = bg;
            scrollStrip.Invalidate();
        }

        public void ResetScroll()
        {
            engine.Reset();
            ApplyScrollPosition();
            scrollStrip.Invalidate();
        }

        public int MeasureContentHeight()
        {
            int maxBottom = 0;
            bool hasDockTop = false;
            int dockTopSum = 0;
            foreach (Control c in content.Controls)
            {
                if (c == null || !c.Visible) continue;
                if (c.Dock == DockStyle.Top)
                {
                    hasDockTop = true;
                    dockTopSum += c.Height + c.Margin.Vertical;
                }
                if (c.Bottom > maxBottom) maxBottom = c.Bottom;
            }
            int h = Math.Max(maxBottom, hasDockTop ? dockTopSum : 0);
            if (h > 0) h += Theme.Scale(this, BottomPadding);
            return h;
        }

        public void RefreshScrollBounds()
        {
            if (updatingBounds || IsDisposed) return;
            updatingBounds = true;
            try
            {
                int viewH = Math.Max(0, viewport.ClientSize.Height);
                int fullW = Math.Max(0, ClientSize.Width);
                int stripW = Math.Max(9, Theme.Scale(this, 10));
                if (scrollStrip.Width != stripW) scrollStrip.Width = stripW;

                int contentH = MeasureContentHeight();
                bool needSb = contentH > viewH && viewH > 20;
                if (scrollStrip.Visible != needSb)
                    scrollStrip.Visible = needSb;

                int cw = Math.Max(20, needSb ? (fullW - stripW) : fullW);
                int targetH = Math.Max(viewH, contentH);
                if (content.Width != cw || content.Height != targetH)
                    content.Size = new Size(cw, targetH);

                engine.SetBounds(contentH, viewH, clampImmediate: false);
                ApplyScrollPosition();
                scrollStrip.Invalidate();
            }
            finally
            {
                updatingBounds = false;
            }
        }

        void StopPump()
        {
            if (pumpToken != null)
            {
                HighFreqFramePump.Unsubscribe(pumpToken);
                pumpToken = null;
            }
            clock.Stop();
        }

        void ApplyScrollPosition()
        {
            int nextTop = -(int)Math.Round(engine.CurrentY);
            if (content.Top != nextTop)
            {
                viewport.SuspendLayout();
                try { content.Top = nextTop; }
                finally { viewport.ResumeLayout(false); }
                if (viewport.IsHandleCreated && viewport.Visible)
                    viewport.Update();
            }
            scrollStrip.Invalidate();
        }

        void EnsureAnim()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (pumpToken == null)
                pumpToken = HighFreqFramePump.Subscribe(this, StepAnim, 120.0);
        }

        void StepAnim()
        {
            if (IsDisposed) { StopPump(); return; }
            long now = clock.ElapsedTicks;
            double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
            lastTicks = now;
            if (dt <= 0.0 || dt > 0.05) dt = 1.0 / 120.0;

            bool active = engine.Step(dt);
            ApplyScrollPosition();
            if (!active)
                StopPump();
        }

        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(Point pt);

        public void ScrollControlIntoViewSmooth(Control target)
        {
            if (IsDisposed || !IsHandleCreated || target == null || target.IsDisposed) return;
            RefreshScrollBounds();
            if (!engine.HasScrollbar) return;

            Point topLeft = content.PointToClient(target.PointToScreen(Point.Empty));
            int pad = Theme.Scale(this, 24);
            int targetTop = topLeft.Y;
            int targetBottom = targetTop + target.Height;
            int viewH = viewport.ClientSize.Height;
            float cur = engine.CurrentY;

            if (targetTop - pad >= cur && targetBottom + pad <= cur + viewH)
                return;

            float desired = targetTop - pad;
            if (target.Height + pad * 2 <= viewH && targetBottom + pad > cur + viewH && targetTop >= cur)
                desired = targetBottom + pad - viewH;

            engine.ScrollTo(desired, immediate: false);
            EnsureAnim();
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !Visible || !IsHandleCreated || !engine.HasScrollbar)
                return false;

            Point screenPt = new Point(
                (int)(short)(m.LParam.ToInt64() & 0xFFFF),
                (int)(short)((m.LParam.ToInt64() >> 16) & 0xFFFF));

            Rectangle screenBounds = RectangleToScreen(ClientRectangle);
            if (!screenBounds.Contains(screenPt)) return false;

            Form top = FindForm();
            if (top != null && Form.ActiveForm != top) return false;

            IntPtr hwndUnder = WindowFromPoint(screenPt);
            Control hovered = hwndUnder != IntPtr.Zero ? Control.FromHandle(hwndUnder) : null;
            if (hovered == null || (hovered != this && !ContainsDescendant(this, hovered)))
                return false;

            Control cur = hovered;
            while (cur != null && cur != this)
            {
                if (cur is ComboBox cb && cb.DroppedDown) return false;
                if (cur is ISmoothWheelConsumer) return false;
                cur = cur.Parent;
            }

            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if (delta == 0) return false;

            engine.AddWheelDelta(delta, Theme.Scale(this, 76));
            EnsureAnim();
            return true;
        }

        static bool ContainsDescendant(Control root, Control candidate)
        {
            Control cur = candidate;
            while (cur != null)
            {
                if (cur == root) return true;
                cur = cur.Parent;
            }
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DetachFilter();
                StopPump();
            }
            base.Dispose(disposing);
        }
    }

    public sealed class SmoothTextScrollHost : Panel, ISmoothWheelConsumer, IMessageFilter
    {
        const int WM_MOUSEWHEEL = 0x020A;
        const int WM_VSCROLL = 0x0115;
        const int SB_VERT = 1;
        const int SB_THUMBPOSITION = 4;
        const int EM_GETFIRSTVISIBLELINE = 0x00CE;
        const int EM_LINESCROLL = 0x00B6;
        const int EM_GETSCROLLPOS = 0x04DD;
        const int EM_SETSCROLLPOS = 0x04DE;
        const int SIF_ALL = 0x0017;

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct SCROLLINFO
        {
            public uint cbSize;
            public uint fMask;
            public int nMin;
            public int nMax;
            public uint nPage;
            public int nPos;
            public int nTrackPos;
        }

        [DllImport("user32.dll")]
        static extern bool GetScrollInfo(IntPtr hwnd, int nBar, ref SCROLLINFO lpsi);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref POINT lParam);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        readonly Panel clipPanel;
        readonly TextBoxBase textBox;
        readonly SlimScrollBarStrip scrollStrip;
        readonly SmoothScrollEngine engine = new SmoothScrollEngine();
        object pumpToken;
        readonly Stopwatch clock = new Stopwatch();
        long lastTicks;
        bool filterAttached;
        bool syncingFromEngine;
        bool drawBorder;
        int lastLineHeightPx = 16;

        public TextBoxBase InnerTextBox { get { return textBox; } }
        public bool DrawBorder
        {
            get { return drawBorder; }
            set { drawBorder = value; UpdateInnerLayout(); Invalidate(); }
        }

        public SmoothTextScrollHost(TextBoxBase inner, bool drawBorder = false)
        {
            textBox = inner ?? throw new ArgumentNullException(nameof(inner));
            this.drawBorder = drawBorder;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            textBox.BorderStyle = BorderStyle.None;
            if (textBox is RichTextBox rtb)
            {
                rtb.ScrollBars = RichTextBoxScrollBars.Vertical;
                rtb.VScroll += delegate { if (!syncingFromEngine) SyncFromNative(); };
            }
            else if (textBox is TextBox tb)
            {
                tb.Multiline = true;
                tb.ScrollBars = ScrollBars.Vertical;
            }
            textBox.TextChanged += delegate { SyncFromNative(); };
            textBox.KeyUp += delegate { SyncFromNative(); };
            textBox.Resize += delegate { SyncFromNative(); };

            clipPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = textBox.BackColor
            };
            clipPanel.Controls.Add(textBox);
            clipPanel.Resize += delegate { UpdateInnerLayout(); SyncFromNative(); };

            scrollStrip = new SlimScrollBarStrip(engine)
            {
                Dock = DockStyle.Right,
                Width = 11,
                TrackBackColor = textBox.BackColor
            };
            scrollStrip.ScrollChanged += PushEngineToNative;
            scrollStrip.AnimationTickRequested += EnsureAnim;

            Controls.Add(clipPanel);
            Controls.Add(scrollStrip);

            HandleCreated += delegate { AttachFilter(); UpdateInnerLayout(); SyncFromNative(); };
            HandleDestroyed += delegate { DetachFilter(); StopPump(); };
        }

        void AttachFilter()
        {
            if (filterAttached || IsDisposed) return;
            filterAttached = true;
            Application.AddMessageFilter(this);
        }

        void DetachFilter()
        {
            if (!filterAttached) return;
            filterAttached = false;
            try { Application.RemoveMessageFilter(this); } catch { }
        }

        public void RefreshTheme(Color bg)
        {
            BackColor = bg;
            clipPanel.BackColor = bg;
            textBox.BackColor = bg;
            scrollStrip.TrackBackColor = bg;
            scrollStrip.Invalidate();
            Invalidate();
        }

        void UpdateInnerLayout()
        {
            int pad = drawBorder ? Theme.Scale(this, 8) : Theme.Scale(this, 6);
            int padR = Theme.Scale(this, 2);
            Padding = drawBorder ? new Padding(pad, pad, padR, pad) : new Padding(Theme.Scale(this, 8), Theme.Scale(this, 6), 0, Theme.Scale(this, 6));

            scrollStrip.Width = Theme.Scale(this, 12);
            int sbW = SystemInformation.VerticalScrollBarWidth;
            int w = Math.Max(40, clipPanel.ClientSize.Width + sbW + 2);
            int h = Math.Max(20, clipPanel.ClientSize.Height);
            textBox.Bounds = new Rectangle(0, 0, w, h);

            int lh = textBox.Font != null ? (int)Math.Ceiling(textBox.Font.GetHeight()) : 16;
            lastLineHeightPx = Math.Max(12, lh);
        }

        public void SyncFromNative()
        {
            if (IsDisposed || !textBox.IsHandleCreated) return;
            SCROLLINFO si = new SCROLLINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(SCROLLINFO)),
                fMask = SIF_ALL
            };
            if (!GetScrollInfo(textBox.Handle, SB_VERT, ref si)) return;

            int range = Math.Max(0, si.nMax - si.nMin + 1);
            int page = Math.Max(1, (int)si.nPage);

            if (textBox is RichTextBox)
            {
                POINT pt = new POINT();
                SendMessage(textBox.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref pt);
                int maxPx = Math.Max(0, range - page);
                bool canClampImmediate = pumpToken == null && !engine.Dragging;
                engine.SetBounds(range, page, clampImmediate: canClampImmediate);
                if (canClampImmediate)
                    engine.ScrollTo(Math.Max(0, Math.Min(maxPx, pt.Y)), immediate: true);
            }
            else
            {
                int contentPx = range * lastLineHeightPx;
                int viewPx = page * lastLineHeightPx;
                int firstLine = (int)SendMessage(textBox.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
                bool canClampImmediate = pumpToken == null && !engine.Dragging;
                engine.SetBounds(contentPx, viewPx, clampImmediate: canClampImmediate);
                if (canClampImmediate)
                    engine.ScrollTo(Math.Max(0, firstLine * lastLineHeightPx), immediate: true);
            }
            scrollStrip.Invalidate();
        }

        void PushEngineToNative()
        {
            if (IsDisposed || !textBox.IsHandleCreated) return;
            syncingFromEngine = true;
            try
            {
                if (textBox is RichTextBox)
                {
                    POINT pt = new POINT();
                    SendMessage(textBox.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref pt);
                    pt.Y = Math.Max(0, (int)Math.Round(engine.CurrentY));
                    SendMessage(textBox.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref pt);
                }
                else
                {
                    int targetLine = Math.Max(0, (int)Math.Round(engine.CurrentY / Math.Max(1, lastLineHeightPx)));
                    int curLine = (int)SendMessage(textBox.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
                    int diff = targetLine - curLine;
                    if (diff != 0)
                        SendMessage(textBox.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)diff);
                }
            }
            finally
            {
                syncingFromEngine = false;
            }
        }

        void StopPump()
        {
            if (pumpToken != null)
            {
                HighFreqFramePump.Unsubscribe(pumpToken);
                pumpToken = null;
            }
            clock.Stop();
        }

        void EnsureAnim()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (pumpToken == null)
                pumpToken = HighFreqFramePump.Subscribe(this, StepAnim, 120.0);
        }

        void StepAnim()
        {
            if (IsDisposed) { StopPump(); return; }
            long now = clock.ElapsedTicks;
            double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
            lastTicks = now;
            if (dt <= 0.0 || dt > 0.05) dt = 1.0 / 120.0;

            bool active = engine.Step(dt);
            PushEngineToNative();
            scrollStrip.Invalidate();
            if (!active)
                StopPump();
        }

        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(Point pt);

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !Visible || !IsHandleCreated)
                return false;

            Point screenPt = new Point(
                (int)(short)(m.LParam.ToInt64() & 0xFFFF),
                (int)(short)((m.LParam.ToInt64() >> 16) & 0xFFFF));
            if (!RectangleToScreen(ClientRectangle).Contains(screenPt))
                return false;

            Form top = FindForm();
            if (top != null && Form.ActiveForm != top)
                return false;

            IntPtr hwndUnder = WindowFromPoint(screenPt);
            Control hovered = hwndUnder != IntPtr.Zero ? Control.FromHandle(hwndUnder) : null;
            if (hovered == null || (hovered != this && hovered != textBox && hovered != clipPanel && hovered != scrollStrip))
                return false;

            SyncFromNative();
            if (!engine.HasScrollbar) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if (delta == 0) return false;
            engine.AddWheelDelta(delta, Math.Max(Theme.Scale(this, 56), lastLineHeightPx * 3));
            EnsureAnim();
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            if (drawBorder)
            {
                Color parentBg = Theme.ResolveParentBg(this, p.BgCard);
                g.Clear(parentBg);
                SmoothingMode prevS = g.SmoothingMode;
                PixelOffsetMode prevO = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                RectangleF rf = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                float rad = Math.Min(Theme.Scale(this, 6), Math.Min(rf.Width, rf.Height) * 0.5f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, rad))
                {
                    using (SolidBrush br = new SolidBrush(textBox.BackColor)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(p.Border, 1f)) g.DrawPath(pen, gp);
                }
                g.SmoothingMode = prevS;
                g.PixelOffsetMode = prevO;
            }
            else
            {
                g.Clear(textBox.BackColor);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DetachFilter();
                StopPump();
            }
            base.Dispose(disposing);
        }
    }

    public sealed class SmoothTableColumn
    {
        public string Title;
        public int BaseWidth;
        public bool IsStatusDot;
    }

    public sealed class SmoothTableRow
    {
        internal SmoothTableCanvas Owner;
        public List<string> SubItems { get; } = new List<string>();
        public object Tag { get; set; }
        public Color ForeColor { get; set; } = Color.Empty;
        public bool Selected { get; internal set; }

        public string Text
        {
            get { return SubItems.Count > 0 ? SubItems[0] : ""; }
            set
            {
                if (SubItems.Count == 0) SubItems.Add(value ?? "");
                else SubItems[0] = value ?? "";
            }
        }

        public SmoothTableRow(params string[] values)
        {
            if (values != null)
            {
                for (int i = 0; i < values.Length; i++)
                    SubItems.Add(values[i] ?? "");
            }
        }

        public void SetSubItem(int idx, string text)
        {
            while (SubItems.Count <= idx) SubItems.Add("");
            if (SubItems[idx] == (text ?? "")) return;
            SubItems[idx] = text ?? "";
            if (Owner != null && !Owner.IsDisposed) Owner.RequestInvalidate();
        }
    }

    public sealed class SmoothTableHit
    {
        public SmoothTableRow Row;
        public int RowIndex;
        public int ColumnIndex;
        public Rectangle RowBounds;
        public Rectangle CellBounds;
    }

    public sealed class SmoothTableCanvas : Control, ISmoothWheelConsumer
    {
        static readonly Font FontHeader = new Font("Segoe UI Semibold", 8.5f);
        static readonly Font FontRow = new Font("Segoe UI", 9.0f);

        readonly List<SmoothTableColumn> columns = new List<SmoothTableColumn>();
        readonly List<SmoothTableRow> rows = new List<SmoothTableRow>();
        readonly SmoothScrollEngine scroll = new SmoothScrollEngine();
        object pumpToken;
        readonly Stopwatch clock = new Stopwatch();
        long lastTicks;
        int updateDepth;
        int selectedIdx = -1;
        int hoveredIdx = -1;
        int[] computedColX = Array.Empty<int>();
        int[] computedColW = Array.Empty<int>();
        int lastLayoutW = -1;
        bool lastLayoutHasSb;

        public event EventHandler SelectedIndexChanged;

        public IList<SmoothTableColumn> Columns { get { return columns; } }
        public IList<SmoothTableRow> Items { get { return rows; } }
        public int SelectedIndex
        {
            get { return selectedIdx; }
            set { SelectRow(value, notify: true); }
        }
        public SmoothTableRow SelectedRow
        {
            get { return (selectedIdx >= 0 && selectedIdx < rows.Count) ? rows[selectedIdx] : null; }
        }

        int Sc(int px) { return Theme.Scale(this, px); }
        int HeaderH { get { return Sc(26); } }
        int RowH { get { return Sc(24); } }
        int ContentRight { get { return scroll.HasScrollbar ? Math.Max(Sc(60), ClientSize.Width - Sc(11)) : ClientSize.Width; } }

        public SmoothTableCanvas()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            Font = FontRow;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable, true);
        }

        public void AddColumn(string title, int baseWidth, bool isStatusDot = false)
        {
            columns.Add(new SmoothTableColumn { Title = title ?? "", BaseWidth = baseWidth, IsStatusDot = isStatusDot });
            lastLayoutW = -1;
        }

        public void BeginUpdate() { updateDepth++; }

        public void EndUpdate()
        {
            if (updateDepth > 0) updateDepth--;
            if (updateDepth == 0)
            {
                SyncScrollBounds();
                lastLayoutW = -1;
                Invalidate();
            }
        }

        public void ClearItems()
        {
            for (int i = 0; i < rows.Count; i++) rows[i].Owner = null;
            rows.Clear();
            selectedIdx = -1;
            hoveredIdx = -1;
            scroll.Reset();
            if (updateDepth == 0)
            {
                SyncScrollBounds();
                Invalidate();
            }
        }

        public SmoothTableRow AddRow(SmoothTableRow row)
        {
            if (row == null) return null;
            row.Owner = this;
            rows.Add(row);
            if (row.Selected) SelectRow(rows.Count - 1, notify: false);
            if (updateDepth == 0)
            {
                SyncScrollBounds();
                Invalidate();
            }
            return row;
        }

        public void SelectRow(int index, bool notify = true)
        {
            int clamped = (index >= 0 && index < rows.Count) ? index : -1;
            if (clamped == selectedIdx) return;
            if (selectedIdx >= 0 && selectedIdx < rows.Count) rows[selectedIdx].Selected = false;
            selectedIdx = clamped;
            if (selectedIdx >= 0) rows[selectedIdx].Selected = true;
            Invalidate();
            if (notify && SelectedIndexChanged != null)
                SelectedIndexChanged(this, EventArgs.Empty);
        }

        public void EnsureVisible(int index)
        {
            if (index < 0 || index >= rows.Count) return;
            SyncScrollBounds();
            int rowTop = index * RowH;
            int rowBot = rowTop + RowH;
            int viewH = Math.Max(1, ClientSize.Height - HeaderH);
            if (rowTop < scroll.TargetY)
                scroll.ScrollTo(rowTop, immediate: false);
            else if (rowBot > scroll.TargetY + viewH)
                scroll.ScrollTo(rowBot - viewH, immediate: false);
            EnsureAnim();
        }

        internal void RequestInvalidate()
        {
            if (updateDepth == 0 && !IsDisposed)
                Invalidate();
        }

        void SyncScrollBounds()
        {
            int viewH = Math.Max(0, ClientSize.Height - HeaderH);
            int contentH = rows.Count * RowH + Sc(2);
            scroll.SetBounds(contentH, viewH, clampImmediate: false);
        }

        void EnsureColumnLayout()
        {
            bool hasSb = scroll.HasScrollbar;
            int availW = Math.Max(60, hasSb ? (ClientSize.Width - Sc(11)) : ClientSize.Width);
            if (columns.Count == 0)
            {
                computedColX = Array.Empty<int>();
                computedColW = Array.Empty<int>();
                return;
            }
            if (lastLayoutW == availW && lastLayoutHasSb == hasSb && computedColW.Length == columns.Count)
                return;

            lastLayoutW = availW;
            lastLayoutHasSb = hasSb;
            computedColX = new int[columns.Count];
            computedColW = new int[columns.Count];

            int used = 0;
            for (int i = 0; i < columns.Count - 1; i++)
            {
                int w = Sc(columns[i].BaseWidth);
                computedColX[i] = used;
                computedColW[i] = w;
                used += w;
            }
            int lastW = Math.Max(Sc(68), availW - used);
            computedColX[columns.Count - 1] = used;
            computedColW[columns.Count - 1] = lastW;
        }

        public SmoothTableHit HitTest(Point pt)
        {
            if (pt.Y < HeaderH || pt.X < 0 || pt.X > ContentRight) return null;
            int docY = pt.Y - HeaderH + (int)Math.Round(scroll.CurrentY);
            if (docY < 0) return null;
            int rowIdx = docY / RowH;
            if (rowIdx < 0 || rowIdx >= rows.Count) return null;

            EnsureColumnLayout();
            int colIdx = 0;
            for (int i = 0; i < computedColW.Length; i++)
            {
                if (pt.X >= computedColX[i] && pt.X < computedColX[i] + computedColW[i])
                {
                    colIdx = i;
                    break;
                }
            }

            int ry = HeaderH + rowIdx * RowH - (int)Math.Round(scroll.CurrentY);
            Rectangle rowRect = new Rectangle(0, ry, ContentRight, RowH);
            Rectangle cellRect = (colIdx >= 0 && colIdx < computedColW.Length)
                ? new Rectangle(computedColX[colIdx], ry, computedColW[colIdx], RowH)
                : rowRect;

            return new SmoothTableHit
            {
                Row = rows[rowIdx],
                RowIndex = rowIdx,
                ColumnIndex = colIdx,
                RowBounds = rowRect,
                CellBounds = cellRect
            };
        }

        void StopPump()
        {
            if (pumpToken != null)
            {
                HighFreqFramePump.Unsubscribe(pumpToken);
                pumpToken = null;
            }
            clock.Stop();
        }

        void EnsureAnim()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (!clock.IsRunning) { clock.Restart(); lastTicks = 0; }
            if (pumpToken == null)
                pumpToken = HighFreqFramePump.Subscribe(this, StepAnim, 120.0);
        }

        void StepAnim()
        {
            if (IsDisposed) { StopPump(); return; }
            long now = clock.ElapsedTicks;
            double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
            lastTicks = now;
            if (dt <= 0.0 || dt > 0.05) dt = 1.0 / 120.0;

            bool active = scroll.Step(dt);
            Invalidate();
            if (!active)
                StopPump();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncScrollBounds();
            lastLayoutW = -1;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (scroll.HasScrollbar)
            {
                scroll.AddWheelDelta(e.Delta, RowH * 3);
                EnsureAnim();
            }
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Up || key == Keys.Down || key == Keys.PageUp || key == Keys.PageDown || key == Keys.Home || key == Keys.End)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (rows.Count > 0)
            {
                if (e.KeyCode == Keys.Down)
                {
                    int next = selectedIdx < 0 ? 0 : Math.Min(rows.Count - 1, selectedIdx + 1);
                    SelectRow(next, notify: true);
                    EnsureVisible(next);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Up)
                {
                    int next = selectedIdx < 0 ? 0 : Math.Max(0, selectedIdx - 1);
                    SelectRow(next, notify: true);
                    EnsureVisible(next);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.PageDown)
                {
                    scroll.ScrollTo(scroll.TargetY + Math.Max(RowH, ClientSize.Height - HeaderH - RowH));
                    EnsureAnim();
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.PageUp)
                {
                    scroll.ScrollTo(scroll.TargetY - Math.Max(RowH, ClientSize.Height - HeaderH - RowH));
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

        protected override void OnMouseMove(MouseEventArgs e)
        {
            float dpi = Theme.GetDpiFactor(this);
            if (scroll.Dragging)
            {
                scroll.DragMove(e.Y, ClientSize.Height, dpi, HeaderH);
                Invalidate();
                return;
            }

            bool overSb = scroll.HitTestScrollbarArea(e.Location, ClientSize.Width, ClientSize.Height, dpi, HeaderH);
            if (overSb != scroll.Hovering)
            {
                scroll.Hovering = overSb;
                Cursor = overSb ? Cursors.Hand : Cursors.Default;
                EnsureAnim();
            }

            SmoothTableHit hit = overSb ? null : HitTest(e.Location);
            int nextHover = hit != null ? hit.RowIndex : -1;
            if (nextHover != hoveredIdx)
            {
                hoveredIdx = nextHover;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                float dpi = Theme.GetDpiFactor(this);
                if (scroll.HitTestScrollbarArea(e.Location, ClientSize.Width, ClientSize.Height, dpi, HeaderH))
                {
                    Rectangle thumb = scroll.GetThumbRect(ClientSize.Width, ClientSize.Height, dpi, HeaderH);
                    if (thumb.Contains(e.Location))
                    {
                        scroll.BeginDrag(e.Y);
                        Capture = true;
                    }
                    else
                    {
                        scroll.JumpToTrackPoint(e.Y, ClientSize.Height, dpi, HeaderH);
                        EnsureAnim();
                    }
                    return;
                }

                SmoothTableHit hit = HitTest(e.Location);
                if (hit != null)
                    SelectRow(hit.RowIndex, notify: true);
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
            if (!scroll.Dragging)
            {
                if (hoveredIdx != -1) { hoveredIdx = -1; Invalidate(); }
                if (scroll.Hovering) { scroll.Hovering = false; Cursor = Cursors.Default; EnsureAnim(); }
            }
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(p.BgInput);
            EnsureColumnLayout();

            int hh = HeaderH;
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            GraphicsState bodyState = g.Save();
            g.SetClip(new Rectangle(0, hh, w, Math.Max(0, h - hh)));

            float sy = scroll.CurrentY;
            int first = Math.Max(0, (int)Math.Floor(sy / RowH));
            int last = Math.Min(rows.Count - 1, (int)Math.Ceiling((sy + (h - hh)) / RowH));
            int dotSz = Sc(8);
            int rightX = ContentRight;

            for (int r = first; r <= last; r++)
            {
                SmoothTableRow row = rows[r];
                int ry = hh + r * RowH - (int)Math.Round(sy);
                bool isSel = r == selectedIdx;
                bool isHov = !isSel && r == hoveredIdx;
                Color bg = isSel ? p.BgSelected : (isHov ? p.BgHover : p.BgInput);

                using (SolidBrush br = new SolidBrush(bg))
                    g.FillRectangle(br, 0, ry, w, RowH);
                if (isSel)
                {
                    using (SolidBrush acc = new SolidBrush(p.Accent))
                        g.FillRectangle(acc, 0, ry, Math.Max(2, Sc(3)), RowH);
                }

                Color fg = row.ForeColor;
                if (fg == Color.Empty || fg == SystemColors.WindowText || fg == Color.Black)
                    fg = p.TextPrimary;

                for (int c = 0; c < columns.Count; c++)
                {
                    int cx = computedColX[c];
                    int cw = computedColW[c];
                    string val = c < row.SubItems.Count ? (row.SubItems[c] ?? "") : "";

                    if (columns[c].IsStatusDot)
                    {
                        string tr = val.Trim();
                        if (string.Equals(tr, "OK", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(tr, "нет", StringComparison.OrdinalIgnoreCase))
                        {
                            bool ok = string.Equals(tr, "OK", StringComparison.OrdinalIgnoreCase);
                            SmoothingMode prevS = g.SmoothingMode;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            using (SolidBrush db = new SolidBrush(ok ? p.Success : p.Danger))
                                g.FillEllipse(db, cx + (cw - dotSz) * 0.5f, ry + (RowH - dotSz) * 0.5f, dotSz, dotSz);
                            g.SmoothingMode = prevS;
                        }
                        else
                        {
                            TextRenderer.DrawText(g, tr, FontRow, new Rectangle(cx, ry, cw, RowH), p.TextMuted, bg,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        }
                        continue;
                    }

                    if (val == "__probing__" || val == "__fail__")
                    {
                        float gSz = Math.Max(12f, Math.Min(RowH - Sc(6), Sc(14)));
                        RectangleF ir = new RectangleF(cx + Sc(10), ry + (RowH - gSz) * 0.5f, gSz, gSz);
                        SmoothingMode prevS = g.SmoothingMode;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        if (val == "__probing__")
                        {
                            float spinDeg = (float)((Environment.TickCount64 * 0.36) % 360.0);
                            StatusGlyphRenderer.DrawGlyph(g, ir, StatusIconKind.Spinner, p.Warning, 1f, 1f, spinDeg, 0f);
                        }
                        else
                        {
                            StatusGlyphRenderer.DrawGlyph(g, ir, StatusIconKind.Cross, p.Danger, 1f, 1f, 0f, 0f);
                        }
                        g.SmoothingMode = prevS;
                        continue;
                    }

                    int textRightPad = (c == columns.Count - 1 && scroll.HasScrollbar) ? Sc(14) : Sc(6);
                    Rectangle textRect = new Rectangle(cx + Sc(8), ry, Math.Max(10, cw - Sc(8) - textRightPad), RowH);
                    TextRenderer.DrawText(g, val, FontRow, textRect, fg, bg,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            g.Restore(bodyState);

            using (SolidBrush hbr = new SolidBrush(p.BgSidebar))
                g.FillRectangle(hbr, 0, 0, w, hh);
            using (Pen sep = new Pen(p.Border))
            {
                g.DrawLine(sep, 0, hh - 1, w, hh - 1);
                int sepPad = Sc(5);
                for (int c = 0; c < columns.Count; c++)
                {
                    int cx = computedColX[c];
                    int cw = computedColW[c];
                    if (c < columns.Count - 1)
                        g.DrawLine(sep, cx + cw - 1, sepPad, cx + cw - 1, hh - sepPad);
                    Rectangle hRect = columns[c].IsStatusDot
                        ? new Rectangle(cx, 0, cw, hh - 1)
                        : new Rectangle(cx + Sc(8), 0, Math.Max(10, cw - Sc(12)), hh - 1);
                    TextFormatFlags flags = (columns[c].IsStatusDot ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left)
                        | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
                    TextRenderer.DrawText(g, columns[c].Title, FontHeader, hRect, p.TextSecondary, p.BgSidebar, flags);
                }
            }

            if (scroll.HasScrollbar)
                scroll.DrawScrollbar(g, w, h, Theme.GetDpiFactor(this), p, hh);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopPump();
            }
            base.Dispose(disposing);
        }
    }
}
