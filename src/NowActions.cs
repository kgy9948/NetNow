// Now 앱 포트에서 하는 일: 허용 · 차단 계획(바뀔 규칙을 먼저 보여 주고 실행, 실패하면 되돌림) · 남은 규칙 · 충돌 · 빈 포트 · 포트 바꾸기 · 멈추기 · 접속 확인
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NowKit;

namespace NetNow
{
    /// <summary>방화벽을 어떻게 바꿀지 (실행하기 전에 보여 주는 것)</summary>
    public sealed class FwPlan
    {
        public List<FwRule> Add = new List<FwRule>(), Disable = new List<FwRule>(), Enable = new List<FwRule>(), Remove = new List<FwRule>();
        public List<string> Notes = new List<string>();
        public bool Empty => Add.Count + Disable.Count + Enable.Count + Remove.Count == 0;
        public List<string> Lines()
        {
            string D(FwRule r) => $"{r.Name}  [{(r.Allow ? I18n.T("허용") : I18n.T("차단"))} · {r.ProtocolText} {r.PortsText} · {r.ProfilesText} · {NowApps.RemoteText(r)}]";
            return Add.Select(r => "+ " + I18n.T("만들기") + ": " + D(r)).Concat(Enable.Select(r => "● " + I18n.T("다시 켜기") + ": " + D(r)))
                .Concat(Disable.Select(r => "○ " + I18n.T("끄기") + ": " + D(r))).Concat(Remove.Select(r => "− " + I18n.T("지우기") + ": " + D(r))).ToList();
        }
    }

    /// <summary>문제 하나와 권하는 빈 포트</summary>
    public sealed class Conflict { public string Kind = "", Text = ""; public NowApp App; public bool Udp; public int Port, Free; public bool Serious; public NowPort Wish; }
    /// <summary>지운 앱이 남긴 규칙. Sure = 우리 앱의 규칙이 확실함</summary>
    public sealed class Leftover { public FwRule Rule; public bool Sure; public string Why = ""; }

    public static partial class NowApps
    {
        const string Marker = "FireGuard Now apps: ", OldMarker = "NetNow Now apps: ";   // 이 화면이 만든 규칙의 설명 (뒤에 앱 · 포트)
        const string SeenKey = "apps.seen", OffKey = "apps.off";

        public static string RemoteText(FwRule r)
        {
            var (h, n, s) = RemoteOf(r);
            return n ? I18n.T("모든 주소") : h ? I18n.T("같은 네트워크") + (s ? " +" : "") : I18n.T("정해 둔 주소");
        }

        // ── 허용 · 차단 ──
        static bool MineFor(FwRule r, NowPort p) => r.Mine && r.Direction == Dir.In && string.Equals(r.AppFull, p.Exe, StringComparison.OrdinalIgnoreCase) && r.Protocol == (p.Udp ? 17 : 6) && r.LocalPorts.Trim() == p.Port.ToString();
        static FwRule Make(NowPort p, bool allow, int profiles, bool anywhere) => new FwRule
        {
            Name = $"FireGuard: {(allow ? "allow" : "block")} {p.Proto} {p.Port} ({p.App.Name}{(allow && !anywhere ? ", home" : "")})", Description = Marker + p.App.Id + " " + p.Key,
            App = p.Exe, Direction = Dir.In, Allow = allow, Protocol = p.Udp ? 17 : 6, LocalPorts = p.Port.ToString(), RemoteAddresses = allow && !anywhere ? "LocalSubnet" : "*",
            Profiles = (profiles & 7) == 7 ? 0x7FFFFFFF : profiles, Group = Fw.MyGroup,
        };

