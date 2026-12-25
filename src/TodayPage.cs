// 오늘 누가 나갔나 (화면) · 처음 보는 프로그램 알림 · 🧪 연결 되감기 · 🧪 연습 모드 (실험실 카드와 창)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace NetNow
{
    public sealed partial class MainForm
    {
        // 창을 다시 만들어도 (테마 · 언어) 이어서 하나만 돎
        static Radar _radar;
        void StartRadar()
        {
            if (_radar == null) { _radar = new Radar(Src) { Tell = TellFirst }; _radar.Start(); Application.ApplicationExit += (s, e) => { var r = _radar; _radar = null; r?.Stop(); }; }
        }

        /// <summary>처음 보는 프로그램 알림 (아무 스레드). 창이 보이면 창 안의 띠, 알림 영역에 있으면 Windows 알림 하나. 앞으로 튀어나오지 않음</summary>
        static bool TellFirst(List<Known.Item> l)
        {
            var f = Current(); if (f == null || !f.IsHandleCreated) return false;
            string who = string.Join(", ", l.Take(3).Select(x => Path.GetFileNameWithoutExtension(x.Path))) + (l.Count > 3 ? " …" : "");
            string text = I18n.F("처음 보는 프로그램 {0}개가 인터넷에 연결했습니다: {1}", l.Count, who);
            try { return (bool)f.Invoke(new Func<bool>(() =>
            {
                if (f.Visible && f.WindowState != FormWindowState.Minimized) { f.Banner(text, ("보기", () => { f.Banner(null); f.ShowPage("today"); }, true), ("닫기", () => f.Banner(null), false)); return true; }
                if (_tray == null) return false; _tray.ShowBalloonTip(5000, "FireGuard", text, ToolTipIcon.None); return true;
            })); }
            catch { return false; }
        }

        // ═══════════ 오늘 누가 나갔나 ═══════════
        Control BuildToday()
        {
            var list = new TList();
            list.Col("프로그램", 170).Col("어디로", 170).Col("처음", 62).Col("마지막", 66).Col("연결", 56, 1).Col("포트", 110).Col("방화벽", 120).Col("만든이", 140);
            var page = ListPage("오늘 누가 나갔나", "오늘 밖으로 연결한 프로그램입니다. 이 PC 에만 적고, 날이 바뀌면 지웁니다.", list, out var tools, out var status);
            var mode = new TCombo(210, I18n.T("인터넷에 나간 것"), I18n.T("집 네트워크까지 모두"), I18n.T("처음 보는 것만")) { SelectedIndex = Math.Max(0, Math.Min(2, (int)Kit.GetNum("today.mode", 0))) };
            var find = new TInput(170); var where = Btn("어디로 갔나", BtnKind.Primary); var ok = Btn("알겠음"); var block = Btn("이 프로그램 차단"); var opt = Btn("기록 · 알림");
            tools.Controls.AddRange(new Control[] { mode, find, where, ok, block, opt }); List<FwRule> rules = null;
            void Fill()
            {
                var rows = new List<TRow>(); string q = find.Text.Trim(); int fresh = 0; if (_radar == null) { list.SetRows(rows); status.Text = I18n.T("기록이 꺼져 있습니다. '기록 · 알림'에서 켤 수 있습니다."); return; }
                foreach (var a in _radar.Today.Apps.OrderBy(a => a.Path != "" && _radar.Known.Find(a.Path)?.Seen == false ? 0 : 1))
                {
                    int net = a.Internet, home = a.Home; if (a.Out == 0) continue; var k = a.Path == "" ? null : _radar.Known.Find(a.Path); bool isNew = k != null && !k.Seen && net > 0; if (isNew) fresh++;
                    if (mode.SelectedIndex != 1 && net == 0 || mode.SelectedIndex == 2 && !isNew) continue; if (q != "" && a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && a.Path.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && !a.Peers.Values.Any(p => p.Ip.Contains(q))) continue;
                    string to = string.Join(" · ", new[] { net > 0 ? I18n.F("인터넷 {0}곳", net) + (a.More ? "+" : "") : null, home > 0 ? I18n.F("집 {0}대", home) : null }.Where(x => x != null));
                    var rc = rules == null ? default : Ports.RulesFor(a.Path, rules); string fw = rc.blockOut > 0 ? I18n.T("나가는 차단 있음") : rc.allowOut > 0 ? I18n.T("허용 규칙 있음") : "";
                    string ports = string.Join(", ", a.Peers.Values.Where(p => !p.In).GroupBy(p => p.Port).OrderByDescending(g => g.Sum(p => p.Count)).Take(4).Select(g => g.Key.ToString()));
                    rows.Add(new TRow(a, (isNew ? "★ " : "") + a.Name, to, a.First.ToString("HH:mm"), a.Last.ToString("HH:mm"), a.Out.ToString(), ports, fw, k?.Maker ?? "") { Fore = isNew ? T.Cur.Accent : rc.blockOut > 0 ? T.Cur.Warn : (Color?)null }
                        .K((isNew ? "0" : "1") + a.Name.ToLowerInvariant(), net * 1000 + home, a.First, a.Last, a.Out, ports, fw, k?.Maker ?? ""));
                }
                list.SetRows(rows); var w = _radar.Today.Watched; bool learn = _radar.Known.Learning && !_demo; where.Enabled = block.Enabled = rows.Count > 0; ok.Enabled = fresh > 0;
                status.Text = !Radar.TodayOn ? I18n.T("기록이 꺼져 있습니다. '기록 · 알림'에서 켤 수 있습니다.")
                    : I18n.F("프로그램 {0}개", rows.Count) + (fresh > 0 ? "   ·   ★ " + I18n.F("처음 보는 것 {0}", fresh) : "") + "   ·   " + I18n.F("오늘 {0} 동안 지켜봄 (FireGuard 가 켜져 있던 동안만)", w.TotalHours >= 1 ? I18n.F("{0}시간 {1}분", (int)w.TotalHours, w.Minutes) : I18n.F("{0}분", w.Minutes))
                    + (learn ? "   ·   " + I18n.F("{0} 까지는 쓰던 프로그램을 외우는 중", _radar.Known.LearnUntil.ToString("MM-dd HH:mm")) : "");
            }
            Today.App Sel() => list.SelectedRows.FirstOrDefault()?.Tag as Today.App;
            void Where(Today.App a) { if (a == null) Dialogs.Info(this, "목록에서 프로그램을 고르세요."); else PeersDialog(a); }
            void Block(Today.App a) { if (a == null || a.Path == "") { Dialogs.Info(this, "목록에서 경로를 아는 프로그램을 고르세요."); return; } if (BlockProgram(a.Name, a.Path)) ReadRules(); }
            void Ok(Today.App a) { if (_demo) return; _radar?.Known.Ok(a?.Path); Fill(); }
            async void ReadRules() { try { var r = await Task.Run(() => Rules()); if (list.IsDisposed) return; rules = r; Fill(); } catch { } }
            mode.SelectedIndexChanged += (s, e) => { Kit.Set("today.mode", mode.SelectedIndex); Fill(); }; find.Box.TextChanged += (s, e) => Fill();
            where.Click += (s, e) => Where(Sel()); block.Click += (s, e) => Block(Sel()); opt.Click += (s, e) => { if (TodayOptions()) RefreshPage(); };
            ok.Click += (s, e) => { var a = Sel(); var k = a == null ? null : _radar?.Known.Find(a.Path); Ok(k != null && !k.Seen ? a : null); };
            list.RowActivated += row => Where(row.Tag as Today.App);
            list.RowMenu = row =>
            {
                if (!(row.Tag is Today.App a)) return null; var m = new ContextMenuStrip(); void It(string t, Action act, bool en = true) { var i = m.Items.Add(I18n.T(t)); i.Enabled = en; i.Click += (s, e) => act(); }
                It("어디로 갔나", () => Where(a)); It("알겠음", () => Ok(a), _radar?.Known.Find(a.Path)?.Seen == false); m.Items.Add(new ToolStripSeparator()); It("이 프로그램 차단", () => Block(a), a.Path != "");
                It("규칙 보기", () => { _ruleFilterApp = a.Path == "" ? a.Name : Path.GetFileName(a.Path); ShowPage("rules"); }); It("위치 열기", () => Kit.Reveal(a.Path), File.Exists(a.Path)); return m;
            };
            var tm = new Timer { Interval = 10000 }; tm.Tick += (s, e) => { if (!list.IsDisposed && Page == "today" && WindowState != FormWindowState.Minimized) Fill(); }; if (!_demo) tm.Start(); page.Disposed += (s, e) => tm.Dispose();
            Fill(); ReadRules(); return page;
        }

        /// <summary>한 프로그램이 오늘 간 곳. 이름은 누를 때만 찾음</summary>
        void PeersDialog(Today.App a) => Dialogs.Custom(this, a.Name, a.Path + "\n\n" + I18n.F("오늘 {0} ~ {1} · 밖으로 {2}번 · 들어온 연결 {3}번", a.First.ToString("HH:mm"), a.Last.ToString("HH:mm"), a.Out, a.In), new[] { I18n.T("닫기") }, b =>
        {
            var l = new TList { Size = new Size(T.Dpi(716), T.Dpi(300)) }; l.Col("상대 주소", 200).Col("포트", 60).Col("곳", 100).Col("연결", 56, 1).Col("마지막", 66).Col("이름", 190); l.SetRowHeight(26); bool names = false;
            void Fill() => l.SetRows(a.Peers.Values.OrderByDescending(p => p.Last).Select(p => { IPAddress.TryParse(p.Ip, out var ip); return new TRow(p, p.Ip, p.Port.ToString(), (ip != null && NowApps.IsHome(ip) ? I18n.T("집 네트워크") : I18n.T("인터넷")) + (p.In ? " ←" : ""), p.Count.ToString(), p.Last.ToString("HH:mm"), names && !_demo ? Rdns.Name(ip) : ""); }));
            Fill(); b.Body.Controls.Add(l); var find = Btn("주소 이름 찾기"); find.Margin = new Padding(0, T.Dpi(8), 0, 0); var t = new Timer { Interval = 700 }; t.Tick += (s, e) => Fill(); b.FormClosed += (s, e) => t.Dispose();
            find.Click += (s, e) => { names = true; find.Enabled = false; Fill(); t.Start(); }; b.Body.Controls.Add(L.Row(find, L.Text("쓰는 DNS 서버에 이 주소들의 이름을 묻습니다. 누르지 않으면 묻지 않습니다.", true)));
        }, 760);

        bool TodayOptions()
        {
            TCheck on = null, tell = null; bool clear = false, forget = false;
            int r = Dialogs.Custom(this, "기록 · 알림", "", new[] { I18n.T("저장"), I18n.T("취소") }, b =>
            {
                on = new TCheck("오늘 누가 나갔나 적기") { Checked = Radar.TodayOn }; b.Body.Controls.Add(on);
                b.Body.Controls.Add(Sub("FireGuard 가 켜져 있는 동안 5초마다 연결 목록을 읽습니다. 5초 안에 끝난 연결과 UDP(QUIC) 상대는 보이지 않을 수 있습니다."));
                tell = new TCheck("처음 보는 프로그램이 나가면 알리기") { Checked = Kit.GetBool(Radar.TellKey, false) }; b.Body.Controls.Add(tell);
                b.Body.Controls.Add(Sub("끄면 이 화면에 ★ 로만 표시합니다. 켜도 모아서 30분에 한 번만, 전체 화면 게임이나 영상 중에는 알리지 않습니다."));
                var c1 = Btn("오늘 기록 지우기"); c1.Click += (s, e) => { if (_demo) return; _radar?.Today.Clear(); clear = true; c1.Enabled = false; }; var c2 = Btn("아는 프로그램 다시 외우기"); c2.Click += (s, e) => { if (_demo || !Dialogs.Confirm(b, "외워 둔 프로그램을 모두 잊고, 하루 동안 다시 외웁니다.", "다시 외우기")) return; _radar?.Known.Forget(); forget = true; c2.Enabled = false; };
                var row = L.Row(c1, c2); row.Margin = new Padding(0, T.Dpi(8), 0, 0); b.Body.Controls.Add(row);
            }, 620);
            if (r == 0 && !_demo) { Kit.Set(Radar.TodayKey, on.Checked); Kit.Set(Radar.TellKey, tell.Checked); } return r == 0 || clear || forget;
        }

        /// <summary>프로그램 막기 (포트 화면 · 오늘 화면). 바꿨으면 true</summary>
        bool BlockProgram(string name, string path)
        {
            var btn = new List<string> { I18n.T("나가고 들어오는 연결 모두 막기"), I18n.T("나가는 연결만 막기") }; bool lab = Labs.On(Labs.Practice); if (lab) btn.Add(I18n.T("🧪 연습만 (막지 않고 적기)")); btn.Add(I18n.T("취소"));
            int which = Dialogs.Choose(this, I18n.F("{0} 의 인터넷 · 네트워크 연결을 막습니다.\n{1}", name, path), btn.ToArray()); if (which < 0 || which == btn.Count - 1) return false;
            FwRule R(Dir d) => new FwRule { Name = $"FireGuard: block {Path.GetFileName(path)} ({(d == Dir.In ? "in" : "out")})", App = path, Direction = d, Allow = false, Group = Fw.MyGroup };
            if (lab && which == 2) { if (!_demo) try { _radar?.Practice.Add(R(Dir.Out)); Banner(I18n.F("🧪 연습에 넣었습니다: {0}. 실제로는 막지 않습니다.", name), ("보기", () => { Banner(null); ShowPage("labs"); }, false), ("닫기", () => Banner(null), false)); } catch (Exception ex) { Dialogs.Error(this, ex.Message); } return false; }
            var set = new ChangeSet { Title = I18n.F("{0} 차단", name) }; foreach (var d in which == 0 ? new[] { Dir.In, Dir.Out } : new[] { Dir.Out }) set.Add(R(d));
            return Change(set, "", null, "막기", true);
        }

        // ═══════════ 🧪 연결 되감기 ═══════════
        void RewindCard(TCard c)
        {
            if (!Labs.On(Labs.Rewind) && !_demo) return; var rw = _radar?.Rewind; if (rw == null) return;
            var open = Btn("되감아 보기", BtnKind.Primary); open.Click += (s, e) => { _radar.Rewind.Flush(Clock.Now, false); RewindDialog(); }; var clear = Btn("모두 지우기");
            clear.Click += (s, e) => { if (_demo || !Dialogs.Confirm(this, "적어 둔 연결 기록을 모두 지웁니다. 되돌릴 수 없습니다.", "지우기", "취소", true)) return; _radar.Rewind.Clear(); RefreshPage(); };
            var days = new TCombo(130, Rewind.DayChoices.Select(d => (object)I18n.F("{0}일 동안", d)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(Rewind.DayChoices, (int)Kit.GetNum(Rewind.DaysKey, Rewind.DefDays))) };
            var mb = new TCombo(130, Rewind.MbChoices.Select(m => (object)I18n.F("많아도 {0} MB", m)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(Rewind.MbChoices, (int)Kit.GetNum(Rewind.MbKey, Rewind.DefMb))) };
            days.SelectedIndexChanged += (s, e) => { Kit.Set(Rewind.DaysKey, Rewind.DayChoices[days.SelectedIndex]); rw.Trim(Clock.Now); }; mb.SelectedIndexChanged += (s, e) => { Kit.Set(Rewind.MbKey, Rewind.MbChoices[mb.SelectedIndex]); rw.Trim(Clock.Now); };
            Row(c, "기록", L.Row(open, clear, L.Text(I18n.F("지금 {0}", Kit.Size(rw.Size())), true))); Row(c, "남겨 둘 만큼", L.Row(days, mb)); Full(c, Sub("프로그램 · 주소 · 포트 · 시각만 이 PC 의 데이터 폴더에 적고 어디에도 보내지 않습니다. UDP(QUIC) 상대와 5초 안에 끝난 연결은 보이지 않습니다."));
        }
        static string Clk(int min) => (min / 60).ToString("00") + ":" + (min % 60).ToString("00");
        void RewindDialog()
        {
            var rw = _radar?.Rewind; if (rw == null) return; var dates = rw.Dates().Reverse().ToList(); if (dates.Count == 0) { Dialogs.Info(this, "아직 적힌 것이 없습니다. 켠 뒤 몇 분 지나면 볼 수 있습니다."); return; }
            Dialogs.Custom(this, "🧪 연결 되감기", "", new[] { I18n.T("닫기") }, b =>
            {
                var day = new TCombo(190, dates.Select(d => (object)d.ToString("yyyy-MM-dd")).ToArray()) { SelectedIndex = 0 }; int[] wide = { 0, 5, 30, 1440 };
                var span = new TCombo(150, I18n.T("바로 그때"), I18n.T("앞뒤 5분"), I18n.T("앞뒤 30분"), I18n.T("하루 전체")) { SelectedIndex = 1 }; var find = new TInput(170); var csv = Btn("CSV 저장");
                Rewind.Day d0 = null; var strip = new RewindStrip { Size = new Size(T.Dpi(836), T.Dpi(64)), Margin = new Padding(0, T.Dpi(8), 0, 0) }; var info = L.Text("", true, 830);
                var l = new TList { Size = new Size(T.Dpi(836), T.Dpi(290)) }; l.Col("시작", 74).Col("끝", 74).Col("프로그램", 150).Col("방향", 90).Col("상대 주소", 174).Col("포트", 60).Col("경로", 180); l.SetRowHeight(26); List<Rewind.Span> cur = new List<Rewind.Span>();
                void Fill()
                {
                    int w = wide[span.SelectedIndex]; var at = d0.Date.AddMinutes(strip.Minute); var (from, to) = w == 1440 ? (d0.Date, d0.Date.AddDays(1)) : (at.AddMinutes(-w), at.AddMinutes(w).AddSeconds(w == 0 ? 59 : 0)); string q = find.Text.Trim();
                    cur = Rewind.Between(d0, from, to).Where(s => q == "" || s.Path.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || s.Ip.Contains(q) || s.Port.ToString() == q).ToList(); strip.Wide = w;
                    l.SetRows(cur.Select(s => new TRow(s, s.Start.ToString("HH:mm:ss"), s.Cut ? "…" : s.End.ToString("HH:mm:ss"), s.Name, s.Dir == Dir.In ? I18n.T("들어오는") : I18n.T("나가는"), s.Ip, s.Port.ToString(), s.Path)));
                    bool seen = w == 1440 || d0.Watched.Any(x => x.from <= to && x.to >= from); info.Text = (w == 1440 ? I18n.T("하루 전체") : Clk(strip.Minute) + (w > 0 ? " ± " + I18n.F("{0}분", w) : "")) + "   ·   " + (seen ? I18n.F("연결 {0}개 · 프로그램 {1}개", cur.Count, cur.Select(s => s.Path).Distinct().Count()) : I18n.T("이때는 FireGuard 가 꺼져 있어 기록이 없습니다.")) + (d0.Full ? "   ·   " + I18n.T("이날은 정한 크기를 다 써서 도중에 멈췄습니다.") : "");
                }
                void Load() { d0 = rw.Read(dates[day.SelectedIndex]); strip.Set(d0); Fill(); }
                b.Body.Controls.Add(L.Row(day, span, find, csv)); b.Body.Controls.Add(strip); b.Body.Controls.Add(info); b.Body.Controls.Add(l); b.Body.Controls.Add(Sub("줄을 누르거나 ← → 로 시각을 고르세요. 빗금은 보고 있지 않던 시간입니다."));
                day.SelectedIndexChanged += (s, e) => Load(); span.SelectedIndexChanged += (s, e) => Fill(); find.Box.TextChanged += (s, e) => Fill(); strip.Changed += Fill;
                csv.Click += (s, e) => { using (var f = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "FireGuard-rewind-" + d0.Date.ToString("yyyyMMdd") + ".csv" }) if (f.ShowDialog(b) == DialogResult.OK) try { var sb = new StringBuilder(string.Join(",", l.Columns.Cast<ColumnHeader>().Select(c => Csv.Cell(c.Text))) + "\r\n"); foreach (var r in l.Rows) sb.AppendLine(string.Join(",", r.Cells.Select(Csv.Cell))); File.WriteAllText(f.FileName, sb.ToString(), new UTF8Encoding(true)); } catch (Exception ex) { Dialogs.Error(b, ex.Message); } };
                Load();
            }, 880);
        }
        /// <summary>하루를 한 줄로: 10분마다 연결 수 막대 · 보지 않던 시간은 빗금 · 고른 시각</summary>
        sealed class RewindStrip : Control
        {
            readonly int[] _n = new int[144]; List<(int from, int to)> _seen = new List<(int, int)>(); int _min; public int Wide; public event Action Changed;
            public RewindStrip() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; Font = T.Cur.Small; AccessibleRole = AccessibleRole.Slider; AccessibleName = I18n.T("시각"); }
            public int Minute { get => _min; set { value = Math.Max(0, Math.Min(1439, value)); if (value == _min) return; _min = value; Invalidate(); Changed?.Invoke(); } }
            public void Set(Rewind.Day d) { Array.Clear(_n, 0, 144); foreach (var s in d.Spans) for (int i = Math.Max(0, (int)(s.Start - d.Date).TotalMinutes / 10); i <= Math.Min(143, (int)(s.End - d.Date).TotalMinutes / 10); i++) _n[i]++; _seen = d.Watched.Select(w => ((int)(w.from - d.Date).TotalMinutes, (int)(w.to - d.Date).TotalMinutes)).ToList(); _min = _seen.Count > 0 ? Math.Min(1439, _seen.Last().to) : 720; Invalidate(); }
            protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
            protected override void OnKeyDown(KeyEventArgs e) { int st = e.Shift ? 60 : e.Control ? 1 : 10; if (e.KeyCode == Keys.Left) Minute -= st; else if (e.KeyCode == Keys.Right) Minute += st; else if (e.KeyCode == Keys.Home) Minute = 0; else if (e.KeyCode == Keys.End) Minute = 1439; base.OnKeyDown(e); }
            void At(int x) => Minute = (int)(x * 1440.0 / Math.Max(1, Width)); protected override void OnMouseDown(MouseEventArgs e) { Focus(); At(e.X); } protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) At(e.X); }
            protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); } protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; var t = T.Cur; int lab = T.Fh(18), h = Height - lab; float X(double m) => (float)(m * Width / 1440); g.Clear(t.Window); int max = Math.Max(4, _n.Max());
                using (var hb = new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.LightUpwardDiagonal, t.Border, t.Window)) g.FillRectangle(hb, 0, 0, Width, h);
                using (var bg = new SolidBrush(t.Input)) foreach (var (a, z) in _seen) g.FillRectangle(bg, X(a), 0, Math.Max(1, X(z) - X(a)), h);
                using (var br = new SolidBrush(Kit.Mix(t.Input, t.Accent, 0.55))) for (int i = 0; i < 144; i++) if (_n[i] > 0) { float bh = Math.Max(2, (h - T.Dpi(6)) * _n[i] / (float)max); g.FillRectangle(br, X(i * 10) + 0.5f, h - bh, Math.Max(1, X(10) - 1), bh); }
                if (Wide > 0 && Wide < 1440) using (var sb = new SolidBrush(Color.FromArgb(50, t.Accent))) g.FillRectangle(sb, X(_min - Wide), 0, X(Wide * 2), h);
                using (var p = new Pen(t.Accent, T.Dpi(2))) g.DrawLine(p, X(_min), 0, X(_min), h); using (var p = new Pen(Focused ? t.Accent : t.Border)) g.DrawRectangle(p, 0, 0, Width - 1, h);
                for (int hr = 0; hr < 24; hr += 3) TextRenderer.DrawText(g, hr.ToString("00"), Font, new Point((int)X(hr * 60), h + T.Dpi(1)), t.SubText);
            }
        }

        // ═══════════ 🧪 연습 모드 ═══════════
        void PracticeCard(TCard c)
        {
            var pr = _radar?.Practice; if (!Labs.On(Labs.Practice) && !_demo || pr == null) return;
            foreach (var i in pr.Items)
            {
                var x = i; var see = Btn("막혔을 것 보기"); see.Click += (s, e) => PracticeDialog(x); var real = Btn("진짜로 막기"); var del = Btn("빼기");
                real.Click += (s, e) => { var set = new ChangeSet { Title = I18n.F("연습하던 규칙 넣기: {0}", x.Title) }; if (x.AllOut) { var p = Profiles_().FirstOrDefault(q => q.Current); if (p == null) { Dialogs.Info(this, "지금 연결된 네트워크가 없습니다."); return; } set.Items.Add(NetNow.Change.Default(p, Dir.Out, true)); } else set.Add(x.Rule); if (Change(set, I18n.F("연습하는 동안 {0}번 막혔을 규칙입니다.", x.Count), null, "진짜로 막기", true)) { if (!_demo) pr.Remove(x.Id); RefreshPage(); } };
                del.Click += (s, e) => { if (_demo) return; pr.Remove(x.Id); RefreshPage(); };
                Full(c, L.Color_(x.Title, T.Cur.Text, true)); Full(c, L.Row(see, real, del, L.Text(I18n.F("{0} 부터 · 막혔을 연결 {1}번", x.Since.ToString("MM-dd HH:mm"), x.Count), true)));
            }
            var add = Btn("막을 규칙 연습", BtnKind.Primary); add.Click += (s, e) => { var r = EditRule(null, true); if (r != null && !_demo) try { pr.Add(r); RefreshPage(); } catch (Exception ex) { Dialogs.Error(this, ex.Message); } };
            var all = Btn("나가는 연결을 모두 막는 연습"); all.Enabled = pr.Items.All(i => !i.AllOut); all.Click += (s, e) => { if (_demo) return; pr.Add(null); RefreshPage(); };
            Full(c, L.Row(add, all)); Full(c, Sub("실제로는 아무것도 막지 않습니다. FireGuard 가 켜져 있는 동안 5초마다 본 TCP 연결만 세므로, 아주 짧은 연결과 UDP 는 빠질 수 있습니다."));
        }
        void PracticeDialog(Practice.Item x) => ShowTable(I18n.T("🧪 막혔을 연결"), I18n.F("'{0}' 이(가) 진짜였다면 막혔을 연결입니다. 실제로는 모두 지나갔습니다.", x.Title), new[] { "프로그램", "상대 주소", "포트", "연결", "마지막", "경로" }, new[] { 170, 200, 70, 60, 120, 260 },
            x.Hits.Values.OrderByDescending(h => h.Count).ThenByDescending(h => h.Last).Select(h => new[] { h.Name, h.Ip, h.Port.ToString(), h.Count.ToString(), h.Last.ToString("MM-dd HH:mm"), h.Path }).ToList());

        // ═══════════ 시연 (예시 값) ═══════════
        static List<ChangeSet> DemoHistory()
        {
            FwRule R(string n, Dir d, bool al, string app, string port) => new FwRule { Name = n, Direction = d, Allow = al, App = app, Protocol = port == "" ? 256 : 6, LocalPorts = port, Group = "FireGuard", RemoteAddresses = al ? "LocalSubnet" : "*", Profiles = al ? 2 : 7 };
            var t = Clock.Now.Date.AddHours(9); return new List<ChangeSet>
            {
                new ChangeSet { Time = t.AddDays(-2), Title = I18n.F("{0} 차단", "game"), Why = I18n.T("업데이트를 저녁에만 받으려고") }.Add(R("FireGuard: block game.exe (out)", Dir.Out, false, @"D:\Games\game.exe", "")),
                new ChangeSet { Time = t.AddDays(-1).AddHours(4), Title = I18n.F("잠깐만 허용: {0} ({1} 까지)", "java.exe TCP 25565", "13:30"), Why = I18n.T("친구가 서버에 들어올 때"), Kind = "temp:x" }.Add(R("FireGuard: temp allow java.exe TCP 25565", Dir.In, true, @"C:\Program Files\Java\bin\java.exe", "25565")),
                new ChangeSet { Time = t.AddDays(-1).AddHours(4.5), Title = I18n.F("닫음: {0} — {1}", "java.exe TCP 25565", I18n.T("시간이 지남")), By = "auto", Kind = "temp-end", Items = { NetNow.Change.Remove(R("FireGuard: temp allow java.exe TCP 25565", Dir.In, true, @"C:\Program Files\Java\bin\java.exe", "25565")) } },
                new ChangeSet { Time = t, Title = I18n.F("상황 묶음 켜기: {0}", I18n.T("밖")), Kind = "situation:out", Items = { NetNow.Change.Enable(R("SyncPier", Dir.In, true, @"C:\Program Files\SyncPier\SyncPier.exe", "8080"), false) } },
            };
        }
        static void DemoToday(MemSource d)
        {
            var real = Clock.Source; var day = DateTime.Now.Date; int n = 0;
            string dir = Path.Combine(Path.GetTempPath(), "fireguard-demo-" + System.Diagnostics.Process.GetCurrentProcess().Id); _radar = new Radar(d) { Busy = () => true }; var rw = new Rewind(dir);
            string chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe", dis = @"C:\Users\user\AppData\Local\Discord\app-1.0.9\Discord.exe", steam = @"C:\Program Files (x86)\Steam\steam.exe", sync = @"C:\Program Files\SyncPier\SyncPier.exe", tool = @"D:\Tools\photo-helper\photo-helper.exe", java = @"C:\Program Files\Java\bin\java.exe";
            var at = new[] { (8.2, chrome, "203.0.113.20", 443), (8.3, chrome, "203.0.113.21", 443), (8.5, dis, "198.51.100.8", 443), (9.1, steam, "198.51.100.40", 443), (9.2, steam, "198.51.100.41", 27017), (10.4, chrome, "203.0.113.77", 443), (11.0, sync, "192.168.0.21", 22), (12.6, tool, "198.51.100.200", 8443), (13.1, java, "203.0.113.90", 25565), (14.5, chrome, "203.0.113.20", 443), (15.2, dis, "198.51.100.9", 443) };
            var links = new List<(Link l, double from, double to)>();
            foreach (var (h, exe, ip, port) in at) links.Add((new Link { Id = ++n, Pid = n, Path = exe, Ip = IPAddress.Parse(ip), RemotePort = port, LocalPort = 50000 + n, Dir = Dir.Out }, h, h + 0.4 + n % 5 * 0.35));
            for (int i = 0; i < 60; i++) links.Add((new Link { Id = ++n, Pid = n, Path = i % 3 == 0 ? dis : chrome, Ip = IPAddress.Parse("203.0.113." + (100 + i)), RemotePort = 443, LocalPort = 50000 + n, Dir = Dir.Out }, 8.2 + i * 37 % 78 / 10.0, 8.4 + i * 37 % 78 / 10.0 + i % 7 * 0.1));
            try
            {
                for (double h = 8; h < 16.5; h += 1 / 240.0)
                {
                    if (h > 11.8 && h < 12.4) continue; var now = day.AddHours(h); _radar.Today.Begin(now, new Link[0]); rw.Begin(now, links.Where(x => x.from < h && x.to > h).Select(x => x.l));
                    foreach (var x in links.Where(x => x.from >= h && x.from < h + 1 / 240.0)) { _radar.Today.Add(x.l, now); rw.Open(x.l, now); }
                    foreach (var x in links.Where(x => x.to >= h && x.to < h + 1 / 240.0)) { _radar.Today.Gone(x.l, now); rw.Close(x.l, now); }
                }
                rw.Flush(day.AddHours(16.5), true); _radar.Rewind = rw; Application.ApplicationExit += (s, e) => { try { Directory.Delete(dir, true); } catch { } }; AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { Directory.Delete(dir, true); } catch { } };
                Clock.Source = () => day.AddDays(-9); foreach (var (p, by) in new[] { (chrome, "Google LLC"), (dis, "Discord Inc."), (steam, "Valve Corporation"), (sync, "NAMU.LABS"), (java, "Example Runtime") }) _radar.Known.Meet(p, day.AddDays(-9), by); _radar.Known.Meet(tool, day.AddHours(12.6), "Photo Helper");
                var pr = _radar.Practice.Add(new FwRule { Name = "FireGuard: block steam.exe (out)", App = steam, Direction = Dir.Out, Allow = false }); Clock.Source = () => day.AddHours(16.5); _radar.Practice.Begin(day.AddHours(9), new NetInfo()); foreach (var x in links.Where(x => x.l.Path == steam)) _radar.Practice.See(x.l, day.AddHours(x.from));
            }
            catch (Exception ex) { Kit.Log("demo: " + ex); Clock.Source = real; }
        }
    }
}
