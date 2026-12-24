using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        internal sealed class TerminalLineCanvas : Control, ISmoothWheelConsumer
        {
            const int MaxVisibleLines = 2500;
            object pumpToken;
            Rectangle lastCursorDirtyRect = Rectangle.Empty;

            static readonly Font FontLine = new Font("Consolas", 9.0f);
            static readonly Font FontNum = new Font("Consolas", 8.2f);
            static readonly Font FontEmpty = new Font("Segoe UI", 9.3f);
            static readonly Font FontPill = new Font("Segoe UI Semibold", 8.3f);

            readonly List<LogRecord> visibleLines = new List<LogRecord>();
            readonly List<int> wrappedCounts = new List<int>();
            readonly List<int> lineOffsets = new List<int>();
            readonly SmoothScrollEngine scroll = new SmoothScrollEngine();
            readonly System.Windows.Forms.Timer autoScrollTimer;
            readonly System.Windows.Forms.Timer cursorTimer;
            readonly Stopwatch clock = new Stopwatch();
            readonly Stopwatch typeClock = new Stopwatch();
            long lastTicks;

            int selAnchor = -1;
            int selCurrent = -1;
            int hoveredRow = -1;
            bool isDraggingSelect;
            bool selectMode;
            bool jumpPillHovered;
            Rectangle jumpPillRect;
            Point lastDragPoint;
            int totalVisualRows;

            bool userScrolledUp;
            int unseenBelowCount;
            Bitmap cachedArrowDownBmp;
            int cachedArrowDownSz;

            int typingLineIndex = -1;
            int typingCharCount = int.MaxValue;
            double cursorPhase;

            public event Action SelectionChanged;

            public bool SelectMode
            {
                get { return selectMode; }
                set
                {
                    if (selectMode == value) return;
                    selectMode = value;
                    if (selectMode)
                    {
                        isDraggingSelect = false;
                        autoScrollTimer.Stop();
                        FinishTypingImmediate();
                    }
                    SyncCursorTimer();
                    Invalidate();
                }
            }

            public int VisibleLineCount { get { return visibleLines.Count; } }

            public int SelectionCount
            {
                get
                {
                    if (selAnchor < 0 || selCurrent < 0 || visibleLines.Count == 0) return 0;
                    int a = Math.Max(0, Math.Min(selAnchor, selCurrent));
                    int b = Math.Min(visibleLines.Count - 1, Math.Max(selAnchor, selCurrent));
                    return b >= a ? (b - a + 1) : 0;
                }
            }

            int Sc(int px) { return Theme.Scale(this, px); }
            int RowH { get { return Sc(20); } }
            int GutterW { get { return Sc(52); } }
            int SbTrackW { get { return Sc(10); } }
            int ContentRight { get { return scroll.HasScrollbar ? (ClientSize.Width - SbTrackW - Sc(4)) : (ClientSize.Width - Sc(4)); } }
            int TotalH { get { return Math.Max(0, totalVisualRows * RowH + Sc(14)); } }

            public TerminalLineCanvas()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                TabStop = true;
                BackColor = Theme.Current.LogBg;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.Selectable, true);

                autoScrollTimer = new System.Windows.Forms.Timer { Interval = 30 };
                autoScrollTimer.Tick += delegate { StepDragAutoScroll(); };

                cursorTimer = new System.Windows.Forms.Timer { Interval = 30 };
                cursorTimer.Tick += delegate { StepCursorAndTyping(); };
            }

            void SyncCursorTimer()
            {
                bool shouldRun = !IsDisposed && IsHandleCreated && Visible && !selectMode;
                if (shouldRun && !cursorTimer.Enabled) cursorTimer.Start();
                else if (!shouldRun && cursorTimer.Enabled) cursorTimer.Stop();
            }

            protected override void OnVisibleChanged(EventArgs e)
            {
                base.OnVisibleChanged(e);
                SyncCursorTimer();
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                SyncCursorTimer();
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
                UpdateScrollFollowState();
                Invalidate();
                if (!active) StopPump();
            }

            void StepCursorAndTyping()
            {
                if (IsDisposed || !Visible || selectMode)
                {
                    cursorTimer.Stop();
                    return;
                }

                cursorPhase += 0.03 * 2.0 * Math.PI * 1.1;
                if (cursorPhase > 2.0 * Math.PI) cursorPhase -= 2.0 * Math.PI;

                if (typingLineIndex >= 0 && typingLineIndex < visibleLines.Count)
                {
                    string full = visibleLines[typingLineIndex].FormatLine();
                    double elapsedMs = typeClock.Elapsed.TotalMilliseconds;
                    double durationMs = Math.Min(320.0, Math.Max(160.0, full.Length * 3.5));
                    int chars = (int)Math.Ceiling(full.Length * Math.Min(1.0, elapsedMs / durationMs));
                    typingCharCount = Math.Max(1, Math.Min(full.Length, chars));
                    if (typingCharCount >= full.Length)
                    {
                        typingLineIndex = -1;
                        typingCharCount = int.MaxValue;
                        typeClock.Stop();
                    }
                    Invalidate();
                }
                else if (!lastCursorDirtyRect.IsEmpty)
                {
                    Invalidate(lastCursorDirtyRect);
                }
                else
                {
                    Invalidate();
                }
            }

            void FinishTypingImmediate()
            {
                typingLineIndex = -1;
                typingCharCount = int.MaxValue;
                typeClock.Stop();
            }

            void StepDragAutoScroll()
            {
                if (!isDraggingSelect || IsDisposed)
                {
                    autoScrollTimer.Stop();
                    return;
                }
                int edge = Sc(28);
                double delta = 0;
                if (lastDragPoint.Y < edge)
                    delta = -Math.Max(14, (edge - lastDragPoint.Y) * 1.4);
                else if (lastDragPoint.Y > ClientSize.Height - edge)
                    delta = Math.Max(14, (lastDragPoint.Y - (ClientSize.Height - edge)) * 1.4);

                if (Math.Abs(delta) > 0.1 && scroll.HasScrollbar)
                {
                    scroll.ScrollTo((float)(scroll.CurrentY + delta), immediate: true);
                    UpdateScrollFollowState();
                    UpdateDragSelectionFromPoint(lastDragPoint);
                    Invalidate();
                }
            }

            void UpdateScrollFollowState()
            {
                if (!scroll.HasScrollbar)
                {
                    userScrolledUp = false;
                    unseenBelowCount = 0;
                    return;
                }
                double maxScroll = Math.Max(0, TotalH - ClientSize.Height);
                bool nearBottom = (maxScroll - scroll.TargetY) <= RowH * 2.5;
                if (nearBottom)
                {
                    userScrolledUp = false;
                    unseenBelowCount = 0;
                }
                else
                {
                    userScrolledUp = true;
                }
            }

            public void JumpToBottom()
            {
                userScrolledUp = false;
                unseenBelowCount = 0;
                float maxScroll = Math.Max(0, TotalH - ClientSize.Height);
                scroll.ScrollTo(maxScroll);
                EnsureAnim();
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = Theme.Current.LogBg;
                Invalidate();
            }

            public void SetLines(IList<LogRecord> lines, bool scrollToBottomIfFollowing = false)
            {
                FinishTypingImmediate();
                bool stickBottom = scrollToBottomIfFollowing && !userScrolledUp;
                visibleLines.Clear();
                if (lines != null)
                {
                    for (int i = 0; i < lines.Count; i++)
                    {
                        if (lines[i] != null) visibleLines.Add(lines[i]);
                    }
                }
                if (selAnchor >= visibleLines.Count || selCurrent >= visibleLines.Count)
                {
                    selAnchor = -1;
                    selCurrent = -1;
                    RaiseSelectionChanged();
                }
                RebuildLineMetrics();
                scroll.SetBounds(TotalH, ClientSize.Height, clampImmediate: !stickBottom);
                if (stickBottom)
                {
                    scroll.ScrollTo(Math.Max(0, TotalH - ClientSize.Height), immediate: true);
                    unseenBelowCount = 0;
                }
                Invalidate();
            }

            public void AppendLiveBatch(IList<LogRecord> newLines)
            {
                if (newLines == null || newLines.Count == 0) return;

                int maxW = Math.Max(Sc(120), ContentRight - GutterW - Sc(16));
                int charsPerLine = Math.Max(20, maxW / Math.Max(6, Sc(7)));

                FinishTypingImmediate();

                for (int i = 0; i < newLines.Count; i++)
                {
                    LogRecord rec = newLines[i];
                    if (rec == null) continue;
                    visibleLines.Add(rec);
                    int rows = EstimateWrappedRows(rec.FormatLine(), charsPerLine);
                    lineOffsets.Add(totalVisualRows);
                    wrappedCounts.Add(rows);
                    totalVisualRows += rows;
                    if (userScrolledUp) unseenBelowCount++;
                }

                int removedRows = 0;
                if (visibleLines.Count > MaxVisibleLines)
                {
                    int removeCount = visibleLines.Count - MaxVisibleLines;
                    for (int i = 0; i < removeCount; i++)
                        removedRows += wrappedCounts[i];

                    visibleLines.RemoveRange(0, removeCount);
                    wrappedCounts.RemoveRange(0, removeCount);
                    lineOffsets.Clear();
                    totalVisualRows = 0;
                    for (int i = 0; i < wrappedCounts.Count; i++)
                    {
                        lineOffsets.Add(totalVisualRows);
                        totalVisualRows += wrappedCounts[i];
                    }

                    if (selAnchor >= 0) selAnchor = Math.Max(-1, selAnchor - removeCount);
                    if (selCurrent >= 0) selCurrent = Math.Max(-1, selCurrent - removeCount);
                    if (selAnchor < 0 || selCurrent < 0)
                    {
                        selAnchor = -1;
                        selCurrent = -1;
                        RaiseSelectionChanged();
                    }
                }

                if (!selectMode && !userScrolledUp && visibleLines.Count > 0)
                {
                    typingLineIndex = visibleLines.Count - 1;
                    typingCharCount = 1;
                    typeClock.Restart();
                }

                scroll.SetBounds(TotalH, ClientSize.Height, clampImmediate: false);
                if (removedRows > 0)
                    scroll.OffsetScrollImmediate(-(removedRows * RowH));

                if (!userScrolledUp)
                {
                    scroll.ScrollTo(Math.Max(0, TotalH - ClientSize.Height), immediate: false);
                    unseenBelowCount = 0;
                    EnsureAnim();
                }
                SyncCursorTimer();
                Invalidate();
            }

            public void ClearLines()
            {
                FinishTypingImmediate();
                visibleLines.Clear();
                wrappedCounts.Clear();
                lineOffsets.Clear();
                totalVisualRows = 0;
                selAnchor = -1;
                selCurrent = -1;
                userScrolledUp = false;
                unseenBelowCount = 0;
                scroll.SetBounds(0, ClientSize.Height, clampImmediate: true);
                RaiseSelectionChanged();
                Invalidate();
            }

            public void SelectAllVisible()
            {
                if (visibleLines.Count == 0) return;
                selAnchor = 0;
                selCurrent = visibleLines.Count - 1;
                RaiseSelectionChanged();
                Invalidate();
            }

            public void ClearSelection()
            {
                if (selAnchor == -1 && selCurrent == -1) return;
                selAnchor = -1;
                selCurrent = -1;
                RaiseSelectionChanged();
                Invalidate();
            }

            public List<LogRecord> GetSelectedRecords()
            {
                List<LogRecord> result = new List<LogRecord>();
                if (selAnchor < 0 || selCurrent < 0 || visibleLines.Count == 0) return result;
                int a = Math.Max(0, Math.Min(selAnchor, selCurrent));
                int b = Math.Min(visibleLines.Count - 1, Math.Max(selAnchor, selCurrent));
                for (int i = a; i <= b; i++) result.Add(visibleLines[i]);
                return result;
            }

            public string GetAllText()
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < visibleLines.Count; i++)
                    sb.AppendLine(visibleLines[i].FormatLine());
                return sb.ToString();
            }

            public string GetSelectedOrAllText()
            {
                List<LogRecord> sel = GetSelectedRecords();
                if (sel.Count == 0) return GetAllText();
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < sel.Count; i++)
                    sb.AppendLine(sel[i].FormatLine());
                return sb.ToString();
            }

            void RaiseSelectionChanged()
            {
                if (SelectionChanged != null) SelectionChanged();
            }

            static int EstimateWrappedRows(string text, int charsPerLine)
            {
                if (string.IsNullOrEmpty(text)) return 1;
                string[] hard = text.Replace("\r", "").Split('\n');
                int total = 0;
                for (int i = 0; i < hard.Length; i++)
                {
                    int len = hard[i].Length;
                    total += Math.Max(1, (len + charsPerLine - 1) / charsPerLine);
                }
                return Math.Max(1, total);
            }

            void RebuildLineMetrics()
            {
                wrappedCounts.Clear();
                lineOffsets.Clear();
                totalVisualRows = 0;
                int maxW = Math.Max(Sc(120), ContentRight - GutterW - Sc(16));
                int charsPerLine = Math.Max(20, maxW / Math.Max(6, Sc(7)));
                for (int i = 0; i < visibleLines.Count; i++)
                {
                    int rows = EstimateWrappedRows(visibleLines[i].FormatLine(), charsPerLine);
                    lineOffsets.Add(totalVisualRows);
                    wrappedCounts.Add(rows);
                    totalVisualRows += rows;
                }
            }

            int FindFirstVisibleLine(int scrollY)
            {
                if (visibleLines.Count == 0) return 0;
                int targetRow = Math.Max(0, (scrollY - Sc(10)) / Math.Max(1, RowH));
                int lo = 0, hi = visibleLines.Count - 1, ans = 0;
                while (lo <= hi)
                {
                    int mid = (lo + hi) / 2;
                    int endRow = lineOffsets[mid] + wrappedCounts[mid];
                    if (endRow <= targetRow) lo = mid + 1;
                    else { ans = mid; hi = mid - 1; }
                }
                return ans;
            }

            int HitTestLine(int clientY)
            {
                if (visibleLines.Count == 0) return -1;
                int docY = (int)Math.Round(scroll.CurrentY) + clientY - Sc(10);
                int visualRow = Math.Max(0, docY / Math.Max(1, RowH));
                int lo = 0, hi = visibleLines.Count - 1, found = visibleLines.Count - 1;
                while (lo <= hi)
                {
                    int mid = (lo + hi) / 2;
                    int start = lineOffsets[mid];
                    int end = start + wrappedCounts[mid];
                    if (visualRow < start) hi = mid - 1;
                    else if (visualRow >= end) lo = mid + 1;
                    else { found = mid; break; }
                }
                return Math.Max(0, Math.Min(visibleLines.Count - 1, found));
            }

            void UpdateDragSelectionFromPoint(Point pt)
            {
                int idx = HitTestLine(pt.Y);
                if (idx >= 0 && idx != selCurrent)
                {
                    selCurrent = idx;
                    RaiseSelectionChanged();
                }
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                RebuildLineMetrics();
                scroll.SetBounds(TotalH, ClientSize.Height, clampImmediate: true);
                if (!userScrolledUp && scroll.HasScrollbar)
                    scroll.ScrollTo(Math.Max(0, TotalH - ClientSize.Height), immediate: true);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (scroll.HasScrollbar)
                {
                    scroll.AddWheelDelta(e.Delta, RowH * 3);
                    UpdateScrollFollowState();
                    EnsureAnim();
                    if (isDraggingSelect)
                    {
                        lastDragPoint = e.Location;
                        UpdateDragSelectionFromPoint(e.Location);
                    }
                }
                base.OnMouseWheel(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                Focus();

                if (userScrolledUp && !jumpPillRect.IsEmpty && jumpPillRect.Contains(e.Location))
                {
                    JumpToBottom();
                    return;
                }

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
                        UpdateScrollFollowState();
                        EnsureAnim();
                    }
                    return;
                }

                int idx = HitTestLine(e.Y);
                if (idx >= 0)
                {
                    if ((ModifierKeys & Keys.Shift) == Keys.Shift && selAnchor >= 0)
                        selCurrent = idx;
                    else
                    {
                        selAnchor = idx;
                        selCurrent = idx;
                    }
                    isDraggingSelect = true;
                    lastDragPoint = e.Location;
                    Capture = true;
                    autoScrollTimer.Start();
                    RaiseSelectionChanged();
                    Invalidate();
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                float dpi = Theme.GetDpiFactor(this);
                if (scroll.Dragging)
                {
                    scroll.DragMove(e.Y, ClientSize.Height, dpi);
                    UpdateScrollFollowState();
                    Invalidate();
                    return;
                }

                if (isDraggingSelect)
                {
                    lastDragPoint = e.Location;
                    UpdateDragSelectionFromPoint(e.Location);
                    Invalidate();
                    return;
                }

                bool overJump = userScrolledUp && !jumpPillRect.IsEmpty && jumpPillRect.Contains(e.Location);
                if (overJump != jumpPillHovered)
                {
                    jumpPillHovered = overJump;
                    Invalidate();
                }

                bool overSb = !overJump && scroll.HitTestScrollbarArea(e.Location, ClientSize.Width, ClientSize.Height, dpi);
                if (overSb != scroll.Hovering)
                {
                    scroll.Hovering = overSb;
                    EnsureAnim();
                }

                int hov = (overSb || overJump) ? -1 : HitTestLine(e.Y);
                if (hov != hoveredRow)
                {
                    hoveredRow = hov;
                    Invalidate();
                }
                Cursor = (overSb || overJump || e.X <= GutterW || selectMode) ? Cursors.Hand : Cursors.IBeam;
                base.OnMouseMove(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (scroll.Dragging)
                {
                    scroll.EndDrag();
                    Capture = false;
                    EnsureAnim();
                }
                if (isDraggingSelect)
                {
                    isDraggingSelect = false;
                    autoScrollTimer.Stop();
                    Capture = false;
                }
                base.OnMouseUp(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (!scroll.Dragging && !isDraggingSelect)
                {
                    hoveredRow = -1;
                    jumpPillHovered = false;
                    if (scroll.Hovering) { scroll.Hovering = false; EnsureAnim(); }
                    Invalidate();
                }
                base.OnMouseLeave(e);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.C)
                {
                    string txt = GetSelectedOrAllText();
                    if (!string.IsNullOrEmpty(txt))
                    {
                        try { Clipboard.SetText(txt); } catch { }
                    }
                    e.Handled = true;
                }
                else if (e.Control && e.KeyCode == Keys.A)
                {
                    SelectAllVisible();
                    e.Handled = true;
                }
                base.OnKeyDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Theme.ResolveParentBg(this, p.BgMain));

                int w = ClientSize.Width;
                int hTotal = ClientSize.Height;
                if (w < 6 || hTotal < 6) return;

                SmoothingMode prevSmooth = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF frameRect = new RectangleF(0.5f, 0.5f, w - 1f, hTotal - 1f);
                float frameRad = Math.Min(Sc(8), Math.Min(frameRect.Width, frameRect.Height) * 0.5f);
                using (GraphicsPath framePath = Theme.CreateRoundedPath(frameRect, frameRad))
                {
                    GraphicsState clipState = g.Save();
                    g.SetClip(framePath, CombineMode.Intersect);
                    g.SmoothingMode = prevSmooth;

                    using (SolidBrush bgBr = new SolidBrush(p.LogBg))
                        g.FillRectangle(bgBr, 0, 0, w, hTotal);

                    Color gutterBg = p.IsDark
                        ? UiAnim.LerpColor(p.LogBg, Color.White, 0.03f)
                        : UiAnim.LerpColor(p.LogBg, Color.Black, 0.03f);
                    using (SolidBrush gb = new SolidBrush(gutterBg))
                        g.FillRectangle(gb, 0, 0, GutterW, hTotal);
                    using (Pen sep = new Pen(p.Border, 1f))
                        g.DrawLine(sep, GutterW - 0.5f, 0, GutterW - 0.5f, hTotal);

                    float cursorAlpha = selectMode ? 0f : (float)(0.08 + 0.92 * (0.5 + 0.5 * Math.Sin(cursorPhase)));
                    int cAlphaByte = (int)Math.Round(255f * cursorAlpha);
                    int curW = Sc(10);
                    int curH = Math.Max(2, Sc(3));

                    if (visibleLines.Count == 0)
                    {
                        TextRenderer.DrawText(g,
                            "Журнал пуст — здесь будут появляться события запуска, диагностики, проверки стратегий и ошибки.",
                            FontEmpty,
                            new Rectangle(GutterW + Sc(12), Sc(24), Math.Max(80, w - GutterW - Sc(24)), Sc(60)),
                            p.TextMuted,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                        if (!selectMode)
                        {
                            if (!cursorTimer.Enabled && Visible) cursorTimer.Start();
                            Rectangle curRect = new Rectangle(GutterW + Sc(12), Sc(10) + RowH - curH - Sc(2), curW, curH);
                            using (SolidBrush cb = new SolidBrush(Color.FromArgb(cAlphaByte, p.Accent)))
                                g.FillRectangle(cb, curRect);
                            curRect.Inflate(3, 3);
                            lastCursorDirtyRect = curRect;
                        }
                        else
                        {
                            lastCursorDirtyRect = Rectangle.Empty;
                        }
                        jumpPillRect = Rectangle.Empty;
                    }
                    else
                    {
                        int selMin = (selAnchor >= 0 && selCurrent >= 0) ? Math.Min(selAnchor, selCurrent) : -1;
                        int selMax = (selAnchor >= 0 && selCurrent >= 0) ? Math.Max(selAnchor, selCurrent) : -1;
                        int scrollY = (int)Math.Round(scroll.CurrentY);
                        int topPad = Sc(10);
                        int viewH = hTotal;
                        int textX = GutterW + Sc(10);
                        int textW = Math.Max(Sc(80), ContentRight - textX - Sc(10));

                        Color selBg = Color.FromArgb(p.IsDark ? 56 : 38, p.Accent);
                        Color hovBg = Color.FromArgb(p.IsDark ? 18 : 12, p.TextPrimary);

                        int firstIdx = FindFirstVisibleLine(scrollY);
                        int lastIdx = visibleLines.Count - 1;
                        bool drewCursor = false;
                        for (int i = firstIdx; i < visibleLines.Count; i++)
                        {
                            int y = topPad + lineOffsets[i] * RowH - scrollY;
                            int h = wrappedCounts[i] * RowH;
                            if (y + h < 0) continue;
                            if (y > viewH) break;

                            bool isSel = (selMin >= 0 && i >= selMin && i <= selMax);
                            bool isHov = (i == hoveredRow);

                            if (isSel)
                            {
                                using (SolidBrush sb = new SolidBrush(selBg))
                                    g.FillRectangle(sb, 0, y, ContentRight, h);
                                using (SolidBrush bar = new SolidBrush(p.Accent))
                                    g.FillRectangle(bar, 0, y, Sc(3), h);
                            }
                            else if (isHov)
                            {
                                using (SolidBrush hb = new SolidBrush(hovBg))
                                    g.FillRectangle(hb, 0, y, ContentRight, h);
                            }

                            Color numCol = isSel ? p.Accent : p.TextMuted;
                            TextRenderer.DrawText(g, (i + 1).ToString(), FontNum,
                                new Rectangle(Sc(4), y, GutterW - Sc(12), RowH),
                                numCol,
                                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                            LogRecord rec = visibleLines[i];
                            Color fg = rec.Kind == LogKind.Err ? p.Danger
                                : rec.Kind == LogKind.Warn ? p.Warning
                                : rec.Kind == LogKind.Ok ? p.Success
                                : p.TextPrimary;

                            string display = rec.FormatLine();
                            bool isTyping = (i == typingLineIndex && typingCharCount < display.Length);
                            if (isTyping)
                                display = display.Substring(0, Math.Max(1, typingCharCount));

                            TextRenderer.DrawText(g, display, FontLine,
                                new Rectangle(textX, y, textW, h), fg,
                                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

                            if (i == lastIdx && !selectMode)
                            {
                                if (!cursorTimer.Enabled && Visible) cursorTimer.Start();
                                string[] hard = display.Replace("\r", "").Split('\n');
                                string tailLine = hard[hard.Length - 1];
                                int cx;
                                int cy;
                                if (isTyping || wrappedCounts[i] == 1)
                                {
                                    Size m = TextRenderer.MeasureText(g, tailLine, FontLine, new Size(textW, h), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                                    cx = Math.Min(textX + textW - curW, textX + m.Width + Sc(2));
                                    cy = y + RowH - curH - Sc(2);
                                }
                                else
                                {
                                    int charsPerLine = Math.Max(20, textW / Math.Max(6, Sc(7)));
                                    int tailLen = tailLine.Length % charsPerLine;
                                    if (tailLen == 0 && tailLine.Length > 0) tailLen = Math.Min(tailLine.Length, charsPerLine);
                                    string subTail = tailLine.Substring(Math.Max(0, tailLine.Length - tailLen));
                                    Size m = TextRenderer.MeasureText(g, subTail, FontLine, new Size(textW, RowH), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                                    cx = Math.Min(textX + textW - curW, textX + m.Width + Sc(2));
                                    cy = y + h - curH - Sc(2);
                                }
                                Rectangle curRect = new Rectangle(cx, cy, curW, curH);
                                using (SolidBrush cb = new SolidBrush(Color.FromArgb(cAlphaByte, p.Accent)))
                                    g.FillRectangle(cb, curRect);
                                curRect.Inflate(3, 3);
                                lastCursorDirtyRect = curRect;
                                drewCursor = true;
                            }
                        }
                        if (!drewCursor) lastCursorDirtyRect = Rectangle.Empty;

                        if (scroll.CurrentY > 0.5f)
                        {
                            float fadeK = Math.Max(0f, Math.Min(1f, scroll.CurrentY / Math.Max(1f, Sc(24))));
                            int fadeH = Sc(28);
                            int alpha = (int)Math.Round(248f * fadeK);
                            Rectangle gFade = new Rectangle(0, 0, Math.Max(1, GutterW - 1), fadeH);
                            using (LinearGradientBrush lbg = new LinearGradientBrush(gFade, Color.FromArgb(alpha, gutterBg), Color.FromArgb(0, gutterBg), LinearGradientMode.Vertical))
                                g.FillRectangle(lbg, gFade);
                            Rectangle mFade = new Rectangle(GutterW, 0, Math.Max(1, w - GutterW), fadeH);
                            using (LinearGradientBrush lbm = new LinearGradientBrush(mFade, Color.FromArgb(alpha, p.LogBg), Color.FromArgb(0, p.LogBg), LinearGradientMode.Vertical))
                                g.FillRectangle(lbm, mFade);
                        }

                        if (scroll.HasScrollbar)
                            scroll.DrawScrollbar(g, w, hTotal, Theme.GetDpiFactor(this), p);

                        if (userScrolledUp && !selectMode)
                        {
                            int btnSz = Sc(42);
                            int px = Math.Max(GutterW + Sc(12), ContentRight - btnSz - Sc(14));
                            int py = Math.Max(Sc(8), hTotal - btnSz - Sc(14));
                            jumpPillRect = new Rectangle(px, py, btnSz, btnSz);

                            SmoothingMode prevS = g.SmoothingMode;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            using (GraphicsPath gp = Theme.CreateRoundedPath(jumpPillRect, Sc(12)))
                            {
                                Color pFill = jumpPillHovered ? ControlPaint.Light(p.Accent, 0.14f) : p.Accent;
                                using (SolidBrush br = new SolidBrush(pFill)) g.FillPath(br, gp);
                            }
                            g.SmoothingMode = prevS;

                            int gSz = Math.Max(16, Sc(20));
                            if (cachedArrowDownBmp == null || cachedArrowDownSz != gSz)
                            {
                                if (cachedArrowDownBmp != null) cachedArrowDownBmp.Dispose();
                                cachedArrowDownBmp = AppIcons.RenderGlyph(GlyphKind.ArrowDown, gSz, Color.White);
                                cachedArrowDownSz = gSz;
                            }
                            g.DrawImage(cachedArrowDownBmp, px + (btnSz - gSz) / 2, py + (btnSz - gSz) / 2, gSz, gSz);
                        }
                        else
                        {
                            jumpPillRect = Rectangle.Empty;
                        }
                    }

                    g.Restore(clipState);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (Pen borderPen = new Pen(p.Border, 1f))
                        g.DrawPath(borderPen, framePath);
                    g.SmoothingMode = prevSmooth;
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    StopPump();
                    autoScrollTimer.Stop(); autoScrollTimer.Dispose();
                    cursorTimer.Stop(); cursorTimer.Dispose();
                    if (cachedArrowDownBmp != null) { cachedArrowDownBmp.Dispose(); cachedArrowDownBmp = null; }
                }
                base.Dispose(disposing);
            }
        }

        enum IssueExportFormat
        {
            Zip,
            Txt,
            Json
        }

        sealed class ExportProblemDialog : Form
        {
            public string UserNote { get; private set; } = "";
            public IssueExportFormat SelectedFormat { get; private set; } = IssueExportFormat.Zip;
            public bool IncludeMeta { get; private set; } = true;

            readonly TextBox txtNote;
            readonly RadioButton rbZip, rbTxt, rbJson;
            readonly CheckBox chkMeta;

            public ExportProblemDialog(int selectedLineCount)
            {
                ThemePalette p = Theme.Current;
                Text = "Экспорт проблемы";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                StartPosition = FormStartPosition.CenterParent;
                MaximizeBox = false;
                MinimizeBox = false;
                ClientSize = new Size(468, 362);
                BackColor = p.BgCard;
                ForeColor = p.TextPrimary;
                Font = new Font("Segoe UI", 9.0f);

                Label lblTitle = new Label
                {
                    Text = "Экспортировать проблему (" + selectedLineCount + " стр.)",
                    Font = new Font("Segoe UI Semibold", 11f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(18, 14),
                    AutoSize = true
                };

                Label lblHint = new Label
                {
                    Text = "Пояснение к ошибке (что происходило, какой сервис или игра сбоили):",
                    Font = new Font("Segoe UI", 8.8f),
                    ForeColor = p.TextSecondary,
                    Location = new Point(18, 44),
                    AutoSize = true
                };

                txtNote = new TextBox
                {
                    Multiline = true,
                    AcceptsReturn = true,
                    ScrollBars = ScrollBars.Vertical,
                    Location = new Point(18, 66),
                    Size = new Size(432, 92),
                    BackColor = p.BgInput,
                    ForeColor = p.TextPrimary,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 9.2f)
                };

                Label lblFmt = new Label
                {
                    Text = "Формат экспорта:",
                    Font = new Font("Segoe UI Semibold", 9.2f),
                    ForeColor = p.TextPrimary,
                    Location = new Point(18, 168),
                    AutoSize = true
                };

                rbZip = new RadioButton
                {
                    Text = "ZIP-архив (.zip) — лог + отчёт report.json (рекомендуется)",
                    Location = new Point(20, 192),
                    Size = new Size(430, 22),
                    ForeColor = p.TextPrimary,
                    Checked = true
                };
                rbTxt = new RadioButton
                {
                    Text = "Текстовый файл (.txt) — читаемый журнал с пояснением",
                    Location = new Point(20, 216),
                    Size = new Size(430, 22),
                    ForeColor = p.TextPrimary
                };
                rbJson = new RadioButton
                {
                    Text = "JSON (.json) — структурированный отчёт для разбора",
                    Location = new Point(20, 240),
                    Size = new Size(430, 22),
                    ForeColor = p.TextPrimary
                };

                chkMeta = new CheckBox
                {
                    Text = "Приложить версию Zapret, активную стратегию, режим и тему",
                    Location = new Point(20, 268),
                    Size = new Size(430, 22),
                    ForeColor = p.TextSecondary,
                    Checked = true
                };

                Label lblAnon = new Label
                {
                    Text = "Имя пользователя Windows в путях скрывается автоматически (<USER>).",
                    Location = new Point(20, 292),
                    Size = new Size(430, 18),
                    Font = new Font("Segoe UI", 8.1f),
                    ForeColor = p.TextMuted
                };

                Button btnCancel = Theme.CreateButton("Отмена");
                btnCancel.Size = new Size(106, 32);
                btnCancel.Location = new Point(196, 318);
                if (btnCancel is ModernButton mbCancel) mbCancel.LeadingGlyph = GlyphKind.Stop;
                btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

                Button btnOk = Theme.CreateButton("Экспортировать", primary: true);
                btnOk.Size = new Size(140, 32);
                btnOk.Location = new Point(310, 318);
                if (btnOk is ModernButton mbOk) mbOk.LeadingGlyph = GlyphKind.Upload;
                btnOk.Click += delegate
                {
                    UserNote = (txtNote.Text ?? "").Trim();
                    SelectedFormat = rbZip.Checked ? IssueExportFormat.Zip
                        : rbJson.Checked ? IssueExportFormat.Json
                        : IssueExportFormat.Txt;
                    IncludeMeta = chkMeta.Checked;
                    DialogResult = DialogResult.OK;
                    Close();
                };

                Controls.Add(lblTitle);
                Controls.Add(lblHint);
                Controls.Add(txtNote);
                Controls.Add(lblFmt);
                Controls.Add(rbZip);
                Controls.Add(rbTxt);
                Controls.Add(rbJson);
                Controls.Add(chkMeta);
                Controls.Add(lblAnon);
                Controls.Add(btnCancel);
                Controls.Add(btnOk);
                AcceptButton = btnOk;
                CancelButton = btnCancel;
            }
        }

        sealed class PromptThemePresetDialog : Form
        {
            public string PresetName { get; private set; } = "";
            readonly TextBox txtName;

            public PromptThemePresetDialog(string defaultName)
            {
                ThemePalette p = Theme.Current;
                Text = "Сохранить пресет темы";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                StartPosition = FormStartPosition.CenterParent;
                MaximizeBox = false;
                MinimizeBox = false;
                ClientSize = new Size(368, 152);
                BackColor = p.BgCard;
                ForeColor = p.TextPrimary;
                Font = new Font("Segoe UI", 9.0f);

                Controls.Add(new Label
                {
                    Text = "Название пресета (сохранятся тема, акцент, фон и частицы):",
                    Location = new Point(16, 14),
                    Size = new Size(336, 20),
                    ForeColor = p.TextPrimary,
                    Font = new Font("Segoe UI Semibold", 8.8f)
                });
                txtName = new TextBox
                {
                    Location = new Point(16, 42),
                    Size = new Size(336, 24),
                    Text = defaultName ?? "Мой пресет",
                    BackColor = p.BgInput,
                    ForeColor = p.TextPrimary,
                    BorderStyle = BorderStyle.FixedSingle
                };

                Button btnCancel = Theme.CreateButton("Отмена");
                btnCancel.Size = new Size(98, 32);
                btnCancel.Location = new Point(136, 98);
                btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

                Button btnSave = Theme.CreateButton("Сохранить", primary: true);
                btnSave.Size = new Size(110, 32);
                btnSave.Location = new Point(242, 98);
                if (btnSave is ModernButton mbSave) mbSave.LeadingGlyph = GlyphKind.Save;
                btnSave.Click += delegate
                {
                    PresetName = (txtName.Text ?? "").Trim();
                    if (string.IsNullOrEmpty(PresetName)) return;
                    DialogResult = DialogResult.OK;
                    Close();
                };

                Controls.Add(txtName);
                Controls.Add(btnCancel);
                Controls.Add(btnSave);
                AcceptButton = btnSave;
                CancelButton = btnCancel;
            }
        }

        void ExportProblemRecords(List<LogRecord> selected)
        {
            if (selected == null || selected.Count == 0)
            {
                Notify("Сначала выделите хотя бы одну строку журнала.", ToastKind.Info);
                return;
            }

            using (ExportProblemDialog dlg = new ExportProblemDialog(selected.Count))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                string ext = dlg.SelectedFormat == IssueExportFormat.Zip ? "zip"
                    : dlg.SelectedFormat == IssueExportFormat.Json ? "json"
                    : "txt";
                string filter = dlg.SelectedFormat == IssueExportFormat.Zip ? "ZIP-архив (*.zip)|*.zip"
                    : dlg.SelectedFormat == IssueExportFormat.Json ? "JSON (*.json)|*.json"
                    : "Текст (*.txt)|*.txt";

                using (SaveFileDialog sfd = new SaveFileDialog
                {
                    Filter = filter,
                    FileName = "zapret-problem-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + "." + ext
                })
                {
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var meta = new
                        {
                            exportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                            note = WinwsLogTailer.AnonymizeUserPaths(dlg.UserNote),
                            appVersion = SelfUpdater.CurrentVersion,
                            zapretVersion = dlg.IncludeMeta ? (Zapret.HasActiveVersion ? Zapret.LocalVersion : "none") : null,
                            strategy = dlg.IncludeMeta ? Settings.Get("LastStrategy", "") : null,
                            terminalMode = dlg.IncludeMeta ? (Zapret.TerminalAdvancedMode ? "advanced" : "simple") : null,
                            theme = dlg.IncludeMeta ? Theme.Current.Mode.ToString() : null,
                            lineCount = selected.Count
                        };

                        StringBuilder txtSb = new StringBuilder();
                        txtSb.AppendLine("=== Zapret Manager — Отчёт о проблеме ===");
                        txtSb.AppendLine("Дата: " + meta.exportedAt);
                        if (dlg.IncludeMeta)
                        {
                            txtSb.AppendLine("Версия Zapret Manager: " + meta.appVersion);
                            txtSb.AppendLine("Версия Zapret: " + meta.zapretVersion);
                            txtSb.AppendLine("Активная стратегия: " + (string.IsNullOrEmpty(meta.strategy) ? "—" : meta.strategy));
                            txtSb.AppendLine("Режим терминала: " + meta.terminalMode);
                            txtSb.AppendLine("Тема: " + meta.theme);
                        }
                        if (!string.IsNullOrEmpty(dlg.UserNote))
                        {
                            txtSb.AppendLine();
                            txtSb.AppendLine("Пояснение пользователя:");
                            txtSb.AppendLine(dlg.UserNote);
                        }
                        txtSb.AppendLine();
                        txtSb.AppendLine("--- Выбранные строки журнала (" + selected.Count + ") ---");
                        for (int i = 0; i < selected.Count; i++)
                            txtSb.AppendLine((i + 1) + ": " + selected[i].FormatLine());

                        string safeTxt = WinwsLogTailer.AnonymizeUserPaths(txtSb.ToString());

                        List<object> formattedLines = new List<object>(selected.Count);
                        for (int i = 0; i < selected.Count; i++)
                        {
                            LogRecord r = selected[i];
                            formattedLines.Add(new
                            {
                                line = i + 1,
                                time = r.Stamp,
                                level = r.Kind.ToString(),
                                source = r.IsAdvanced ? "winws" : "app",
                                text = WinwsLogTailer.AnonymizeUserPaths(r.Text)
                            });
                        }
                        var jsonPayload = new
                        {
                            meta,
                            lines = formattedLines
                        };
                        JsonSerializerOptions jsonOpts = new JsonSerializerOptions
                        {
                            WriteIndented = true,
                            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                        };
                        string safeJson = WinwsLogTailer.AnonymizeUserPaths(
                            JsonSerializer.Serialize(jsonPayload, jsonOpts));

                        if (dlg.SelectedFormat == IssueExportFormat.Txt)
                        {
                            File.WriteAllText(sfd.FileName, safeTxt, Encoding.UTF8);
                        }
                        else if (dlg.SelectedFormat == IssueExportFormat.Json)
                        {
                            File.WriteAllText(sfd.FileName, safeJson, Encoding.UTF8);
                        }
                        else
                        {
                            if (File.Exists(sfd.FileName)) File.Delete(sfd.FileName);
                            using (ZipArchive zip = ZipFile.Open(sfd.FileName, ZipArchiveMode.Create))
                            {
                                ZipArchiveEntry logEntry = zip.CreateEntry("problem-log.txt", CompressionLevel.Optimal);
                                using (StreamWriter sw = new StreamWriter(logEntry.Open(), Encoding.UTF8))
                                    sw.Write(safeTxt);

                                ZipArchiveEntry metaEntry = zip.CreateEntry("report.json", CompressionLevel.Optimal);
                                using (StreamWriter sw = new StreamWriter(metaEntry.Open(), Encoding.UTF8))
                                    sw.Write(safeJson);
                            }
                        }

                        Notify("Проблема экспортирована: " + Path.GetFileName(sfd.FileName), ToastKind.Success);
                        SetLogPauseMode(false);
                    }
                    catch (Exception ex)
                    {
                        Warn("Ошибка экспорта проблемы: " + ex.Message);
                    }
                }
            }
        }
    }
}
