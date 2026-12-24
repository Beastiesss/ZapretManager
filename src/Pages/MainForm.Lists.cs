using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager
{
    public sealed partial class MainForm : Form
    {
        sealed class DomainPingState
        {
            public bool IsProbing;
            public bool HasResult;
            public bool Ok;
            public long LatencyMs = -1;
            public string TestedDomain = "";
            public string Detail = "";
            public readonly AnimatedStatusIconState IconAnim = new AnimatedStatusIconState();
        }

        sealed class DomainListCanvas : Control, ISmoothWheelConsumer
        {
            static readonly Font FontTitle = new Font("Segoe UI Semibold", 9.3f);
            static readonly Font FontDomain = new Font("Segoe UI", 8.2f);
            static readonly Font FontPing = new Font("Segoe UI Semibold", 8.0f);
            static readonly Font FontSym = new Font("Segoe UI Symbol", 9.4f);
            static readonly Font FontDel = new Font("Segoe UI Semibold", 12.2f);
            static readonly Font FontEmpty = new Font("Segoe UI", 9.2f);

            const double ToggleAnimMs = 150.0;

            readonly List<DomainListEntry> entries = new List<DomainListEntry>();
            readonly Dictionary<string, float> togglePos = new Dictionary<string, float>(StringComparer.Ordinal);
            readonly Dictionary<string, float> toggleStart = new Dictionary<string, float>(StringComparer.Ordinal);
            readonly Dictionary<string, long> toggleStartMs = new Dictionary<string, long>(StringComparer.Ordinal);
            readonly Dictionary<string, DomainPingState> pingStates = new Dictionary<string, DomainPingState>(StringComparer.Ordinal);
            readonly Dictionary<string, float> rowVisualDocY = new Dictionary<string, float>(StringComparer.Ordinal);
            readonly Stopwatch clock = Stopwatch.StartNew();
            readonly SmoothScrollEngine scroll = new SmoothScrollEngine();
            long lastAnimTicks;
            object pumpToken;
            readonly ToolTip tip;

            int hoveredRow = -1;
            int hoveredPart;

            int dragIndex = -1;
            int dragCurrentMouseY;
            int dragPointerOffsetY;
            int targetSlotIndex = -1;
            float dragDocY;
            bool mouseDownOnHandle;
            Point dragDownPt;

            string lastTipText = "";
            Bitmap cachedSignalIdle;
            int cachedSignalSize;
            int cachedSignalArgb;
            Bitmap cachedGlobeFallback;
            int cachedGlobeSize;
            int cachedGlobeArgb;

            public event Action<DomainListEntry, bool> ToggleChanged;
            public event Action<DomainListEntry> EditRequested;
            public event Action<DomainListEntry> DeleteRequested;
            public event Action<DomainListEntry> PingRequested;
            public event Action<DomainListEntry, DomainListEntry, bool> Reordered;

            int Sc(int px) { return Theme.Scale(this, px); }
            int RowH { get { return Sc(54); } }
            int RowGap { get { return Sc(5); } }
            int TopPad { get { return Sc(6); } }
            int ScrollBarTrackW { get { return Sc(10); } }
            int ScrollY { get { return (int)Math.Round(scroll.CurrentY); } }
            int TotalContentH { get { return entries.Count == 0 ? 0 : (TopPad + entries.Count * RowH + Math.Max(0, entries.Count - 1) * RowGap + Sc(8)); } }

            public DomainListCanvas()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                TabStop = true;
                Cursor = Cursors.Default;
                SetStyle(ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.Selectable, true);

                tip = new ToolTip { InitialDelay = 220, ReshowDelay = 80, AutoPopDelay = 5500 };
            }

            int SlotDocY(int slotIdx) { return TopPad + slotIdx * (RowH + RowGap); }

            void StopPump()
            {
                if (pumpToken != null)
                {
                    HighFreqFramePump.Unsubscribe(pumpToken);
                    pumpToken = null;
                }
            }

            public void ResetScroll()
            {
                scroll.Reset();
                Invalidate();
            }

            public void SetEntries(IList<DomainListEntry> visible)
            {
                entries.Clear();
                HashSet<string> alive = new HashSet<string>(StringComparer.Ordinal);
                bool needAnim = false;
                if (visible != null)
                {
                    for (int i = 0; i < visible.Count; i++)
                    {
                        DomainListEntry e = visible[i];
                        if (e == null) continue;
                        entries.Add(e);
                        alive.Add(e.Id);
                        float slotY = SlotDocY(entries.Count - 1);
                        float prevY;
                        if (!rowVisualDocY.TryGetValue(e.Id, out prevY))
                            rowVisualDocY[e.Id] = slotY;
                        else if (Math.Abs(prevY - slotY) > 0.5f)
                            needAnim = true;

                        if (!togglePos.ContainsKey(e.Id))
                            togglePos[e.Id] = e.Enabled ? 1f : 0f;
                        if (!pingStates.ContainsKey(e.Id))
                        {
                            DomainPingState st = new DomainPingState();
                            st.IconAnim.SnapKind(StatusIconKind.Dot, clock.Elapsed.TotalMilliseconds);
                            pingStates[e.Id] = st;
                        }
                    }
                }
                List<string> stale = null;
                foreach (string key in rowVisualDocY.Keys)
                {
                    if (!alive.Contains(key))
                    {
                        if (stale == null) stale = new List<string>();
                        stale.Add(key);
                    }
                }
                if (stale != null)
                {
                    for (int i = 0; i < stale.Count; i++) rowVisualDocY.Remove(stale[i]);
                }

                scroll.SetBounds(TotalContentH, ClientSize.Height, clampImmediate: true);
                hoveredRow = -1;
                hoveredPart = 0;
                targetSlotIndex = -1;
                if (needAnim) EnsureAnim();
                Invalidate();
            }

            public void SetPingProbing(string entryId)
            {
                if (string.IsNullOrEmpty(entryId)) return;
                DomainPingState st = GetOrCreatePingState(entryId);
                st.IsProbing = true;
                st.IconAnim.SetKind(StatusIconKind.Spinner, clock.Elapsed.TotalMilliseconds);
                EnsureAnim();
                Invalidate();
            }

            public void SetPingResult(string entryId, bool ok, long ms, string testedDomain, string detail)
            {
                if (string.IsNullOrEmpty(entryId)) return;
                DomainPingState st = GetOrCreatePingState(entryId);
                st.IsProbing = false;
                st.HasResult = true;
                st.Ok = ok;
                st.LatencyMs = ms;
                st.TestedDomain = testedDomain ?? "";
                st.Detail = detail ?? "";
                st.IconAnim.SetKind(ok ? StatusIconKind.Check : StatusIconKind.Cross, clock.Elapsed.TotalMilliseconds);
                EnsureAnim();
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = Theme.Current.BgCard;
                if (cachedSignalIdle != null) { cachedSignalIdle.Dispose(); cachedSignalIdle = null; }
                if (cachedGlobeFallback != null) { cachedGlobeFallback.Dispose(); cachedGlobeFallback = null; }
                FaviconService.ClearTintedCache();
                Invalidate();
            }

            DomainPingState GetOrCreatePingState(string entryId)
            {
                DomainPingState st;
                if (!pingStates.TryGetValue(entryId, out st))
                {
                    st = new DomainPingState();
                    st.IconAnim.SnapKind(StatusIconKind.Dot, clock.Elapsed.TotalMilliseconds);
                    pingStates[entryId] = st;
                }
                return st;
            }

            void EnsureAnim()
            {
                if (IsDisposed || !IsHandleCreated) return;
                if (pumpToken == null)
                {
                    lastAnimTicks = clock.ElapsedTicks;
                    pumpToken = HighFreqFramePump.Subscribe(this, StepAnimations, 120.0);
                }
            }

            void StepAnimations()
            {
                if (IsDisposed)
                {
                    StopPump();
                    return;
                }
                long nowTicks = clock.ElapsedTicks;
                double dtSec = (double)(nowTicks - lastAnimTicks) / Stopwatch.Frequency;
                lastAnimTicks = nowTicks;
                if (dtSec <= 0.0 || dtSec > 0.05) dtSec = 1.0 / 120.0;

                double nowMs = clock.Elapsed.TotalMilliseconds;
                long nowLong = clock.ElapsedMilliseconds;
                bool active = scroll.Step(dtSec);

                if (dragIndex >= 0)
                {
                    int edge = Sc(26);
                    if (dragCurrentMouseY < edge && scroll.CurrentY > 0)
                    {
                        scroll.ScrollTo(scroll.CurrentY - Sc(8), immediate: true);
                        UpdateDragCardPosition(dragCurrentMouseY);
                        active = true;
                    }
                    else if (dragCurrentMouseY > ClientSize.Height - edge && scroll.CurrentY < scroll.MaxScroll)
                    {
                        scroll.ScrollTo(scroll.CurrentY + Sc(8), immediate: true);
                        UpdateDragCardPosition(dragCurrentMouseY);
                        active = true;
                    }
                }

                float kRow = (float)(1.0 - Math.Exp(-22.0 * dtSec));
                for (int i = 0; i < entries.Count; i++)
                {
                    DomainListEntry e = entries[i];

                    if (i != dragIndex)
                    {
                        int visSlot = i;
                        if (dragIndex >= 0 && targetSlotIndex >= 0)
                        {
                            if (dragIndex < targetSlotIndex && i > dragIndex && i <= targetSlotIndex)
                                visSlot = i - 1;
                            else if (dragIndex > targetSlotIndex && i >= targetSlotIndex && i < dragIndex)
                                visSlot = i + 1;
                        }
                        float goalY = SlotDocY(visSlot);
                        float curY;
                        if (!rowVisualDocY.TryGetValue(e.Id, out curY))
                        {
                            rowVisualDocY[e.Id] = goalY;
                        }
                        else if (Math.Abs(goalY - curY) > 0.35f)
                        {
                            rowVisualDocY[e.Id] = curY + (goalY - curY) * kRow;
                            active = true;
                        }
                        else
                        {
                            rowVisualDocY[e.Id] = goalY;
                        }
                    }

                    float target = e.Enabled ? 1f : 0f;
                    float cur;
                    if (!togglePos.TryGetValue(e.Id, out cur))
                    {
                        togglePos[e.Id] = target;
                    }
                    else if (Math.Abs(cur - target) > 0.002f)
                    {
                        long t0;
                        float s0;
                        if (toggleStartMs.TryGetValue(e.Id, out t0) && toggleStart.TryGetValue(e.Id, out s0))
                        {
                            double u = Math.Min(1.0, Math.Max(0.0, (nowLong - t0) / ToggleAnimMs));
                            double inv = 1.0 - u;
                            double ease = 1.0 - inv * inv * inv;
                            togglePos[e.Id] = s0 + (target - s0) * (float)ease;
                            if (u < 1.0) active = true;
                            else togglePos[e.Id] = target;
                        }
                        else
                        {
                            togglePos[e.Id] = target;
                        }
                    }

                    DomainPingState ps;
                    if (pingStates.TryGetValue(e.Id, out ps) && (ps.IsProbing || ps.IconAnim.NeedsAnimation(nowMs)))
                        active = true;
                }

                Invalidate();
                if (!active)
                    StopPump();
            }

            bool HasScrollbar { get { return scroll.HasScrollbar; } }

            int ContentRight
            {
                get { return HasScrollbar ? (ClientSize.Width - ScrollBarTrackW - Sc(4)) : (ClientSize.Width - Sc(2)); }
            }

            void GetRowRectsAtY(int rowIdx, int y, out Rectangle row, out Rectangle handle, out Rectangle edit, out Rectangle del, out Rectangle ping, out Rectangle toggle)
            {
                int w = Math.Max(Sc(200), ContentRight);
                row = new Rectangle(0, y, w, RowH);

                handle = new Rectangle(row.X + Sc(4), row.Y, Sc(26), row.Height);

                int togW = Sc(38);
                int togH = Sc(20);
                toggle = new Rectangle(row.Right - togW - Sc(12), row.Y + (row.Height - togH) / 2, togW, togH);

                int pingW = Sc(82);
                int pingH = Sc(26);
                ping = new Rectangle(toggle.Left - Sc(10) - pingW, row.Y + (row.Height - pingH) / 2, pingW, pingH);

                if (rowIdx >= 0 && rowIdx < entries.Count && !entries[rowIdx].IsBuiltIn)
                {
                    int iconBtnSz = Sc(26);
                    del = new Rectangle(ping.Left - Sc(6) - iconBtnSz, row.Y + (row.Height - iconBtnSz) / 2, iconBtnSz, iconBtnSz);
                    edit = new Rectangle(del.Left - Sc(2) - iconBtnSz, row.Y + (row.Height - iconBtnSz) / 2, iconBtnSz, iconBtnSz);
                }
                else
                {
                    del = Rectangle.Empty;
                    edit = Rectangle.Empty;
                }
            }

            void GetRowRects(int rowIdx, out Rectangle row, out Rectangle handle, out Rectangle edit, out Rectangle del, out Rectangle ping, out Rectangle toggle)
            {
                int y = SlotDocY(rowIdx) - ScrollY;
                GetRowRectsAtY(rowIdx, y, out row, out handle, out edit, out del, out ping, out toggle);
            }

            int HitRow(Point pt, out int part)
            {
                part = 0;
                if (pt.X > ContentRight) return -1;
                int docY = pt.Y + ScrollY - TopPad;
                if (docY < 0) return -1;
                int stride = RowH + RowGap;
                int idx = docY / stride;
                if (idx < 0 || idx >= entries.Count) return -1;

                Rectangle row, handle, edit, del, ping, toggle;
                GetRowRects(idx, out row, out handle, out edit, out del, out ping, out toggle);
                if (!row.Contains(pt)) return -1;

                if (handle.Contains(pt)) part = 1;
                else if (toggle.Contains(pt)) part = 5;
                else if (ping.Contains(pt)) part = 4;
                else if (!del.IsEmpty && del.Contains(pt)) part = 3;
                else if (!edit.IsEmpty && edit.Contains(pt)) part = 2;
                else part = 0;
                return idx;
            }

            void UpdateDragCardPosition(int mouseY)
            {
                if (entries.Count == 0) { targetSlotIndex = -1; return; }
                int maxDocY = Math.Max(TopPad, SlotDocY(entries.Count - 1));
                dragDocY = Math.Max(TopPad, Math.Min(maxDocY, mouseY + ScrollY - dragPointerOffsetY));
                int stride = RowH + RowGap;
                int nextTarget = Math.Max(0, Math.Min(entries.Count - 1, (int)Math.Round((double)(dragDocY - TopPad) / stride)));
                if (nextTarget != targetSlotIndex)
                {
                    targetSlotIndex = nextTarget;
                    EnsureAnim();
                }
                Invalidate();
            }

            void SetTip(string text)
            {
                string t = text ?? "";
                if (lastTipText == t) return;
                lastTipText = t;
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

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (scroll.HasScrollbar)
                {
                    if (e.KeyCode == Keys.PageDown) { scroll.ScrollTo(scroll.TargetY + Math.Max(RowH, ClientSize.Height - RowH)); EnsureAnim(); e.Handled = true; }
                    else if (e.KeyCode == Keys.PageUp) { scroll.ScrollTo(scroll.TargetY - Math.Max(RowH, ClientSize.Height - RowH)); EnsureAnim(); e.Handled = true; }
                    else if (e.KeyCode == Keys.Home) { scroll.ScrollTo(0f); EnsureAnim(); e.Handled = true; }
                    else if (e.KeyCode == Keys.End) { scroll.ScrollTo(scroll.MaxScroll); EnsureAnim(); e.Handled = true; }
                }
                base.OnKeyDown(e);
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

                if (mouseDownOnHandle && (e.Button & MouseButtons.Left) != 0)
                {
                    dragCurrentMouseY = e.Y;
                    if (dragIndex < 0 && Math.Abs(e.Y - dragDownPt.Y) >= 4)
                    {
                        int startPart;
                        int startIdx = HitRow(dragDownPt, out startPart);
                        if (startIdx >= 0)
                        {
                            dragIndex = startIdx;
                            dragDocY = SlotDocY(startIdx);
                            targetSlotIndex = startIdx;
                            EnsureAnim();
                        }
                    }
                    if (dragIndex >= 0)
                    {
                        UpdateDragCardPosition(e.Y);
                        Cursor = Cursors.SizeAll;
                        return;
                    }
                }

                bool overSb = scroll.HitTestScrollbarArea(e.Location, ClientSize.Width, ClientSize.Height, dpi);
                if (overSb != scroll.Hovering)
                {
                    scroll.Hovering = overSb;
                    EnsureAnim();
                }
                int part = 0;
                int rowIdx = overSb ? -1 : HitRow(e.Location, out part);
                if (overSb) part = 0;

                if (rowIdx != hoveredRow || part != hoveredPart)
                {
                    hoveredRow = rowIdx;
                    hoveredPart = part;
                    Cursor = overSb ? Cursors.Hand
                           : (part == 1 ? Cursors.SizeAll
                           : (part >= 2 ? Cursors.Hand : Cursors.Default));

                    if (rowIdx >= 0 && rowIdx < entries.Count)
                    {
                        DomainListEntry entry = entries[rowIdx];
                        if (part == 4)
                        {
                            DomainPingState ps = GetOrCreatePingState(entry.Id);
                            if (ps.IsProbing) SetTip("Идёт проверка доступности…");
                            else if (ps.HasResult)
                                SetTip(string.Format("{0} — {1}{2}\nКликните, чтобы проверить снова.",
                                    ps.TestedDomain, ps.Detail, ps.Ok && ps.LatencyMs >= 0 ? (" (" + ps.LatencyMs + " мс)") : ""));
                            else
                                SetTip("Проверить доступность и пинг сервиса");
                        }
                        else if (part == 2) SetTip("Редактировать запись");
                        else if (part == 3) SetTip("Удалить запись");
                        else if (part == 1) SetTip("Перетащите для изменения порядка");
                        else if (part == 5) SetTip(entry.Enabled ? "Отключить сервис" : "Включить сервис");
                        else SetTip("");
                    }
                    else
                    {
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

                int part;
                int rowIdx = HitRow(e.Location, out part);
                if (rowIdx < 0 || rowIdx >= entries.Count) return;
                DomainListEntry entry = entries[rowIdx];

                if (part == 1)
                {
                    mouseDownOnHandle = true;
                    dragDownPt = e.Location;
                    dragCurrentMouseY = e.Y;
                    dragPointerOffsetY = e.Y - (SlotDocY(rowIdx) - ScrollY);
                    Capture = true;
                }
                else if (part == 5)
                {
                    float cur;
                    if (!togglePos.TryGetValue(entry.Id, out cur)) cur = entry.Enabled ? 1f : 0f;
                    entry.Enabled = !entry.Enabled;
                    toggleStart[entry.Id] = cur;
                    toggleStartMs[entry.Id] = clock.ElapsedMilliseconds;
                    EnsureAnim();
                    Action<DomainListEntry, bool> handler = ToggleChanged;
                    if (handler != null) handler(entry, entry.Enabled);
                    Invalidate();
                }
                else if (part == 4)
                {
                    Action<DomainListEntry> handler = PingRequested;
                    if (handler != null) handler(entry);
                }
                else if (part == 2)
                {
                    Action<DomainListEntry> handler = EditRequested;
                    if (handler != null) handler(entry);
                }
                else if (part == 3)
                {
                    Action<DomainListEntry> handler = DeleteRequested;
                    if (handler != null) handler(entry);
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
                    return;
                }

                if (mouseDownOnHandle || dragIndex >= 0)
                {
                    int from = dragIndex;
                    int finalTarget = targetSlotIndex;
                    float releaseDocY = dragDocY;
                    mouseDownOnHandle = false;
                    dragIndex = -1;
                    targetSlotIndex = -1;
                    Capture = false;
                    Cursor = Cursors.Default;

                    if (from >= 0 && from < entries.Count && finalTarget >= 0 && finalTarget < entries.Count && finalTarget != from)
                    {
                        DomainListEntry moved = entries[from];
                        DomainListEntry target = entries[finalTarget];
                        rowVisualDocY[moved.Id] = releaseDocY;
                        bool above = finalTarget < from;
                        Action<DomainListEntry, DomainListEntry, bool> handler = Reordered;
                        if (handler != null && target != moved)
                            handler(moved, target, above);
                    }
                    else if (from >= 0 && from < entries.Count)
                    {
                        rowVisualDocY[entries[from].Id] = releaseDocY;
                        EnsureAnim();
                    }
                    Invalidate();
                }
                base.OnMouseUp(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (!scroll.Dragging && dragIndex < 0)
                {
                    hoveredRow = -1;
                    hoveredPart = 0;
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
                scroll.SetBounds(TotalContentH, ClientSize.Height, clampImmediate: true);
            }

            Bitmap GetGlobeFallback(int size, Color col)
            {
                int argb = col.ToArgb();
                if (cachedGlobeFallback == null || cachedGlobeSize != size || cachedGlobeArgb != argb)
                {
                    if (cachedGlobeFallback != null) cachedGlobeFallback.Dispose();
                    cachedGlobeFallback = AppIcons.RenderGlyph(GlyphKind.Globe, size, col);
                    cachedGlobeSize = size;
                    cachedGlobeArgb = argb;
                }
                return cachedGlobeFallback;
            }

            Bitmap GetSignalGlyph(int size, Color col)
            {
                int argb = col.ToArgb();
                if (cachedSignalIdle == null || cachedSignalSize != size || cachedSignalArgb != argb)
                {
                    if (cachedSignalIdle != null) cachedSignalIdle.Dispose();
                    cachedSignalIdle = AppIcons.RenderGlyph(GlyphKind.Pulse, size, col);
                    cachedSignalSize = size;
                    cachedSignalArgb = argb;
                }
                return cachedSignalIdle;
            }

            void DrawDomainRow(Graphics g, DomainListEntry entry, int i, int screenY, bool isDragging, ThemePalette p, double nowMs)
            {
                Rectangle row, handle, edit, del, ping, toggle;
                GetRowRectsAtY(i, screenY, out row, out handle, out edit, out del, out ping, out toggle);

                bool isHov = (i == hoveredRow && dragIndex < 0 && !isDragging);
                Color fill = isDragging ? p.BgSelected : (isHov ? p.BgHover : p.BgInput);
                Color border = isDragging ? p.Accent : (entry.Enabled ? UiAnim.LerpColor(p.Border, p.Accent, 0.44f) : p.Border);

                RectangleF rf = new RectangleF(row.X + 0.5f, row.Y + 0.5f, row.Width - 1f, row.Height - 1f);
                float rad = Math.Min(Sc(8), rf.Height / 2f);

                if (isDragging)
                {
                    RectangleF shadowRect = new RectangleF(rf.X, rf.Y + Sc(3), rf.Width, rf.Height);
                    using (GraphicsPath sp = Theme.CreateRoundedPath(shadowRect, rad))
                    using (SolidBrush sbr = new SolidBrush(Color.FromArgb(p.IsDark ? 105 : 42, 0, 0, 0)))
                        g.FillPath(sbr, sp);
                }

                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, rad))
                {
                    using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(border, isDragging ? 1.5f : 1f)) g.DrawPath(pen, gp);
                }

                Color hCol = (isDragging || (isHov && hoveredPart == 1)) ? p.Accent : p.TextMuted;
                int lineW = Sc(12);
                int lx = handle.X + (handle.Width - lineW) / 2;
                int cy = handle.Y + handle.Height / 2;
                int gap = Sc(4);
                using (Pen hp = new Pen(hCol, Math.Max(1.4f, Theme.GetDpiFactor(this) * 1.5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(hp, lx, cy - gap, lx + lineW, cy - gap);
                    g.DrawLine(hp, lx, cy, lx + lineW, cy);
                    g.DrawLine(hp, lx, cy + gap, lx + lineW, cy + gap);
                }

                int iconTileSz = Sc(32);
                int iconTileX = handle.Right + Sc(4);
                int iconTileY = row.Y + (row.Height - iconTileSz) / 2;
                Rectangle iconTileRect = new Rectangle(iconTileX, iconTileY, iconTileSz, iconTileSz);
                Color tileBg = entry.Enabled
                    ? Color.FromArgb(p.IsDark ? 32 : 20, p.Accent)
                    : p.BgCard;
                Color tileBd = entry.Enabled
                    ? Color.FromArgb(p.IsDark ? 105 : 85, p.Accent)
                    : p.Border;
                using (GraphicsPath itp = Theme.CreateRoundedPath(iconTileRect, Sc(7)))
                {
                    using (SolidBrush itbr = new SolidBrush(tileBg)) g.FillPath(itbr, itp);
                    using (Pen itpen = new Pen(tileBd, 1f)) g.DrawPath(itpen, itp);
                }
                int favSz = Math.Max(16, Sc(20));
                string primDom = (entry.Domains != null && entry.Domains.Count > 0) ? entry.Domains[0] : "";
                Color favTint = entry.Enabled ? p.Accent : UiAnim.LerpColor(p.TextMuted, p.Accent, 0.45f);
                Bitmap fav = FaviconService.GetOrRequestAccentIcon(primDom, favTint, favSz, delegate
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        try { BeginInvoke((Action)Invalidate); } catch { }
                    }
                });
                Bitmap drawIcon = fav ?? GetGlobeFallback(favSz, favTint);
                if (drawIcon != null)
                    g.DrawImage(drawIcon, iconTileX + (iconTileSz - favSz) / 2, iconTileY + (iconTileSz - favSz) / 2, favSz, favSz);

                int rightBound = !edit.IsEmpty ? (edit.Left - Sc(8)) : (ping.Left - Sc(10));
                int tx = iconTileRect.Right + Sc(10);
                int tw = Math.Max(Sc(60), rightBound - tx);
                TextRenderer.DrawText(g, entry.Title ?? "", FontTitle,
                    new Rectangle(tx, row.Y + Sc(8), tw, Sc(20)),
                    entry.Enabled ? p.TextPrimary : p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, entry.PreviewText(), FontDomain,
                    new Rectangle(tx, row.Y + Sc(28), tw, Sc(18)),
                    p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (!edit.IsEmpty)
                {
                    bool editHov = isHov && hoveredPart == 2;
                    bool delHov = isHov && hoveredPart == 3;
                    if (editHov)
                    {
                        using (GraphicsPath ep = Theme.CreateRoundedPath(edit, Sc(5)))
                        using (SolidBrush eb = new SolidBrush(Color.FromArgb(32, p.Accent)))
                            g.FillPath(eb, ep);
                    }
                    if (delHov)
                    {
                        using (GraphicsPath dp = Theme.CreateRoundedPath(del, Sc(5)))
                        using (SolidBrush db = new SolidBrush(Color.FromArgb(34, p.Danger)))
                            g.FillPath(db, dp);
                    }
                    TextRenderer.DrawText(g, "✎", FontSym, edit, editHov ? p.Accent : p.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    TextRenderer.DrawText(g, "×", FontDel, del, delHov ? p.Danger : p.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }

                DomainPingState ps = GetOrCreatePingState(entry.Id);
                bool pingHov = isHov && hoveredPart == 4;
                Color pAccent;
                string pLabel;
                if (ps.IsProbing)
                {
                    pAccent = p.Warning;
                    pLabel = "…";
                }
                else if (ps.HasResult && ps.Ok)
                {
                    pAccent = ps.LatencyMs > 300 ? p.Warning : p.Success;
                    pLabel = ps.LatencyMs >= 0 ? (ps.LatencyMs + " мс") : "OK";
                }
                else if (ps.HasResult && !ps.Ok)
                {
                    pAccent = p.Danger;
                    pLabel = "Нет";
                }
                else
                {
                    pAccent = pingHov ? p.Accent : p.TextSecondary;
                    pLabel = "Пинг";
                }

                Color pingBg = (ps.IsProbing || ps.HasResult)
                    ? Color.FromArgb(pingHov ? 42 : 24, pAccent)
                    : (pingHov ? Color.FromArgb(34, p.Accent) : Theme.SecondaryButtonFill(p));
                Color pingBd = (ps.IsProbing || ps.HasResult)
                    ? Color.FromArgb(pingHov ? 185 : 108, pAccent)
                    : (pingHov ? p.Accent : Theme.SecondaryButtonBorder(p));
                RectangleF pf = new RectangleF(ping.X + 0.5f, ping.Y + 0.5f, ping.Width - 1f, ping.Height - 1f);
                using (GraphicsPath pp = Theme.CreateRoundedPath(pf, Math.Min(Sc(6), pf.Height / 2f)))
                {
                    using (SolidBrush pbr = new SolidBrush(pingBg)) g.FillPath(pbr, pp);
                    using (Pen ppen = new Pen(pingBd, 1f)) g.DrawPath(ppen, pp);
                }

                int gSz = Math.Max(11, Sc(13));
                RectangleF iconRect = new RectangleF(ping.X + Sc(8), ping.Y + (ping.Height - gSz) * 0.5f, gSz, gSz);
                if (ps.IsProbing || ps.HasResult)
                {
                    StatusGlyphRenderer.DrawAnimated(g, iconRect, ps.IconAnim, pAccent, pAccent, nowMs);
                }
                else
                {
                    Bitmap sig = GetSignalGlyph(gSz, pAccent);
                    g.DrawImage(sig, iconRect);
                }
                Rectangle pingTextRect = new Rectangle(ping.X + Sc(23), ping.Y, Math.Max(10, ping.Width - Sc(29)), ping.Height);
                TextRenderer.DrawText(g, pLabel, FontPing, pingTextRect, pAccent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                float visPos;
                if (!togglePos.TryGetValue(entry.Id, out visPos)) visPos = entry.Enabled ? 1f : 0f;
                bool togHov = isHov && hoveredPart == 5;
                Color offTrack = togHov ? UiAnim.LerpColor(p.BgInput, p.BgHover, 0.7f) : p.BgInput;
                Color onTrack = togHov ? p.AccentHover : p.Accent;
                Color trackCol = UiAnim.LerpColor(offTrack, onTrack, visPos);
                Color offBorder = togHov ? p.Accent : Theme.SecondaryButtonBorder(p);
                Color onBorder = togHov ? p.AccentHover : p.Accent;
                Color borderCol = UiAnim.LerpColor(offBorder, onBorder, visPos);

                RectangleF tr = new RectangleF(toggle.X + 0.5f, toggle.Y + 0.5f, toggle.Width - 1f, toggle.Height - 1f);
                using (GraphicsPath tp = Theme.CreateRoundedPath(tr, tr.Height / 2f))
                {
                    using (SolidBrush tbr = new SolidBrush(trackCol)) g.FillPath(tbr, tp);
                    using (Pen tpen = new Pen(borderCol, 1f)) g.DrawPath(tpen, tp);
                }
                int pad = Math.Max(2, Sc(3));
                float knobD = Math.Max(8f, toggle.Height - pad * 2f);
                float kx = toggle.X + pad + (toggle.Width - knobD - pad * 2f) * visPos;
                float ky = toggle.Y + (toggle.Height - knobD) * 0.5f;
                Color knobCol = UiAnim.LerpColor(togHov ? p.TextPrimary : p.TextSecondary, Color.White, visPos);
                using (SolidBrush kb = new SolidBrush(knobCol))
                    g.FillEllipse(kb, kx, ky, knobD, knobD);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(p.BgCard);

                if (entries.Count == 0)
                {
                    TextRenderer.DrawText(g,
                        "Ничего не найдено. Нажмите «+ Добавить» сверху, чтобы добавить нужный домен.",
                        FontEmpty,
                        new Rectangle(Sc(12), Sc(16), Math.Max(100, ClientSize.Width - Sc(24)), Sc(54)),
                        p.TextSecondary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                    return;
                }

                double nowMs = clock.Elapsed.TotalMilliseconds;
                SmoothingMode prevSmooth = g.SmoothingMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                if (dragIndex >= 0 && targetSlotIndex >= 0 && targetSlotIndex < entries.Count)
                {
                    int phY = SlotDocY(targetSlotIndex) - ScrollY;
                    int phW = Math.Max(Sc(200), ContentRight);
                    RectangleF phRect = new RectangleF(0.5f, phY + 0.5f, phW - 1f, RowH - 1f);
                    float phRad = Math.Min(Sc(8), phRect.Height / 2f);
                    using (GraphicsPath phPath = Theme.CreateRoundedPath(phRect, phRad))
                    {
                        using (SolidBrush phFill = new SolidBrush(Color.FromArgb(p.IsDark ? 24 : 16, p.Accent)))
                            g.FillPath(phFill, phPath);
                        using (Pen phPen = new Pen(Color.FromArgb(145, p.Accent), 1.2f) { DashStyle = DashStyle.Dash })
                            g.DrawPath(phPen, phPath);
                    }
                }

                int viewH = ClientSize.Height;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (i == dragIndex) continue;
                    DomainListEntry entry = entries[i];
                    float docY;
                    if (!rowVisualDocY.TryGetValue(entry.Id, out docY)) docY = SlotDocY(i);
                    int screenY = (int)Math.Round(docY) - ScrollY;
                    if (screenY + RowH < -Sc(12) || screenY > viewH + Sc(12)) continue;
                    DrawDomainRow(g, entry, i, screenY, isDragging: false, p, nowMs);
                }

                if (dragIndex >= 0 && dragIndex < entries.Count)
                {
                    DrawDomainRow(g, entries[dragIndex], dragIndex, (int)Math.Round(dragDocY) - ScrollY, isDragging: true, p, nowMs);
                }

                if (HasScrollbar)
                    scroll.DrawScrollbar(g, ClientSize.Width, ClientSize.Height, Theme.GetDpiFactor(this), p);

                g.SmoothingMode = prevSmooth;
                g.PixelOffsetMode = prevOffset;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    StopPump();
                    tip.Dispose();
                    if (cachedSignalIdle != null) { cachedSignalIdle.Dispose(); cachedSignalIdle = null; }
                    if (cachedGlobeFallback != null) { cachedGlobeFallback.Dispose(); cachedGlobeFallback = null; }
                }
                base.Dispose(disposing);
            }
        }

        string editingDomainEntryId;

        SmoothTextScrollHost CreateFramedEditorWrap(TextBox tb)
        {
            SmoothTextScrollHost wrap = new SmoothTextScrollHost(tb, drawBorder: true)
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Current.BgInput
            };
            inputControls.Add(wrap);
            return wrap;
        }

        Panel BuildListsPage()
        {
            Panel page = new ParticleHostPanel { Particles = particles };

            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 0, 0, 6), BackColor = Color.Transparent };
            segListsTab = new SegmentedControl
            {
                Items = new[] { "Сайты для обхода (0)", "Исключения (0)" },
                Location = new Point(0, 0),
                Size = new Size(360, 28)
            };
            segListsTab.SelectedIndexChanged += delegate
            {
                listsExcludeActive = segListsTab.SelectedIndex == 1;
                if (pnlAddDomainInline != null) pnlAddDomainInline.Visible = false;
                editingDomainEntryId = null;
                if (domainListCanvas != null) domainListCanvas.ResetScroll();
                if (listsRawMode) SyncRawEditorText();
                else RenderDomainRows();
            };
            HelpBadgeControl listsHelpBadge = new HelpBadgeControl(
                "Списки доменов",
                "Включайте нужные сервисы тумблером справа или добавьте свой домен кнопкой «+ Добавить».\nПеретаскивайте строки за значок «≡» слева.\nПосле изменений перезапустите обход на вкладке «Обход».")
            {
                Location = new Point(368, 4)
            };
            topBar.Controls.Add(segListsTab);
            topBar.Controls.Add(listsHelpBadge);
            topBar.Resize += delegate
            {
                int w = topBar.ClientSize.Width;
                int segW = Math.Min(S(380), Math.Max(S(240), w - S(40)));
                segListsTab.Bounds = new Rectangle(0, 0, segW, S(28));
                listsHelpBadge.Location = new Point(segListsTab.Right + S(8), S(4));
            };

            Panel mainCard = RegisterCard(Theme.CreateCard(12));
            mainCard.Dock = DockStyle.Fill;

            Panel searchRow = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 0, 0, 8), BackColor = Color.Transparent };
            txtListsSearch = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 9.0f),
                AutoSize = false
            };
            Theme.SetCueBanner(txtListsSearch, "Поиск сервиса или домена…");
            txtListsSearch.TextChanged += delegate
            {
                if (domainListCanvas != null) domainListCanvas.ResetScroll();
                RenderDomainRows();
            };
            inputControls.Add(txtListsSearch);

            btnListsPingEnabled = RegisterButton(Theme.CreateButton("Пинг включённых"));
            btnListsPingEnabled.Size = new Size(156, 30);
            btnListsPingEnabled.Font = new Font("Segoe UI Semibold", 8.4f);
            if (btnListsPingEnabled is ModernButton mbPing) mbPing.LeadingGlyph = GlyphKind.Pulse;
            btnListsPingEnabled.Click += delegate { PingAllEnabledDomainEntries(); };

            btnListsAdd = RegisterButton(Theme.CreateButton("Добавить", primary: true));
            btnListsAdd.Size = new Size(112, 30);
            if (btnListsAdd is ModernButton mbAdd) mbAdd.LeadingGlyph = GlyphKind.Plus;
            btnListsAdd.Click += delegate { OpenAddDomainInline(null); };

            btnListsRawMode = RegisterButton(Theme.CreateButton("Редактор .txt"));
            btnListsRawMode.Size = new Size(134, 30);
            btnListsRawMode.Font = new Font("Segoe UI Semibold", 8.4f);
            if (btnListsRawMode is ModernButton mbRaw) mbRaw.LeadingGlyph = GlyphKind.Edit;
            btnListsRawMode.Click += delegate { ToggleListsRawMode(); };

            searchRow.Controls.Add(txtListsSearch);
            searchRow.Controls.Add(btnListsPingEnabled);
            searchRow.Controls.Add(btnListsAdd);
            searchRow.Controls.Add(btnListsRawMode);
            Rectangle listsSearchFrame = new Rectangle(0, 0, 260, 30);
            searchRow.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Theme.ResolveParentBg(searchRow, p.BgCard));
                if (listsSearchFrame.Width <= 10) return;
                SmoothingMode prevS = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rf = new RectangleF(listsSearchFrame.X + 0.5f, listsSearchFrame.Y + 0.5f, listsSearchFrame.Width - 1f, listsSearchFrame.Height - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(S(6), rf.Height / 2f)))
                {
                    using (SolidBrush br = new SolidBrush(p.BgInput)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(p.Border, 1f)) g.DrawPath(pen, gp);
                }
                g.SmoothingMode = prevS;
            };
            searchRow.Resize += delegate
            {
                int w = searchRow.ClientSize.Width;
                int rawW = S(134);
                int addW = S(112);
                int pingW = S(156);
                int bh = S(30);
                int gap = S(7);
                btnListsRawMode.Bounds = new Rectangle(Math.Max(S(320), w - rawW), 0, rawW, bh);
                btnListsAdd.Bounds = new Rectangle(Math.Max(S(200), btnListsRawMode.Left - gap - addW), 0, addW, bh);
                btnListsPingEnabled.Bounds = new Rectangle(Math.Max(S(110), btnListsAdd.Left - gap - pingW), 0, pingW, bh);
                int sw = Math.Max(S(100), btnListsPingEnabled.Left - gap);
                listsSearchFrame = new Rectangle(0, 0, sw, bh);
                int tbH = Math.Min(bh - S(6), Math.Max(S(15), txtListsSearch.PreferredHeight));
                txtListsSearch.Bounds = new Rectangle(S(10), (bh - tbH) / 2, Math.Max(S(50), sw - S(20)), tbH);
                searchRow.Invalidate();
            };

            pnlListsStructured = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };

            pnlAddDomainInline = new Panel
            {
                Dock = DockStyle.Top,
                Height = 96,
                Padding = new Padding(10, 8, 10, 8),
                Visible = false,
                BackColor = Theme.Current.BgCard
            };
            pnlAddDomainInline.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Theme.ResolveParentBg(pnlAddDomainInline, p.BgCard));
                SmoothingMode prevS = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rf = new RectangleF(0.5f, 0.5f, pnlAddDomainInline.Width - 1f, pnlAddDomainInline.Height - 5f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, S(8)))
                {
                    using (SolidBrush br = new SolidBrush(UiAnim.LerpColor(p.BgInput, p.Accent, p.IsDark ? 0.10f : 0.06f))) g.FillPath(br, gp);
                    using (Pen pen = new Pen(p.Accent, 1f)) g.DrawPath(pen, gp);
                }
                g.SmoothingMode = prevS;
            };

            Label lblNewTitle = RegisterSecondary(new Label { Text = "Название (например: Мой сайт):", Location = new Point(12, 8), AutoSize = true, Font = new Font("Segoe UI", 8.2f) });
            txtNewEntryTitle = new TextBox { BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 9.0f), Location = new Point(12, 26), Width = 200 };
            inputControls.Add(txtNewEntryTitle);

            Label lblNewDom = RegisterSecondary(new Label { Text = "Домен или ссылка (можно несколько через запятую):", Location = new Point(224, 8), AutoSize = true, Font = new Font("Segoe UI", 8.2f) });
            txtNewEntryDomains = new TextBox { BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9.0f), Location = new Point(224, 26), Width = 320 };
            inputControls.Add(txtNewEntryDomains);

            Button btnConfirmAdd = RegisterButton(Theme.CreateButton("Добавить наверх", primary: true));
            btnConfirmAdd.Size = new Size(146, 28);
            btnConfirmAdd.Location = new Point(12, 56);
            btnConfirmAdd.Click += delegate { ConfirmAddOrEditDomain(); };

            Button btnCancelAdd = RegisterButton(Theme.CreateButton("Отмена"));
            btnCancelAdd.Size = new Size(92, 28);
            btnCancelAdd.Location = new Point(166, 56);
            btnCancelAdd.Click += delegate
            {
                editingDomainEntryId = null;
                pnlAddDomainInline.Visible = false;
            };

            pnlAddDomainInline.Controls.Add(lblNewTitle);
            pnlAddDomainInline.Controls.Add(txtNewEntryTitle);
            pnlAddDomainInline.Controls.Add(lblNewDom);
            pnlAddDomainInline.Controls.Add(txtNewEntryDomains);
            pnlAddDomainInline.Controls.Add(btnConfirmAdd);
            pnlAddDomainInline.Controls.Add(btnCancelAdd);
            pnlAddDomainInline.Resize += delegate
            {
                int w = pnlAddDomainInline.ClientSize.Width;
                int tW = Math.Max(S(140), (w - S(36)) / 3);
                txtNewEntryTitle.Bounds = new Rectangle(S(12), S(26), tW, S(24));
                lblNewDom.Location = new Point(txtNewEntryTitle.Right + S(12), S(8));
                txtNewEntryDomains.Bounds = new Rectangle(txtNewEntryTitle.Right + S(12), S(26), Math.Max(S(160), w - txtNewEntryTitle.Right - S(24)), S(24));
                btnConfirmAdd.Location = new Point(S(12), S(56));
                btnCancelAdd.Location = new Point(btnConfirmAdd.Right + S(8), S(56));
                pnlAddDomainInline.Invalidate();
            };

            domainListCanvas = new DomainListCanvas
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Current.BgCard
            };
            domainListCanvas.ToggleChanged += delegate
            {
                List<DomainListEntry> source = listsExcludeActive ? excludeDomainEntries : generalDomainEntries;
                bool ok = DomainListStore.SaveAndSync(listsExcludeActive, source);
                UpdateListsFileTimestamps();
                UpdateListsTabTitles();
                if (!ok && !Zapret.HasActiveVersion)
                    Warn("Активная сборка Zapret не выбрана — изменение сохранено в профиле и применится после установки сборки.");
            };
            domainListCanvas.EditRequested += delegate(DomainListEntry ed) { OpenAddDomainInline(ed); };
            domainListCanvas.DeleteRequested += delegate(DomainListEntry del)
            {
                List<DomainListEntry> source = listsExcludeActive ? excludeDomainEntries : generalDomainEntries;
                source.RemoveAll(x => string.Equals(x.Id, del.Id, StringComparison.Ordinal));
                bool ok = DomainListStore.SaveAndSync(listsExcludeActive, source);
                UpdateListsFileTimestamps();
                UpdateListsTabTitles();
                RenderDomainRows();
                if (!ok && !Zapret.HasActiveVersion)
                    Warn("Удалено из профиля (активная сборка Zapret не выбрана).");
                else
                    Notify("Удалено: " + del.Title, ToastKind.Info);
            };
            domainListCanvas.PingRequested += delegate(DomainListEntry entry) { PingSingleDomainEntry(entry); };
            domainListCanvas.Reordered += delegate(DomainListEntry moved, DomainListEntry target, bool above)
            {
                List<DomainListEntry> source = listsExcludeActive ? excludeDomainEntries : generalDomainEntries;
                int fromIdx = source.IndexOf(moved);
                int toIdx = source.IndexOf(target);
                if (fromIdx < 0 || toIdx < 0) return;

                source.RemoveAt(fromIdx);
                int insertIdx = source.IndexOf(target);
                if (insertIdx < 0) insertIdx = source.Count;
                if (!above) insertIdx++;
                source.Insert(Math.Max(0, Math.Min(source.Count, insertIdx)), moved);

                DomainListStore.SaveAndSync(listsExcludeActive, source);
                UpdateListsFileTimestamps();
                RenderDomainRows();
            };

            pnlListsStructured.Controls.Add(domainListCanvas);
            pnlListsStructured.Controls.Add(pnlAddDomainInline);

            pnlListsRawWrap = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = Color.Transparent };
            txtGeneralUser = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                Font = new Font("Consolas", 9.5f),
                BorderStyle = BorderStyle.None
            };
            txtExcludeUser = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                Font = new Font("Consolas", 9.5f),
                BorderStyle = BorderStyle.None
            };
            inputControls.Add(txtGeneralUser);
            inputControls.Add(txtExcludeUser);

            generalEditorHost = CreateFramedEditorWrap(txtGeneralUser);
            excludeEditorHost = CreateFramedEditorWrap(txtExcludeUser);
            excludeEditorHost.Visible = false;

            Panel rawEditorContainer = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            rawEditorContainer.Controls.Add(generalEditorHost);
            rawEditorContainer.Controls.Add(excludeEditorHost);

            Panel rawFoot = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 8, 0, 0), BackColor = Color.Transparent };
            btnSaveRawList = RegisterButton(Theme.CreateButton("Сохранить .txt и синхронизировать", primary: true));
            btnSaveRawList.Size = new Size(256, 30);
            btnSaveRawList.Location = new Point(0, 8);
            btnSaveRawList.Click += delegate
            {
                string raw = listsExcludeActive ? txtExcludeUser.Text : txtGeneralUser.Text;
                List<DomainListEntry> synced = DomainListStore.SyncFromRawText(listsExcludeActive, raw);
                List<DomainListEntry> targetList = listsExcludeActive ? excludeDomainEntries : generalDomainEntries;
                targetList.Clear();
                targetList.AddRange(synced);
                SyncRawEditorText();
                RenderDomainRows();
                UpdateListsFileTimestamps();
                UpdateListsTabTitles();
                if (!Zapret.HasActiveVersion)
                    Warn("Активная сборка Zapret не выбрана — домены сохранены в профиле и применятся после установки сборки.");
                else
                    Notify("Список сохранён и синхронизирован — перезапустите обход.", ToastKind.Success);
            };
            rawFoot.Controls.Add(btnSaveRawList);

            pnlListsRawWrap.Controls.Add(rawEditorContainer);
            pnlListsRawWrap.Controls.Add(rawFoot);

            mainCard.Controls.Add(pnlListsStructured);
            mainCard.Controls.Add(pnlListsRawWrap);
            mainCard.Controls.Add(searchRow);

            page.Controls.Add(mainCard);
            page.Controls.Add(topBar);
            return page;
        }

        CancellationToken EnsureDomainPingCts()
        {
            if (domainPingCts == null || domainPingCts.IsCancellationRequested)
                domainPingCts = new CancellationTokenSource();
            return domainPingCts.Token;
        }

        void PingSingleDomainEntry(DomainListEntry entry)
        {
            if (entry == null || domainListCanvas == null || domainListCanvas.IsDisposed) return;
            string id = entry.Id;
            List<string> domains = entry.Domains != null ? new List<string>(entry.Domains) : new List<string>();
            CancellationToken token = EnsureDomainPingCts();
            domainListCanvas.SetPingProbing(id);

            Task.Run(async delegate
            {
                try
                {
                    var res = await NetworkProbe.PingServiceDomainAsync(domains, token).ConfigureAwait(false);
                    BeginUi(delegate
                    {
                        if (domainListCanvas != null && !domainListCanvas.IsDisposed)
                            domainListCanvas.SetPingResult(id, res.Ok, res.LatencyMs, res.TestedDomain, res.Detail);
                    });
                }
                catch (OperationCanceledException) { }
            });
        }

        void PingAllEnabledDomainEntries()
        {
            if (domainListCanvas == null || domainListCanvas.IsDisposed) return;
            List<DomainListEntry> source = listsExcludeActive ? excludeDomainEntries : generalDomainEntries;
            List<DomainListEntry> enabled = source.FindAll(e => e != null && e.Enabled);
            if (enabled.Count == 0)
            {
                Notify("Включите хотя бы один сервис или нажмите «Пинг» в нужной строке.", ToastKind.Info);
                return;
            }

            CancellationToken token = EnsureDomainPingCts();
            if (btnListsPingEnabled != null) btnListsPingEnabled.Enabled = false;
            foreach (DomainListEntry entry in enabled)
                domainListCanvas.SetPingProbing(entry.Id);

            Task.Run(async delegate
            {
                using (SemaphoreSlim sem = new SemaphoreSlim(4, 4))
                {
                    List<Task> tasks = new List<Task>(enabled.Count);
                    foreach (DomainListEntry entry in enabled)
                    {
                        DomainListEntry captured = entry;
                        List<string> domains = captured.Domains != null ? new List<string>(captured.Domains) : new List<string>();
                        tasks.Add(Task.Run(async delegate
                        {
                            try
                            {
                                await sem.WaitAsync(token).ConfigureAwait(false);
                                try
                                {
                                    var res = await NetworkProbe.PingServiceDomainAsync(domains, token).ConfigureAwait(false);
                                    BeginUi(delegate
                                    {
                                        if (domainListCanvas != null && !domainListCanvas.IsDisposed)
                                            domainListCanvas.SetPingResult(captured.Id, res.Ok, res.LatencyMs, res.TestedDomain, res.Detail);
                                    });
                                }
                                finally
                                {
                                    sem.Release();
                                }
                            }
                            catch (OperationCanceledException) { }
                        }));
                    }
                    try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch { }
                }
                BeginUi(delegate
                {
                    if (btnListsPingEnabled != null && !btnListsPingEnabled.IsDisposed)
                        btnListsPingEnabled.Enabled = true;
                });
            });
        }

        void OpenAddDomainInline(DomainListEntry toEdit)
        {
            if (listsRawMode) ToggleListsRawMode();
            editingDomainEntryId = toEdit != null ? toEdit.Id : null;
            txtNewEntryTitle.Text = toEdit != null ? (toEdit.Title ?? "") : "";
            txtNewEntryDomains.Text = toEdit != null && toEdit.Domains != null ? string.Join(", ", toEdit.Domains) : "";
            pnlAddDomainInline.Visible = true;
            pnlAddDomainInline.Invalidate();
            txtNewEntryTitle.Focus();
        }

        void ConfirmAddOrEditDomain()
        {
            List<string> domains = DomainListStore.ParseDomainInput(txtNewEntryDomains.Text);
            if (domains.Count == 0)
            {
                Warn("Введите хотя бы один корректный домен (например: example.com).");
                txtNewEntryDomains.Focus();
                return;
            }
            string title = (txtNewEntryTitle.Text ?? "").Trim();
            if (title.Length == 0) title = domains[0];

            List<DomainListEntry> list = listsExcludeActive ? excludeDomainEntries : generalDomainEntries;
            if (!string.IsNullOrEmpty(editingDomainEntryId))
            {
                DomainListEntry existing = list.Find(x => string.Equals(x.Id, editingDomainEntryId, StringComparison.Ordinal));
                if (existing != null)
                {
                    existing.Title = title;
                    existing.Domains = domains;
                }
            }
            else
            {
                DomainListEntry created = new DomainListEntry
                {
                    Id = "custom:" + Guid.NewGuid().ToString("N"),
                    Title = title,
                    Domains = domains,
                    Enabled = true,
                    IsBuiltIn = false
                };
                list.Insert(0, created);
            }

            bool wasEdit = !string.IsNullOrEmpty(editingDomainEntryId);
            bool ok = DomainListStore.SaveAndSync(listsExcludeActive, list);
            UpdateListsFileTimestamps();
            editingDomainEntryId = null;
            pnlAddDomainInline.Visible = false;
            UpdateListsTabTitles();
            RenderDomainRows();
            if (!ok && !Zapret.HasActiveVersion)
                Warn("Сохранено в профиле (активная сборка Zapret не выбрана).");
            else
                Notify((wasEdit ? "Домен «" + title + "» обновлён" : "Домен «" + title + "» добавлен") + " — перезапустите обход для применения.", ToastKind.Success);
        }

        void ToggleListsRawMode()
        {
            listsRawMode = !listsRawMode;
            if (pnlListsStructured != null) pnlListsStructured.Visible = !listsRawMode;
            if (pnlListsRawWrap != null) pnlListsRawWrap.Visible = listsRawMode;
            if (btnListsPingEnabled != null) btnListsPingEnabled.Enabled = !listsRawMode;
            if (btnListsAdd != null) btnListsAdd.Enabled = !listsRawMode;
            if (txtListsSearch != null) txtListsSearch.Enabled = !listsRawMode;
            if (btnListsRawMode != null)
            {
                btnListsRawMode.Text = listsRawMode ? "К списку" : "Редактор .txt";
                if (btnListsRawMode is ModernButton mb)
                    mb.LeadingGlyph = listsRawMode ? GlyphKind.ArrowRight : GlyphKind.Edit;
            }
            if (listsRawMode) SyncRawEditorText();
            else RenderDomainRows();
        }

        void SyncRawEditorText()
        {
            if (txtGeneralUser == null || txtExcludeUser == null) return;
            if (generalEditorHost != null) generalEditorHost.Visible = !listsExcludeActive;
            if (excludeEditorHost != null) excludeEditorHost.Visible = listsExcludeActive;
            txtGeneralUser.Text = DomainListStore.BuildRawTxtFromEntries(generalDomainEntries);
            txtExcludeUser.Text = DomainListStore.BuildRawTxtFromEntries(excludeDomainEntries);
            if (generalEditorHost != null) generalEditorHost.SyncFromNative();
            if (excludeEditorHost != null) excludeEditorHost.SyncFromNative();
        }

        void UpdateListsTabTitles()
        {
            if (segListsTab == null || segListsTab.IsDisposed) return;
            int genOn = generalDomainEntries.FindAll(e => e.Enabled).Count;
            int excOn = excludeDomainEntries.FindAll(e => e.Enabled).Count;
            segListsTab.Items = new[]
            {
                "Сайты для обхода (" + genOn + ")",
                "Исключения (" + excOn + ")"
            };
        }

        void RenderDomainRows()
        {
            if (domainListCanvas == null || domainListCanvas.IsDisposed) return;
            List<DomainListEntry> source = listsExcludeActive ? excludeDomainEntries : generalDomainEntries;
            string query = txtListsSearch != null ? (txtListsSearch.Text ?? "").Trim() : "";

            List<DomainListEntry> visible = new List<DomainListEntry>(source.Count);
            foreach (DomainListEntry e in source)
            {
                if (e == null) continue;
                string[] kw = DomainListStore.GetKeywordsForEntry(e, listsExcludeActive);
                if (e.Matches(query, kw)) visible.Add(e);
            }
            domainListCanvas.SetEntries(visible);
        }

        void RefreshDomainListTheme()
        {
            ThemePalette p = Theme.Current;
            if (domainListCanvas != null && !domainListCanvas.IsDisposed)
                domainListCanvas.RefreshTheme();
            if (generalEditorHost != null && !generalEditorHost.IsDisposed)
                generalEditorHost.RefreshTheme(p.BgInput);
            if (excludeEditorHost != null && !excludeEditorHost.IsDisposed)
                excludeEditorHost.RefreshTheme(p.BgInput);
            if (pnlAddDomainInline != null && !pnlAddDomainInline.IsDisposed)
                pnlAddDomainInline.Invalidate();
        }

        static DateTime SafeLastWriteUtc(string path)
        {
            try
            {
                return (!string.IsNullOrEmpty(path) && File.Exists(path)) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
            catch { return DateTime.MinValue; }
        }

        void GetListsFilePaths(out string jsonPath, out string genTxt, out string excTxt)
        {
            jsonPath = Path.Combine(Zapret.ManagerDataDir, "domain_lists.json");
            genTxt = string.IsNullOrEmpty(Zapret.Lists) ? "" : Path.Combine(Zapret.Lists, ProfileManager.GeneralUserList);
            excTxt = string.IsNullOrEmpty(Zapret.Lists) ? "" : Path.Combine(Zapret.Lists, ProfileManager.ExcludeUserList);
        }

        void UpdateListsFileTimestamps()
        {
            string jsonPath, genTxt, excTxt;
            GetListsFilePaths(out jsonPath, out genTxt, out excTxt);
            lastListsJsonWriteUtc = SafeLastWriteUtc(jsonPath);
            lastGeneralTxtWriteUtc = SafeLastWriteUtc(genTxt);
            lastExcludeTxtWriteUtc = SafeLastWriteUtc(excTxt);
        }

        void LoadUserListsIntoUi(bool force = true)
        {
            string jsonPath, genTxt, excTxt;
            GetListsFilePaths(out jsonPath, out genTxt, out excTxt);
            DateTime curJson = SafeLastWriteUtc(jsonPath);
            DateTime curGen = SafeLastWriteUtc(genTxt);
            DateTime curExc = SafeLastWriteUtc(excTxt);

            if (!force && listsDataLoaded
                && curJson == lastListsJsonWriteUtc
                && curGen == lastGeneralTxtWriteUtc
                && curExc == lastExcludeTxtWriteUtc)
            {
                return;
            }

            generalDomainEntries.Clear();
            generalDomainEntries.AddRange(DomainListStore.LoadEntries(isExclude: false));
            excludeDomainEntries.Clear();
            excludeDomainEntries.AddRange(DomainListStore.LoadEntries(isExclude: true));
            listsDataLoaded = true;
            lastListsJsonWriteUtc = curJson;
            lastGeneralTxtWriteUtc = curGen;
            lastExcludeTxtWriteUtc = curExc;

            UpdateListsTabTitles();
            if (listsRawMode) SyncRawEditorText();
            else RenderDomainRows();
        }
    }
}