        /// <summary>
        /// 고른 프로필에서만 · 고른 범위에만 열기. 이 앱 전용 규칙 가운데 결과를 바꾸는 것(막는 규칙, 더 넓게 여는 규칙)은 지우지 않고 끈다.
        /// 다른 프로그램에도 걸리는 규칙은 건드리지 않고 알려만 준다.
        /// </summary>
        public static FwPlan PlanAllow(NowPort p, Snapshot s, int profiles, bool anywhere)
        {
            var plan = new FwPlan(); profiles &= 7;
            plan.Remove = s.Rules.Where(r => MineFor(r, p)).ToList();
            plan.Add.Add(Make(p, true, profiles, anywhere));
            foreach (var r in s.Rules.Where(r => !plan.Remove.Contains(r) && Hits(r, p.Exe, p.Udp, p.Port, s.Net.Own)))
            {
                var (home, net, _) = RemoteOf(r);
                bool stops = !r.Allow && (home || net) && (r.Profiles & profiles) != 0;
                bool wider = r.Allow && (net && !anywhere || (home || net) && (r.Profiles & 7 & ~profiles) != 0);
                if (!stops && !wider) continue;
                if (string.IsNullOrEmpty(r.App)) { plan.Notes.Add(stops ? I18n.F("'{0}' 규칙은 다른 프로그램에도 걸려 그대로 둡니다. 이 규칙 때문에 계속 막힐 수 있습니다.", r.Name) : I18n.F("'{0}' 규칙은 다른 프로그램에도 걸려 그대로 둡니다. 이 규칙 때문에 더 넓게 열려 있을 수 있습니다.", r.Name)); continue; }
                plan.Disable.Add(r);
                var also = p.App.Ports.Where(q => !q.Equals(p) && q.Exe == p.Exe && !q.PcOnly && Hits(r, q.Exe, q.Udp, q.Port, s.Net.Own)).Select(q => q.Proto + " " + q.Port).ToList();
                if (also.Count > 0) plan.Notes.Add(r.Allow ? I18n.F("'{0}' 을(를) 끄면 이 앱의 {1} 도 닫힐 수 있습니다. 필요하면 그 포트도 따로 허용하세요.", r.Name, string.Join(", ", also)) : I18n.F("'{0}' 을(를) 끄면 이 앱의 {1} 에 걸린 차단도 풀립니다.", r.Name, string.Join(", ", also)));
            }
            foreach (var x in s.Profiles.Where(x => !x.Enabled)) plan.Notes.Add(I18n.F("'{0}' 프로필은 방화벽이 꺼져 있어 규칙과 상관없이 열려 있습니다.", x.Name));
            var act = Active(s);
            if (act.Count > 0 && act.All(x => (x.Type & profiles) == 0)) plan.Notes.Add(I18n.F("지금 네트워크는 '{0}' 프로필이라 이 규칙이 걸리지 않습니다. 집 네트워크라면 Windows 설정에서 '개인'으로 바꾸세요.", act[0].Name));
            if (p.PcOnly) plan.Notes.Add(I18n.T("이 앱이 이 PC 안에서만 받고 있어 방화벽을 열어도 다른 기기에서는 접속되지 않습니다. 앱 설정에서 받는 범위를 바꾸세요."));
            return plan;
        }

        public static FwPlan PlanBlock(NowPort p, Snapshot s, int profiles = 7)
        {
            var plan = new FwPlan { Remove = s.Rules.Where(r => MineFor(r, p)).ToList() };
            plan.Add.Add(Make(p, false, profiles, true));
            foreach (var x in s.Profiles.Where(x => !x.Enabled && (x.Type & profiles) != 0)) plan.Notes.Add(I18n.F("'{0}' 프로필은 방화벽이 꺼져 있어 차단 규칙이 듣지 않습니다.", x.Name));
            return plan;
        }

        /// <summary>이 화면이 만든 규칙을 지우고, 꺼 둔 규칙을 다시 켬</summary>
        public static FwPlan PlanReset(NowApp a, Snapshot s, INowSource src)
        {
            var off = new HashSet<string>(OffList(src));
            return new FwPlan
            {
                Remove = s.Rules.Where(r => r.Mine && (r.Description.StartsWith(Marker + a.Id + " ") || r.Description.StartsWith(OldMarker + a.Id + " ")) && a.Owns(r.AppFull)).ToList(),
                Enable = s.Rules.Where(r => !r.Enabled && a.Owns(r.AppFull) && off.Contains(Sign(r))).ToList(),
            };
        }

        static string Sign(FwRule r) => string.Join("|", r.Name, r.App.ToLowerInvariant(), (int)r.Direction, r.Allow, r.Protocol, r.LocalPorts, r.RemoteAddresses, r.Profiles);
        static List<string> OffList(INowSource src) { try { return (MiniJson.Arr(MiniJson.Parse(src.Get(OffKey))) ?? new List<object>()).OfType<string>().ToList(); } catch { return new List<string>(); } }

