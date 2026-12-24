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

        Panel BuildBypassPage()
        {
            Panel page = new ParticleHostPanel { AutoScroll = false, Particles = particles };
            page.SuspendLayout();

            Panel heroCard = RegisterCard(Theme.CreateCard(14));
            heroCard.Dock = DockStyle.Top;
            heroCard.Height = 134;

            int heroSepX = 500;
            heroCard.Paint += delegate(object s, PaintEventArgs e)
            {
                if (heroSepX <= 60) return;
                using (Pen pen = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawLine(pen, heroSepX, S(14), heroSepX, heroCard.ClientSize.Height - S(14));
            };

            btnHeroPower = new AnimatedPowerButton
            {
                Location = new Point(14, 14),
                Size = new Size(52, 52)
            };
            btnHeroPower.Click += delegate { ToggleBypassQuick(); };
            lblHeroStatus = RegisterPrimary(new Label
            {
                Text = "Обход выключен",
                Font = new Font("Segoe UI Semibold", 13f),
                Location = new Point(76, 12),
                Size = new Size(340, 26)
            });
            lblHeroDetail = RegisterSecondary(new Label
            {
                Text = "Выберите стратегию или запустите автоподбор.",
                Font = new Font("Segoe UI", 8.8f),
                Location = new Point(76, 38),
                Size = new Size(400, 34)
            });

            btnSmartSelect = RegisterButton(Theme.CreateButton("Автоподбор стратегии", primary: true));
            btnSmartSelect.Size = new Size(250, 34);
            btnSmartSelect.Font = new Font("Segoe UI Semibold", 8.9f);
            if (btnSmartSelect is ModernButton mbSmart) mbSmart.LeadingGlyph = GlyphKind.Sparkles;
            btnSmartSelect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSmartSelect.Click += delegate { StartSmartAutoSelect(fromWizard: false); };

            btnTuneParamsStub = RegisterButton(Theme.CreateButton("Подбор параметров"));
            btnTuneParamsStub.Size = new Size(250, 34);
            btnTuneParamsStub.Font = new Font("Segoe UI Semibold", 8.9f);
            if (btnTuneParamsStub is ModernButton mbTune) mbTune.LeadingGlyph = GlyphKind.Wrench;
            btnTuneParamsStub.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnTuneParamsStub.Click += delegate { StartParameterTuning(); };
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnTuneParamsStub, "Пошаговый подбор IPSet, YouTube WS и Discord UDP для выбранной стратегии (~25 сек)");

            btnHeroWizard = RegisterButton(Theme.CreateButton("Мастер настройки"));
            btnHeroWizard.Size = new Size(250, 34);
            btnHeroWizard.Font = new Font("Segoe UI Semibold", 8.9f);
            if (btnHeroWizard is ModernButton mbWiz) mbWiz.LeadingGlyph = GlyphKind.RouteSplit;
            btnHeroWizard.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnHeroWizard.Click += delegate
            {
                ClosePresetTooltip();
                ClosePresetDropdown(immediate: true);
                ShowOnboardingOverlay(autoRun: false);
            };
            if (sidebarTip != null)
                sidebarTip.SetToolTip(btnHeroWizard, "Пошаговый мастер первоначальной настройки Zapret");

            Panel actionRow = new Panel
            {
                Location = new Point(14, 86),
                Size = new Size(460, 34),
                BackColor = Color.Transparent
            };

            Label lblGrpBypass = RegisterSecondary(new Label
            {
                Text = "Обход:",
                Font = new Font("Segoe UI Semibold", 8.4f),
                AutoSize = true,
                BackColor = Color.Transparent
            });

            btnStart = RegisterButton(Theme.CreateButton("", primary: true));
            btnStart.Size = new Size(36, 32);
            if (btnStart is ModernButton mbStart) mbStart.LeadingGlyph = GlyphKind.Play;
            btnStart.Click += delegate { StartSelectedStrategy(); };

            btnStop = RegisterButton(Theme.CreateButton("", dangerOutline: true));
            btnStop.Size = new Size(36, 32);
            if (btnStop is ModernButton mbStop) mbStop.LeadingGlyph = GlyphKind.Stop;
            btnStop.Click += delegate { Settings.SetBool("BypassDesired", false); RunTask(() => { Zapret.StopBypass(); return true; }, "Остановка обхода"); };

            btnRestart = RegisterButton(Theme.CreateButton(""));
            btnRestart.Size = new Size(36, 32);
            if (btnRestart is ModernButton mbRestart) { mbRestart.LeadingGlyph = GlyphKind.Refresh; mbRestart.AccentGlyph = true; }
            btnRestart.Click += delegate { RunTask(Zapret.Restart, "Перезапуск обхода"); };

            Panel grpSep = new Panel { Size = new Size(1, 20), BackColor = Theme.Current.Border };
            grpSep.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Current.Border);
            };

            Label lblGrpSvc = RegisterSecondary(new Label
            {
                Text = "Служба:",
                Font = new Font("Segoe UI Semibold", 8.4f),
                AutoSize = true,
                BackColor = Color.Transparent
            });

            btnInstall = RegisterButton(Theme.CreateButton(""));
            btnInstall.Size = new Size(36, 32);
            if (btnInstall is ModernButton mbInst) { mbInst.LeadingGlyph = GlyphKind.ShieldCheck; mbInst.AccentGlyph = true; }
            btnInstall.Click += delegate
            {
                if (listStrategies.SelectedItem != null)
                {
                    Settings.SetBool("BypassDesired", true);
                    RunTask(() => Zapret.InstallService((string)listStrategies.SelectedItem), "Установка службы");
                }
            };

            btnRemove = RegisterButton(Theme.CreateButton("", dangerOutline: true));
            btnRemove.Size = new Size(36, 32);
            if (btnRemove is ModernButton mbRem) mbRem.LeadingGlyph = GlyphKind.Trash;
            btnRemove.Click += delegate
            {
                if (Confirm("Удалить службу zapret и выгрузить WinDivert?"))
                    RunTask(() => { Zapret.RemoveServices(); return true; }, "Удаление службы");
            };

            if (sidebarTip != null)
            {
                sidebarTip.SetToolTip(btnStart, "Запустить выбранную стратегию обхода");
                sidebarTip.SetToolTip(btnStop, "Остановить обход");
                sidebarTip.SetToolTip(btnRestart, "Перезапустить обход");
                sidebarTip.SetToolTip(btnInstall, "Установить службу Windows (автозапуск обхода)");
                sidebarTip.SetToolTip(btnRemove, "Удалить службу zapret и выгрузить WinDivert");
            }

            actionRow.Controls.Add(lblGrpBypass);
            actionRow.Controls.Add(btnStart);
            actionRow.Controls.Add(btnStop);
            actionRow.Controls.Add(btnRestart);
            actionRow.Controls.Add(grpSep);
            actionRow.Controls.Add(lblGrpSvc);
            actionRow.Controls.Add(btnInstall);
            actionRow.Controls.Add(btnRemove);

            Action layoutHeroActionRow = delegate
            {
                int rowH = actionRow.ClientSize.Height;
                int bW = S(36);
                int bH = S(32);
                int bY = Math.Max(0, (rowH - bH) / 2);
                int x = 0;

                lblGrpBypass.Location = new Point(x, Math.Max(0, (rowH - lblGrpBypass.PreferredHeight) / 2));
                x += lblGrpBypass.PreferredWidth + S(8);

                btnStart.Bounds = new Rectangle(x, bY, bW, bH); x += bW + S(6);
                btnStop.Bounds = new Rectangle(x, bY, bW, bH); x += bW + S(6);
                btnRestart.Bounds = new Rectangle(x, bY, bW, bH); x += bW + S(12);

                grpSep.Bounds = new Rectangle(x, Math.Max(0, (rowH - S(20)) / 2), 1, S(20));
                x += 1 + S(12);

                lblGrpSvc.Location = new Point(x, Math.Max(0, (rowH - lblGrpSvc.PreferredHeight) / 2));
                x += lblGrpSvc.PreferredWidth + S(8);

                btnInstall.Bounds = new Rectangle(x, bY, bW, bH); x += bW + S(6);
                btnRemove.Bounds = new Rectangle(x, bY, bW, bH);
            };
            actionRow.Resize += delegate { layoutHeroActionRow(); };
            layoutHeroActionRow();

            heroCard.Controls.Add(btnHeroPower);
            heroCard.Controls.Add(lblHeroStatus);
            heroCard.Controls.Add(lblHeroDetail);
            heroCard.Controls.Add(btnSmartSelect);
            heroCard.Controls.Add(btnTuneParamsStub);
            heroCard.Controls.Add(btnHeroWizard);
            heroCard.Controls.Add(actionRow);
            heroCard.Resize += delegate
            {
                int rightW = S(250);
                int rightPad = S(14);
                int rx = heroCard.ClientSize.Width - rightW - rightPad;
                int btnH = S(34);
                int gap = S(6);
                int topY = S(10);

                btnSmartSelect.Bounds = new Rectangle(rx, topY, rightW, btnH);
                btnTuneParamsStub.Bounds = new Rectangle(rx, topY + btnH + gap, rightW, btnH);
                btnHeroWizard.Bounds = new Rectangle(rx, topY + (btnH + gap) * 2, rightW, btnH);

                heroSepX = rx - S(14);
                int leftAvail = Math.Max(S(220), heroSepX - S(86));
                lblHeroStatus.Width = leftAvail;
                lblHeroDetail.Width = leftAvail;
                actionRow.Width = Math.Max(S(220), heroSepX - S(24));
                layoutHeroActionRow();
                heroCard.Invalidate();
            };

            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 6, 0, 0),
                MinimumSize = new Size(0, 470)
            };
            grid.SuspendLayout();
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Panel stratCard = RegisterCard(Theme.CreateCard(14));
            stratCard.Dock = DockStyle.Fill;
            stratCard.Margin = new Padding(0, 0, 10, 0);

            Label lblStratHead = RegisterPrimary(new Label
            {
                Text = "Стратегии обхода",
                Font = new Font("Segoe UI Semibold", 10f),
                Dock = DockStyle.Top,
                Height = 24
            });

            Panel stratFilterBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                Padding = new Padding(0, 0, 0, 4),
                BackColor = Color.Transparent
            };
            txtStrategySearch = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 8.8f),
                AutoSize = false
            };
            Theme.SetCueBanner(txtStrategySearch, "Поиск стратегии…");
            txtStrategySearch.TextChanged += delegate { ApplyStrategyFilter(); };
            inputControls.Add(txtStrategySearch);

            btnStratWorkingOnly = RegisterButton(Theme.CreateButton("Рабочие"));
            btnStratWorkingOnly.Font = new Font("Segoe UI Semibold", 8.0f);
            btnStratWorkingOnly.Size = new Size(78, 24);
            btnStratWorkingOnly.Click += delegate
            {
                stratWorkingOnly = !stratWorkingOnly;
                btnStratWorkingOnly.Tag = stratWorkingOnly ? "primary" : "secondary";
                Theme.StyleButton(btnStratWorkingOnly, Theme.Current);
                ApplyStrategyFilter();
            };

            stratFilterBar.Controls.Add(txtStrategySearch);
            stratFilterBar.Controls.Add(btnStratWorkingOnly);
            Rectangle stratSearchFrame = new Rectangle(0, 2, 200, 24);
            stratFilterBar.Paint += delegate(object s, PaintEventArgs e)
            {
                ThemePalette p = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Theme.ResolveParentBg(stratFilterBar, p.BgCard));
                if (stratSearchFrame.Width <= 10) return;
                SmoothingMode prevS = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rf = new RectangleF(stratSearchFrame.X + 0.5f, stratSearchFrame.Y + 0.5f, stratSearchFrame.Width - 1f, stratSearchFrame.Height - 1f);
                using (GraphicsPath gp = Theme.CreateRoundedPath(rf, Math.Min(S(5), rf.Height / 2f)))
                {
                    using (SolidBrush br = new SolidBrush(p.BgInput)) g.FillPath(br, gp);
                    using (Pen pen = new Pen(p.Border, 1f)) g.DrawPath(pen, gp);
                }
                g.SmoothingMode = prevS;
            };
            stratFilterBar.Resize += delegate
            {
                int fw = stratFilterBar.ClientSize.Width;
                int btnW = S(78);
                int bh = S(24);
                btnStratWorkingOnly.Bounds = new Rectangle(Math.Max(S(110), fw - btnW), S(2), btnW, bh);
                int sw = Math.Max(S(80), btnStratWorkingOnly.Left - S(6));
                stratSearchFrame = new Rectangle(0, S(2), sw, bh);
                int tbH = Math.Min(bh - S(4), Math.Max(S(14), txtStrategySearch.PreferredHeight));
                txtStrategySearch.Bounds = new Rectangle(S(8), S(2) + (bh - tbH) / 2, Math.Max(S(40), sw - S(16)), tbH);
                stratFilterBar.Invalidate();
            };

            pnlStratCols = new BaseNetHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 20
            };
            pnlStratCols.Paint += OnPaintStrategyColsHeader;
            lblStrategyPath = RegisterSecondary(new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.2f),
                Dock = DockStyle.Bottom,
                Height = 38,
                Padding = new Padding(0, 4, 0, 0),
                TextAlign = ContentAlignment.TopLeft
            });
            listStrategies = new StrategyListCanvas
            {
                Dock = DockStyle.Fill,
                ItemHeight = 25,
                Font = new Font("Segoe UI", 9f),
                DrawRow = DrawStrategyListRow
            };
            inputControls.Add(listStrategies);
            listStrategies.MouseMove += OnStrategyListMouseMove;
            listStrategies.MouseLeave += delegate { ClearStrategyListHover(); CloseBypassStrategyPopup(); };
            listStrategies.SizeChanged += delegate
            {
                if (pnlStratCols != null) pnlStratCols.Invalidate();
                listStrategies.Invalidate();
            };
            listStrategies.SelectedIndexChanged += delegate { UpdateStrategyInfo(); RefreshPresetsStrip(); };
            listStrategies.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && listStrategies.SelectedItem != null)
                {
                    StartSelectedStrategy();
                    e.Handled = true;
                }
            };
            listStrategies.DoubleClick += delegate
            {
                if (listStrategies.SelectedItem != null)
                    StartSelectedStrategy();
            };

            stratCard.Controls.Add(listStrategies);
            stratCard.Controls.Add(lblStrategyPath);
            stratCard.Controls.Add(pnlStratCols);
            stratCard.Controls.Add(stratFilterBar);
            stratCard.Controls.Add(lblStratHead);

            paramsCard = RegisterCard(Theme.CreateCard(12));
            paramsCard.Dock = DockStyle.Fill;
            paramsCard.Margin = new Padding(0);

            Panel paramsHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = Color.Transparent
            };
            Label lblParamsTitle = RegisterPrimary(new Label
            {
                Text = "Параметры обхода",
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(0, 1),
                AutoSize = true
            });
            lblParamsDirtyBadge = new Label
            {
                Text = "",
                Font = new Font("Segoe UI Semibold", 8.0f),
                AutoSize = true,
                Visible = false
            };
            paramsHeader.Controls.Add(lblParamsTitle);
            paramsHeader.Controls.Add(lblParamsDirtyBadge);
            paramsHeader.Resize += delegate
            {
                if (lblParamsDirtyBadge != null && !lblParamsDirtyBadge.IsDisposed)
                {
                    lblParamsDirtyBadge.Location = new Point(
                        Math.Max(S(140), paramsHeader.ClientSize.Width - lblParamsDirtyBadge.PreferredWidth - S(2)),
                        S(4));
                }
            };

            Panel paramsFooter = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                Padding = new Padding(0, 6, 0, 0),
                BackColor = Color.Transparent
            };
            paramsFooter.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen sep = new Pen(Theme.Current.Border, 1f))
                    e.Graphics.DrawLine(sep, 0, 0, paramsFooter.Width, 0);
            };
            btnParamsApplyAll = RegisterButton(Theme.CreateButton("Применить изменения", primary: true));
            btnParamsApplyAll.Size = new Size(192, 30);
            btnParamsApplyAll.Enabled = false;
            btnParamsApplyAll.Click += delegate { ApplyAllDirtyFilters(); };

            btnParamsCancelAll = RegisterButton(Theme.CreateButton("Отменить"));
            btnParamsCancelAll.Size = new Size(98, 30);
            btnParamsCancelAll.Enabled = false;
            btnParamsCancelAll.Click += delegate { RevertAllDirtyFilters(); };

            paramsFooter.Controls.Add(btnParamsApplyAll);
            paramsFooter.Controls.Add(btnParamsCancelAll);
            paramsFooter.Resize += delegate
            {
                int fw = paramsFooter.ClientSize.Width;
                int bh = S(30);
                int by = S(8);
                int cancelW = S(96);
                btnParamsCancelAll.Bounds = new Rectangle(Math.Max(S(150), fw - cancelW), by, cancelW, bh);
                int applyW = Math.Max(S(140), btnParamsCancelAll.Left - S(8));
                btnParamsApplyAll.Bounds = new Rectangle(0, by, applyW, bh);
            };

            pnlParamsBody = new SmoothScrollContainer
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Current.BgCard,
                BottomPadding = 4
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
            btnResetSubFake = CreateMiniResetButton("Сбросить Fake-пакеты по умолчанию", () => ResetFakes());
            cmbFakeDiscord = new ThemedComboBox { Location = new Point(98, 28), Width = 260 };
            cmbFakeDiscord.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbFakeDiscord);
            cmbFakeGame = new ThemedComboBox { Location = new Point(98, 56), Width = 260 };
            cmbFakeGame.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbFakeGame);
            pnlSubFake.Controls.Add(lblFakeTitle);
            pnlSubFake.Controls.Add(badgeFake);
            pnlSubFake.Controls.Add(btnResetSubFake);
            pnlSubFake.Controls.Add(RegisterSecondary(new Label { Text = "Discord UDP:", Location = new Point(0, 31), AutoSize = true, Font = new Font("Segoe UI", 8.6f) }));
            pnlSubFake.Controls.Add(cmbFakeDiscord);
            pnlSubFake.Controls.Add(RegisterSecondary(new Label { Text = "Game UDP:", Location = new Point(0, 59), AutoSize = true, Font = new Font("Segoe UI", 8.6f) }));
            pnlSubFake.Controls.Add(cmbFakeGame);
            pnlSubFake.Resize += delegate
            {
                badgeFake.Location = new Point(lblFakeTitle.Right + S(6), Math.Max(0, lblFakeTitle.Top - S(1)));
                btnResetSubFake.Location = new Point(Math.Max(S(140), pnlSubFake.ClientSize.Width - btnResetSubFake.Width), S(4));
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
            btnResetSubGame = CreateMiniResetButton("Сбросить игровой фильтр (Выкл)", () => ResetGameFilter());
            segGameMode = new SegmentedControl
            {
                Items = new[] { "Выкл", "TCP + UDP", "TCP", "UDP" },
                Location = new Point(0, 28),
                Size = new Size(340, 24)
            };
            segGameMode.SelectedIndexChanged += delegate
            {
                UpdateGamePortBoxesEnabled();
                if (!suppressSettingEvents) UpdateFilterApplyButtons();
            };
            Label lblTcp = RegisterSecondary(new Label { Text = "TCP:", Location = new Point(0, 60), AutoSize = true, Font = new Font("Segoe UI", 8.5f) });
            txtTcp = new TextBox { Location = new Point(38, 59), Width = 104, Height = 19, Text = "1024-65535", BorderStyle = BorderStyle.None, AutoSize = false };
            txtTcp.TextChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(txtTcp);
            Label lblUdp = RegisterSecondary(new Label { Text = "UDP:", Location = new Point(162, 60), AutoSize = true, Font = new Font("Segoe UI", 8.5f) });
            txtUdp = new TextBox { Location = new Point(200, 59), Width = 104, Height = 19, Text = "1024-65535", BorderStyle = BorderStyle.None, AutoSize = false };
            txtUdp.TextChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(txtUdp);
            pnlSubGame.Controls.Add(lblGameTitle);
            pnlSubGame.Controls.Add(badgeGame);
            pnlSubGame.Controls.Add(btnResetSubGame);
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
                btnResetSubGame.Location = new Point(Math.Max(S(180), pnlSubGame.ClientSize.Width - btnResetSubGame.Width), S(4));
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
            btnResetSubIpset = CreateMiniResetButton("Сбросить IPSet на none", () => ResetIpset());
            cmbIpset = new ThemedComboBox { Location = new Point(0, 29), Width = 220 };
            cmbIpset.Items.AddRange(new object[] { "loaded — только из списка", "none — не фильтровать", "any — фильтровать всё" });
            cmbIpset.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
            inputControls.Add(cmbIpset);
            btnIpsetUpdate = RegisterButton(Theme.CreateButton("Обновить с GitHub"));
            btnIpsetUpdate.Size = new Size(134, 24);
            btnIpsetUpdate.Font = new Font("Segoe UI Semibold", 8.0f);
            btnIpsetUpdate.Click += delegate { RunTask(Zapret.UpdateIpset, "Обновление IPSet"); };
            pnlSubIpset.Controls.Add(lblIpsetTitle);
            pnlSubIpset.Controls.Add(badgeIpset);
            pnlSubIpset.Controls.Add(btnResetSubIpset);
            pnlSubIpset.Controls.Add(cmbIpset);
            pnlSubIpset.Controls.Add(btnIpsetUpdate);
            pnlSubIpset.Resize += delegate
            {
                badgeIpset.Location = new Point(lblIpsetTitle.Right + S(6), Math.Max(0, lblIpsetTitle.Top - S(1)));
                btnResetSubIpset.Location = new Point(Math.Max(S(140), pnlSubIpset.ClientSize.Width - btnResetSubIpset.Width), S(4));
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
            btnResetSubYtWs = CreateMiniResetButton("Сбросить YouTube WS на ws-disorder", () => ResetYoutubeWs());
            cmbYoutubeWs = new ThemedComboBox { Location = new Point(0, 29), Width = 320 };
            cmbYoutubeWs.Items.AddRange(new object[]
            {
                "1. disabled — отключён",
                "2. ws-fake — фейки + multidisorder",
                "3. ws-disorder — по умолчанию",
                "4. ws-disorder2 — альтернативный"
            });
            cmbYoutubeWs.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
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
            pnlSubYtWs.Controls.Add(btnResetSubYtWs);
            pnlSubYtWs.Controls.Add(cmbYoutubeWs);
            pnlSubYtWs.Controls.Add(lblYoutubeWsStatus);
            pnlSubYtWs.Resize += delegate
            {
                badgeYtWs.Location = new Point(lblYtWsTitle.Right + S(6), Math.Max(0, lblYtWsTitle.Top - S(1)));
                btnResetSubYtWs.Location = new Point(Math.Max(S(140), pnlSubYtWs.ClientSize.Width - btnResetSubYtWs.Width), S(4));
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
            btnResetSubDns = CreateMiniResetButton("Сбросить DNS на Авто (DHCP)", () => ResetDnsFromCard());
            cmbDnsPreset = new ThemedComboBox { Location = new Point(0, 29), Width = 320 };
            foreach (DnsPreset pr in DnsManager.Presets)
                cmbDnsPreset.Items.Add(pr.IsAuto ? pr.Name : (pr.Name + " (" + pr.Primary + ")"));
            if (cmbDnsPreset.Items.Count > 0) cmbDnsPreset.SelectedIndex = 0;
            cmbDnsPreset.SelectedIndexChanged += delegate { if (!suppressSettingEvents) UpdateFilterApplyButtons(); };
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
            pnlSubDns.Controls.Add(btnResetSubDns);
            pnlSubDns.Controls.Add(cmbDnsPreset);
            pnlSubDns.Controls.Add(lblDnsStatus);
            pnlSubDns.Resize += delegate
            {
                badgeDns.Location = new Point(lblDnsTitle.Right + S(6), Math.Max(0, lblDnsTitle.Top - S(1)));
                btnResetSubDns.Location = new Point(Math.Max(S(140), pnlSubDns.ClientSize.Width - btnResetSubDns.Width), S(4));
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
            paramsCard.Controls.Add(paramsFooter);
            paramsCard.Controls.Add(paramsHeader);

            grid.Controls.Add(stratCard, 0, 0);
            grid.Controls.Add(paramsCard, 1, 0);
            grid.ResumeLayout(false);

            presetsStrip = RegisterCard(Theme.CreateCard(10));
            presetsStrip.Dock = DockStyle.Top;
            presetsStrip.Height = 38;

            pnlPresetTrigger = new PresetTriggerPanel
            {
                Location = new Point(6, 4),
                Size = new Size(560, 30),
                Cursor = Cursors.Hand,
                BackColor = Theme.Current.BgCard
            };
            pnlPresetTrigger.Paint += OnPaintPresetTrigger;
            pnlPresetTrigger.MouseEnter += delegate
            {
                presetTriggerHovered = true;
                pnlPresetTrigger.Invalidate();
                if (presetDropdown == null || presetDropdown.IsDisposed)
                {
                    BypassPreset shown = GetDisplayPreset();
                    if (shown != null) ShowPresetTooltip(pnlPresetTrigger, shown);
                }
            };
            pnlPresetTrigger.MouseLeave += delegate
            {
                presetTriggerHovered = false;
                pnlPresetTrigger.Invalidate();
                ClosePresetTooltip();
            };
            pnlPresetTrigger.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ClosePresetTooltip();
                TogglePresetDropdown();
            };

            presetsStrip.Controls.Add(pnlPresetTrigger);
            presetsStrip.Resize += delegate
            {
                int stripH = presetsStrip.ClientSize.Height;
                if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed)
                {
                    pnlPresetTrigger.Bounds = new Rectangle(
                        S(6),
                        S(4),
                        Math.Max(S(160), presetsStrip.ClientSize.Width - S(12)),
                        Math.Max(S(24), stripH - S(8)));
                }
            };

            Panel spacerPresets = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Color.Transparent };

            page.Controls.Add(grid);
            page.Controls.Add(presetsStrip);
            page.Controls.Add(spacerPresets);
            page.Controls.Add(heroCard);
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

            string currentStrat = Zapret.IsWinwsRunning()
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
            else if (syncState == PresetSyncState.DifferentStrategy) dotCol = p.TextMuted;
            else dotCol = shown.Verified ? p.Success : p.Warning;
            using (SolidBrush dbr = new SolidBrush(dotCol))
                g.FillEllipse(dbr, S(10), dotY, dotSz, dotSz);

            int leftX = S(24);
            string titleText = cachedPresets.Count > 0
                ? ("Пресеты (" + cachedPresets.Count + ")")
                : "Готовые пресеты";

            Size tSz = TextRenderer.MeasureText(g, titleText, FontPresetTitle, new Size(w, h), TextFormatFlags.NoPadding);
            int tW = Math.Min(tSz.Width + S(4), S(140));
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

            int rightEdge = chevRect.Left - S(4);

            if (shown == null)
            {
                int emptyW = Math.Max(S(40), rightEdge - leftX);
                TextRenderer.DrawText(g, "Запустите мастер настройки для автоподбора рабочих связок", FontPresetBody,
                    new Rectangle(leftX, 0, emptyW, h), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                return;
            }

            long shownPing = shown.VoiceOk && shown.VoicePingMs >= 0 ? shown.VoicePingMs : shown.AvgPingMs;
            string pingTxt = shownPing >= 0 ? (shownPing + " мс") : "—";
            Color pingCol = shownPing >= 0
                ? (shownPing <= 80 ? p.Success : (shownPing <= 180 ? p.Accent : p.Warning))
                : p.TextMuted;
            int pingW = S(46);
            Rectangle pingRect = new Rectangle(rightEdge - pingW, 0, pingW, h);
            TextRenderer.DrawText(g, pingTxt, FontPresetMini, pingRect, pingCol,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            rightEdge = pingRect.Left - S(6);

            if (rightEdge - leftX > S(180))
            {
                rightEdge = DrawStripBadge(g, FontPresetMini, shown.YouTubeOk ? "YT OK" : "YT —", shown.YouTubeOk ? p.Success : p.Danger, rightEdge, h);
                string vTxt = shown.VoiceTested ? (shown.VoiceOk ? "Голос OK" : "Голос —") : "Голос ?";
                Color vCol = shown.VoiceTested ? (shown.VoiceOk ? p.Success : p.Danger) : p.TextMuted;
                rightEdge = DrawStripBadge(g, FontPresetMini, vTxt, vCol, rightEdge - S(4), h);
                rightEdge = DrawStripBadge(g, FontPresetMini, shown.DiscordOk ? "DC OK" : "DC —", shown.DiscordOk ? p.Success : p.Danger, rightEdge - S(4), h);
                rightEdge -= S(8);
            }

            int stratW = Math.Max(S(60), rightEdge - leftX);
            string stratLabel;
            Color stratCol;
            if (syncState == PresetSyncState.ExactMatch)
            {
                stratLabel = "✓ " + (shown.Name ?? shown.Strategy);
                stratCol = p.Success;
            }
            else if (syncState == PresetSyncState.ModifiedParams)
            {
                stratLabel = (shown.Name ?? shown.Strategy) + " (параметры изменены)";
                stratCol = p.Warning;
            }
            else if (syncState == PresetSyncState.DifferentStrategy)
            {
                stratLabel = "Другая стратегия • пресет: " + (shown.Name ?? shown.Strategy);
                stratCol = p.TextSecondary;
            }
            else
            {
                stratLabel = "Лучший: " + (shown.Name ?? shown.Strategy);
                stratCol = p.Accent;
            }
            TextRenderer.DrawText(g, stratLabel, FontPresetBold,
                new Rectangle(leftX, 0, stratW, h), stratCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        int DrawStripBadge(Graphics g, Font font, string text, Color color, int rightEdge, int stripHeight)
        {
            Size sz = TextRenderer.MeasureText(g, text, font, new Size(S(110), stripHeight), TextFormatFlags.NoPadding);
            int w = sz.Width + S(8);
            int bh = Math.Min(stripHeight - S(8), S(17));
            int y = (stripHeight - bh) / 2;
            int x = rightEdge - w;
            Rectangle r = new Rectangle(x, y, w, bh);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(24, color)))
            using (Pen pen = new Pen(Color.FromArgb(90, color), 1f))
            {
                g.FillRectangle(bg, r);
                g.DrawRectangle(pen, r);
            }
            TextRenderer.DrawText(g, text, font, r, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return x;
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
            SetStatusText("Применение пресета: " + preset.Strategy + "…");
            Task.Run(delegate
            {
                string msg = "";
                bool ok = false;
                try { ok = PresetManager.ApplyPreset(preset, out msg); }
                catch (Exception ex) { msg = "Ошибка применения пресета: " + ex.Message; }

                BeginUi(delegate
                {
                    busy = false;
                    LoadAllUiState();
                    RefreshStatus();
                    SetStatusText(ok ? ("Пресет активен: " + preset.Strategy) : "Ошибка запуска пресета");
                    Notify(msg, ok ? ToastKind.Success : ToastKind.Warning);
                    if (ok) StartProbe();
                });
            });
        }

        void RefreshPresetsStrip()
        {
            if (presetsStrip == null || presetsStrip.IsDisposed)
                return;

            ClosePresetTooltip();
            ThemePalette p = Theme.Current;
            presetsStrip.BackColor = p.BgCard;
            presetsStrip.Height = S(38);

            cachedPresets.Clear();
            cachedPresets.AddRange(PresetManager.GetAll());

            if (pnlPresetTrigger != null && !pnlPresetTrigger.IsDisposed)
            {
                pnlPresetTrigger.BackColor = p.BgCard;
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

        Button CreateMiniResetButton(string tooltip, Action onClick)
        {
            Button btn = RegisterButton(Theme.CreateButton("↺"));
            btn.Font = new Font("Segoe UI Semibold", 8.5f);
            btn.Size = new Size(24, 21);
            if (sidebarTip != null) sidebarTip.SetToolTip(btn, tooltip);
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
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
