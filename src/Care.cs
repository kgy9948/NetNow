// 바꾸기 전에 보여 주는 창 · 30초 확인 · 지금 상황(묶음 · 잠깐만 허용) · 바꾼 기록 · 이유 적기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace NetNow
{
    public sealed partial class MainForm
    {
        static INowSource Src => NowApps.Src;

        // ═══════════ 바꾸기 ═══════════
        /// <summary>무엇이 바뀌는지 · 끊기는 것이 있는지 보여 주고, 이유를 받아 실행. 했으면 true</summary>
        /// <param name="quiet">사용자가 방금 그 값을 직접 적은 일 (규칙 만들기 창 등): 위험이 없으면 묻지 않고 바로</param>
        internal bool Change(ChangeSet set, string intro, List<string> notes = null, string yes = "실행", bool danger = false, bool quiet = false, Action run = null, IWin32Window owner = null)
        {
            var o = owner ?? this;
            if (!CanEdit) { Dialogs.Error(o, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return false; }
            if (set.Items.Count == 0) { Dialogs.Info(o, I18n.T("바꿀 것이 없습니다.") + (notes?.Count > 0 ? "\n\n" + string.Join("\n", notes.Select(x => "※ " + x)) : "")); return false; }
            var src = Src; List<Risk> risks = null; bool done = false, busy = false; string err = null;
            if (quiet && !_demo)
            {
                UseWaitCursor = true; Cursor.Current = Cursors.WaitCursor;
                try { risks = Guard.Check(set, src); if (risks.Count == 0) { Changes.Commit(set, src); AfterChange(set); return true; } }
                catch (Exception ex) { Fail(set, ex, o); return false; } finally { UseWaitCursor = false; }
            }
            Dialogs.Custom(o, I18n.T(set.Title), I18n.T(intro), new[] { I18n.T(yes), I18n.T("취소") }, b =>
            {
                if (string.IsNullOrEmpty(intro)) b.Body.Controls[0].Visible = false;
                var lines = set.Lines(); b.Body.Controls.Add(L.Text(I18n.F("바뀌는 것 {0}개", lines.Count), true));
                b.Body.Controls.Add(Plain(string.Join("\n", lines.Take(10)) + (lines.Count > 10 ? "\n" + I18n.F("(외 {0}개)", lines.Count - 10) : "")));
                if (notes?.Count > 0) b.Body.Controls.Add(Plain(string.Join("\n", notes.Distinct().Take(6).Select(x => "※ " + x)), T.Cur.SubText));
                var risk = Plain(I18n.T("끊기는 것이 없는지 살펴보는 중…"), T.Cur.SubText); b.Body.Controls.Add(risk);
                var sure = new TCheck("끊겨도 괜찮습니다 (바꾼 뒤 30초 안에 확인하지 않으면 저절로 되돌립니다)") { Visible = false }; b.Body.Controls.Add(sure);
                b.Body.Controls.Add(L.Text("왜 바꾸나요? (비워 두어도 됩니다 · 나중에 규칙 목록에서 보입니다)", true));
                var why = new TInput(560) { Text = set.Why }; why.Box.MaxLength = 300; b.Body.Controls.Add(why);
                void Show()
                {
                    var l = risks ?? new List<Risk>(); risk.Text = l.Count == 0 ? I18n.T("✓ 원격 접속과 인터넷 연결에 필요한 길은 그대로입니다.") : string.Join("\n", l.Take(6).Select(x => (x.Level >= 2 ? "⚠ " : "※ ") + x.Text));
                    risk.ForeColor = l.Count == 0 ? T.Cur.SubText : T.Cur.Warn; sure.Visible = Guard.Danger(l); if (b.IsHandleCreated) b.FitHeight();
                }
                if (risks != null) Show();
                else if (_demo) { risks = _demoRisks ?? new List<Risk>(); Show(); }
                else b.Shown += async (s, e) => { List<Risk> r; try { r = await Task.Run(() => Guard.Check(set, src)); } catch (Exception ex) { r = new List<Risk> { new Risk { Level = 2, Text = ex.GetBaseException().Message } }; } if (b.IsDisposed) return; risks = r; Show(); };
                b.CanClose = res =>
                {
                    if (res != 0) return !busy; if (busy) return false;
                    if (risks == null) return false;                                                    // 아직 살펴보는 중
                    if (Guard.Danger(risks) && !sure.Checked) { Dialogs.Info(b, "위의 경고를 읽고 '끊겨도 괜찮습니다'를 켜야 실행할 수 있습니다."); return false; }
                    set.Why = why.Text.Trim(); if (_demo) { done = true; return true; }
                    busy = true; b.Body.Enabled = false; bool trial = Guard.Danger(risks);
                    Task.Run(() => { try { if (trial) Changes.CommitTrial(set, src, run); else if (run != null) run(); else Changes.Commit(set, src); } catch (Exception ex) { Kit.Log("바꾸기 실패: " + ex.GetBaseException().Message); err = ex.Message; } })
                        .ContinueWith(t => { busy = false; done = err == null; if (!b.IsDisposed) { b.Result = done ? 0 : 1; b.Close(); } }, TaskScheduler.FromCurrentSynchronizationContext());
                    return false;
                };
                b.FormClosing += (s, e) => { if (busy) e.Cancel = true; };
            }, 660);
            if (err != null) { Dialogs.Error(o, I18n.T("바꾸지 못해 처음대로 되돌렸습니다") + " — " + err); return false; }
            if (!done || _demo) return done;
            if (Guard.Danger(risks) && !Keep(set, o)) return true;    // 되돌렸어도 화면은 다시 읽어야 함
            AfterChange(set); return true;
        }
        static List<Risk> _demoRisks;
        void Fail(ChangeSet set, Exception ex, IWin32Window o) { Kit.Log("바꾸기 실패: " + set.Title + " — " + ex.GetBaseException().Message); Dialogs.Error(o, I18n.T("바꾸지 못해 처음대로 되돌렸습니다") + " — " + ex.GetBaseException().Message); }
        static Label Plain(string s, Color? c = null) => new Label { Text = s, AutoSize = true, MaximumSize = new Size(T.Dpi(610), 0), Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(8)), ForeColor = c ?? T.Cur.Text, BackColor = Color.Transparent, UseMnemonic = false };

        void AfterChange(ChangeSet set)
        {
            if (_demo || set.Items.Count == 0) return; bool own = set.Kind.StartsWith("temp:") || set.Kind.StartsWith("situation:");
            Banner(set.Title, (own ? "지금 끝내기" : "되돌리기", () => { Banner(null); UndoSet(set); }, false), ("닫기", () => Banner(null), false));
        }
        void UndoSet(ChangeSet s)
        {
            if (s.Kind.StartsWith("temp:") || s.Kind.StartsWith("situation:")) { if (Try(() => Changes.Undo(s, Src), "되돌리기")) RefreshPage(); return; }
            var notes = new List<string>(); ChangeSet u = null;
            if (!Try(() => u = Changes.PlanUndo(s, Src.Rules(), notes), "되돌리기")) return;
            if (Change(u, I18n.F("{0} 에 바꾼 것을 되돌립니다.", s.Time.ToString("g")), notes, "되돌리기", run: () => { Changes.Commit(u, Src); Changes.MarkUndone(s.Id, Src); })) RefreshPage();
        }

        /// <summary>바꾼 뒤 30초: '그대로 둠'을 누르지 않으면 되돌림. 남겼으면 true</summary>
        bool Keep(ChangeSet set, IWin32Window o)
        {
            int left = Changes.TrialSec; Label n = null; string Text_() => I18n.F("{0}초 뒤에 저절로 되돌립니다. 원격으로 보고 있다면 화면이 계속 움직이는지 확인하세요.", left);
            int r = Dialogs.Custom(o, "연결이 살아 있나요?", I18n.F("'{0}' 을(를) 실행했습니다.", set.Title), new[] { I18n.T("그대로 둠"), I18n.T("되돌리기") }, b =>
            {
                n = Plain(Text_()); b.Body.Controls.Add(n);
                var t = new Timer { Interval = 1000 }; t.Tick += (s, e) => { if (--left <= 0) { t.Stop(); b.Result = -1; b.Close(); } else n.Text = Text_(); }; b.Shown += (s, e) => t.Start(); b.FormClosed += (s, e) => t.Dispose();
            }, 520);
            try { if (r == 0) { Changes.KeepTrial(Src); return true; } Changes.TrialSweep(Src, true); Banner(I18n.F("되돌렸습니다: {0}", set.Title), ("닫기", () => Banner(null), false)); }
            catch (Exception ex) { Fail(set, ex, o); }
            return false;
        }

        // ═══════════ 돌보기: 시간이 지난 것 닫기 · 도중에 꺼진 것 되돌리기 ═══════════
        static bool _careBusy; static DateTime _deep = DateTime.MinValue;
        /// <summary>10초마다 (값 몇 개만 읽음). 처음 켤 때와 30분마다는 남은 규칙까지 모두 확인</summary>
        async void CareTick()
        {
            if (_careBusy || !CanEdit) return; _careBusy = true; bool deep = (DateTime.Now - _deep).TotalMinutes >= 30; if (deep) _deep = DateTime.Now;
            var said = await Task.Run(() =>
            {
                var l = new List<string>(); void Do(Func<string> f) { try { var s = f(); if (!string.IsNullOrEmpty(s)) l.Add(s); } catch (Exception ex) { Kit.Log("돌보기 실패: " + ex.GetBaseException().Message); } }
                Do(() => Changes.Recover(Src) is string a ? I18n.F("끝내지 못한 일을 되돌렸습니다: {0}", a) : null);
                Do(() => Changes.TrialSweep(Src) is string b ? I18n.F("확인을 받지 못해 되돌렸습니다: {0}", b) : null);
                Do(() => { var c = TempAllow.Sweep(Src, deep); return c.Count > 0 ? I18n.F("닫았습니다: {0}", string.Join(", ", c)) : null; });
                Do(() => Situations.Sweep(Src, deep) is string d ? I18n.F("상황 묶음 '{0}' 이(가) 시간이 지나 끝났습니다.", d) : null);
                return l;
            });
            _careBusy = false; if (IsDisposed || said.Count == 0) return;
            Banner(string.Join("  ", said), ("바꾼 기록", () => { Banner(null); HistoryDialog(); }, false), ("닫기", () => Banner(null), false));
            if (Page == "home") RefreshPage();
        }

        // ═══════════ 상태 화면: 지금 상황 ═══════════
        void BuildCare(FlowLayoutPanel f, List<FwProfile> ps)
        {
            var src = Src; List<Situation> all; SituationOn on; List<TempOpen> temps;
            try { all = Situations.All(src); on = Situations.Now(src); temps = TempAllow.List(src); } catch (Exception ex) { Kit.Log("상황 읽기 실패: " + ex.Message); return; }
            var c = new TCard("지금 상황", "밖이나 게임처럼 잠시 더 닫아 두고 싶을 때 한 번에 바꾸고, 끝나면 평소대로 돌아갑니다.");
            int sel = on == null ? 0 : all.FindIndex(x => x.Id == on.Id) + 1;
            var seg = new TSegment(new[] { I18n.T("평소 (집)") }.Concat(all.Select(x => x.Title)).ToArray()) { SelectedIndex = Math.Max(0, sel) };
            seg.SelectedIndexChanged += (s, e) => { int i = seg.SelectedIndex; BeginInvoke(new Action(() => { if (i == 0) EndSituation(); else StartSituation(all[i - 1]); RefreshPage(); })); };
            var edit = Btn("묶음 고치기"); edit.Click += (s, e) => { if (PickSituation() is Situation x && EditSituation(x)) RefreshPage(); };
            Row(c, "상황", L.Row(seg, edit));
            if (on != null)
            {
                int off = on.Set.Items.Count(x => x.Kind == "disable"), blk = on.Set.Items.Count(x => x.Kind == "add");
                Full(c, Sub(I18n.F("'{0}' 이(가) {1} 부터 켜져 있습니다 — 끈 허용 규칙 {2}개 · 막은 프로그램 {3}개.", on.Name, on.Since.ToString("t"), off, blk) + " " + (on.Until is DateTime u ? I18n.F("{0} 에 평소대로 돌아갑니다.", u.ToString("t")) : I18n.T("'평소 (집)'를 누를 때까지 이어집니다."))
                    + "\n" + I18n.T("그때 FireGuard 가 꺼져 있으면 닫힌 채로 두었다가, 다음에 관리자 권한으로 켤 때 되돌립니다.")));
            }
            else if (ps.Any(p => p.Current && p.Type == 4)) Full(c, Sub("지금은 '공용' 네트워크입니다. 믿을 수 없는 곳이라면 '밖'을 켜 두세요."));
            foreach (var t in temps)
            {
                var x = t; var end = Btn("지금 닫기"); end.Click += (s, e) => { if (Try(() => TempAllow.End(x.Id, src, I18n.T("직접 끝냄")), "닫기")) RefreshPage(); };
                int min = Math.Max(0, (int)Math.Ceiling((t.Until - Clock.Now).TotalMinutes)); Row(c, "잠깐 연 것", L.Row(L.Color_(t.Title, T.Cur.Warn), L.Text(I18n.F("{0}분 남음", min), true), end));
            }
            if (temps.Count > 0) Full(c, Sub("FireGuard 가 꺼져 있어도 시간이 되면 Windows 가 닫고, 그 전에 PC 를 다시 시작하면 그때 닫힙니다."));
            var log = Btn("바꾼 기록"); log.Click += (s, e) => HistoryDialog();
            Row(c, "FireGuard 가 바꾼 것", L.Row(log, L.Text("언제 · 무엇을 · 왜 바꿨는지 보고 되돌립니다.", true)));
            if (!_demo && _radar != null && Radar.TodayOn) { int n = _radar.Known.New().Count; if (n > 0) { var go = Btn("보기"); go.Click += (s, e) => ShowPage("today"); Row(c, "처음 보는 프로그램", L.Row(L.Text(I18n.F("{0}개가 인터넷에 연결했습니다.", n)), go)); } }
            f.Controls.Add(c);
        }
        static List<FwProfile> Profiles_() { try { return Profiles(); } catch { return new List<FwProfile>(); } }

        void EndSituation()
        {
            var on = Situations.Now(Src); if (on == null) return; var notes = new List<string>(); ChangeSet set = null;
            if (_demo || !Try(() => set = Situations.PlanEnd(on, Src.Rules(), notes), "상황 묶음 끝내기")) return;
            if (set.Items.Count == 0) { Try(() => Situations.End(Src, I18n.T("직접 끝냄")), "상황 묶음 끝내기"); return; }
            Change(set, "묶음이 바꾼 것만 평소대로 돌립니다. 그 사이 직접 바꾼 규칙은 그대로 둡니다.", notes, "평소대로", run: () => Situations.End(Src, I18n.T("직접 끝냄")));
        }
        void StartSituation(Situation s)
        {
            if (s.Empty) { if (!EditSituation(s)) return; s = Situations.All(Src).First(x => x.Id == s.Id); if (s.Empty) return; }
            var notes = new List<string>(); ChangeSet set = null; if (!Try(() => set = Situations.Plan(s, Src.Rules(), notes), "상황 묶음 켜기")) return; if (set == null) return;
            var on = Situations.Now(Src); if (on != null) notes.Insert(0, I18n.F("먼저 켜져 있던 '{0}' 을(를) 평소대로 돌린 뒤에 켭니다.", on.Name));
            notes.Add(I18n.T("묶음은 더 닫기만 합니다. FireGuard 가 꺼지거나 PC 를 다시 시작해도 닫힌 채로 남고, 다음에 켤 때 되돌립니다."));
            Change(set, s.Minutes > 0 ? I18n.F("{0} 뒤에 평소대로 돌아갑니다.", Span_(s.Minutes)) : I18n.T("'평소 (집)'를 누를 때까지 이어집니다."), notes, "켜기", run: () => Situations.Start(s, set, s.Minutes, Src));
        }
        static string Span_(int min) => min % 60 == 0 ? I18n.F("{0}시간", min / 60) : I18n.F("{0}분", min);
        Situation PickSituation()
        {
            var all = Situations.All(Src); var names = all.Select(x => x.Title + (x.Empty ? "  — " + I18n.T("아직 고른 것 없음") : "  — " + I18n.F("끌 규칙 {0}개 · 막을 프로그램 {1}개", x.Close.Count, x.Block.Count))).ToList();
            if (all.Count < Situations.Max) names.Add(I18n.T("+ 새 묶음"));
            int i = Dialogs.Pick(this, "어떤 묶음을 고칠까요?", names, 0, "묶음 고치기"); return i < 0 ? null : i < all.Count ? all[i] : new Situation { Id = "s" + Changes.NewId(), Name = "" };
        }

        /// <summary>묶음에 넣을 것 고르기. 저장했으면 true</summary>
        bool EditSituation(Situation s)
        {
            if (Situations.Now(Src)?.Id == s.Id) { Dialogs.Info(this, "켜져 있는 묶음입니다. 먼저 '평소 (집)'로 돌린 뒤에 고치세요."); return false; }
            List<FwRule> cand = null; if (!TryRead(() => cand = Situations.Candidates(Src.Rules()))) return false;
            bool preset = s.Id == "out" || s.Id == "game", custom = !preset; bool fresh = s.Empty; var apps = new List<string>(s.Block);
            foreach (var a in Outgoing()) if (!apps.Contains(a, StringComparer.OrdinalIgnoreCase)) apps.Add(a);
            TInput name = null; TList rl = null, al = null; TCombo len = null; int[] mins = { 0, 60, 120, 180, 300, 480 }; bool del = false;
            var btn = custom && !fresh ? new[] { I18n.T("저장"), I18n.T("취소"), I18n.T("묶음 지우기") } : new[] { I18n.T("저장"), I18n.T("취소") };
            int r = Dialogs.Custom(this, custom ? I18n.T("상황 묶음") : I18n.F("상황 묶음: {0}", s.Title), "이 묶음을 켜면 무엇을 닫을지 고르세요. 지금은 저장만 하고 방화벽은 바꾸지 않습니다.", btn, b =>
            {
                if (custom) { b.Body.Controls.Add(L.Text("이름", true)); name = new TInput(300) { Text = s.Name }; name.Box.MaxLength = 20; b.Body.Controls.Add(name); }
                b.Body.Controls.Add(L.Text("끌 허용 규칙 (다른 기기가 들어오는 길)", true));
                rl = new TList { Checkable = true, Size = new Size(T.Dpi(776), T.Dpi(190)) }; rl.Col("규칙", 250).Col("프로그램", 150).Col("포트", 100).Col("알아 둘 것", 220); rl.SetRowHeight(26);
                var keys = new HashSet<string>(s.Close.Select(x => x.key));
                rl.SetRows(cand.Select(x => { bool rem = Guard.KeepsRemote(x); return new TRow(x, x.Name, x.AppText, x.ProtocolText + " " + x.PortsText, rem ? I18n.T("원격 접속 — 끄면 끊길 수 있음") : "") { Checked = keys.Contains(RuleId.Key(x)) || fresh && s.Id == "out" && !rem, Fore = rem ? T.Cur.Warn : (Color?)null }; })); b.Body.Controls.Add(rl);
                b.Body.Controls.Add(L.Text("막을 프로그램 (밖으로 나가지 못하게 · 오늘 인터넷에 나간 것부터)", true));
                al = new TList { Checkable = true, Size = new Size(T.Dpi(776), T.Dpi(150)) }; al.Col("프로그램", 200).Col("경로", 500); al.SetRowHeight(26);
                void Apps(HashSet<string> on) => al.SetRows(apps.Select(x => new TRow(x, Path.GetFileNameWithoutExtension(x), x) { Checked = on.Contains(x), Fore = Guard.IsRemote(x) ? T.Cur.Warn : (Color?)null })); Apps(new HashSet<string>(s.Block)); b.Body.Controls.Add(al);
                var add = Btn("프로그램 더하기"); add.Click += (o, e) => { using (var d = new OpenFileDialog { Filter = "exe|*.exe" }) if (d.ShowDialog(b) == DialogResult.OK && !apps.Contains(d.FileName, StringComparer.OrdinalIgnoreCase)) { var on = new HashSet<string>(al.CheckedRows.Select(x => (string)x.Tag)) { d.FileName }; apps.Insert(0, d.FileName); Apps(on); } };
                len = new TCombo(220, mins.Select(m => (object)(m == 0 ? I18n.T("끝낼 때까지") : I18n.F("{0} 뒤 평소대로", Span_(m)))).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(mins, s.Minutes)) };
                var row = L.Row(add, len); row.Margin = new Padding(0, T.Dpi(8), 0, 0); b.Body.Controls.Add(row);
                b.CanClose = res => { if (res == 0 && custom && name.Text.Trim() == "") { Dialogs.Info(b, "이름을 넣으세요."); return false; } if (res == 2) del = Dialogs.Confirm(b, "이 묶음을 지웁니다. 방화벽 규칙은 바뀌지 않습니다.", "지우기", "취소", true); return res != 2 || del; };
            }, 820);
            if (del) { if (!_demo) Situations.Delete(s.Id, Src); return true; }
            if (r != 0) return false;
            var n = new Situation { Id = s.Id, Name = custom ? name.Text.Trim() : "", Minutes = mins[Math.Max(0, len.SelectedIndex)], Close = rl.CheckedRows.Select(x => (FwRule)x.Tag).Select(x => (RuleId.Key(x), x.Name)).ToList(), Block = al.CheckedRows.Select(x => (string)x.Tag).ToList() };
            // 지금은 꺼져 있거나 없어서 목록에 안 보인 규칙은 그대로 둠
            n.Close.AddRange(s.Close.Where(c => cand.All(x => RuleId.Key(x) != c.key))); if (!_demo) Situations.Save(n, Src); return true;
        }
        bool TryRead(Action a) { try { a(); return true; } catch (Exception ex) { Dialogs.Error(this, I18n.T("방화벽 정보를 읽지 못했습니다: ") + ex.GetBaseException().Message); return false; } }
        static IEnumerable<string> Outgoing() { string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows); return (_radar?.Today.Apps ?? new List<Today.App>()).Where(a => a.Path != "" && a.Internet > 0 && !NowApps.Inside(a.Path, win)).Select(a => a.Path); }

        // ═══════════ 잠깐만 허용 ═══════════
        static readonly int[] TempMins = { 10, 30, 60, 180, 480 };
        bool TempAllowDialog(PortEntry x)
        {
            if (x == null || string.IsNullOrEmpty(x.Path) || x.Pid <= 4) { Dialogs.Info(this, "목록에서 경로를 아는 프로그램을 고르세요."); return false; }
            if (!CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return false; }
            bool udp = x.Proto.StartsWith("UDP"); int port = x.Listening ? x.LocalPort : 0; TCombo len = null; TSegment who = null, what = null;
            int r = Dialogs.Custom(this, "잠깐만 허용", I18n.F("{0} 에 다른 기기가 접속하는 것을 정한 시간만 허용합니다. 시간이 되면 저절로 닫힙니다.", x.Process), new[] { I18n.T("다음"), I18n.T("취소") }, b =>
            {
                len = new TCombo(200, TempMins.Select(m => (object)Span_(m)).ToArray()) { SelectedIndex = 1 }; b.Body.Controls.Add(L.Text("얼마 동안", true)); b.Body.Controls.Add(len);
                who = new TSegment(I18n.T("같은 네트워크만 (권장)"), I18n.T("어디서나 · 인터넷 포함")) { SelectedIndex = 0 }; b.Body.Controls.Add(L.Text("접속할 수 있는 기기", true)); b.Body.Controls.Add(who);
                if (port > 0) { what = new TSegment(I18n.F("이 포트만 ({0} {1})", udp ? "UDP" : "TCP", port), I18n.T("이 프로그램의 모든 포트")) { SelectedIndex = 0 }; b.Body.Controls.Add(L.Text("여는 범위", true)); b.Body.Controls.Add(what); }
                b.Body.Controls.Add(Sub("FireGuard 가 꺼져 있어도 시간이 되면 Windows 가 닫고, 그 전에 PC 를 다시 시작하면 그때 닫힙니다."));
            }, 560);
            if (r != 0) return false;
            int min = TempMins[Math.Max(0, len.SelectedIndex)]; var notes = new List<string>(); ChangeSet set = null;
            if (_demo) set = TempAllow.Plan(x.Path, udp, what?.SelectedIndex == 1 ? 0 : port, min, who.SelectedIndex == 1, Src, _dRules, _dProfiles, notes);
            else if (!Try(() => set = TempAllow.Plan(x.Path, udp, what?.SelectedIndex == 1 ? 0 : port, min, who.SelectedIndex == 1, Src, Src.Rules(), Src.Profiles(), notes), "잠깐만 허용")) return false;
            return Change(set, who.SelectedIndex == 1 ? "집 밖에서 오는 접속도 방화벽이 들여보냅니다. 암호를 걸어 두었는지 먼저 확인하세요." : "", notes, "열기", run: () => TempAllow.Start(set, Clock.Now.AddMinutes(min), Src));
        }

        // ═══════════ 바꾼 기록 ═══════════
        void HistoryDialog()
        {
            var all = _demo ? DemoHistory() : Changes.History(Src); all.Reverse(); ChangeSet undo = null;
            if (all.Count == 0) { Dialogs.Info(this, "아직 FireGuard 가 바꾼 것이 없습니다."); return; }
            Dialogs.Custom(this, "바꾼 기록", I18n.F("FireGuard 가 방화벽에 한 일입니다 (최근 {0}번까지). 고르면 자세히 보입니다.", Changes.Keep), new[] { I18n.T("고른 것 되돌리기"), I18n.T("닫기") }, b =>
            {
                var l = new TList { Size = new Size(T.Dpi(816), T.Dpi(250)) }; l.Col("언제", 120).Col("무엇을", 330).Col("왜", 200).Col("상태", 90); l.SetRowHeight(26);
                l.SetRows(all.Select(s => new TRow(s, s.Time.ToString("MM-dd HH:mm"), s.Title, s.Why, s.Undone ? I18n.T("되돌림") : s.By == "auto" ? I18n.T("저절로") : s.By == "cli" ? I18n.T("명령줄") : "").K(-s.Time.Ticks, s.Title, s.Why, s.Undone ? 1 : 0)));
                var d = Plain(""); d.AutoSize = false; d.Size = new Size(T.Dpi(816), T.Dpi(110)); d.AutoEllipsis = true; ChangeSet Sel() => l.SelectedRows.FirstOrDefault()?.Tag as ChangeSet;
                l.SelectedIndexChanged += (o, e) => { var s = Sel(); d.Text = s == null ? "" : string.Join("\n", s.Lines().Take(5)) + (s.Items.Count > 5 ? "\n" + I18n.F("(외 {0}개)", s.Items.Count - 5) : ""); };
                b.Body.Controls.Add(l); b.Body.Controls.Add(d); l.SelectedIndices.Add(0);
                b.CanClose = res => { if (res != 0) return true; var s = Sel(); if (s == null) return false; if (s.Undone || s.Kind.EndsWith("-end")) { Dialogs.Info(b, s.Undone ? "이미 되돌린 것입니다." : "저절로 닫힌 일은 되돌리지 않습니다. 필요하면 다시 여세요."); return false; } undo = s; return true; };
            }, 860);
            if (undo != null && !_demo) UndoSet(undo);
        }

        // ═══════════ 이유 적기 ═══════════
        bool WriteReason(FwRule r)
        {
            if (r == null) { Dialogs.Info(this, "목록에서 규칙을 고르세요."); return false; } var at = _demo ? null : Reasons.At(r);
            string v = Dialogs.Input(this, I18n.F("'{0}' 규칙을 왜 두었는지 적어 두세요. 방화벽 규칙은 바뀌지 않고 이 PC 에만 남습니다.", r.Name) + (at is DateTime t ? "\n\n" + I18n.F("마지막으로 적은 때: {0}", t.ToString("g")) : ""), Reasons.Of(r), "이유 적기");
            if (v == null) return false; if (!_demo) Reasons.Set(r, v, Src); else r.Why = v; return true;
        }
    }
}
