// (개발) netnow selftest-apps: Now 앱 포트의 판단 · 계획 · 충돌 · 남은 규칙 · 알림 파일 검사를 메모리 안의 가짜 방화벽으로 확인. 이 PC 는 바꾸지 않음
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using NowKit;

namespace NetNow
{
    static class NowTests
    {
        const string A = @"C:\Test\Alpha\Alpha.exe", B = @"C:\Test\Beta\Beta.exe";
        static PortEntry Listen(string proto, string ip, int port, int pid) => new PortEntry { Proto = proto, LocalIp = IPAddress.Parse(ip), LocalPort = port, State = proto.StartsWith("TCP") ? "LISTEN" : "", Pid = pid, Process = "p" + pid };
        static FwRule R(string name, bool allow, string app, int proto, string ports, int prof = 7, string remote = "*", string grp = "") => new FwRule { Name = name, Allow = allow, App = app, Protocol = proto, LocalPorts = ports, Profiles = prof, RemoteAddresses = remote, Group = grp };

        static MemSource Pc()
        {
            var s = new MemSource();
            foreach (int t in Fw.ProfileTypes) s.Profs.Add(new FwProfile { Type = t, Name = Fw.ProfileName(t), Enabled = true, InboundBlock = true, Current = t == 2 });
            s.Pc = new NetInfo { Lan = "192.168.0.10", Own = new List<string> { "192.168.0.10" }, Profile = 2 };
            s.Inst.Add(("Alpha", @"C:\Test\Alpha", A, "1.0")); s.Inst.Add(("Beta", @"C:\Test\Beta", B, "2.0"));
            s.Procs.Add((100, A)); s.Entries.Add(Listen("TCP", "0.0.0.0", 8080, 100)); s.Entries.Add(Listen("TCPv6", "::", 8080, 100));
            return s;
        }

