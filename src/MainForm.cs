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
    public sealed partial class MainForm : KitForm
    {
        static bool _demo;
        static List<FwProfile> _dProfiles;
        static List<FwRule> _dRules;
        static List<PortEntry> _dPorts;
        static string _ruleFilterApp;   // 포트 화면에서 '규칙 보기' → 규칙 화면 검색

        public MainForm() : base(1180, 760)
        {
            AddPage("home", "상태", "\uE9D9", BuildHome);
            AddFillPage("today", "오늘 누가 나갔나", "\uE774", BuildToday);
            AddFillPage("ports", "포트 · 프로그램", "\uE968", BuildPorts);
            AddFillPage("apps", "Now 앱", "\uECAA", BuildApps);
            AddFillPage("rules", "방화벽 규칙", "\uEA18", BuildRules);
            AddSettingsPage();
            AddPage("labs", "실험실", "\uE9CA", BuildLabs);
            if (!_demo && !DevShot.On)
            {
                StartWatch();
                Shown += (s, e) => { StartRadar(); CareTick(); };
                // 🧪 일시 차단: 꺼져 있던 동안 시간이 지난 규칙을 연 직후 정리
                if (Labs.On(Labs.TempBlock) && CanEdit) Shown += async (s, e) => { _lastClean = DateTime.Now; int n = await Task.Run(() => { try { return TempBlock.CleanExpired(Src); } catch { return 0; } }); if (n > 0 && !IsDisposed) Banner(I18n.F("🧪 일시 차단 규칙 {0}개가 시간이 지나 풀렸습니다.", n), ("닫기", () => Banner(null), false)); };
            }
            ExtraSettings = SetupSettings;
            if (!_demo && !DevShot.On) { SetupAuto(); }
            // 첫 실행 설정 마법사 (처음 켤 때 한 번 · 테마 · 언어를 바꿔 창을 다시 만든 뒤 이어서)
            if (!_demo && !DevShot.On && SetupWizard.Pending && Started == null) Shown += (s, e) => BeginInvoke(new Action(() => RunSetup(Math.Max(0, SetupWizard.ResumeStep))));
            if (!CanEdit && !DevShot.On) Shown += (s, e) => Banner("관리자 권한이 없어 보기만 할 수 있습니다. 규칙을 바꾸려면 FireGuard 를 다시 실행해 권한을 허용하세요.", ("닫기", () => Banner(null), false));
        }

        // ── 데이터 (시연 화면은 예시 값 — 실제 PC 의 주소 · 이름이 찍히지 않게) ──
        internal static List<FwProfile> Profiles() => _demo ? _dProfiles : Src.Profiles();
        internal static List<FwRule> Rules() => _demo ? _dRules : Src.Rules();
        internal static List<PortEntry> PortList() => _demo ? _dPorts : Src.Simulated ? Src.Ports() : Ports.All();
        internal static bool CanEdit => _demo || Src.CanEdit;
        internal static bool IsDemo => _demo;

        // ── 처음 설정 · 처음 열 화면 ──
        public const string StartPageKey = "start.page";
        static bool _started;
        protected override void OnShown(EventArgs e)
        {
            // 이 실행에서 처음 여는 창만 '처음 열 화면'으로 (테마 · 언어로 창을 다시 만들 때는 보던 화면 그대로)
            if (!_started) { _started = true; string sp = Kit.Get(StartPageKey, "home"); if (sp != "home" && !_demo && !DevShot.On) ShowPage(sp); }
            base.OnShown(e);
        }

        void RunSetup(int step)
        {
            if (IsDisposed) return;
            Kit.Set(SetupWizard.DoneKey, true);   // 중간에 닫아도 '본 것'
            SetupWizard.ResumeStep = -1;
            int rebuild;
            using (var w = new SetupWizard(this, step)) { w.ShowDialog(this); rebuild = w.RebuildAt; }
            if (rebuild >= 0) { SetupWizard.ResumeStep = rebuild; MarkRebuilding(); Kit.RequestRebuild(); return; }
            RefreshPage();
        }

        void SetupSettings(FlowLayoutPanel f)
        {
            f.Controls.Add(AutoStart.Card(this));
            var c = new TCard("시작 · 처음 설정");
            string[] keys = { "home", "today", "ports", "apps", "rules" };
            var sp = new TSegment(I18n.T("상태"), I18n.T("오늘"), I18n.T("포트 · 프로그램"), I18n.T("Now 앱"), I18n.T("방화벽 규칙")) { SelectedIndex = Math.Max(0, Array.IndexOf(keys, Kit.Get(StartPageKey, "home"))) };
            sp.SelectedIndexChanged += (s, e) => Kit.Set(StartPageKey, keys[sp.SelectedIndex]);
            Row(c, "처음 열 화면", sp);
            var again = Btn("처음 설정 다시");
            again.Click += (s, e) => { if (!_demo) RunSetup(0); };
            Row(c, "처음 설정", L.Row(again, L.Text("모양 · 시작 · 포트 보기 · 네트워크 점검 · 실험실을 차례로 다시 고릅니다.", true)));
            f.Controls.Add(c);
        }

        public static void Demo()
        {
            _demo = true; DemoApps(); AutoStart.Demo = new AutoState { Mode = "admin-quiet", Copy = true };
            _dProfiles = new List<FwProfile>
            {
                new FwProfile { Type = 1, Name = Fw.ProfileName(1), Enabled = true, InboundBlock = true },
                new FwProfile { Type = 2, Name = Fw.ProfileName(2), Enabled = true, InboundBlock = true, Current = true },
                new FwProfile { Type = 4, Name = Fw.ProfileName(4), Enabled = false, InboundBlock = true },
            };
            FwRule R(string n, Dir d, bool allow, string app, int proto, string ports, int prof = 0x7FFFFFFF, bool on = true, string grp = "") =>
                new FwRule { Name = n, Direction = d, Allow = allow, App = app, Protocol = proto, LocalPorts = ports, Profiles = prof, Enabled = on, Group = grp };
            _dRules = new List<FwRule>
            {
                R("Steam", Dir.In, true, @"C:\Program Files (x86)\Steam\steam.exe", 17, "27036"),
                R("Discord", Dir.Out, true, @"C:\Users\user\AppData\Local\Discord\app-1.0.9\Discord.exe", 256, "*"),
                R("FireGuard: block game.exe (out)", Dir.Out, false, @"D:\Games\game.exe", 256, "*", grp: "FireGuard"),
                R("SyncPier", Dir.In, true, @"C:\Program Files\SyncPier\SyncPier.exe", 6, "8080", 6),
                R("원격 데스크톱 - 사용자 모드(TCP-In)", Dir.In, true, @"%SystemRoot%\system32\svchost.exe", 6, "3389", 0x7FFFFFFF, false, "@FirewallAPI.dll,-28752"),
                R("FireGuard: allow TCP 25565", Dir.In, true, "", 6, "25565", 2, true, "FireGuard"),
            };
            _dRules[2].Why = I18n.T("업데이트를 저녁에만 받으려고"); _dRules[5].Why = I18n.T("친구가 서버에 들어올 때");
            PortEntry P(string proto, string ip, int port, string state, int pid, string name, string path, string svc = "", string rip = null, int rport = 0) =>
                new PortEntry { Proto = proto, LocalIp = IPAddress.Parse(ip), LocalPort = port, State = state, Pid = pid, Process = name, Path = path, Services = svc, RemoteIp = rip == null ? null : IPAddress.Parse(rip), RemotePort = rport };
            _dPorts = new List<PortEntry>
            {
                P("TCP", "0.0.0.0", 8080, "LISTEN", 4120, "SyncPier", @"C:\Program Files\SyncPier\SyncPier.exe"),
                P("TCP", "0.0.0.0", 25565, "LISTEN", 8812, "java", @"C:\Program Files\Java\bin\java.exe"),
                P("UDP", "0.0.0.0", 27036, "", 2280, "steam", @"C:\Program Files (x86)\Steam\steam.exe"),
                P("TCP", "127.0.0.1", 9222, "LISTEN", 3300, "chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
                P("TCP", "0.0.0.0", 135, "LISTEN", 1004, "svchost", @"C:\Windows\System32\svchost.exe", "RpcSs"),
                P("TCP", "192.168.0.10", 52144, "ESTABLISHED", 6610, "Discord", @"C:\Users\user\AppData\Local\Discord\app-1.0.9\Discord.exe", "", "162.159.130.234", 443),
            };
        }

        static TButton Btn(string text, BtnKind k = BtnKind.Normal) => new TButton(text, k, "");

        Control ListPage(string title, string desc, TList list, out FlowLayoutPanel tools, out Label status)
        {
            var t = T.Cur;
            var p = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(20), T.Dpi(14)) };
            var head = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = t.Window };
            Header(head, title, desc);
            var tl = tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = t.Window, Margin = new Padding(0, 0, 0, T.Dpi(10)) };
            head.Controls.Add(tl);
            status = new Label { Dock = DockStyle.Bottom, Height = T.Fh(30), ForeColor = t.SubText, BackColor = t.Window, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            var frame = new Panel { Dock = DockStyle.Fill, BackColor = t.Border, Padding = new Padding(1) };
            list.Dock = DockStyle.Fill; list.SetRowHeight(30);
            frame.Controls.Add(list);
            p.Controls.Add(frame); p.Controls.Add(status); p.Controls.Add(head);
            p.Resize += (s, e) => tl.MaximumSize = new Size(Math.Max(100, p.ClientSize.Width - p.Padding.Horizontal), 0);
            return p;
        }

        bool Try(Action a, string what)
        {
            if (!CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return false; }
            if (_demo) return true;
            try { a(); return true; }
            catch (Exception ex) { Kit.Log(what + " 실패: " + ex.GetBaseException().Message); Dialogs.Error(this, I18n.T(what) + " — " + ex.GetBaseException().Message); return false; }
        }

        // ── 상태 ──
        void BuildHome(FlowLayoutPanel f)
        {
            List<FwProfile> ps; try { ps = Profiles(); } catch (Exception ex) { Header(f, "방화벽 상태", "방화벽 정보를 읽지 못했습니다: " + ex.Message); return; }
            var cur = ps.FirstOrDefault(p => p.Current);
            Header(f, "방화벽 상태", cur == null ? "지금 연결된 네트워크가 없습니다." : I18n.F("지금 네트워크는 '{0}' 프로필입니다. 공용 Wi-Fi 처럼 믿을 수 없는 곳은 '공용'을 쓰세요.", cur.Name));

            var off = ps.Where(p => !p.Enabled).ToList();
            if (off.Count > 0)
            {
                var warn = new TCard("⚠ 방화벽이 꺼진 프로필이 있습니다", I18n.F("{0} 프로필은 들어오는 연결을 막지 않습니다{1}.", string.Join(" · ", off.Select(p => p.Name)), off.Any(p => p.Current) ? I18n.T(" — 지금 쓰는 네트워크입니다") : ""));
                var all = Btn("모두 켜기", BtnKind.Primary);
                all.Click += (s, e) => { if (Change(new ChangeSet { Title = I18n.T("방화벽 켜기") }.Do(off.Select(p => NetNow.Change.Prof(p, true))), "", null, "켜기")) RefreshPage(); };
                Full(warn, L.Row(all, L.Text("다른 보안 프로그램(백신 · VPN)이 방화벽을 대신 맡고 있다면 그대로 두어도 됩니다.", true)));
                f.Controls.Add(warn);
            }

            BuildCare(f, ps);

            foreach (var p in ps)
            {
                var c = new TCard(p.Name + (p.Current ? I18n.T("  · 지금 사용 중") : ""), p.Type == 1 ? I18n.T("회사 · 학교 도메인에 가입한 PC 의 네트워크") : p.Type == 2 ? I18n.T("집 · 믿을 수 있는 네트워크") : I18n.T("카페 · 공공 Wi-Fi 같은 믿을 수 없는 네트워크"));
                var on = new TCheck("방화벽 켜기") { Checked = p.Enabled };
                var pp = p;
                on.CheckedChanged += (s, e) => { if (on.Checked != pp.Enabled) { Change(new ChangeSet { Title = on.Checked ? I18n.T("방화벽 켜기") : I18n.T("방화벽 끄기") }.Do(new[] { NetNow.Change.Prof(pp, on.Checked) }), "", null, on.Checked ? "켜기" : "끄기", !on.Checked); RefreshSoon(); } };
                Row(c, "방화벽", on);
                var inb = new TSegment(I18n.T("차단 (권장)"), I18n.T("허용")) { SelectedIndex = p.InboundBlock ? 0 : 1 };
                void Def(Dir d, bool block) { Change(new ChangeSet { Title = I18n.F("기본 동작 바꾸기: {0}", pp.Name) }.Do(new[] { NetNow.Change.Default(pp, d, block) }), "", null, block ? "차단" : "허용", true); RefreshSoon(); }
                inb.SelectedIndexChanged += (s, e) => { if (inb.SelectedIndex == 0 != pp.InboundBlock) Def(Dir.In, inb.SelectedIndex == 0); };
                Row(c, "들어오는 연결 (규칙 없음)", inb);
                var outb = new TSegment(I18n.T("허용 (기본)"), I18n.T("차단")) { SelectedIndex = p.OutboundBlock ? 1 : 0 };
                outb.SelectedIndexChanged += (s, e) => { if (outb.SelectedIndex == 1 != pp.OutboundBlock) Def(Dir.Out, outb.SelectedIndex == 1); };
                Row(c, "나가는 연결 (규칙 없음)", outb);
                if (p.BlockAllInbound) Full(c, Sub("'허용된 앱 목록에 있는 연결을 포함하여 들어오는 연결 모두 차단'이 켜져 있습니다."));
                f.Controls.Add(c);
            }

            // 밖에서 접속할 수 있는 포트
            var oc = new TCard("다른 기기에서 접속할 수 있는 포트", "모든 네트워크에서 받는(0.0.0.0 · ::) 프로그램과, 그 프로그램을 허용하는 들어오는 규칙");
            try
            {
                var rules = Rules();
                var all = PortList();
                var open = all.Where(x => x.Listening && x.AllInterfaces && x.Pid > 4 && x.LocalPort < 49152).GroupBy(x => x.Pid).Select(g => g.First()).Take(12).ToList();
                if (open.Count == 0) Full(oc, Sub("없습니다."));
                foreach (var x in open)
                {
                    var rc = Ports.RulesFor(x.Path, rules);
                    string fw = rc.blockIn > 0 ? I18n.T("차단 규칙 있음") : rc.allowIn > 0 ? I18n.F("허용 규칙 {0}개", rc.allowIn) : I18n.T("규칙 없음 (기본 동작)");
                    var ports = string.Join(", ", all.Where(y => y.Pid == x.Pid && y.Listening && y.AllInterfaces).Select(y => y.Proto.Replace("v6", "") + " " + y.LocalPort).Distinct().Take(6));
                    Row(oc, x.Who, L.Row(L.Text(ports), L.Text("· " + fw, true)));
                }
                var go = Btn("포트 · 프로그램 전체 보기"); go.Click += (s, e) => ShowPage("ports");
                Full(oc, L.Row(go));
            }
            catch (Exception ex) { Full(oc, Sub(ex.Message)); }
            f.Controls.Add(oc);

            var tc = new TCard("Windows 도구");
            var wf = Btn("고급 보안이 포함된 Windows Defender 방화벽"); wf.Click += (s, e) => Kit.Open("wf.msc");
            var fwcpl = Btn("Windows 보안 › 방화벽"); fwcpl.Click += (s, e) => Kit.Open("windowsdefender://network");
            Full(tc, L.Row(wf, fwcpl));
            f.Controls.Add(tc);
        }

        // ── 포트 · 프로그램 ──
        Control BuildPorts()
        {
            var list = new TList();
            list.Col("프로그램", 220).Col("PID", 64, 1).Col("프로토콜", 76).Col("로컬 주소", 180).Col("원격 주소", 190).Col("원격 이름", 200).Col("상태", 84).Col("방화벽 규칙", 190);
            var page = ListPage("포트 · 프로그램", "어떤 프로그램이 어떤 포트를 쓰는지. '받는 중'은 다른 기기의 접속을 기다리는 포트입니다. 새로 생긴 줄은 강조색으로 보입니다.", list, out var tools, out var status);
            var mode = new TCombo(220, I18n.T("받는 중인 포트만"), I18n.T("연결까지 모두"), I18n.T("다른 기기에서 접속 가능한 것만"));
            mode.SelectedIndex = (int)Kit.GetNum("ports.mode", 0);
            var find = new TInput(180);
            int[] autoSec = { 0, 2, 5, 10 };
            var auto = new TCombo(170, I18n.T("자동 새로 고침 끔"), I18n.T("2초마다 새로 고침"), I18n.T("5초마다 새로 고침"), I18n.T("10초마다 새로 고침"));
            auto.SelectedIndex = Math.Max(0, Math.Min(3, (int)Kit.GetNum("ports.auto", 0)));
            var names = new TCheck("주소 이름 찾기") { Checked = Kit.GetBool("ports.rdns", true) };
            var refresh = Btn("새로 고침", BtnKind.Primary);
            var block = Btn("이 프로그램 차단");
            var temp = Btn("🧪 잠시 차단");
            var allow = Btn("이 포트 허용"); var brief = Btn("잠깐만 허용");
            var blockIp = Btn("상대 주소 차단");
            var kill = Btn("프로그램 끝내기");
            var rules = Btn("규칙 보기");
            var reveal = Btn("위치 열기");
            var csv = Btn("목록 저장");
            tools.Controls.AddRange(new Control[] { mode, find, auto, names, refresh, block });
            if (Labs.On(Labs.TempBlock)) tools.Controls.Add(temp);
            tools.Controls.AddRange(new Control[] { allow, brief, blockIp, kill, rules, reveal, csv });
            List<PortEntry> data = null; List<FwRule> fw = null; HashSet<PortEntry> prev = null;
            DateTime rulesAt = DateTime.MinValue; bool loading = false;
            void Fill()
            {
                string q = find.Text.Trim();
                var rows = new List<TRow>(); int fresh = 0;
                foreach (var x in data ?? new List<PortEntry>())
                {
                    if (mode.SelectedIndex == 0 && !x.Listening) continue;
                    if (mode.SelectedIndex == 2 && !(x.Listening && x.AllInterfaces)) continue;
                    string rname = names.Checked && !_demo && x.Remote != "" ? Rdns.Name(x.RemoteIp) : "";
                    if (q.Length > 0 && x.Who.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && !x.LocalPort.ToString().Contains(q) && x.Path.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                        && x.Remote.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && rname.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var rc = fw == null ? default : Ports.RulesFor(x.Path, fw);
                    string fwText = string.Join(" · ", new[] { rc.allowIn > 0 ? I18n.F("들어오는 허용 {0}", rc.allowIn) : null, rc.blockIn > 0 ? I18n.F("들어오는 차단 {0}", rc.blockIn) : null, rc.allowOut > 0 ? I18n.F("나가는 허용 {0}", rc.allowOut) : null, rc.blockOut > 0 ? I18n.F("나가는 차단 {0}", rc.blockOut) : null }.Where(s => s != null));
                    var row = new TRow(x, x.Who, x.Pid.ToString(), x.Proto, x.Local, x.Remote, rname, Ports.StateText(x.State), fwText).K(x.Who, x.Pid, x.Proto, x.LocalPort, x.Remote, rname, x.State, fwText);
                    bool isNew = prev != null && !prev.Contains(x);
                    if (isNew) fresh++;
                    if (rc.blockIn + rc.blockOut > 0) row.Fore = T.Cur.Warn; else if (isNew) row.Fore = T.Cur.Accent;
                    rows.Add(row);
                }
                list.SetRows(rows);
                status.Text = I18n.F("{0}개 · 프로그램 {1}개", rows.Count, rows.Select(r => ((PortEntry)r.Tag).Pid).Distinct().Count())
                    + (fresh > 0 ? "   ·   " + I18n.F("새로 생김 {0}", fresh) : "")
                    + (auto.SelectedIndex > 0 ? "   ·   " + I18n.F("{0} 새로 고침", DateTime.Now.ToString("HH:mm:ss")) : "")
                    + (Kit.IsAdmin || _demo ? "" : "   ·   " + I18n.T("관리자 권한이 아니면 일부 프로그램 경로가 보이지 않습니다"));
            }
            // full = 새로 고침 버튼 · 처음 (규칙도 다시 읽음). 자동 새로 고침은 포트만 (규칙은 30초마다)
            async void Load(bool full = true)
            {
                if (loading) return;
                loading = true;
                if (full) { refresh.Enabled = false; status.Text = I18n.T("읽는 중…"); }
                bool needRules = full || fw == null || (DateTime.Now - rulesAt).TotalSeconds > 30;
                try
                {
                    var r = await Task.Run(() => (PortList(), needRules ? Rules() : null));
                    if (data != null) prev = new HashSet<PortEntry>(data);
                    data = r.Item1;
                    if (r.Item2 != null) { fw = r.Item2; rulesAt = DateTime.Now; }
                }
                catch (Exception ex) { loading = false; if (!list.IsDisposed) { refresh.Enabled = true; status.Text = ex.Message; } return; }
                loading = false;
                if (list.IsDisposed) return;
                refresh.Enabled = true; Fill();
            }
            PortEntry Sel() => list.SelectedRows.FirstOrDefault()?.Tag as PortEntry;
            void ShowRules(PortEntry x) { if (x == null) return; _ruleFilterApp = string.IsNullOrEmpty(x.Path) ? x.Process : Path.GetFileName(x.Path); ShowPage("rules"); }
            void Reveal(PortEntry x) { if (x != null && File.Exists(x.Path)) Kit.Reveal(x.Path); }
            void BlockApp(PortEntry x)
            {
                if (x == null) { Dialogs.Info(this, "목록에서 프로그램을 고르세요."); return; }
                if (string.IsNullOrEmpty(x.Path) || x.Pid <= 4) { Dialogs.Info(this, "이 프로그램은 경로를 알 수 없어 프로그램 규칙을 만들 수 없습니다. '이 포트 허용' 처럼 포트 규칙을 쓰세요."); return; }
                if (BlockProgram(x.Process, x.Path)) Load();
            }
            void AllowPort(PortEntry x)
            {
                if (x == null || !x.Listening) { Dialogs.Info(this, "목록에서 '받는 중'인 포트를 고르세요."); return; }
                bool udp = x.Proto.StartsWith("UDP");
                var r = new FwRule { Name = $"FireGuard: allow {(udp ? "UDP" : "TCP")} {x.LocalPort} ({x.Process})", Protocol = udp ? 17 : 6, LocalPorts = x.LocalPort.ToString(), App = x.Path, Direction = Dir.In, Allow = true, Group = Fw.MyGroup };
                if (Change(new ChangeSet { Title = I18n.F("{0} {1} 포트 허용", udp ? "UDP" : "TCP", x.LocalPort) }.Add(r), I18n.F("들어오는 {0} {1} 포트를 허용하는 규칙을 만듭니다 ({2}). 같은 네트워크의 다른 기기가 이 포트로 접속할 수 있게 됩니다.", udp ? "UDP" : "TCP", x.LocalPort, x.Process), null, "허용 규칙 만들기")) Load();
            }
            void BlockRemote(PortEntry x)
            {
                if (x == null || x.Remote == "" || Rdns.Skip(x.RemoteIp)) { Dialogs.Info(this, "목록에서 상대 주소가 있는 연결을 고르세요 (보기를 '연결까지 모두'로 바꾸면 보입니다)."); return; }
                var ipa = x.RemoteIp.IsIPv4MappedToIPv6 ? x.RemoteIp.MapToIPv4() : x.RemoteIp;
                string ip = ipa.ToString(), nm = _demo ? "" : Rdns.Name(x.RemoteIp);
                var set = new ChangeSet { Title = I18n.F("{0} 차단", ip) }; foreach (var d in new[] { Dir.In, Dir.Out }) set.Add(new FwRule { Name = $"FireGuard: block {ip} ({(d == Dir.In ? "in" : "out")})", Description = nm, RemoteAddresses = ip, Direction = d, Allow = false, Group = Fw.MyGroup });
                if (Change(set, I18n.F("{0}{1} 와(과)의 들어오고 나가는 연결을 모두 막는 규칙을 만듭니다. 같은 주소를 쓰는 다른 프로그램 · 웹사이트도 함께 막힐 수 있습니다.", ip, nm == "" ? "" : " (" + nm + ")"), null, "차단 규칙 만들기", true)) Load();
            }
            void KillApp(PortEntry x)
            {
                if (x == null) { Dialogs.Info(this, "목록에서 프로그램을 고르세요."); return; }
                var why = Ports.WhyNotKill(x.Pid, x.Process);
                if (why != null) { Dialogs.Info(this, why); return; }
                if (!Dialogs.Confirm(this, I18n.F("{0} (PID {1}) 을(를) 바로 끝냅니다. 저장하지 않은 작업은 사라집니다.", x.Process, x.Pid)
                    + (string.IsNullOrEmpty(x.Services) ? "" : "\n\n" + I18n.F("이 프로그램은 서비스({0})입니다. Windows 가 곧 다시 시작할 수 있습니다.", x.Services))
                    + (string.IsNullOrEmpty(x.Path) ? "" : "\n\n" + x.Path), "끝내기", "취소", true)) return;
                if (_demo) return;
                try { Ports.Kill(x.Pid); }
                catch (Exception ex) { Kit.Log("프로그램 끝내기 실패: " + ex.GetBaseException().Message); Dialogs.Error(this, I18n.T("프로그램 끝내기") + " — " + ex.GetBaseException().Message); }
                Load();
            }
            void TempBlockApp(PortEntry x)
            {
                if (x == null || string.IsNullOrEmpty(x.Path) || x.Pid <= 4) { Dialogs.Info(this, "목록에서 경로를 아는 프로그램을 고르세요."); return; }
                var mins = new[] { 15, 60, 180, 480 };
                int i = Dialogs.Pick(this, I18n.F("{0} 의 들어오고 나가는 연결을 잠시 막습니다. 시간이 지나면 FireGuard 가 차단 규칙을 지웁니다 (FireGuard 가 꺼져 있었다면 다음에 열 때).", x.Process), new[] { I18n.T("15분"), I18n.T("1시간"), I18n.T("3시간"), I18n.T("8시간") }, 1, I18n.T("🧪 잠시 차단"));
                if (i < 0) return;
                if (Change(TempBlock.Plan(x.Path, mins[i]), "", null, "막기", true)) Load();
            }
            void SaveCsv()
            {
                if (list.Rows.Count == 0) return;
                using (var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "FireGuard-ports-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var sb = new System.Text.StringBuilder();
                        sb.AppendLine(string.Join(",", list.Columns.Cast<ColumnHeader>().Select(c => Csv.Cell(c.Text)).Concat(new[] { Csv.Cell(I18n.T("경로")) })));
                        foreach (var r in list.Rows) sb.AppendLine(string.Join(",", r.Cells.Select(Csv.Cell).Concat(new[] { Csv.Cell(((PortEntry)r.Tag).Path) })));
                        File.WriteAllText(d.FileName, sb.ToString(), new System.Text.UTF8Encoding(true));
                        status.Text = I18n.F("{0}줄을 저장했습니다: {1}", list.Rows.Count, d.FileName);
                    }
                    catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                }
            }
            mode.SelectedIndexChanged += (s, e) => { Kit.Set("ports.mode", mode.SelectedIndex); Fill(); };
            find.Box.TextChanged += (s, e) => Fill();
            refresh.Click += (s, e) => Load();
            reveal.Click += (s, e) => Reveal(Sel());
            rules.Click += (s, e) => ShowRules(Sel());
            block.Click += (s, e) => BlockApp(Sel());
            temp.Click += (s, e) => TempBlockApp(Sel());
            allow.Click += (s, e) => AllowPort(Sel()); brief.Click += (s, e) => { if (TempAllowDialog(Sel())) Load(); };
            blockIp.Click += (s, e) => BlockRemote(Sel());
            kill.Click += (s, e) => KillApp(Sel());
            csv.Click += (s, e) => SaveCsv();
            list.RowActivated += row => ShowRules(row.Tag as PortEntry);
            list.RowMenu = row =>
            {
                if (!(row.Tag is PortEntry x)) return null;
                var m = new ContextMenuStrip();
                void It(string text, Action<PortEntry> a, bool on = true) { var i = m.Items.Add(I18n.T(text)); i.Enabled = on; i.Click += (s, e) => a(x); }
                It("규칙 보기", ShowRules);
                It("위치 열기", Reveal, File.Exists(x.Path));
                m.Items.Add(new ToolStripSeparator());
                It("이 프로그램 차단", BlockApp, !string.IsNullOrEmpty(x.Path));
                if (Labs.On(Labs.TempBlock)) It("🧪 잠시 차단", TempBlockApp, !string.IsNullOrEmpty(x.Path));
                It("이 포트 허용", AllowPort, x.Listening); It("잠깐만 허용", p => { if (TempAllowDialog(p)) Load(); }, !string.IsNullOrEmpty(x.Path));
                It("상대 주소 차단", BlockRemote, x.Remote != "" && !Rdns.Skip(x.RemoteIp));
                m.Items.Add(new ToolStripSeparator());
                It("프로그램 끝내기", KillApp, Ports.WhyNotKill(x.Pid, x.Process) == null);
                m.Items.Add(new ToolStripSeparator());
                var cp = m.Items.Add(I18n.T("복사")); cp.Click += (s, e) => { try { Clipboard.SetText(string.Join("\t", row.Cells) + (x.Path != "" ? "\t" + x.Path : "")); } catch { } };
                return m;
            };

            // 자동 새로 고침 · 주소 이름이 새로 오면 다시 그림 (조금씩 모아서)
            var timer = new Timer();
            timer.Tick += (s, e) => { if (!list.IsDisposed && Page == "ports") Load(false); };
            void SetAuto() { timer.Stop(); int sec = autoSec[Math.Max(0, auto.SelectedIndex)]; if (sec > 0 && !_demo) { timer.Interval = sec * 1000; timer.Start(); } }
            auto.SelectedIndexChanged += (s, e) => { Kit.Set("ports.auto", auto.SelectedIndex); SetAuto(); Fill(); };
            bool dirty = false;
            Action onName = () => dirty = true;
            var nameTimer = new Timer { Interval = 800 };
            nameTimer.Tick += (s, e) => { if (dirty && !list.IsDisposed && !loading) { dirty = false; Fill(); } };
            Rdns.Resolved += onName; nameTimer.Start();
            names.CheckedChanged += (s, e) => { Kit.Set("ports.rdns", names.Checked); Fill(); };
            page.Disposed += (s, e) => { Rdns.Resolved -= onName; timer.Dispose(); nameTimer.Dispose(); };
            SetAuto();
            Load();
            return page;
        }

        // ── 방화벽 규칙 ──
        Control BuildRules()
        {
            var list = new TList();
            list.Col("사용", 56).Col("이름", 270).Col("이유", 170).Col("방향", 90).Col("동작", 70).Col("프로그램", 200).Col("프로토콜", 80).Col("포트", 120).Col("프로필", 130).Col("그룹", 130);
            var page = ListPage("방화벽 규칙", "Windows 방화벽의 규칙. 같은 연결에 허용과 차단 규칙이 모두 맞으면 차단이 이깁니다.", list, out var tools, out var status);
            var dir = new TCombo(150, I18n.T("모든 방향"), I18n.T("들어오는"), I18n.T("나가는"));
            var kind = new TCombo(170, I18n.T("모든 규칙"), I18n.T("켜진 규칙만"), I18n.T("차단 규칙만"), I18n.T("FireGuard 가 만든 것"));
            dir.SelectedIndex = 0; kind.SelectedIndex = 0;
            var find = new TInput(200) { Text = _ruleFilterApp ?? "" }; _ruleFilterApp = null;
            var add = Btn("새 규칙", BtnKind.Primary);
            var edit = Btn("고치기");
            var toggle = Btn("켜기 · 끄기");
            var del = Btn("지우기");
            var why = Btn("이유 적기");
            var exp = Btn("내보내기");
            var imp = Btn("가져오기"); var log = Btn("바꾼 기록");
            tools.Controls.AddRange(new Control[] { dir, kind, find, add, edit, toggle, del, why, exp, imp, log });
            List<FwRule> data = null;
            void Fill()
            {
                string q = find.Text.Trim();
                var rows = new List<TRow>();
                foreach (var r in data ?? new List<FwRule>())
                {
                    if (dir.SelectedIndex == 1 && r.Direction != Dir.In || dir.SelectedIndex == 2 && r.Direction != Dir.Out) continue;
                    if (kind.SelectedIndex == 1 && !r.Enabled || kind.SelectedIndex == 2 && r.Allow || kind.SelectedIndex == 3 && !r.Mine) continue;
                    if (q.Length > 0 && r.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && r.App.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && r.Service.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && r.LocalPorts != q && Reasons.Of(r).IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string note = Reasons.Of(r), grp = r.Group.StartsWith("@") ? I18n.T("(Windows)") : r.Group;
                    var row = new TRow(r, r.Enabled ? "●" : "○", r.Name, note, r.Direction == Dir.In ? I18n.T("들어오는") : I18n.T("나가는"), r.Allow ? I18n.T("허용") : I18n.T("차단"), r.AppText, r.ProtocolText, r.PortsText, r.ProfilesText, grp)
                        .K(r.Enabled ? 0 : 1, r.Name, note, (int)r.Direction, r.Allow ? 0 : 1, r.AppText, r.ProtocolText, r.PortsText, r.ProfilesText, grp);
                    if (!r.Enabled) row.Fore = T.Cur.SubText; else if (!r.Allow) row.Fore = T.Cur.Warn;
                    rows.Add(row);
                }
                list.SetRows(rows);
                var d = data ?? new List<FwRule>();
                status.Text = I18n.F("{0}개 보임 · 전체 {1}개 (들어오는 {2} · 나가는 {3} · 켜짐 {4})", rows.Count, d.Count, d.Count(x => x.Direction == Dir.In), d.Count(x => x.Direction == Dir.Out), d.Count(x => x.Enabled));
            }
            async void Load()
            {
                status.Text = I18n.T("읽는 중…");
                try { data = await Task.Run(() => Rules()); } catch (Exception ex) { status.Text = ex.Message; return; }
                if (!list.IsDisposed) Fill();
            }
            FwRule Sel() => list.SelectedRows.FirstOrDefault()?.Tag as FwRule;
            dir.SelectedIndexChanged += (s, e) => Fill(); kind.SelectedIndexChanged += (s, e) => Fill(); find.Box.TextChanged += (s, e) => Fill();
            why.Click += (s, e) => { if (WriteReason(Sel())) Fill(); }; log.Click += (s, e) => { HistoryDialog(); Load(); };
            add.Click += (s, e) => { var r = EditRule(null); if (r != null && Change(new ChangeSet { Title = I18n.F("새 규칙: {0}", r.Name), Why = r.Why }.Add(r), "", null, "규칙 만들기", quiet: true)) Load(); };
            void Edit(FwRule o)
            {
                if (o == null) return; var r = EditRule(o); if (r == null) return; bool same = RuleId.Key(o) == RuleId.Key(r) && o.Enabled == r.Enabled && o.Description == r.Description;
                if (same) { if (!_demo) Reasons.Set(o, r.Why, Src); Fill(); return; }
                if (!_demo && r.Why == "" && Reasons.Of(o) != "") Reasons.Set(o, "", Src);
                if (Change(new ChangeSet { Title = I18n.F("규칙 고치기: {0}", o.Name), Why = r.Why }.Do(new[] { NetNow.Change.Update(o, r) }), "", null, "고치기", quiet: true)) Load();
            }
            edit.Click += (s, e) => Edit(Sel());
            toggle.Click += (s, e) => { var sel = list.SelectedRows.Select(x => (FwRule)x.Tag).ToList(); if (sel.Count == 0) return; bool on = !sel[0].Enabled; if (Change(new ChangeSet { Title = I18n.F(on ? "규칙 {0}개 켜기" : "규칙 {0}개 끄기", sel.Count) }.Do(sel.Select(r => NetNow.Change.Enable(r, on))), "", null, on ? "켜기" : "끄기")) Load(); };
            del.Click += (s, e) =>
            {
                var sel = list.SelectedRows.Select(x => (FwRule)x.Tag).ToList(); if (sel.Count == 0) return;
                bool windows = sel.Any(r => r.Group.StartsWith("@"));
                if (Change(new ChangeSet { Title = I18n.F("규칙 {0}개 지우기", sel.Count) }.Do(sel.Select(NetNow.Change.Remove)), windows ? "Windows 기본 규칙이 들어 있습니다. 지우는 대신 '켜기 · 끄기'로 끄는 것을 권장합니다." : "", null, "지우기", true)) Load();
            };
            list.RowActivated += row => Edit(row.Tag as FwRule);
            exp.Click += (s, e) =>
            {
                var vis = list.Rows.Select(x => (FwRule)x.Tag).ToList();
                var sel = list.SelectedRows.Select(x => (FwRule)x.Tag).ToList();
                if (vis.Count == 0) { Dialogs.Info(this, "내보낼 규칙이 없습니다."); return; }
                var pick = vis;
                if (sel.Count > 0)
                {
                    int c = Dialogs.Choose(this, "어떤 규칙을 파일로 내보낼까요?", I18n.F("고른 규칙 {0}개", sel.Count), I18n.F("목록에 보이는 규칙 {0}개", vis.Count), I18n.T("취소"));
                    if (c < 0 || c == 2) return;
                    if (c == 0) pick = sel;
                }
                using (var d = new SaveFileDialog { Filter = "FireGuard JSON|*.json", FileName = "FireGuard-rules-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".json" })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { RuleIo.Save(d.FileName, pick); status.Text = I18n.F("규칙 {0}개를 저장했습니다: {1}", pick.Count, d.FileName); Kit.Log($"규칙 내보내기: {pick.Count}개 → {d.FileName}"); }
                    catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                }
            };
            imp.Click += (s, e) =>
            {
                if (!CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return; }
                string file;
                using (var d = new OpenFileDialog { Filter = "FireGuard JSON|*.json|*.*|*.*" }) { if (d.ShowDialog(this) != DialogResult.OK) return; file = d.FileName; }
                List<FwRule> inc;
                try { inc = RuleIo.Load(file); } catch (Exception ex) { Dialogs.Error(this, I18n.T("규칙 파일을 읽지 못했습니다") + " — " + ex.Message); return; }
                if (inc.Count == 0) { Dialogs.Info(this, "파일에 가져올 규칙이 없습니다."); return; }
                var have = (data ?? new List<FwRule>()).ToList();
                var plan = RuleIo.PlanImport(inc, have);
                if (!Change(plan.set, I18n.F("규칙 {0}개를 가져옵니다 (허용 {1} · 차단 {2}). 이미 있는 같은 규칙 {3}개는 건너뜁니다.", inc.Count, inc.Count(r => r.Allow), inc.Count(r => !r.Allow), plan.skipped), null, "가져오기")) return;
                Load();
            };
            Load();
            return page;
        }

        /// <summary>규칙 만들기 · 고치기 창. 취소하면 null</summary>
        FwRule EditRule(FwRule o, bool practice = false)
        {
            if (!CanEdit && !practice) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return null; }
            if (practice) o = new FwRule { Name = "FireGuard: practice", Direction = Dir.Out, Allow = false, Protocol = 256, Group = Fw.MyGroup };
            var x = o?.Clone() ?? new FwRule { Name = "", Direction = Dir.In, Allow = true, Protocol = 6, Group = Fw.MyGroup };
            TInput name = null, app = null, lp = null, rp = null, ra = null, desc = null, why = null;
            TSegment dir = null, act = null; TCombo proto = null; TCheck[] prof = null; TCheck on = null;
            var protos = new[] { 6, 17, 256, 1, 58 };
            FwRule result = null;
            int r = Dialogs.Custom(this, practice ? I18n.T("🧪 막을 규칙 연습") : o == null ? I18n.T("새 규칙") : I18n.T("규칙 고치기"), practice ? I18n.T("방화벽에 넣지 않고, 넣었다면 무엇이 막혔을지만 적습니다.") : "", new[] { I18n.T("저장"), I18n.T("취소") }, b =>
            {
                Control Lbl(string s) => L.Text(s, true);
                name = new TInput(460) { Text = x.Name }; b.Body.Controls.Add(Lbl("이름")); b.Body.Controls.Add(name);
                dir = new TSegment(I18n.T("들어오는"), I18n.T("나가는")) { SelectedIndex = x.Direction == Dir.In ? 0 : 1 };
                act = new TSegment(I18n.T("허용"), I18n.T("차단")) { SelectedIndex = x.Allow ? 0 : 1 };
                b.Body.Controls.Add(Lbl("방향 · 동작")); b.Body.Controls.Add(L.Row(dir, act));
                app = new TInput(380) { Text = x.App };
                var browse = Btn("찾아보기"); browse.Click += (s, e) => { using (var d = new OpenFileDialog { Filter = "exe|*.exe|*.*|*.*" }) if (d.ShowDialog(b) == DialogResult.OK) app.Text = d.FileName; };
                b.Body.Controls.Add(Lbl("프로그램 (비우면 모든 프로그램)")); b.Body.Controls.Add(L.Row(app, browse));
                proto = new TCombo(160, protos.Select(p => (object)Fw.ProtocolName(p)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(protos, x.Protocol)) };
                lp = new TInput(140) { Text = x.LocalPorts == "*" ? "" : x.LocalPorts }; rp = new TInput(140) { Text = x.RemotePorts == "*" ? "" : x.RemotePorts };
                b.Body.Controls.Add(Lbl("프로토콜 · 이 PC 의 포트 · 상대 포트 (예: 80,443 또는 5000-5010, 비우면 모두)")); b.Body.Controls.Add(L.Row(proto, lp, rp));
                ra = new TInput(460) { Text = x.RemoteAddresses == "*" ? "" : x.RemoteAddresses };
                b.Body.Controls.Add(Lbl("상대 주소 (예: 192.168.0.0/24, LocalSubnet — 비우면 모두)")); b.Body.Controls.Add(ra);
                prof = Fw.ProfileTypes.Select(t => new TCheck(Fw.ProfileName(t)) { Checked = (x.Profiles & t) != 0 }).ToArray();
                b.Body.Controls.Add(Lbl("프로필")); b.Body.Controls.Add(L.Row(prof));
                desc = new TInput(460) { Text = x.Description }; b.Body.Controls.Add(Lbl("설명")); b.Body.Controls.Add(desc);
                why = new TInput(460) { Text = o == null || practice ? "" : Reasons.Of(o) }; why.Box.MaxLength = 300; if (!practice) { b.Body.Controls.Add(Lbl("이유 (왜 두는 규칙인지 · 이 PC 에만 남음)")); b.Body.Controls.Add(why); }
                on = new TCheck("규칙 켜기") { Checked = x.Enabled }; if (!practice) b.Body.Controls.Add(on);
                if (practice) act.Enabled = false;
                b.CanClose = res =>
                {
                    if (res != 0) return true;
                    if (string.IsNullOrWhiteSpace(name.Text)) { Dialogs.Info(b, "이름을 넣으세요."); return false; }
                    int pr = protos[Math.Max(0, proto.SelectedIndex)];
                    if ((pr != 6 && pr != 17) && (lp.Text.Trim().Length > 0 || rp.Text.Trim().Length > 0)) { Dialogs.Info(b, "포트는 TCP · UDP 규칙에서만 쓸 수 있습니다."); return false; }
                    if (app.Text.Trim().Length > 0 && !File.Exists(Fw.Expand(app.Text.Trim())) && !Dialogs.Confirm(b, "그 프로그램 파일이 없습니다. 그래도 저장할까요?", "저장")) return false;
                    int mask = 0; for (int i = 0; i < 3; i++) if (prof[i].Checked) mask |= Fw.ProfileTypes[i];
                    if (mask == 0) { Dialogs.Info(b, "프로필을 하나 이상 고르세요."); return false; }
                    result = x.Clone();
                    result.Name = name.Text.Trim(); result.Direction = dir.SelectedIndex == 0 ? Dir.In : Dir.Out; result.Allow = act.SelectedIndex == 0;
                    result.App = app.Text.Trim(); result.Protocol = pr; result.LocalPorts = lp.Text.Trim(); result.RemotePorts = rp.Text.Trim();
                    result.RemoteAddresses = ra.Text.Trim(); result.Profiles = mask == 7 ? 0x7FFFFFFF : mask; result.Description = desc.Text.Trim(); result.Enabled = on.Checked; result.Why = why.Text.Trim(); result.Com = null;
                    return true;
                };
            }, 560);
            return r == 0 ? result : null;
        }

        // ── 🧪 실험실 ──
        readonly Watch _watch = new Watch();
        Timer _watchTimer;
        DateTime _lastClean = DateTime.MinValue;

        /// <summary>실험실 기능용 감시 (4초마다). 켜진 실험 기능이 없으면 아무것도 하지 않음</summary>
        void StartWatch()
        {
            var care = new Timer { Interval = 10000 }; care.Tick += (s, e) => CareTick(); care.Start(); FormClosed += (s, e) => care.Dispose();
            _watchTimer = new Timer { Interval = 4000 };
            _watchTimer.Tick += async (s, e) =>
            {
                bool la = Labs.On(Labs.ListenAlert), cl = Labs.On(Labs.ConnLog);
                if (la || cl)
                {
                    var fresh = await _watch.Tick(la, cl);
                    if (IsDisposed) return;
                    if (la && fresh.Count > 0) AlertNewPorts(fresh);
                }
                else _watch.Reset();
                if (Labs.On(Labs.TempBlock) && CanEdit && (DateTime.Now - _lastClean).TotalSeconds >= 60)
                {
                    _lastClean = DateTime.Now;
                    int n = await Task.Run(() => { try { return TempBlock.CleanExpired(Src); } catch { return 0; } });
                    if (n > 0 && !IsDisposed) Banner(I18n.F("🧪 일시 차단 규칙 {0}개가 시간이 지나 풀렸습니다.", n), ("닫기", () => Banner(null), false));
                }
            };
            _watchTimer.Start();
            FormClosed += (s, e) => _watchTimer.Dispose();
        }

        void AlertNewPorts(List<PortEntry> fresh)
        {
            var x = fresh[0];
            Kit.Log("새로 열린 포트: " + string.Join(", ", fresh.Select(p => $"{p.Process} {p.Proto} {p.LocalPort}")));
            Banner(I18n.F("🧪 {0} 이(가) 다른 기기에서 접속할 수 있는 {1} {2} 포트를 열었습니다.", x.Process, x.Proto.Replace("v6", ""), x.LocalPort) + (fresh.Count > 1 ? " " + I18n.F("(외 {0}개)", fresh.Count - 1) : ""),
                ("포트 보기", () => { Banner(null); ShowPage("ports"); }, true), ("닫기", () => Banner(null), false));
            if (Form.ActiveForm != this) Flash();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags, uCount, dwTimeout; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO fi);
        void Flash()
        {
            try { var fi = new FLASHWINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(FLASHWINFO)), hwnd = Handle, dwFlags = 3 | 12 /* ALL | TIMERNOFG */, uCount = 5 }; FlashWindowEx(ref fi); } catch { }
        }

        /// <summary>표 하나를 보여 주는 창</summary>
        void ShowTable(string title, string desc, string[] cols, int[] widths, List<string[]> rows)
        {
            Dialogs.Custom(this, title, desc, new[] { I18n.T("닫기") }, b =>
            {
                var l = new TList { Size = new Size(T.Dpi(856), T.Dpi(400)) };
                for (int i = 0; i < cols.Length; i++) l.Col(cols[i], widths[i]);
                l.SetRowHeight(26);
                l.SetRows(rows.Select(r => new TRow(r, r)));
                b.Body.Controls.Add(l);
            }, 900);
        }

        bool _labBusy;
        void BuildLabs(FlowLayoutPanel f)
        {
            Header(f, "실험실", "아직 다듬는 중인 기능을 먼저 써 볼 수 있습니다. 모두 기본으로 꺼져 있습니다.");
            var warn = new TCard("⚠ 실험 기능");
            Full(warn, L.Text("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요."));
            f.Controls.Add(warn);
            RevertAllCard(f);

            TCard Lab(string key, string title, string desc, Func<bool> confirmOn = null)
            {
                var c = new TCard("🧪 " + title, desc);
                var on = new TCheck("켜기") { Checked = Labs.On(key) };
                on.CheckedChanged += (s, e) =>
                {
                    if (_labBusy) return;
                    if (on.Checked && confirmOn != null && !confirmOn()) { _labBusy = true; on.Checked = false; _labBusy = false; return; }
                    Labs.Set(key, on.Checked);
                    Kit.Log($"실험실 {key}: {(on.Checked ? "켬" : "끔")}");
                    BeginInvoke(new Action(RefreshPage));
                };
                Row(c, "사용", on);
                f.Controls.Add(c);
                return c;
            }

            // 1) 새로 열린 포트 알림
            var la = Lab(Labs.ListenAlert, "새로 열린 포트 알림", "FireGuard 창이 열려 있는 동안, 어떤 프로그램이 다른 기기에서 접속할 수 있는 포트를 새로 열면 창 위에 알려 줍니다.");
            if (Labs.On(Labs.ListenAlert)) Full(la, Sub("4초마다 살펴봅니다. 창을 닫으면 멈춥니다."));

            // 2) 연결 기록
            var cl = Lab(Labs.ConnLog, "연결 기록", "FireGuard 창이 열려 있는 동안 새로 맺어진 연결(시각 · 프로그램 · 상대 주소)을 모아 둡니다. 창을 닫으면 사라지니 필요하면 CSV 로 저장하세요.");
            if (Labs.On(Labs.ConnLog))
            {
                int n; lock (_watch.Log) n = _watch.Log.Count;
                var view = Btn("기록 보기"); var save = Btn("CSV 저장"); var clear = Btn("지우기");
                view.Click += (s, e) =>
                {
                    List<string[]> rows;
                    lock (_watch.Log) rows = _watch.Log.AsEnumerable().Reverse().Select(c => new[] { c.Time.ToString("HH:mm:ss"), c.Process, c.Pid.ToString(), c.Proto, c.Remote, Rdns.Name(IPAddress.TryParse(c.RemoteIp, out var ip) ? ip : null), c.Path }).ToList();
                    ShowTable(I18n.T("🧪 연결 기록"), I18n.F("새로 맺어진 연결 {0}개 (최근 것부터)", rows.Count), new[] { "시각", "프로그램", "PID", "프로토콜", "원격 주소", "원격 이름", "경로" }, new[] { 80, 150, 60, 70, 190, 200, 300 }, rows);
                };
                save.Click += (s, e) =>
                {
                    using (var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "FireGuard-connections-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" })
                        if (d.ShowDialog(this) == DialogResult.OK) try { _watch.SaveCsv(d.FileName); } catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                };
                clear.Click += (s, e) => { lock (_watch.Log) _watch.Log.Clear(); RefreshPage(); };
                Row(cl, "기록", L.Row(view, save, clear, L.Text(I18n.F("{0}개 모임", n), true)));
            }

            // 연결 되감기 · 연습 모드
            RewindCard(Lab(Labs.Rewind, "연결 되감기", "어떤 프로그램이 언제 어디에 연결돼 있었는지 이 PC 에만 적어 두고, 시각을 골라 되돌아봅니다."));
            PracticeCard(Lab(Labs.Practice, "연습 모드", "막는 규칙을 진짜로 넣기 전에, 넣었다면 무엇이 막혔을지 며칠 동안 적어 봅니다."));

            // 3) 일시 차단
            var tb = Lab(Labs.TempBlock, "일시 차단", "포트 · 프로그램 화면에 '🧪 잠시 차단'이 생깁니다. 프로그램의 연결을 15분 ~ 8시간만 막고, 시간이 지나면 FireGuard 가 규칙을 지웁니다.");
            if (Labs.On(Labs.TempBlock))
            {
                var info = L.Text("읽는 중…", true);
                var free = Btn("모두 지금 풀기"); free.Enabled = false;
                Row(tb, "지금 걸린 것", L.Row(info, free));
                if (!CanEdit) Full(tb, Sub("관리자 권한이 없어 시간이 지나도 규칙을 지우지 못합니다."));
                List<FwRule> act = null;
                Task.Run(() => { try { return TempBlock.Active(Rules()); } catch { return new List<FwRule>(); } }).ContinueWith(t =>
                {
                    if (info.IsDisposed) return;
                    act = t.Result;
                    info.Text = act.Count == 0 ? I18n.T("없음") : string.Join(" · ", act.Where(r => r.Direction == Dir.Out).Select(r => Path.GetFileName(r.App) + " ~" + TempBlock.Until(r)?.ToString("HH:mm")));
                    free.Enabled = act.Count > 0;
                }, TaskScheduler.FromCurrentSynchronizationContext());
                free.Click += (s, e) => { if (act != null && Change(new ChangeSet { Title = I18n.T("일시 차단 풀기") }.Do(act.Select(NetNow.Change.Remove)), "", null, "풀기")) RefreshPage(); };
            }

            // 4) 차단된 연결 기록
            var bl = Lab(Labs.BlockedLog, "차단된 연결 보기", "Windows 방화벽이 막은 연결을 보안 로그(이벤트 5157)에서 읽어 보여 줍니다. Windows 의 감사 기록이 켜져 있어야 쌓입니다.");
            if (Labs.On(Labs.BlockedLog))
            {
                bool? audit = _demo ? false : BlockedLog.AuditOn();
                Row(bl, "Windows 기록", L.Text(audit == true ? I18n.T("켜짐 — 막힌 연결이 보안 로그에 쌓입니다") : audit == false ? I18n.T("꺼짐 — 새로 막힌 연결은 기록되지 않습니다") : I18n.T("알 수 없음 (관리자 권한 필요)"), true));
                var view = Btn("차단 기록 보기", BtnKind.Primary);
                var setOn = Btn("Windows 기록 켜기"); var setOff = Btn("Windows 기록 끄기");
                view.Click += async (s, e) =>
                {
                    view.Enabled = false;
                    List<BlockedLog.Item> items = null; string err = null;
                    try { items = _demo ? new List<BlockedLog.Item>() : await Task.Run(() => BlockedLog.Read(1000)); } catch (Exception ex) { err = ex.GetBaseException().Message; }
                    if (view.IsDisposed) return;
                    view.Enabled = true;
                    if (err != null) { Dialogs.Error(this, I18n.T("보안 로그를 읽지 못했습니다 (관리자 권한 필요)") + " — " + err); return; }
                    ShowTable(I18n.T("🧪 차단된 연결"), I18n.F("최근 {0}개 (최근 것부터)", items.Count), new[] { "시각", "프로그램", "방향", "프로토콜", "보낸 쪽", "받는 쪽" }, new[] { 130, 280, 70, 70, 170, 170 },
                        items.Select(x => new[] { x.Time.ToString("MM-dd HH:mm:ss"), x.App, x.Dir, x.Proto, x.Source, x.Dest }).ToList());
                };
                setOn.Click += (s, e) =>
                {
                    if (!CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return; }
                    if (!Dialogs.Confirm(this, "Windows 의 감사 정책(시스템 설정)을 바꿉니다: '필터링 플랫폼 연결'의 실패 기록을 켭니다.\n\n막힌 연결마다 보안 로그에 기록이 쌓여 로그가 빨리 커지고, 오래된 보안 기록이 먼저 밀려날 수 있습니다. 다 보면 여기서 끄세요.", "켜기", "취소", true)) return;
                    if (!_demo) { Tweaks.NoteAuditOn(audit == true); if (!BlockedLog.SetAudit(true)) Dialogs.Error(this, "감사 정책을 바꾸지 못했습니다."); }
                    RefreshPage();
                };
                setOff.Click += (s, e) =>
                {
                    if (!CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return; }
                    if (!_demo) { if (BlockedLog.SetAudit(false)) Tweaks.ForgetAudit(); else Dialogs.Error(this, "감사 정책을 바꾸지 못했습니다."); }
                    RefreshPage();
                };
                Full(bl, L.Row(view, audit == true ? setOff : setOn));
            }

            // 5) 연결 품질 측정
            var qc = Lab(Labs.Quality, "연결 품질 측정", "ping 을 30번 보내 지연(평균 · 최소 · 최대) · 흔들림(지터) · 손실을 잽니다. 아래 시스템 튜닝을 켜기 전과 다시 시작한 뒤를 비교해 보세요.");
            if (Labs.On(Labs.Quality)) QualityRows(qc);

            // 6~8) 시스템 튜닝 (Windows 네트워크 설정을 바꿈)
            foreach (var tw in Tweaks.All) TweakCard(f, tw);
        }

        void QualityRows(TCard qc)
        {
            var host = new TInput(220);
            var saved = Kit.Get("lab.quality.host", "");
            host.Box.Text = saved != "" ? saved : _demo ? "192.168.0.1" : Quality.Gateway();
            var go = Btn("측정", BtnKind.Primary);
            var res = L.Text("", true);
            Row(qc, "대상", L.Row(host, go));
            Row(qc, "결과", res);
            var hist = Kit.Get("lab.quality.history", "");
            if (hist != "") Full(qc, Sub(I18n.T("최근 측정") + "\n" + hist));
            Full(qc, Sub("처음 값은 공유기(기본 게이트웨이) 주소 — 집 안 네트워크의 품질입니다. 인터넷까지 재려면 1.1.1.1 같은 주소를 넣으세요."));
            go.Click += async (s, e) =>
            {
                string h = host.Box.Text.Trim();
                if (h == "" || _demo) return;
                Kit.Set("lab.quality.host", h);
                go.Enabled = false;
                try
                {
                    var r = await Quality.Measure(h, 30, i => { if (!res.IsDisposed) res.Text = I18n.F("측정 중… {0}/30", i); });
                    var line = r.Time.ToString("MM-dd HH:mm") + "  " + r.Text;
                    Kit.Set("lab.quality.history", string.Join("\n", new[] { line }.Concat(Kit.Get("lab.quality.history", "").Split('\n').Where(x => x != "")).Take(5)));
                    Kit.Log("연결 품질: " + r.Text);
                    if (!IsDisposed) RefreshPage();
                }
                catch (Exception ex) { if (!res.IsDisposed) { res.Text = I18n.T("측정하지 못했습니다") + " — " + ex.Message; go.Enabled = true; } }
            };
        }

        /// <summary>시스템 튜닝 카드: 켤 때 경고 · 원래 값 백업, 끌 때 정확히 되돌림</summary>
        void TweakCard(FlowLayoutPanel f, Tweak tw)
        {
            int n = Tweaks.AppliedCount(tw.Key);
            if (!_demo && Labs.On(tw.Key) != (n > 0)) Labs.Set(tw.Key, n > 0);   // 백업 파일이 기준
            var c = new TCard("🧪 " + I18n.T(tw.Title), I18n.T(tw.Desc));
            var on = new TCheck("켜기") { Checked = n > 0 };
            on.CheckedChanged += (s, e) =>
            {
                if (_labBusy) return;
                bool want = on.Checked;
                if (!(want ? TweakOn(tw) : TweakOff(tw))) { _labBusy = true; on.Checked = !want; _labBusy = false; return; }
                BeginInvoke(new Action(RefreshPage));
            };
            Row(c, "사용", on);
            Full(c, L.Color_(I18n.T("⚙ Windows 시스템 설정을 바꿉니다 — 켤 때 바꾸는 값을 보여 주고, 끄면 원래 값으로 돌아갑니다."), T.Cur.Warn));
            if (n > 0) Row(c, "바뀐 값", L.Text(I18n.F("{0}개 · Windows 를 다시 시작해야 적용됩니다", n), true));
            f.Controls.Add(c);
        }

        internal bool TweakOn(Tweak tw, IWin32Window owner = null)
        {
            var o = owner ?? this;
            if (_demo) return false;
            if (!Kit.IsAdmin) { Dialogs.Error(o, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return false; }
            List<(string where, string label, string now, string next)> pv;
            try { pv = Tweaks.Preview(tw); } catch (Exception ex) { Dialogs.Error(o, ex.Message); return false; }
            if (pv.Count == 0) { Dialogs.Error(o, "바꿀 대상이 없습니다 (켜져 있는 유선 · 무선 어댑터가 없음)"); return false; }
            var list = string.Join("\n", pv.Take(10).Select(p => "• " + p.where + (p.label != "" ? "\n   " + p.label : "") + "\n   " + p.now + "  →  " + p.next))
                + (pv.Count > 10 ? "\n" + I18n.F("(외 {0}개)", pv.Count - 10) : "");
            var text = I18n.F("Windows 시스템 설정(레지스트리)을 바꿉니다: {0}", I18n.T(tw.Title))
                + "\n\n" + I18n.T("바꾸는 값 (지금 → 새 값)") + "\n" + list
                + "\n\n" + I18n.T("생길 수 있는 문제") + "\n" + I18n.T(tw.Risk)
                + "\n\n" + I18n.T("되돌리는 법") + "\n" + I18n.F("이 스위치를 끄거나 '실험실 › 모두 되돌리기'를 누르면 바꾸기 전 값으로 정확히 돌아갑니다 (원래 없던 값은 지움). FireGuard 를 지운 뒤라면 {0} 을(를) 두 번 눌러 실행하세요.", Tweaks.RestoreRegFile)
                + "\n\n" + I18n.T("바뀐 값은 Windows 를 다시 시작해야 적용됩니다.");
            if (Dialogs.Custom(o, I18n.T("⚠ 시스템 설정 변경"), text, new[] { I18n.T("이해했고 켭니다"), I18n.T("취소") }, null, 720) != 0) return false;
            try
            {
                int n = Tweaks.Apply(tw);
                Labs.Set(tw.Key, true);
                Banner(I18n.F("🧪 {0}: 값 {1}개를 바꿨습니다. Windows 를 다시 시작하면 적용됩니다.", I18n.T(tw.Title), n), ("닫기", () => Banner(null), false));
                return true;
            }
            catch (Exception ex)
            {
                Kit.Log("튜닝 실패 " + tw.Key + ": " + ex);
                var errs = Tweaks.Revert(tw.Key);   // 반쯤 바뀐 것도 원래대로
                Labs.Set(tw.Key, Tweaks.Applied(tw.Key));
                Dialogs.Error(o, I18n.T("바꾸지 못해 원래 값으로 되돌렸습니다.") + " — " + ex.Message + (errs.Count > 0 ? "\n\n" + string.Join("\n", errs) : ""));
                return false;
            }
        }

        internal bool TweakOff(Tweak tw, IWin32Window owner = null)
        {
            var o = owner ?? this;
            if (_demo) return true;
            if (!Kit.IsAdmin) { Dialogs.Error(o, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return false; }
            var errs = Tweaks.Revert(tw.Key);
            Labs.Set(tw.Key, Tweaks.Applied(tw.Key));
            if (errs.Count > 0) { Dialogs.Error(o, I18n.T("일부 값을 되돌리지 못했습니다. 다시 시도하세요.") + "\n\n" + string.Join("\n", errs)); return false; }
            Banner(I18n.F("🧪 {0}: 원래 값으로 되돌렸습니다. Windows 를 다시 시작하면 적용됩니다.", I18n.T(tw.Title)), ("닫기", () => Banner(null), false));
            return true;
        }

        /// <summary>실험실 › 모두 되돌리기: 실험 기능을 모두 끄고, 실험실이 바꾼 Windows 설정을 원래대로, 일시 차단 규칙을 풂</summary>
        void RevertAllCard(FlowLayoutPanel f)
        {
            var c = new TCard("↩ 모두 되돌리기", "실험 기능을 모두 끄고, 실험실이 바꾼 Windows 설정(네트워크 튜닝 · 감사 정책)을 바꾸기 전 값으로 돌리고, 일시 차단 규칙을 풉니다.");
            var b = Btn("모두 되돌리기", BtnKind.Danger);
            bool any = !_demo && Tweaks.AnyBackup();
            Row(c, any ? I18n.T("되돌릴 시스템 설정 있음") : I18n.T("바뀐 시스템 설정 없음"), b);
            if (any) Full(c, Sub(I18n.F("FireGuard 를 지운 뒤에는 {0} 을(를) 실행하면 원래 값으로 돌아갑니다.", Tweaks.RestoreRegFile)));
            b.Click += async (s, e) =>
            {
                if (_demo) return;
                if (!Dialogs.Confirm(this, "실험 기능을 모두 끄고 실험실이 바꾼 Windows 설정을 원래 값으로 되돌립니다. 일시 차단 규칙도 지금 풉니다.", "모두 되돌리기", "취소", true)) return;
                if (!Kit.IsAdmin) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return; }
                b.Enabled = false;
                var errs = await Task.Run(() =>
                {
                    var er = Tweaks.RevertAll();
                    try { Changes.Commit(new ChangeSet { Title = I18n.T("일시 차단 풀기") }.Do(TempBlock.Active(Src.Rules()).Select(NetNow.Change.Remove)), Src); } catch (Exception ex) { er.Add(I18n.T("일시 차단 풀기") + " — " + ex.Message); }
                    return er;
                });
                foreach (var k in Labs.AllKeys) Labs.Set(k, Tweaks.Applied(k));
                Kit.Log("실험실 모두 되돌리기: 오류 " + errs.Count);
                if (IsDisposed) return;
                if (errs.Count > 0) Dialogs.Error(this, I18n.T("일부 값을 되돌리지 못했습니다. 다시 시도하세요.") + "\n\n" + string.Join("\n", errs));
                else Banner("실험실을 모두 되돌렸습니다. 네트워크 설정은 Windows 를 다시 시작하면 원래대로 적용됩니다.", ("닫기", () => Banner(null), false));
                RefreshPage();
            };
            f.Controls.Add(c);
        }

        public override IEnumerable<KeyValuePair<string, Action>> DevDialogs(string page)
        {
            KeyValuePair<string, Action> K(string n, Action a) => new KeyValuePair<string, Action>(n, a);
            if (page == "rules") { yield return K("edit", () => EditRule(_dRules[3])); yield return K("history", HistoryDialog); }
            if (page == "home") yield return K("situation", () => EditSituation(Situations.All(Src)[0]));
            if (page == "ports") { yield return K("brief", () => TempAllowDialog(_dPorts[1])); yield return K("block", () => { _demoRisks = new List<Risk> { new Risk { Level = 2, Text = I18n.F("지금 {0} 에 접속해 있는 다른 기기 {1}대가 끊깁니다 ({2} {3} 포트). 원격으로 이 PC 를 쓰고 있다면 여기서 갇힙니다.", "FarHand", 1, "TCP", 9400) } }; Change(new ChangeSet { Title = I18n.F("{0} 차단", "FarHand") }.Add(new FwRule { Name = "FireGuard: block FarHand.exe (in)", App = @"C:\Program Files\FarHand\FarHand.exe", Allow = false }), "", null, "막기", true); _demoRisks = null; }); }
            if (page == "today") { yield return K("peers", () => PeersDialog(_radar.Today.Apps.First(a => a.Name == "chrome"))); yield return K("options", () => TodayOptions()); }
            if (page == "labs") { yield return K("rewind", RewindDialog); yield return K("practice", () => PracticeDialog(_radar.Practice.Items[0])); }
            if (page == "apps") foreach (var d in AppDialogs()) yield return d;
            foreach (var d in base.DevDialogs(page)) yield return d;
        }
    }
}