        /// <summary>계획을 실행. 중간에 실패하면 한 일을 되돌리고 예외를 던짐</summary>
        public static void Apply(FwPlan plan, INowSource src)
        {
            var undo = new Stack<Action>();
            var signs = plan.Disable.Select(Sign).ToList();
            try
            {
                foreach (var r in plan.Add) { src.Add(r); var x = r; undo.Push(() => src.Remove(src.Rules().LastOrDefault(y => RuleIo.Same(y, x) && y.Description == x.Description) ?? x)); }   // 방화벽에 정말 들어간 규칙을 다시 찾아 지움
                foreach (var r in plan.Enable) { src.SetEnabled(r, true); var x = r; undo.Push(() => src.SetEnabled(x, false)); }
                foreach (var r in plan.Disable) { src.SetEnabled(r, false); var x = r; undo.Push(() => src.SetEnabled(x, true)); }
                foreach (var r in plan.Remove) { var copy = r.Clone(); copy.Com = null; src.Remove(r); undo.Push(() => src.Add(copy)); }
            }
            catch { while (undo.Count > 0) try { undo.Pop()(); } catch { } throw; }
            if (signs.Count + plan.Enable.Count > 0)
            {
                var off = OffList(src).Except(plan.Enable.Select(Sign)).Union(signs).ToList();
                src.Set(OffKey, MiniJson.Write(off.Skip(Math.Max(0, off.Count - 200)).Select(x => (object)x).ToList()));
            }
        }

        // ── 본 적 있는 앱 (지운 뒤 남은 규칙 · 꺼져 있는 앱의 포트를 알아보려고 이 PC 에만 기억) ──
        public sealed class Seen { public string Id = "", Name = "", Dir = "", Exe = ""; public bool Installed; public List<string> Ports = new List<string>(); }
        public static List<Seen> LoadSeen(INowSource src)
        {
            try
            {
                return (MiniJson.Arr(MiniJson.Parse(src.Get(SeenKey))) ?? new List<object>()).Select(o => new Seen
                {
                    Id = MiniJson.Str(o, "id") ?? "", Name = MiniJson.Str(o, "name") ?? "", Dir = MiniJson.Str(o, "dir") ?? "", Exe = MiniJson.Str(o, "exe") ?? "", Installed = MiniJson.Bool(o, false, "installed"),
                    Ports = (MiniJson.Arr(MiniJson.Get(o, "ports")) ?? new List<object>()).OfType<string>().ToList()
                }).Where(x => x.Dir != "").ToList();
            }
            catch { return new List<Seen>(); }
        }
        public static void Remember(Snapshot s, INowSource src)
        {
            var old = LoadSeen(src); string before = src.Get(SeenKey);
            foreach (var a in s.Apps)
            {
                var x = old.FirstOrDefault(o => o.Dir.Equals(a.Dir, StringComparison.OrdinalIgnoreCase));
                old.Remove(x); x = x ?? new Seen();
                x.Id = a.Id; x.Name = a.Name; x.Dir = a.Dir; x.Exe = a.Exe; x.Installed = a.Installed;
                var ports = a.Ports.Where(p => p.Port < 49152 || p.Info != null).Select(p => p.Key).ToList();
                if (a.Running && ports.Count > 0) x.Ports = ports;
                old.Add(x);
            }
            string now = MiniJson.Write(old.Skip(Math.Max(0, old.Count - 100)).OrderBy(x => x.Dir).Select(x => (object)MiniJson.O("id", x.Id, "name", x.Name, "dir", x.Dir, "exe", x.Exe, "installed", x.Installed, "ports", x.Ports.Select(p => (object)p).ToList())).ToList());
            if (now != before) src.Set(SeenKey, now);
        }