        public static int Run(Action<string> W)
        {
            int bad = 0, n = 0;
            void Is(bool c, string what) { n++; if (!c) bad++; W((c ? "PASS " : "FAIL ") + what); }
            NowPort P(MemSource x, int port = 8080) => NowApps.Read(x).Ports.First(p => p.Port == port);

            // 찾기
            var s = Pc(); var r = NowApps.Read(s);
            Is(r.Apps.Count == 2 && r.Apps[0].Name == "Alpha" && r.Apps[0].Running && !r.Apps[1].Running && r.Apps[0].Ports.Count == 1 && r.Apps[0].Ports[0].V4 && r.Apps[0].Ports[0].V6, "discover installed apps, v4 + v6 joined");
            s.Procs.Add((101, @"D:\Tools\Gamma\Gamma.exe")); s.Procs.Add((102, @"D:\Copy\Alpha\Alpha.exe")); s.Procs.Add((103, @"C:\Test\Alpha\bin\helper.exe")); s.Entries.Add(Listen("TCP", "0.0.0.0", 8081, 103));
            r = NowApps.Read(s);
            Is(r.Apps.Any(a => a.Name == "Gamma" && !a.Installed) && r.Apps.Single(a => a.Id == "alpha-2").Dir == @"D:\Copy\Alpha" && r.Apps.Single(a => a.Id == "alpha").Ports.Count == 2, "portable apps, second copy, helper program in the app folder");
            Is(NowApps.Inside(@"C:\Test\AlphaX\a.exe", @"C:\Test\Alpha") == false, "folder check does not match a longer name");

            // 방화벽 판단
            s = Pc(); Is(P(s).Home == Reach.No && P(s).Internet == Reach.No, "no rule = blocked by default");
            s.RuleList.Add(R("a", true, A, 6, "8080", 2, "LocalSubnet")); Is(P(s).Home == Reach.Yes && P(s).Internet == Reach.No, "LocalSubnet rule = home only");
            s.RuleList.Add(R("b", true, "", 6, "8000-8100", 2)); Is(P(s).Internet == Reach.Behind, "port range rule for any program = open, behind router");
            s.Maps = new List<Mapping> { new Mapping { External = 80, Internal = 8080, Client = "192.168.0.10" } }; Is(P(s).Internet == Reach.Yes, "router mapping = open to internet");
            s.Maps[0].Client = "192.168.0.77"; Is(P(s).Internet == Reach.Behind, "router mapping of another PC does not count");
            s.RuleList.Add(R("c", false, A, 6, "*", 2)); Is(P(s).Home == Reach.No && P(s).HomeWhy.Contains("c"), "block rule wins");
            s.RuleList.Last().Profiles = 4; Is(P(s).Home == Reach.Yes, "block rule of another profile does not count");
            s.Profs[1].Enabled = false; Is(P(s).Home == Reach.Yes && P(s).Deciding.Count == 0, "firewall off = open"); s.Profs[1].Enabled = true;
            s.Profs[1].BlockAllInbound = true; Is(P(s).Home == Reach.No, "block all inbound");
            s = Pc(); s.RuleList.Add(new FwRule { Name = "store", Allow = true, Protocol = 256, Package = "S-1-15-2-1" }); s.RuleList.Add(new FwRule { Name = "svc", Allow = true, Protocol = 6, LocalPorts = "8080", Service = "x" }); Is(P(s).Home == Reach.No, "store app and service rules are not 'any program'");
            s.RuleList.Add(R("ip", true, A, 6, "8080", 7, "192.168.0.5/255.255.255.255")); Is(P(s).Home == Reach.Some, "rule for one address = partly");
            s = Pc(); s.Entries.Clear(); s.Entries.Add(Listen("TCP", "127.0.0.1", 8080, 100)); s.RuleList.Add(R("x", true, A, 256, "")); Is(P(s).PcOnly && P(s).Home == Reach.No && NowApps.Address(P(s), s.Pc) == "127.0.0.1:8080", "loopback = this PC only");
            s = Pc(); s.Entries.Add(new PortEntry { Proto = "TCP", State = "ESTABLISHED", Pid = 100, LocalIp = IPAddress.Parse("192.168.0.10"), LocalPort = 8080, RemoteIp = IPAddress.Parse("192.168.0.20"), RemotePort = 5000 });
            s.Entries.Add(new PortEntry { Proto = "TCP", State = "ESTABLISHED", Pid = 100, LocalIp = IPAddress.Parse("192.168.0.10"), LocalPort = 8080, RemoteIp = IPAddress.Parse("203.0.113.9"), RemotePort = 5001 });
            Is(P(s).Clients.Count == 2 && NowApps.Where(P(s).Clients[0], s.Pc) == 1 && NowApps.Where(P(s).Clients[1], s.Pc) == 2, "who is connected: home and internet");

            // 허용 · 차단 계획
            s = Pc(); s.RuleList.Add(R("wide", true, A, 256, "")); s.RuleList.Add(R("prompt", false, A, 6, "*", 6)); s.RuleList.Add(R("other", true, B, 6, "8080")); s.RuleList.Add(R("generic", true, "", 6, "8080", 4));
            r = NowApps.Read(s); var p1 = r.Ports.First(); var plan = NowApps.PlanAllow(p1, r, 2, false);
            Is(plan.Add.Count == 1 && plan.Add[0].Profiles == 2 && plan.Add[0].RemoteAddresses == "LocalSubnet" && plan.Add[0].App == A, "allow = private profile, same network, this program only");
            Is(plan.Disable.Count == 2 && plan.Disable.All(x => x.App == A) && plan.Notes.Any(t => t.Contains("generic")), "allow turns off wider and blocking rules of the app only, tells about shared rules");
            NowApps.Apply(plan, s); Is(P(s).Home == Reach.Yes && P(s).Internet == Reach.No, "after allow: home open, internet closed");
            r = NowApps.Read(s); NowApps.Apply(NowApps.PlanAllow(r.Ports.First(), r, 2, false), s); Is(s.RuleList.Count(x => x.Mine) == 1, "allow twice leaves one rule");
            r = NowApps.Read(s); NowApps.Apply(NowApps.PlanBlock(r.Ports.First(), r), s); Is(P(s).Home == Reach.No && s.RuleList.Count(x => x.Mine) == 1, "block replaces the allow rule");
            r = NowApps.Read(s); NowApps.Apply(NowApps.PlanReset(r.Apps.First(), r, s), s); Is(!s.RuleList.Any(x => x.Mine) && s.RuleList.All(x => x.Enabled) && s.RuleList.Count == 4, "reset removes own rules and turns the others back on");
            r = NowApps.Read(s); string before = RuleIo.ToJson(s.RuleList).Split(new[] { "\"rules\"" }, StringSplitOptions.None)[1];
            for (int at = 1; at <= 3; at++) { r = NowApps.Read(s); s.Arm(at); bool threw = false; try { NowApps.Apply(NowApps.PlanAllow(r.Ports.First(), r, 2, false), s); } catch (InvalidOperationException) { threw = true; } s.Arm(-1); Is(threw && RuleIo.ToJson(s.RuleList).Split(new[] { "\"rules\"" }, StringSplitOptions.None)[1] == before, "failure at step " + at + " is rolled back"); }
            s.Pc.Profile = 4; r = NowApps.Read(s); Is(NowApps.PlanAllow(r.Ports.First(), r, 2, false).Notes.Any(t => t.Contains(Fw.ProfileName(4))), "warns when the rule does not fit the current network");

            // 충돌 · 빈 포트
            s = Pc(); s.Procs.Add((200, B)); s.Entries.Add(Listen("TCP", "127.0.0.1", 8080, 200)); s.Res.Add((8081, 8090)); r = NowApps.Read(s);
            var c = NowApps.Conflicts(r, s); Is(c.Count == 1 && c[0].Kind == "shared" && c[0].Free == 8091, "two apps on one port, free port skips the reserved range");
            s = Pc(); r = NowApps.Read(s); NowApps.Remember(r, s); s.Procs.Clear(); s.Entries.Clear(); s.Entries.Add(Listen("TCP", "0.0.0.0", 8080, 300)); r = NowApps.Read(s); NowApps.Remember(r, s);
            c = NowApps.Conflicts(r, s); Is(c.Count == 1 && c[0].Kind == "later" && !c[0].Serious && c[0].App.Id == "alpha", "stopped app: its last port is taken");
            s.Entries.Clear(); s.Res.Add((8000, 8100)); c = NowApps.Conflicts(NowApps.Read(s), s); Is(c.Count == 1 && c[0].Kind == "reserved" && c[0].Free == 8101, "last port inside a reserved range");
            Is(NowApps.WhyNotPort(false, 8050, NowApps.Read(s), s) != null && NowApps.WhyNotPort(false, 9000, NowApps.Read(s), s) == null && NowApps.WhyNotPort(false, 70000, NowApps.Read(s), s) != null, "port number check");
            var res = NowApps.ParseReserved("\r\nProtokoll tcp\r\n\r\nStart   End\r\n-----   ----\r\n      5357        5357     \r\n     50000       50059     *\r\n\r\n* - x 1 2 3"); Is(res.Count == 2 && res[1].Item2 == 50059, "reserved ranges are read in any language");

            // 남은 규칙
            s = Pc(); r = NowApps.Read(s); NowApps.Remember(r, s);
            string gone = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Test");
            s.RuleList.Add(R("left1", true, gone + @"\Alpha\Alpha.exe", 6, "8080")); s.RuleList.Add(R("left2", true, gone + @"\Zeta\Zeta.exe", 6, "1")); s.RuleList.Add(R("foreign", true, gone + @"\Zeta\other.exe", 6, "1")); s.RuleList.Add(R("grp", true, @"C:\None\x.exe", 6, "1", grp: "NAMU.LABS"));
            s.RuleList.Add(R("alive", true, Path.Combine(Environment.SystemDirectory, "cmd.exe"), 6, "1", grp: "NAMU.LABS")); s.RuleList.Add(R("nodrive", true, @"?:\x\y.exe", 6, "1", grp: "NAMU.LABS"));
            var left = NowApps.Leftovers(NowApps.Read(s), s);
            Is(left.Count == 3 && left.Single(x => x.Rule.Name == "left1").Sure && left.Single(x => x.Rule.Name == "grp").Sure && !left.Single(x => x.Rule.Name == "left2").Sure, "leftover rules: sure and unsure, existing files and other programs are left alone");

            // 알림 파일: 믿지 않기
            string dir = Path.Combine(Path.GetTempPath(), "netnow-ports-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                PortApp L(string id, string text) { string f = Path.Combine(dir, id + ".json"); File.WriteAllText(f, text); return PortFile.Load(f); }
                string J(string extra) => "{\"v\":1,\"id\":\"x\",\"name\":\"X\",\"pid\":100,\"exe\":\"C:\\\\Test\\\\Alpha\\\\Alpha.exe\"" + extra + "}";
                var good = L("x", J(",\"setPort\":\"set port {port} from {old}\",\"ports\":[{\"port\":80,\"purpose\":\"웹\\u202e\\n 화면\",\"purposeEn\":\"Web\",\"web\":{\"path\":\"/a?b=1\",\"https\":true}}]"));
                Is(good != null && good.Ports[0].Purpose == "웹 화면" && good.Ports[0].Url() == "https://127.0.0.1:80/a?b=1" && PortFile.SetPortArgs(good, good.Ports[0], 81) == "set port 81 from 80", "port file: read, text cleaned, address built here");
                Is(L("y", J("")) == null && L("x", "{") == null && L("x", J("").Replace("\"v\":1", "\"v\":2")) == null && L("x", J("").Replace("100", "4")) == null, "port file: wrong id, broken, unknown version, system pid are refused");
                Is(L("x", J(",\"setPort\":\"a {port} & calc\"")).SetPort == null && L("x", J(",\"setPort\":\"a \\\" {port}\"")).SetPort == null && L("x", J(",\"setPort\":\"a\"")).SetPort == null, "port file: odd command text is dropped");
                Is(L("x", J(",\"ports\":[{\"port\":0},{\"port\":70000},{\"port\":1.5},{\"port\":5,\"proto\":\"icmp\"},{\"port\":6,\"web\":{\"path\":\"//evil.example/\"}},{\"port\":7,\"web\":{\"path\":\"javascript:1\"}}]")).Ports.All(q => q.WebPath == null && q.Port >= 6), "port file: bad ports and web paths are dropped");
                good.Cli = @"..\evil.exe"; Is(PortFile.CliExe(good) == null, "port file: command program outside the app folder is refused");
                Is(!PortFile.GoodId("../x") && !PortFile.GoodId("a..b") && !PortFile.GoodId("한글") && PortFile.GoodId("my-app.core"), "port file: id check");
                Is(PortFile.Clean(new string('가', 100), 60).Length == 60, "port file: long text is cut");
                PortFile.UseFolder(dir); File.Delete(Path.Combine(dir, "x.json"));
                bool w = PortFile.Write(new PortApp { Id = "self", Name = "Self", Ports = { new PortInfo { Port = 4321, Purpose = "p" } } });
                var back = PortFile.Read(); Is(w && back.Count == 1 && back[0].Pid == System.Diagnostics.Process.GetCurrentProcess().Id && !back[0].Ports[0].Owned, "port file: written by this program, port not owned = only a wish");
                PortFile.Write(new PortApp { Id = "self", Name = "Self", Pid = 99999999 }); Is(PortFile.Read().Count == 0, "port file: dead process is ignored");
                PortFile.Remove("self"); Is(File.Exists(Path.Combine(dir, "self.json")), "port file: another process' file is not removed");
                PortFile.Write(new PortApp { Id = "self", Name = "Self" }); PortFile.Remove("self"); Is(!File.Exists(Path.Combine(dir, "self.json")), "port file: removed at the end");
            }
            finally { PortFile.UseFolder(null); try { Directory.Delete(dir, true); } catch { } }
            W(bad == 0 ? "ALL PASS (" + n + ")" : bad + " FAILED of " + n);
            return bad == 0 ? 0 : 1;
        }
    }
}
