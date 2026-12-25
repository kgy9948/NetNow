// 'Now 앱' 화면: 앱마다 연 포트 · 닿는 범위 · 접속 중인 기기, 허용 · 차단 · 포트 바꾸기 · 충돌 · 남은 규칙
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace NetNow
{
    public sealed partial class MainForm
    {
        Control BuildApps()
        {
            var src = NowApps.Src;
            var list = new TList { Sortable = false };
            list.Col("앱 · 용도", 200).Col("포트", 98).Col("집 네트워크", 104).Col("인터넷", 104).Col("접속 중", 104).Col("오가는 양", 136).Col("주소", 180);
            var page = ListPage("Now 앱", "이 PC 의 Now 앱이 연 포트와, 그 포트에 어디까지 닿는지 보여 줍니다. 앱은 스스로 찾습니다.", list, out var tools, out var status);
            var t = T.Cur;
            var detail = new Label { Dock = DockStyle.Bottom, Height = T.Fh(116), ForeColor = t.SubText, BackColor = t.Window, Padding = new Padding(T.Dpi(2), T.Dpi(8), 0, 0), AutoEllipsis = true, UseMnemonic = false };
            page.Controls.Add(detail); page.Controls.SetChildIndex(detail, 1);   // 목록 아래 · 상태 줄 위

            var refresh = Btn("새로 고침", BtnKind.Primary);
            var open = Btn("웹으로 열기"); var copy = Btn("주소 복사"); var allow = Btn("허용"); var block = Btn("차단"); var setp = Btn("포트 바꾸기"); var stop = Btn("앱에서 닫기");
            var check = Btn("접속 확인"); var reset = Btn("규칙 되돌리기"); var conf = Btn("충돌 찾기"); var left = Btn("남은 규칙");
            tools.Controls.AddRange(new Control[] { refresh, open, copy, allow, block, setp, stop, check, reset, conf, left });

            NowApps.Snapshot snap = null; var traffic = new Traffic(); DateTime rulesAt = DateTime.MinValue; bool loading = false, again = false, first = true;
            List<Conflict> conflicts = new List<Conflict>(); List<Leftover> leftovers = new List<Leftover>();

            NowPort Port() => list.SelectedRows.FirstOrDefault()?.Tag as NowPort;
            NowApp App() => list.SelectedRows.FirstOrDefault()?.Tag is NowApp a ? a : Port()?.App;
            string Amount(NowPort p)
            {
                if (p.Udp || !p.Rate.Known || p.Clients.Count == 0 && p.Rate.In + p.Rate.Out == 0) return "";
                return p.Rate.InPerSec + p.Rate.OutPerSec >= 1 ? $"↓ {Kit.Size(p.Rate.InPerSec)}/s  ↑ {Kit.Size(p.Rate.OutPerSec)}/s" : $"↓ {Kit.Size(p.Rate.In)}  ↑ {Kit.Size(p.Rate.Out)}";
            }
            void Buttons()
            {
                var p = Port(); var a = App(); bool on = p != null && p.Pid > 0;
                open.Enabled = p != null && NowApps.OpenUrl(p) != null; copy.Enabled = on; allow.Enabled = block.Enabled = check.Enabled = on;
                setp.Enabled = p != null && NowApps.CanSetPort(p); stop.Enabled = p != null && NowApps.CanStop(p); reset.Enabled = a != null;
            }
            void Detail()
            {
                var p = Port(); var a = App(); Buttons();
                if (snap == null) { detail.Text = ""; return; }
                if (p == null) { detail.Text = a == null ? I18n.T("포트를 고르면 누가 접속할 수 있는지와 그 까닭이 여기에 나옵니다.") : a.Exe + (a.Installed ? "" : "\n" + I18n.T("설치하지 않고 실행한 앱입니다 (포터블)")); return; }
                var who = p.Clients.GroupBy(c => c.RemoteIp.ToString()).Select(g => { int w = NowApps.Where(g.First(), snap.Net); string n = _demo || w == 0 ? "" : Rdns.Name(g.First().RemoteIp); return (w == 0 ? I18n.T("이 PC") : (n == "" ? g.Key : n + " (" + g.Key + ")") + (w == 2 ? " · " + I18n.T("인터넷") : "")); }).Distinct().ToList();
                detail.Text = I18n.T("이 PC") + " — " + I18n.T("열림") + "  ·  " + p.Families + "  ·  " + string.Join(", ", p.Listen.Select(e => e.Local))
                    + "\n" + I18n.T("집 네트워크") + " — " + NowApps.ReachText(p.Home) + ". " + p.HomeWhy
                    + "\n" + I18n.T("인터넷") + " — " + NowApps.ReachText(p.Internet) + ". " + p.NetWhy
                    + "\n" + I18n.T("접속 중") + " — " + (p.Udp ? I18n.T("UDP 는 누가 접속했는지 Windows 가 알려 주지 않습니다") : who.Count == 0 ? I18n.T("없음") : string.Join(", ", who.Take(6)) + (who.Count > 6 ? " …" : ""))
                    + (p.Rate.Known && !p.Udp && p.Rate.In + p.Rate.Out > 0 ? "  ·  " + I18n.F("이 화면을 연 뒤 받음 {0} · 보냄 {1}", Kit.Size(p.Rate.In), Kit.Size(p.Rate.Out)) : "")
                    + "\n" + p.Exe + "  (PID " + p.Pid + ")";
            }
            void Fill()
            {
                var rows = new List<TRow>();
                foreach (var a in snap.Apps.Where(a => a.Ports.Count > 0 || a.Wishes.Count > 0))
                {
                    rows.Add(new TRow(a, a.Name + (a.Version == "" ? "" : "  " + a.Version), a.Installed ? "" : I18n.T("포터블")) { Header = true });
                    foreach (var p in a.Ports)
                    {
                        string who = NowApps.ClientsText(p, snap.Net);
                        var row = new TRow(p, "    " + (p.Purpose != "" ? p.Purpose : p.Exe.Equals(a.Exe, StringComparison.OrdinalIgnoreCase) ? I18n.T("(앱이 용도를 알리지 않음)") : Path.GetFileName(p.Exe)), p.Proto + " " + p.Port, p.PcOnly ? I18n.T("이 PC 만") : NowApps.ReachText(p.Home), p.PcOnly ? "—" : NowApps.ReachText(p.Internet), who, Amount(p), NowApps.Address(p, snap.Net));
                        if (p.Internet == Reach.Yes) row.Fore = t.Warn;
                        rows.Add(row);
                    }
                    foreach (var w in a.Wishes)
                        rows.Add(new TRow(w, "    " + (w.Purpose != "" ? w.Purpose : I18n.T("(앱이 용도를 알리지 않음)")), w.Proto + " " + w.Port, I18n.T("열지 못함"), "—", "", "", "") { Fore = t.Warn });
                }
                var quiet = snap.Apps.Where(a => a.Ports.Count == 0 && a.Wishes.Count == 0).ToList();
                if (quiet.Count > 0) rows.Add(new TRow(null, I18n.F("받는 포트가 없는 앱 {0}개", quiet.Count)) { Header = true });
                foreach (var a in quiet) rows.Add(new TRow(a, "    " + a.Name + (a.Version == "" ? "" : "  " + a.Version), "", a.Running ? I18n.T("켜져 있음") : I18n.T("꺼져 있음")) { Fore = t.SubText });
                var was = App();
                list.SetRows(rows);
                var last = list.Columns[6]; last.Width = Math.Max(T.Dpi(140), list.ClientSize.Width - list.Columns.Cast<ColumnHeader>().Take(6).Sum(c => c.Width) - 1);   // 세로 막대가 생긴 만큼 줄임
                // 처음에는 첫 포트, 고른 포트가 사라졌으면(번호를 바꿈) 같은 앱의 포트를 고름
                if (list.SelectedIndices.Count == 0 && (first || was != null)) { first = false; int k = rows.FindIndex(r => r.Tag is NowPort p && (was == null || p.App.Equals(was))); if (k < 0 && was != null) k = rows.FindIndex(r => was.Equals(r.Tag)); if (k >= 0) list.SelectedIndices.Add(k); }
                int bad = conflicts.Count(c => c.Serious);
                conf.Text = conflicts.Count == 0 ? I18n.T("충돌 찾기") : I18n.F("충돌 {0}", conflicts.Count); conf.Fit();
                left.Text = leftovers.Count == 0 ? I18n.T("남은 규칙") : I18n.F("남은 규칙 {0}", leftovers.Count); left.Fit();
                var act = NowApps.Active(snap).FirstOrDefault();
                status.Text = snap.RuleError != null ? I18n.T("방화벽 정보를 읽지 못했습니다: ") + snap.RuleError
                    : I18n.F("앱 {0}개 · 포트 {1}개", snap.Apps.Count, snap.Ports.Count()) + (act == null ? "" : "   ·   " + I18n.F("지금 네트워크 '{0}' 프로필", act.Name)) + (bad > 0 ? "   ·   " + I18n.F("부딪히는 포트 {0}", bad) : "")
                        + (src.CanEdit ? "" : "   ·   " + I18n.T("오간 양과 규칙 바꾸기는 관리자 권한에서")) + (src.Simulated && !_demo ? "   ·   " + I18n.T("시험용 가짜 방화벽") : "");
                status.ForeColor = bad > 0 ? t.Warn : t.SubText;
                Detail();
            }
            async void Load(bool full = true)
            {
                if (loading) { again |= full; return; }   // 읽는 도중에 바꿨으면 끝난 뒤 규칙까지 다시 읽음
                loading = true; if (full) { refresh.Enabled = false; if (snap == null) status.Text = I18n.T("읽는 중…"); }
                bool rules = full || snap == null || (DateTime.Now - rulesAt).TotalSeconds > 30;
                try
                {
                    var r = await Task.Run(() => { var s = NowApps.Read(src, rules ? null : snap, traffic); NowApps.Remember(s, src); return (s, NowApps.Conflicts(s, src), NowApps.Leftovers(s, src)); });
                    snap = r.Item1; conflicts = r.Item2; leftovers = r.Item3; if (rules) rulesAt = DateTime.Now;
                }
                catch (Exception ex) { loading = again = false; if (!list.IsDisposed) { refresh.Enabled = true; status.Text = ex.GetBaseException().Message; } return; }
                loading = false;
                if (list.IsDisposed) return;
                refresh.Enabled = true; Fill();
                if (again) { again = false; Load(); }
            }
            bool Do(FwPlan plan, string what)
            {
                // 원격 접속이 끊길 만한 일이면 한 번 더 보여 주고, 30초 안에 확인하지 않으면 되돌림
                if (!_demo && src.CanEdit) try { if (Guard.Danger(Guard.Check(plan.ToSet(I18n.T(what)), src))) { var set = plan.ToSet(I18n.T(what)); bool did = Change(set, "", plan.Notes, "실행", true, run: () => NowApps.Apply(plan, src, set)); Load(); return did; } } catch (Exception ex) { Kit.Log("살펴보기 실패: " + ex.Message); }
                if (!src.CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return false; }
                try { NowApps.Apply(plan, src); Load(); return true; }
                catch (Exception ex) { Kit.Log(what + " 실패: " + ex.GetBaseException().Message); Dialogs.Error(this, I18n.T("규칙을 바꾸지 못해 처음대로 되돌렸습니다") + " — " + ex.GetBaseException().Message); Load(); return false; }
            }
            async void Ask(string doing, Func<string> work, string ok)
            {
                foreach (Control c in tools.Controls) c.Enabled = false; status.Text = doing;
                string err; try { err = _demo ? null : await Task.Run(work); } catch (Exception ex) { err = ex.GetBaseException().Message; }
                if (list.IsDisposed) return;
                foreach (Control c in tools.Controls) c.Enabled = true; Buttons();
                if (err != null) Dialogs.Error(this, err); else Banner(ok, ("닫기", () => Banner(null), false));
                Load();
            }
            void ChangePort(NowPort p, int suggest)
            {
                if (p == null) return;
                string v = Dialogs.Input(this, I18n.F("{0} 의 {1} {2} 포트를 몇 번으로 바꿀까요? 앱이 스스로 바꾸며, 이 포트로 접속하던 기기는 새 번호로 다시 접속해야 합니다.", p.App.Name, p.Proto, p.Port), suggest > 0 ? suggest.ToString() : "", I18n.T("포트 바꾸기"));
                if (v == null) return;
                int.TryParse(v.Trim(), out int n); var why = NowApps.WhyNotPort(p.Udp, n, snap, src);
                if (why != null) { Dialogs.Info(this, why); return; }
                Ask(I18n.T("앱에게 부탁하는 중…"), () => NowApps.SetPort(p, n, snap, src), I18n.F("{0} 의 포트를 {1} 번으로 바꿨습니다.", p.App.Name, n));
            }

            refresh.Click += (s, e) => Load();
            open.Click += (s, e) => OpenWeb(Port());
            copy.Click += (s, e) => CopyAddress(Port());
            void OpenWeb(NowPort p) { var u = p == null ? null : NowApps.OpenUrl(p); if (u != null && !_demo) Kit.Open(u); }   // 탐색기를 거쳐 브라우저가 관리자 권한을 물려받지 않게
            void CopyAddress(NowPort p) { if (p == null) return; string a = NowApps.Address(p, snap.Net); try { Clipboard.SetText(a); status.Text = I18n.F("복사했습니다: {0}", a); } catch { } }
            void Allow(NowPort p) { if (p != null) { var plan = AllowDialog(p, snap); if (plan != null) Do(plan, "Now 앱 포트 허용"); } }
            void Block(NowPort p)
            {
                if (p == null) return; var plan = NowApps.PlanBlock(p, snap);
                if (Dialogs.Confirm(this, I18n.F("다른 기기가 {0} 의 {1} {2} 포트에 접속하지 못하게 방화벽으로 막습니다. 앱은 계속 켜져 있고, 이 PC 안에서는 그대로 쓸 수 있습니다.", p.App.Name, p.Proto, p.Port) + "\n\n" + string.Join("\n", plan.Lines()) + (plan.Notes.Count == 0 ? "" : "\n\n" + string.Join("\n", plan.Notes)), "차단", "취소", true)) Do(plan, "Now 앱 포트 차단");
            }
            void StopApp(NowPort p) { if (p != null && Dialogs.Confirm(this, I18n.F("{0} 에게 받는 일을 멈추라고 합니다. 지금 접속한 기기는 끊깁니다.", p.App.Name), "멈추기", "취소", true)) Ask(I18n.T("앱에게 부탁하는 중…"), () => NowApps.Stop(p, src), I18n.F("{0} 의 {1} 번 포트를 닫았습니다.", p.App.Name, p.Port)); }
            async void CheckPort(NowPort p)
            {
                if (p == null) return; check.Enabled = false; status.Text = I18n.T("접속해 보는 중…");
                var steps = _demo ? DemoSteps(p) : await Task.Run(() => NowApps.Check(p, snap));
                if (list.IsDisposed) return; Fill(); ShowSteps(p, steps, snap);
            }
            void Reset(NowApp a)
            {
                if (a == null) return; var plan = NowApps.PlanReset(a, snap, src);
                if (plan.Empty) { Dialogs.Info(this, I18n.F("이 화면에서 바꾼 {0} 규칙이 없습니다.", a.Name)); return; }
                if (Dialogs.Confirm(this, I18n.F("이 화면이 만든 {0} 규칙을 지우고, 꺼 두었던 규칙을 다시 켭니다.", a.Name) + "\n\n" + string.Join("\n", plan.Lines()), "되돌리기")) Do(plan, "Now 앱 규칙 되돌리기");
            }
            allow.Click += (s, e) => Allow(Port()); block.Click += (s, e) => Block(Port()); setp.Click += (s, e) => { var p = Port(); if (p != null) ChangePort(p, NowApps.FreePort(p.Udp, p.Port, snap, src)); };
            stop.Click += (s, e) => StopApp(Port()); check.Click += (s, e) => CheckPort(Port()); reset.Click += (s, e) => Reset(App());
            conf.Click += (s, e) => { if (snap == null) return; var c = ConflictDialog(conflicts); if (c != null) ChangePort(c.Wish ?? c.App.Ports.FirstOrDefault(p => p.Port == c.Port && p.Udp == c.Udp), c.Free); };
            left.Click += (s, e) => { if (snap == null) return; var l = LeftoverDialog(leftovers); if (l != null && l.Count > 0) Do(new FwPlan { Remove = l.Select(x => x.Rule).ToList() }, "남은 규칙 지우기"); };
            list.SelectedIndexChanged += (s, e) => Detail();
            list.RowActivated += row => { if (row.Tag is NowPort p) { if (NowApps.OpenUrl(p) != null) OpenWeb(p); else if (p.Listen.Count > 0) CheckPort(p); } };
            list.RowMenu = row =>
            {
                var p = row.Tag as NowPort; var a = row.Tag as NowApp ?? p?.App; if (a == null) return null;
                var m = new ContextMenuStrip();
                void It(string text, Action act, bool on = true) { var i = m.Items.Add(I18n.T(text)); i.Enabled = on; i.Click += (s, e) => act(); }
                if (p != null)
                {
                    bool live = p.Listen.Count > 0;
                    It("웹으로 열기", () => OpenWeb(p), NowApps.OpenUrl(p) != null && live); It("주소 복사", () => CopyAddress(p), live); m.Items.Add(new ToolStripSeparator());
                    It("허용", () => Allow(p), live); It("차단", () => Block(p), live); It("포트 바꾸기", () => ChangePort(p, NowApps.FreePort(p.Udp, p.Port, snap, src)), NowApps.CanSetPort(p)); It("앱에서 닫기", () => StopApp(p), live && NowApps.CanStop(p));
                    It("접속 확인", () => CheckPort(p), live); m.Items.Add(new ToolStripSeparator());
                }
                It("규칙 되돌리기", () => Reset(a)); It("규칙 보기", () => { _ruleFilterApp = Path.GetFileName(p?.Exe ?? a.Exe); ShowPage("rules"); }); It("위치 열기", () => Kit.Reveal(p?.Exe ?? a.Exe), File.Exists(p?.Exe ?? a.Exe));
                return m;
            };
            var timer = new Timer { Interval = 5000 };
            timer.Tick += (s, e) => { if (!list.IsDisposed && Page == "apps" && WindowState != FormWindowState.Minimized) Load(false); };
            if (!_demo) timer.Start();
            page.Disposed += (s, e) => timer.Dispose();
            Buttons(); Load();
            // 공유기의 포트 전달 목록은 몇 초 걸려 뒤에서 읽고, 오면 다시 그림 (읽기만)
            if (src is RealSource real && !DevShot.On) Task.Run(() => { if (real.AskRouter(10000) && IsHandleCreated && !IsDisposed) try { BeginInvoke(new Action(() => { if (!list.IsDisposed) Load(false); })); } catch { } });
            return page;
        }

        /// <summary>누구에게 · 어느 네트워크에서 열지 고르고, 바뀔 규칙을 보여 줌. 취소하면 null</summary>
        FwPlan AllowDialog(NowPort p, NowApps.Snapshot s)
        {
            FwPlan plan = null;
            int r = Dialogs.Custom(this, I18n.T("포트 허용"), I18n.F("{0} 의 {1} {2} 포트에 접속할 수 있는 기기를 고르세요.", p.App.Name, p.Proto, p.Port), new[] { I18n.T("허용"), I18n.T("취소") }, b =>
            {
                var who = new TSegment(I18n.T("같은 네트워크만 (권장)"), I18n.T("어디서나 · 인터넷 포함")) { SelectedIndex = 0 };
                b.Body.Controls.Add(L.Text(I18n.T("접속할 수 있는 기기"), true)); b.Body.Controls.Add(who);
                var prof = Fw.ProfileTypes.Select(x => new TCheck(Fw.ProfileName(x)) { Checked = x == 2 }).ToArray();
                b.Body.Controls.Add(L.Text(I18n.T("이 PC 가 연결된 네트워크 종류 (집은 보통 '개인')"), true)); b.Body.Controls.Add(L.Row(prof));
                b.Body.Controls.Add(L.Text(I18n.T("바뀌는 규칙"), true));
                var pre = new Label { AutoSize = true, MaximumSize = new Size(T.Dpi(590), 0), Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(8)), ForeColor = T.Cur.Text, BackColor = Color.Transparent, UseMnemonic = false };
                b.Body.Controls.Add(pre);
                int Mask() { int m = 0; for (int i = 0; i < 3; i++) if (prof[i].Checked) m |= Fw.ProfileTypes[i]; return m; }
                void Show() { plan = Mask() == 0 ? null : NowApps.PlanAllow(p, s, Mask(), who.SelectedIndex == 1); pre.Text = plan == null ? I18n.T("프로필을 하나 이상 고르세요.") : string.Join("\n", plan.Lines().Concat(plan.Notes.Select(x => "※ " + x))); if (b.IsHandleCreated) b.FitHeight(); }
                who.SelectedIndexChanged += (o, e) => Show(); foreach (var c in prof) c.CheckedChanged += (o, e) => Show(); Show();
                b.CanClose = res =>
                {
                    if (res != 0) return true;
                    if (plan == null) { Dialogs.Info(b, "프로필을 하나 이상 고르세요."); return false; }
                    return who.SelectedIndex == 0 || Dialogs.Confirm(b, I18n.F("집 밖에서 오는 접속도 방화벽이 들여보냅니다. 공유기가 이 포트를 넘겨 주면 인터넷의 누구나 {0} 에 접속을 시도할 수 있습니다. 암호를 걸어 두었는지 먼저 확인하세요.", p.App.Name), "그래도 열기", "취소", true);
                };
            }, 640);
            return r == 0 ? plan : null;
        }

        void ShowSteps(NowPort p, List<NowApps.Step> steps, NowApps.Snapshot s) => Dialogs.Custom(this, I18n.T("접속 확인"), I18n.F("{0} · {1} {2}", p.App.Name, p.Proto, p.Port), new[] { I18n.T("닫기") }, b =>
        {
            foreach (var x in steps) b.Body.Controls.Add(L.Color_((x.State == 1 ? "✓  " : x.State == 0 ? "✕  " : "·  ") + x.Text, x.State == 0 ? T.Cur.Warn : T.Cur.Text));
            b.Body.Controls.Add(L.Text(I18n.T("이 PC 안에서만 확인한 결과입니다.") + (p.PcOnly || p.Home == Reach.No ? "" : " " + I18n.F("확실히 하려면 같은 Wi-Fi 의 휴대폰에서 {0} 에 접속해 보세요.", NowApps.Address(p, s.Net))), true));
        }, 640);

        /// <summary>충돌 목록. 빈 포트로 바꾸기를 누르면 그 항목을 돌려줌</summary>
        Conflict ConflictDialog(List<Conflict> l)
        {
            if (l.Count == 0) { Dialogs.Info(this, "부딪히는 포트가 없습니다. 같은 포트를 쓰려는 앱, 다른 프로그램이 차지한 포트, Windows 가 미리 잡아 둔 범위(Hyper-V · WSL 등)를 확인했습니다."); return null; }
            Conflict pick = null;
            Dialogs.Custom(this, I18n.T("부딪히는 포트"), "", new[] { I18n.T("닫기") }, b =>
            {
                foreach (var c in l.Take(8))
                {
                    b.Body.Controls.Add(L.Color_(c.Text, c.Serious ? T.Cur.Warn : T.Cur.Text));
                    var p = c.Wish ?? c.App.Ports.FirstOrDefault(x => x.Port == c.Port && x.Udp == c.Udp);
                    if (c.Free > 0 && p != null && NowApps.CanSetPort(p)) { var go = Btn(I18n.F("비어 있는 {0} 번으로 바꾸기", c.Free)); go.Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(12)); var x = c; go.Click += (s, e) => { pick = x; b.Close(); }; b.Body.Controls.Add(go); }
                    else { var n = L.Text(c.Free > 0 ? I18n.F("비어 있는 포트: {0}", c.Free) + " · " + I18n.T("앱 설정에서 바꾸세요.") : "", true); n.Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(12)); b.Body.Controls.Add(n); }
                }
            }, 640);
            return pick;
        }

        List<Leftover> LeftoverDialog(List<Leftover> l)
        {
            if (l.Count == 0) { Dialogs.Info(this, "지운 앱이 남긴 규칙이 없습니다."); return null; }
            TList list = null;
            int r = Dialogs.Custom(this, I18n.T("지운 앱이 남긴 규칙"), I18n.T("프로그램 파일이 이제 없는 규칙입니다. 지울 것을 고르세요. 확실하지 않은 것은 표시를 꺼 두었습니다."), new[] { I18n.T("고른 규칙 지우기"), I18n.T("취소") }, b =>
            {
                list = new TList { Checkable = true, Size = new Size(T.Dpi(796), T.Dpi(260)) };
                list.Col("규칙", 230).Col("프로그램", 320).Col("까닭", 200); list.SetRowHeight(26);
                list.SetRows(l.Select(x => new TRow(x, x.Rule.Name, x.Rule.App, x.Why) { Checked = x.Sure }));
                b.Body.Controls.Add(list);
            }, 840);
            return r == 0 ? list.CheckedRows.Select(x => (Leftover)x.Tag).ToList() : null;
        }

        // ── 시연 화면 (예시 값) ──
        static void DemoApps()
        {
            NowApps.Demo = true;
            const string snc = @"C:\Program Files\SyncPier\SyncPier.exe", rem = @"C:\Program Files\FarHand\FarHand.exe", shr = @"D:\Portable\PassOver\PassOver.exe";
            var d = new MemSource { Profs = _dProfiles ?? new List<FwProfile>(), There = f => f.IndexOf("TapCare", StringComparison.OrdinalIgnoreCase) < 0 };
            foreach (int x in Fw.ProfileTypes) d.Profs.Add(new FwProfile { Type = x, Name = Fw.ProfileName(x), Enabled = true, InboundBlock = true, Current = x == 2 });
            d.Pc = new NetInfo { Lan = "192.168.0.10", Own = new List<string> { "192.168.0.10" }, Profile = 2 };
            d.Inst.Add(("SyncPier", @"C:\Program Files\SyncPier", snc, "1.6.0")); d.Inst.Add(("FarHand", @"C:\Program Files\FarHand", rem, "1.4.0")); d.Inst.Add(("MemUp", @"C:\Program Files\MemUp", @"C:\Program Files\MemUp\MemUp.exe", "1.5.0"));
            d.Procs.AddRange(new[] { (4120, snc), (5200, rem), (6100, shr) });
            PortEntry P(string proto, string ip, int port, int pid, string name, string rip = null, int rport = 0) => new PortEntry { Proto = proto, LocalIp = IPAddress.Parse(ip), LocalPort = port, Pid = pid, Process = name, State = rip != null ? "ESTABLISHED" : proto.StartsWith("UDP") ? "" : "LISTEN", RemoteIp = rip == null ? null : IPAddress.Parse(rip), RemotePort = rport };
            d.Entries.AddRange(new[] { P("TCP", "0.0.0.0", 8080, 4120, "SyncPier"), P("TCPv6", "::", 8080, 4120, "SyncPier"), P("TCP", "0.0.0.0", 2121, 4120, "SyncPier"), P("TCP", "192.168.0.10", 8080, 4120, "SyncPier", "192.168.0.21", 50111), P("TCP", "192.168.0.10", 8080, 4120, "SyncPier", "192.168.0.34", 50222),
                P("UDP", "0.0.0.0", 45454, 5200, "FarHand"), P("TCP", "0.0.0.0", 9400, 7700, "node"), P("TCP", "127.0.0.1", 5757, 6100, "PassOver"), P("TCP", "127.0.0.1", 5757, 6100, "PassOver", "127.0.0.1", 50333), P("TCP", "0.0.0.0", 5758, 6100, "PassOver") });
            FwRule R(string n, bool allow, string app, int proto, string ports, int prof, string remote) => new FwRule { Name = n, Allow = allow, App = app, Protocol = proto, LocalPorts = ports, Profiles = prof, RemoteAddresses = remote };
            d.RuleList.AddRange(new[] { R("SyncPier", true, snc, 6, "8080", 2, "LocalSubnet"), R("SyncPier FTP", true, snc, 6, "2121", 0x7FFFFFFF, "*"), R("FarHand", true, rem, 17, "45454", 3, "*"), R("TapCare", true, @"C:\Program Files\NAMU.LABS\TapCare\TapCare.exe", 6, "9300", 2, "*") });
            d.Maps = new List<Mapping> { new Mapping { External = 2121, Internal = 2121, Client = "192.168.0.10" } };
            d.Notes.Add(new PortApp { Id = "sncnow", Name = "SyncPier", Pid = 4120, Exe = snc, SetPort = "set port {port}", Stop = "stop", Ports = { new PortInfo { Port = 8080, Purpose = "웹 · 파일 서버", PurposeEn = "Web and file server", WebPath = "/" }, new PortInfo { Port = 2121, Purpose = "FTP", PurposeEn = "FTP" } } });
            d.Notes.Add(new PortApp { Id = "remotenow", Name = "FarHand", Pid = 5200, Exe = rem, SetPort = "port {port}", Ports = { new PortInfo { Port = 9400, Purpose = "휴대폰 연결", PurposeEn = "Phone connection" }, new PortInfo { Port = 45454, Proto = "udp", Purpose = "기기 찾기", PurposeEn = "Device discovery" } } });
            d.Notes.Add(new PortApp { Id = "sharenow", Name = "PassOver", Pid = 6100, Exe = shr, Ports = { new PortInfo { Port = 5758, Purpose = "파일 받기", PurposeEn = "Receiving files" }, new PortInfo { Port = 5757, Scope = "pc", Purpose = "명령줄 연결", PurposeEn = "Command line link" } } });
            NowApps.Src = d; DemoToday(d);
        }
        static List<NowApps.Step> DemoSteps(NowPort p) => new List<NowApps.Step> { new NowApps.Step { State = 1, Text = I18n.F("{0} 이(가) {1} {2} 포트를 받고 있습니다 ({3})", p.App.Name, p.Proto, p.Port, p.Families) }, new NowApps.Step { State = 1, Text = I18n.F("이 PC 에서 {0}:{1} 접속", "127.0.0.1", p.Port) }, new NowApps.Step { State = 1, Text = I18n.F("집 네트워크 주소 {0}:{1} 로 접속", "192.168.0.10", p.Port) }, new NowApps.Step { State = 1, Text = I18n.T("집 네트워크의 다른 기기") + " — " + p.HomeWhy }, new NowApps.Step { State = p.Internet == Reach.Yes ? 1 : p.Internet == Reach.No ? 0 : -1, Text = I18n.T("인터넷") + " — " + p.NetWhy } };
        IEnumerable<KeyValuePair<string, Action>> AppDialogs()
        {
            var s = NowApps.Read(NowApps.Src); var p = s.Ports.First(x => x.Port == 2121);
            yield return new KeyValuePair<string, Action>("allow", () => AllowDialog(p, s));
            yield return new KeyValuePair<string, Action>("check", () => ShowSteps(p, DemoSteps(p), s));
            yield return new KeyValuePair<string, Action>("conflicts", () => ConflictDialog(NowApps.Conflicts(s, NowApps.Src)));
            yield return new KeyValuePair<string, Action>("leftovers", () => LeftoverDialog(NowApps.Leftovers(s, NowApps.Src)));
        }
    }
}