        // ── 지운 앱이 남긴 규칙 ──
        public static List<Leftover> Leftovers(Snapshot s, INowSource src)
        {
            var seen = LoadSeen(src); var list = new List<Leftover>();
            foreach (var r in s.Rules)
            {
                if (string.IsNullOrEmpty(r.App) || !string.IsNullOrEmpty(r.Package) || r.Group.StartsWith("@")) continue;
                string f = r.AppFull;
                try { if (!Path.IsPathRooted(f) || f.StartsWith(@"\\") || src.Exists(f) || !Directory.Exists(Path.GetPathRoot(f))) continue; } catch { continue; }   // 빠져 있는 드라이브의 앱은 지운 앱이 아님
                var was = seen.FirstOrDefault(x => !TooWide(x.Dir) && Inside(f, x.Dir) && (x.Installed || string.Equals(f, x.Exe, StringComparison.OrdinalIgnoreCase)));
                if (r.Mine && (r.Description.StartsWith(Marker) || r.Description.StartsWith(OldMarker))) list.Add(new Leftover { Rule = r, Sure = true, Why = I18n.T("이 화면에서 만든 규칙") });
                else if (r.Group == PortFile.Publisher) list.Add(new Leftover { Rule = r, Sure = true, Why = I18n.T("Now 앱이 만든 규칙") });
                else if (was != null) list.Add(new Leftover { Rule = r, Sure = true, Why = I18n.F("{0} 이(가) 있던 자리", was.Name) });
                else if (f.IndexOf("\\" + PortFile.Publisher + "\\", StringComparison.OrdinalIgnoreCase) >= 0) list.Add(new Leftover { Rule = r, Sure = true, Why = I18n.T("NAMU.LABS 폴더") });
                else
                {
                    // 확실하지 않음: 다른 Now 앱과 나란한 폴더에 있던 '이름\이름.exe'
                    string dir = Path.GetDirectoryName(f), up = Path.GetDirectoryName(dir);
                    if (up != null && !TooWide(up) && string.Equals(Path.GetFileName(dir), Path.GetFileNameWithoutExtension(f), StringComparison.OrdinalIgnoreCase) && s.Apps.Any(a => a.Installed && string.Equals(Path.GetDirectoryName(a.Dir), up, StringComparison.OrdinalIgnoreCase)))
                        list.Add(new Leftover { Rule = r, Sure = false, Why = I18n.T("다른 Now 앱 옆 폴더 · 직접 확인하세요") });
                }
            }
            return list;
        }

        // ── 충돌 · 빈 포트 ──
        static bool In(List<(int from, int to)> l, int port) => l.Any(r => r.from <= port && port <= r.to);
        /// <summary>아무도 안 쓰고 Windows 가 잡아 두지 않은 포트. near 가까이에서 먼저 찾음 (0 = 못 찾음)</summary>
        public static int FreePort(bool udp, int near, Snapshot s, INowSource src)
        {
            var used = new HashSet<int>(s.All.Where(e => e.Listening).Select(e => e.LocalPort));
            foreach (var k in LoadSeen(src).SelectMany(x => x.Ports)) if (int.TryParse(k.Substring(k.IndexOf(':') + 1), out int p)) used.Add(p);
            foreach (var p in s.Apps.SelectMany(a => a.Files).SelectMany(f => f.Ports)) used.Add(p.Port);
            var res = src.Reserved(udp);
            bool Ok(int p) => p >= 1024 && p < 49152 && !used.Contains(p) && !In(res, p);
            for (int i = 1; i <= 200; i++) if (Ok(near + i)) return near + i;
            for (int p = 20000; p < 40000; p++) if (Ok(p)) return p;
            return 0;
        }

