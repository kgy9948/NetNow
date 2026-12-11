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
    public sealed class MainForm : KitForm
    {
        static bool _demo;
        static List<FwProfile> _dProfiles;
        static List<FwRule> _dRules;
        static List<PortEntry> _dPorts;
        static string _ruleFilterApp;   // 포트 화면에서 '규칙 보기' → 규칙 화면 검색

        public MainForm() : base(1180, 760)
        {
            AddPage("home", "상태", "", BuildHome);
            AddFillPage("ports", "포트 · 프로그램", "", BuildPorts);
            AddFillPage("rules", "방화벽 규칙", "", BuildRules);
            AddSettingsPage();
            if (!Kit.IsAdmin && !DevShot.On) Shown += (s, e) => Banner("관리자 권한이 없어 보기만 할 수 있습니다. 규칙을 바꾸려면 NetNow 를 다시 실행해 권한을 허용하세요.", ("닫기", () => Banner(null), false));
        }

        // ── 데이터 (시연 화면은 예시 값 — 실제 PC 의 주소 · 이름이 찍히지 않게) ──
        static List<FwProfile> Profiles() => _demo ? _dProfiles : Fw.Profiles();
        static List<FwRule> Rules() => _demo ? _dRules : Fw.Rules();
        static List<PortEntry> PortList() => _demo ? _dPorts : Ports.All();
        static bool CanEdit => _demo || Kit.IsAdmin;

        public static void Demo()
        {
            _demo = true;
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
                R("NetNow: block game.exe (out)", Dir.Out, false, @"D:\Games\game.exe", 256, "*", grp: "NetNow"),
                R("ServerNow", Dir.In, true, @"C:\Program Files\ServerNow\ServerNow.exe", 6, "8080", 6),
                R("원격 데스크톱 - 사용자 모드(TCP-In)", Dir.In, true, @"%SystemRoot%\system32\svchost.exe", 6, "3389", 0x7FFFFFFF, false, "@FirewallAPI.dll,-28752"),
                R("NetNow: allow TCP 25565", Dir.In, true, "", 6, "25565", 2, true, "NetNow"),
            };
            PortEntry P(string proto, string ip, int port, string state, int pid, string name, string path, string svc = "", string rip = null, int rport = 0) =>
                new PortEntry { Proto = proto, LocalIp = IPAddress.Parse(ip), LocalPort = port, State = state, Pid = pid, Process = name, Path = path, Services = svc, RemoteIp = rip == null ? null : IPAddress.Parse(rip), RemotePort = rport };
            _dPorts = new List<PortEntry>
            {
                P("TCP", "0.0.0.0", 8080, "LISTEN", 4120, "ServerNow", @"C:\Program Files\ServerNow\ServerNow.exe"),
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
            if (!CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. NetNow 를 관리자 권한으로 다시 실행하세요."); return false; }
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
                all.Click += (s, e) => { if (Try(() => { foreach (var p in off) Fw.SetEnabled(p.Type, true); }, "방화벽 켜기")) RefreshPage(); };
                Full(warn, L.Row(all, L.Text("다른 보안 프로그램(백신 · VPN)이 방화벽을 대신 맡고 있다면 그대로 두어도 됩니다.", true)));
                f.Controls.Add(warn);
            }

            foreach (var p in ps)
            {
                var c = new TCard(p.Name + (p.Current ? I18n.T("  · 지금 사용 중") : ""), p.Type == 1 ? I18n.T("회사 · 학교 도메인에 가입한 PC 의 네트워크") : p.Type == 2 ? I18n.T("집 · 믿을 수 있는 네트워크") : I18n.T("카페 · 공공 Wi-Fi 같은 믿을 수 없는 네트워크"));
                var on = new TCheck("방화벽 켜기") { Checked = p.Enabled };
                var pp = p;
                on.CheckedChanged += (s, e) =>
                {
                    if (!on.Checked && !Dialogs.Confirm(this, I18n.F("{0} 프로필의 방화벽을 끕니다. 이 네트워크의 다른 기기가 PC 의 열린 포트에 바로 접속할 수 있게 됩니다.", pp.Name), "끄기", "취소", true)) { on.Checked = true; return; }
                    if (!Try(() => Fw.SetEnabled(pp.Type, on.Checked), "방화벽 설정")) on.Checked = !on.Checked;
                };
                Row(c, "방화벽", on);
                var inb = new TSegment(I18n.T("차단 (권장)"), I18n.T("허용")) { SelectedIndex = p.InboundBlock ? 0 : 1 };
                inb.SelectedIndexChanged += (s, e) => { if (!Try(() => Fw.SetDefault(pp.Type, Dir.In, inb.SelectedIndex == 0), "기본 동작 바꾸기")) RefreshPage(); };
                Row(c, "들어오는 연결 (규칙 없음)", inb);
                var outb = new TSegment(I18n.T("허용 (기본)"), I18n.T("차단")) { SelectedIndex = p.OutboundBlock ? 1 : 0 };
                outb.SelectedIndexChanged += (s, e) =>
                {
                    if (outb.SelectedIndex == 1 && !Dialogs.Confirm(this, "나가는 연결을 기본으로 막으면, 허용 규칙이 없는 모든 프로그램이 인터넷에 접속하지 못합니다. 브라우저 · 게임 · 업데이트도 막힐 수 있습니다.", "차단", "취소", true)) { outb.SelectedIndex = 0; return; }
                    if (!Try(() => Fw.SetDefault(pp.Type, Dir.Out, outb.SelectedIndex == 1), "기본 동작 바꾸기")) RefreshPage();
                };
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
            list.Col("프로그램", 230).Col("PID", 70, 1).Col("프로토콜", 80).Col("로컬 주소", 200).Col("원격 주소", 200).Col("상태", 90).Col("방화벽 규칙", 200);
            var page = ListPage("포트 · 프로그램", "어떤 프로그램이 어떤 포트를 쓰는지. '받는 중'은 다른 기기의 접속을 기다리는 포트입니다.", list, out var tools, out var status);
            var mode = new TCombo(220, I18n.T("받는 중인 포트만"), I18n.T("연결까지 모두"), I18n.T("다른 기기에서 접속 가능한 것만"));
            mode.SelectedIndex = (int)Kit.GetNum("ports.mode", 0);
            var find = new TInput(200);
            var refresh = Btn("새로 고침", BtnKind.Primary);
            var block = Btn("이 프로그램 차단");
            var allow = Btn("이 포트 허용");
            var rules = Btn("규칙 보기");
            var reveal = Btn("위치 열기");
            tools.Controls.AddRange(new Control[] { mode, find, refresh, block, allow, rules, reveal });
            List<PortEntry> data = null; List<FwRule> fw = null;
            void Fill()
            {
                string q = find.Text.Trim();
                var rows = new List<TRow>();
                foreach (var x in data ?? new List<PortEntry>())
                {
                    if (mode.SelectedIndex == 0 && !x.Listening) continue;
                    if (mode.SelectedIndex == 2 && !(x.Listening && x.AllInterfaces)) continue;
                    if (q.Length > 0 && x.Who.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && !x.LocalPort.ToString().Contains(q) && x.Path.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var rc = fw == null ? default : Ports.RulesFor(x.Path, fw);
                    string fwText = string.Join(" · ", new[] { rc.allowIn > 0 ? I18n.F("들어오는 허용 {0}", rc.allowIn) : null, rc.blockIn > 0 ? I18n.F("들어오는 차단 {0}", rc.blockIn) : null, rc.allowOut > 0 ? I18n.F("나가는 허용 {0}", rc.allowOut) : null, rc.blockOut > 0 ? I18n.F("나가는 차단 {0}", rc.blockOut) : null }.Where(s => s != null));
                    var row = new TRow(x, x.Who, x.Pid.ToString(), x.Proto, x.Local, x.Remote, Ports.StateText(x.State), fwText).K(x.Who, x.Pid, x.Proto, x.LocalPort, x.Remote, x.State, fwText);
                    if (rc.blockIn + rc.blockOut > 0) row.Fore = T.Cur.Warn;
                    rows.Add(row);
                }
                list.SetRows(rows);
                status.Text = I18n.F("{0}개 · 프로그램 {1}개", rows.Count, rows.Select(r => ((PortEntry)r.Tag).Pid).Distinct().Count()) + (Kit.IsAdmin || _demo ? "" : "   ·   " + I18n.T("관리자 권한이 아니면 일부 프로그램 경로가 보이지 않습니다"));
            }
            async void Load()
            {
                refresh.Enabled = false; status.Text = I18n.T("읽는 중…");
                try { var r = await Task.Run(() => (PortList(), Rules())); data = r.Item1; fw = r.Item2; }
                catch (Exception ex) { status.Text = ex.Message; }
                if (list.IsDisposed) return;
                refresh.Enabled = true; Fill();
            }
            PortEntry Sel() => list.SelectedRows.FirstOrDefault()?.Tag as PortEntry;
            mode.SelectedIndexChanged += (s, e) => { Kit.Set("ports.mode", mode.SelectedIndex); Fill(); };
            find.Box.TextChanged += (s, e) => Fill();
            refresh.Click += (s, e) => Load();
            reveal.Click += (s, e) => { var x = Sel(); if (x != null && File.Exists(x.Path)) Kit.Reveal(x.Path); };
            rules.Click += (s, e) => { var x = Sel(); if (x == null) return; _ruleFilterApp = string.IsNullOrEmpty(x.Path) ? x.Process : Path.GetFileName(x.Path); ShowPage("rules"); };
            block.Click += (s, e) =>
            {
                var x = Sel(); if (x == null) { Dialogs.Info(this, "목록에서 프로그램을 고르세요."); return; }
                if (string.IsNullOrEmpty(x.Path) || x.Pid <= 4) { Dialogs.Info(this, "이 프로그램은 경로를 알 수 없어 프로그램 규칙을 만들 수 없습니다. '이 포트 허용' 처럼 포트 규칙을 쓰세요."); return; }
                int which = Dialogs.Choose(this, I18n.F("{0} 의 인터넷 · 네트워크 연결을 막습니다.\n{1}", x.Process, x.Path), "나가고 들어오는 연결 모두 막기", "나가는 연결만 막기", "취소");
                if (which < 0 || which == 2) return;
                var dirs = which == 0 ? new[] { Dir.In, Dir.Out } : new[] { Dir.Out };
                if (Try(() => { foreach (var d in dirs) Fw.Add(new FwRule { Name = $"NetNow: block {Path.GetFileName(x.Path)} ({(d == Dir.In ? "in" : "out")})", App = x.Path, Direction = d, Allow = false }); }, "차단 규칙 만들기")) Load();
            };
            allow.Click += (s, e) =>
            {
                var x = Sel(); if (x == null || !x.Listening) { Dialogs.Info(this, "목록에서 '받는 중'인 포트를 고르세요."); return; }
                bool udp = x.Proto.StartsWith("UDP");
                if (!Dialogs.Confirm(this, I18n.F("들어오는 {0} {1} 포트를 허용하는 규칙을 만듭니다 ({2}). 같은 네트워크의 다른 기기가 이 포트로 접속할 수 있게 됩니다.", udp ? "UDP" : "TCP", x.LocalPort, x.Process), "허용 규칙 만들기")) return;
                if (Try(() => Fw.Add(new FwRule { Name = $"NetNow: allow {(udp ? "UDP" : "TCP")} {x.LocalPort} ({x.Process})", Protocol = udp ? 17 : 6, LocalPorts = x.LocalPort.ToString(), App = x.Path, Direction = Dir.In, Allow = true }), "허용 규칙 만들기")) Load();
            };
            list.RowActivated += row => { if (!(row.Tag is PortEntry x)) return; _ruleFilterApp = string.IsNullOrEmpty(x.Path) ? x.Process : Path.GetFileName(x.Path); ShowPage("rules"); };
            Load();
            return page;
        }

        // ── 방화벽 규칙 ──
        Control BuildRules()
        {
            var list = new TList();
            list.Col("사용", 56).Col("이름", 320).Col("방향", 90).Col("동작", 70).Col("프로그램", 200).Col("프로토콜", 80).Col("포트", 120).Col("프로필", 130).Col("그룹", 160);
            var page = ListPage("방화벽 규칙", "Windows 방화벽의 규칙. 같은 연결에 허용과 차단 규칙이 모두 맞으면 차단이 이깁니다.", list, out var tools, out var status);
            var dir = new TCombo(150, I18n.T("모든 방향"), I18n.T("들어오는"), I18n.T("나가는"));
            var kind = new TCombo(170, I18n.T("모든 규칙"), I18n.T("켜진 규칙만"), I18n.T("차단 규칙만"), I18n.T("NetNow 가 만든 것"));
            dir.SelectedIndex = 0; kind.SelectedIndex = 0;
            var find = new TInput(200) { Text = _ruleFilterApp ?? "" }; _ruleFilterApp = null;
            var add = Btn("새 규칙", BtnKind.Primary);
            var edit = Btn("고치기");
            var toggle = Btn("켜기 · 끄기");
            var del = Btn("지우기");
            tools.Controls.AddRange(new Control[] { dir, kind, find, add, edit, toggle, del });
            List<FwRule> data = null;
            void Fill()
            {
                string q = find.Text.Trim();
                var rows = new List<TRow>();
                foreach (var r in data ?? new List<FwRule>())
                {
                    if (dir.SelectedIndex == 1 && r.Direction != Dir.In || dir.SelectedIndex == 2 && r.Direction != Dir.Out) continue;
                    if (kind.SelectedIndex == 1 && !r.Enabled || kind.SelectedIndex == 2 && r.Allow || kind.SelectedIndex == 3 && !r.Mine) continue;
                    if (q.Length > 0 && r.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && r.App.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && r.Service.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && r.LocalPorts != q) continue;
                    string grp = r.Group.StartsWith("@") ? I18n.T("(Windows)") : r.Group;
                    var row = new TRow(r, r.Enabled ? "●" : "○", r.Name, r.Direction == Dir.In ? I18n.T("들어오는") : I18n.T("나가는"), r.Allow ? I18n.T("허용") : I18n.T("차단"), r.AppText, r.ProtocolText, r.PortsText, r.ProfilesText, grp)
                        .K(r.Enabled ? 0 : 1, r.Name, (int)r.Direction, r.Allow ? 0 : 1, r.AppText, r.ProtocolText, r.PortsText, r.ProfilesText, grp);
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
            add.Click += (s, e) => { var r = EditRule(null); if (r != null && Try(() => Fw.Add(r), "규칙 만들기")) Load(); };
            edit.Click += (s, e) => { var o = Sel(); if (o == null) return; var r = EditRule(o); if (r != null && Try(() => Fw.Update(o, r), "규칙 고치기")) Load(); };
            toggle.Click += (s, e) => { var sel = list.SelectedRows.Select(x => (FwRule)x.Tag).ToList(); if (sel.Count == 0) return; bool on = !sel[0].Enabled; if (Try(() => { foreach (var r in sel) Fw.SetRuleEnabled(r, on); }, "규칙 켜기 · 끄기")) Load(); };
            del.Click += (s, e) =>
            {
                var sel = list.SelectedRows.Select(x => (FwRule)x.Tag).ToList(); if (sel.Count == 0) return;
                bool windows = sel.Any(r => r.Group.StartsWith("@"));
                if (!Dialogs.Confirm(this, I18n.F("규칙 {0}개를 지웁니다: {1}{2}", sel.Count, string.Join(", ", sel.Take(3).Select(r => r.Name)) + (sel.Count > 3 ? " …" : ""),
                    windows ? I18n.T("\n\nWindows 기본 규칙이 들어 있습니다. 지우는 대신 '켜기 · 끄기'로 끄는 것을 권장합니다 (Windows 기본 규칙은 되살리기 어렵습니다).") : ""), "지우기", "취소", true)) return;
                if (Try(() => { foreach (var r in sel) Fw.Remove(r); }, "규칙 지우기")) Load();
            };
            list.RowActivated += row => { if (!(row.Tag is FwRule o)) return; var r = EditRule(o); if (r != null && Try(() => Fw.Update(o, r), "규칙 고치기")) Load(); };
            Load();
            return page;
        }

        /// <summary>규칙 만들기 · 고치기 창. 취소하면 null</summary>
        FwRule EditRule(FwRule o)
        {
            if (!CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. NetNow 를 관리자 권한으로 다시 실행하세요."); return null; }
            var x = o?.Clone() ?? new FwRule { Name = "", Direction = Dir.In, Allow = true, Protocol = 6, Group = Fw.MyGroup };
            TInput name = null, app = null, lp = null, rp = null, ra = null, desc = null;
            TSegment dir = null, act = null; TCombo proto = null; TCheck[] prof = null; TCheck on = null;
            var protos = new[] { 6, 17, 256, 1, 58 };
            FwRule result = null;
            int r = Dialogs.Custom(this, o == null ? I18n.T("새 규칙") : I18n.T("규칙 고치기"), "", new[] { I18n.T("저장"), I18n.T("취소") }, b =>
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
                on = new TCheck("규칙 켜기") { Checked = x.Enabled }; b.Body.Controls.Add(on);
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
                    result.RemoteAddresses = ra.Text.Trim(); result.Profiles = mask == 7 ? 0x7FFFFFFF : mask; result.Description = desc.Text.Trim(); result.Enabled = on.Checked;
                    return true;
                };
            }, 560);
            return r == 0 ? result : null;
        }

        public override IEnumerable<KeyValuePair<string, Action>> DevDialogs(string page)
        {
            if (page == "rules") yield return new KeyValuePair<string, Action>("edit", () => EditRule(_dRules[3]));
            foreach (var d in base.DevDialogs(page)) yield return d;
        }
    }
}