        public static List<Conflict> Conflicts(Snapshot s, INowSource src)
        {
            var l = new List<Conflict>(); var done = new HashSet<string>();
            void Put(string kind, NowApp a, bool udp, int port, bool serious, string text, NowPort wish = null)
            {
                if (!done.Add(a.Id + (udp ? "u" : "t") + port)) return;
                l.Add(new Conflict { Kind = kind, App = a, Udp = udp, Port = port, Serious = serious, Text = text, Wish = wish, Free = FreePort(udp, port, s, src) });
            }
            string Proto(bool u) => u ? "UDP" : "TCP";
            IEnumerable<PortEntry> Who(bool udp, int port) => s.All.Where(e => e.Listening && e.LocalPort == port && e.Proto.StartsWith("UDP") == udp);
            // 1. 앱이 쓰려고 하지만 열지 못한 포트
            foreach (var a in s.Apps)
                foreach (var i in a.Wishes)
                    {
                        bool udp = i.Udp; var o = Who(udp, i.Port).FirstOrDefault(e => !a.Pids.Contains(e.Pid));
                        if (o != null && o.Pid > 4) Put("taken", a, udp, i.Port, true, I18n.F("{0} 이(가) 쓰려는 {1} {2} 포트를 {3} 이(가) 이미 쓰고 있습니다.", a.Name, Proto(udp), i.Port, NameOf(o, s)), i);
                        else if (o == null && In(src.Reserved(udp), i.Port)) Put("reserved", a, udp, i.Port, true, I18n.F("{0} 이(가) 쓰려는 {1} {2} 포트는 Windows 가 미리 잡아 둔 범위(Hyper-V · WSL 등)에 있어 열 수 없습니다.", a.Name, Proto(udp), i.Port), i);
                    }
            // 2. 같은 포트를 둘이 함께 받는 중 (TCP 만 — UDP 는 기기 찾기처럼 일부러 나눠 쓰는 경우가 많음)
            foreach (var p in s.Ports.Where(p => !p.Udp))
            {
                var o = Who(false, p.Port).FirstOrDefault(e => !p.App.Pids.Contains(e.Pid));
                if (o == null) continue;
                var other = s.Apps.FirstOrDefault(a => a.Pids.Contains(o.Pid));
                if (other != null && done.Contains(other.Id + "t" + p.Port)) continue;
                Put("shared", p.App, false, p.Port, true, I18n.F("{0} 와(과) {1} 이(가) TCP {2} 포트를 함께 받고 있습니다. 접속이 엉뚱한 쪽으로 갈 수 있습니다.", p.App.Name, NameOf(o, s), p.Port));
            }
            // 3. 지금은 꺼져 있는 앱이 쓰던 포트
            foreach (var x in LoadSeen(src))
            {
                var a = s.Apps.FirstOrDefault(y => y.Dir.Equals(x.Dir, StringComparison.OrdinalIgnoreCase));
                if (a == null || a.Running) continue;
                foreach (var k in x.Ports)
                {
                    bool udp = k.StartsWith("udp:"); if (!int.TryParse(k.Substring(4), out int port)) continue;
                    var o = Who(udp, port).FirstOrDefault();
                    if (o != null && !udp) Put("later", a, udp, port, false, I18n.F("{0} 을(를) 켜면 부딪힙니다: 지난번에 쓴 {1} {2} 포트를 지금 {3} 이(가) 쓰고 있습니다.", a.Name, Proto(udp), port, NameOf(o, s)));
                    else if (o == null && In(src.Reserved(udp), port)) Put("reserved", a, udp, port, false, I18n.F("{0} 이(가) 지난번에 쓴 {1} {2} 포트가 지금은 Windows 가 미리 잡아 둔 범위(Hyper-V · WSL 등)에 있습니다.", a.Name, Proto(udp), port));
                }
            }
            return l.OrderByDescending(c => c.Serious).ToList();
        }
        static string NameOf(PortEntry e, Snapshot s) => s.Apps.FirstOrDefault(a => a.Pids.Contains(e.Pid))?.Name ?? (e.Pid == 4 ? I18n.T("Windows 시스템") : e.Process);

        // ── 앱에게 시키기 (일반 사용자 권한으로) ──
        public static bool CanSetPort(NowPort p) => p.File != null && PortFile.SetPortArgs(p.File, p.Info, p.Port) != null && (Demo || PortFile.CliExe(p.File) != null);
        public static bool CanStop(NowPort p) => p.File?.Stop != null && (Demo || PortFile.CliExe(p.File) != null);
        /// <summary>시연 화면 (예시 값) — 앱에게 아무것도 시키지 않음</summary>
        public static bool Demo;

        /// <summary>새 번호를 쓸 수 없는 까닭 (쓸 수 있으면 null)</summary>
        public static string WhyNotPort(bool udp, int port, Snapshot s, INowSource src)
        {
            if (port < 1 || port > 65535) return I18n.T("1 ~ 65535 사이의 번호를 넣으세요.");
            var o = s.All.FirstOrDefault(e => e.Listening && e.LocalPort == port && e.Proto.StartsWith("UDP") == udp);
            if (o != null) return I18n.F("{0} 번은 {1} 이(가) 쓰고 있습니다.", port, NameOf(o, s));
            if (In(src.Reserved(udp), port)) return I18n.F("{0} 번은 Windows 가 미리 잡아 둔 범위(Hyper-V · WSL 등)에 있습니다.", port);
            return null;
        }

        /// <summary>앱의 명령으로 포트를 바꾸고, 정말 새 포트가 열렸는지 확인. 이 화면이 만든 규칙은 새 번호로 옮김. 성공하면 null</summary>
        public static string SetPort(NowPort p, int port, Snapshot s, INowSource src)
        {
            if (!CanSetPort(p)) return I18n.T("이 앱은 밖에서 포트를 바꾸는 기능을 알리지 않았습니다. 앱 설정에서 바꾸세요.");
            var why = WhyNotPort(p.Udp, port, s, src); if (why != null) return why;
            var err = AsUser.Run(PortFile.CliExe(p.File), PortFile.SetPortArgs(p.File, p.Info, port), 15000);
            if (err != null) return err;
            Kit.Log($"포트 바꾸기: {p.App.Name} {p.Proto} {p.Port} → {port}");
            if (!Wait(() => src.Ports().Any(e => e.Listening && e.LocalPort == port && e.Proto.StartsWith("UDP") == p.Udp && p.App.Owns(Ports.ExePath(e.Pid))), 10000))
                return I18n.F("앱이 명령은 받았지만 {0} 번 포트가 아직 열리지 않았습니다. 앱을 다시 시작해야 할 수 있습니다.", port);
            var mine = src.Rules().Where(r => MineFor(r, p)).ToList();
            if (mine.Count > 0 && src.CanEdit)
            {
                var plan = new FwPlan { Remove = mine };
                foreach (var r in mine) { var c = r.Clone(); c.Com = null; c.LocalPorts = port.ToString(); c.Name = r.Name.Replace(" " + p.Port + " ", " " + port + " "); c.Description = Marker + p.App.Id + (p.Udp ? " udp:" : " tcp:") + port; plan.Add.Add(c); }
                try { Apply(plan, src); } catch (Exception ex) { return I18n.T("포트는 바뀌었지만 방화벽 규칙을 옮기지 못했습니다") + ": " + ex.GetBaseException().Message; }
            }
            return null;
        }
        /// <summary>앱의 명령으로 받는 일을 멈춤. 성공하면 null</summary>
        public static string Stop(NowPort p, INowSource src)
        {
            if (!CanStop(p)) return I18n.T("이 앱은 밖에서 멈추는 기능을 알리지 않았습니다. 앱에서 끄거나 방화벽으로 막으세요.");
            var err = AsUser.Run(PortFile.CliExe(p.File), p.File.Stop, 15000);
            if (err != null) return err;
            Kit.Log($"멈추기: {p.App.Name} {p.Proto} {p.Port}");
            return Wait(() => !src.Ports().Any(e => e.Listening && e.LocalPort == p.Port && e.Pid == p.Pid && e.Proto.StartsWith("UDP") == p.Udp), 10000) ? null : I18n.T("앱이 명령은 받았지만 포트가 아직 열려 있습니다.");
        }
        static bool Wait(Func<bool> done, int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (true) { if (done()) return true; if (DateTime.UtcNow > end) return false; Thread.Sleep(250); } }

        // ── 접속 확인 (이 PC 안에서만, 바깥 서비스는 쓰지 않음) ──
        public sealed class Step { public int State; public string Text = ""; }   // 1 됨 · 0 안 됨 · -1 알 수 없음
        public static List<Step> Check(NowPort p, Snapshot s)
        {
            var l = new List<Step>();
            void Add(bool? ok, string t) => l.Add(new Step { State = ok == null ? -1 : ok.Value ? 1 : 0, Text = t });
            Add(true, I18n.F("{0} 이(가) {1} {2} 포트를 받고 있습니다 ({3})", p.App.Name, p.Proto, p.Port, p.Families));
            if (p.Udp) Add(null, I18n.T("UDP 는 접속해 보는 것으로 확인할 수 없어 방화벽만 봅니다"));
            else
            {
                string local = p.Listen.Any(e => e.LoopbackOnly || e.AllInterfaces) ? (p.V4 ? "127.0.0.1" : "::1") : p.Listen[0].LocalIp.ToString();
                Add(Connect(local, p.Port), I18n.F("이 PC 에서 {0}:{1} 접속", local, p.Port));
                if (!p.PcOnly && s.Net.Lan != "") Add(Connect(s.Net.Lan, p.Port), I18n.F("집 네트워크 주소 {0}:{1} 로 접속", s.Net.Lan, p.Port));
            }
            var act = Active(s);
            if (p.PcOnly) Add(false, I18n.T("이 PC 안에서만 받으므로 다른 기기에서는 접속할 수 없습니다"));
            else
            {
                if (act.Count > 0) Add(null, I18n.F("지금 네트워크: '{0}' 프로필", act[0].Name));
                Add(p.Home == Reach.Yes ? true : p.Home == Reach.Some ? (bool?)null : false, I18n.T("집 네트워크의 다른 기기") + " — " + p.HomeWhy);
                Add(p.Internet == Reach.Yes ? true : p.Internet == Reach.No ? false : (bool?)null, I18n.T("인터넷") + " — " + p.NetWhy);
            }
            return l;
        }
        static bool Connect(string ip, int port)
        {
            try
            {
                var a = IPAddress.Parse(ip);
                using (var c = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp)) { var r = c.BeginConnect(a, port, null, null); if (!r.AsyncWaitHandle.WaitOne(1500)) return false; c.EndConnect(r); return true; }
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// 앱의 명령을 일반 사용자 권한으로 실행. NetNow 는 관리자로 도는데 회사 이름은 꾸밀 수 있는 값이라, 관리자 권한을 물려주지 않는다
    /// (탐색기의 권한을 빌려 실행 — 빌릴 수 없으면 실행하지 않음)
    /// </summary>
    public static class AsUser
    {
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr t, uint access, IntPtr attr, int level, int type, out IntPtr dup);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessWithTokenW(IntPtr token, int logon, string app, StringBuilder cmd, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct STARTUPINFO { public int cb; public string r, desktop, title; public int x, y, cx, cy, ccx, ccy, fill, flags; public short show, r2; public IntPtr r3, i, o, e; }
        [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hp, ht; public int pid, tid; }

        /// <summary>null = 성공 (끝낸 값 0)</summary>
        public static string Run(string exe, string args, int waitMs)
        {
            if (exe == null) return I18n.T("앱의 실행 파일을 확인하지 못했습니다.");
            string dir = Path.GetDirectoryName(exe); int code;
            if (!Kit.IsAdmin)
            {
                try
                {
                    using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir }))
                    { if (!p.WaitForExit(waitMs)) return I18n.T("앱이 제때 대답하지 않았습니다."); code = p.ExitCode; }
                }
                catch (System.ComponentModel.Win32Exception ex) { return Why(ex.NativeErrorCode); }
            }
            else
            {
                IntPtr hp = IntPtr.Zero, tok = IntPtr.Zero, dup = IntPtr.Zero;
                try
                {
                    var w = GetShellWindow();
                    if (w == IntPtr.Zero || GetWindowThreadProcessId(w, out int pid) == 0 || (hp = OpenProcess(0x1000, false, pid)) == IntPtr.Zero || !OpenProcessToken(hp, 0x000B /* DUPLICATE | QUERY | ASSIGN_PRIMARY */, out tok) || !DuplicateTokenEx(tok, 0x02000000, IntPtr.Zero, 2, 1, out dup))
                        return I18n.T("일반 사용자 권한으로 실행할 수 없어 멈췄습니다. 앱 설정에서 직접 바꾸세요.");
                    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si);
                    if (!CreateProcessWithTokenW(dup, 0, exe, new StringBuilder(Kit.Quote(exe) + " " + args), 0x08000000, IntPtr.Zero, dir, ref si, out var pi)) return Why(Marshal.GetLastWin32Error());
                    try { if (WaitForSingleObject(pi.hp, (uint)waitMs) != 0) return I18n.T("앱이 제때 대답하지 않았습니다."); GetExitCodeProcess(pi.hp, out code); }
                    finally { CloseHandle(pi.hp); CloseHandle(pi.ht); }
                }
                finally { foreach (var h in new[] { dup, tok, hp }) if (h != IntPtr.Zero) CloseHandle(h); }
            }
            return code == 0 ? null : I18n.F("앱이 거절했습니다 (끝낸 값 {0}).", code);
        }
        static string Why(int e) => e == 740 ? I18n.T("이 앱은 관리자 권한이 필요해 밖에서 바꿀 수 없습니다. 앱 설정에서 바꾸세요.") : new System.ComponentModel.Win32Exception(e).Message;
    }

    /// <summary>연결마다 오간 양 (Windows TCP 통계, 관리자 권한 필요). 재기 시작한 뒤의 양만 셈. UDP 는 Windows 가 알려 주지 않음</summary>
    public sealed class Traffic
    {
        public struct Rate { public bool Known; public long In, Out; public double InPerSec, OutPerSec; }
        [DllImport("iphlpapi.dll")] static extern uint SetPerTcpConnectionEStats(byte[] row, int type, byte[] rw, uint ver, uint size, uint offset);
        [DllImport("iphlpapi.dll")] static extern uint GetPerTcpConnectionEStats(byte[] row, int type, byte[] rw, uint rwVer, uint rwSize, IntPtr ros, uint rosVer, uint rosSize, byte[] rod, uint rodVer, uint rodSize);
        [DllImport("iphlpapi.dll")] static extern uint SetPerTcp6ConnectionEStats(byte[] row, int type, byte[] rw, uint ver, uint size, uint offset);
        [DllImport("iphlpapi.dll")] static extern uint GetPerTcp6ConnectionEStats(byte[] row, int type, byte[] rw, uint rwVer, uint rwSize, IntPtr ros, uint rosVer, uint rosSize, byte[] rod, uint rodVer, uint rodSize);
        const int Data = 1; // TcpConnectionEstatsData

        readonly Dictionary<string, (long i, long o)> _last = new Dictionary<string, (long, long)>();
        readonly Dictionary<string, (long i, long o)> _total = new Dictionary<string, (long, long)>();
        DateTime _at;

        static byte[] Row(PortEntry e, bool v6)
        {
            var m = new MemoryStream(); var w = new BinaryWriter(m);
            uint P(int p) => (uint)((p & 0xFF) << 8 | p >> 8);
            w.Write(5);
            w.Write(e.LocalIp.GetAddressBytes()); if (v6) w.Write(0); w.Write(P(e.LocalPort));
            w.Write(e.RemoteIp.GetAddressBytes()); if (v6) w.Write(0); w.Write(P(e.RemotePort));
            return m.ToArray();
        }

        public void Update(IEnumerable<NowPort> ports)
        {
            var now = DateTime.UtcNow; double sec = _at == default ? 0 : (now - _at).TotalSeconds; _at = now;
            var alive = new HashSet<string>();
            foreach (var p in ports.Where(p => !p.Udp))
            {
                long di = 0, dO = 0; bool known = p.Clients.Count == 0 && Kit.IsAdmin;
                foreach (var c in p.Clients)
                {
                    bool v6 = c.Proto.EndsWith("v6"); var row = Row(c, v6); string k = c.Key; var rod = new byte[96]; var rw = new byte[1];
                    alive.Add(k);
                    if (!_last.ContainsKey(k)) { var on = new byte[] { 1 }; if ((v6 ? SetPerTcp6ConnectionEStats(row, Data, on, 0, 1, 0) : SetPerTcpConnectionEStats(row, Data, on, 0, 1, 0)) != 0) continue; }
                    if ((v6 ? GetPerTcp6ConnectionEStats(row, Data, rw, 0, 1, IntPtr.Zero, 0, 0, rod, 0, 96) : GetPerTcpConnectionEStats(row, Data, rw, 0, 1, IntPtr.Zero, 0, 0, rod, 0, 96)) != 0 || rw[0] == 0) continue;
                    long o = BitConverter.ToInt64(rod, 0), i = BitConverter.ToInt64(rod, 16); known = true;
                    if (_last.TryGetValue(k, out var l) && i >= l.i && o >= l.o) { di += i - l.i; dO += o - l.o; }
                    _last[k] = (i, o);
                }
                _total.TryGetValue(p.App.Id + p.Key, out var t); t = (t.i + di, t.o + dO); _total[p.App.Id + p.Key] = t;
                p.Rate = new Rate { Known = known, In = t.i, Out = t.o, InPerSec = sec > 0.2 ? di / sec : 0, OutPerSec = sec > 0.2 ? dO / sec : 0 };
            }
            foreach (var k in _last.Keys.Where(k => !alive.Contains(k)).ToList()) _last.Remove(k);
        }
    }
}
