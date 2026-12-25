// (개발) fireguard selftest-care: 바꾸기 · 되돌리기 · 갇힘 확인 · 잠깐만 허용 · 상황 묶음 · 이유 · 오늘 · 처음 보는 연결 · 되감기 · 연습을 메모리 안의 가짜 방화벽으로 확인. 이 PC 는 바꾸지 않음
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using NowKit;

namespace NetNow
{
    static class CareTests
    {
        const string Game = @"C:\Test\Game\game.exe", Far = @"C:\Test\FarHand\FarHand.exe", Web = @"C:\Test\Web\web.exe";
        static FwRule R(string name, bool allow, Dir d, string app, int proto = 256, string ports = "", string remote = "*", string grp = "", int prof = 7, bool on = true) => new FwRule { Name = name, Allow = allow, Direction = d, App = app, Protocol = proto, LocalPorts = ports, RemoteAddresses = remote, Group = grp, Profiles = prof, Enabled = on };
        static PortEntry E(string exe, int pid, int lport, string state, string rip = "0.0.0.0", int rport = 0, string lip = "192.168.0.10") => new PortEntry { Proto = "TCP", Pid = pid, Path = exe, Process = Path.GetFileNameWithoutExtension(exe), State = state, LocalIp = IPAddress.Parse(state == "LISTEN" ? "0.0.0.0" : lip), LocalPort = lport, RemoteIp = IPAddress.Parse(rip), RemotePort = rport };
        static MemSource Pc()
        {
            var s = new MemSource(); foreach (int t in Fw.ProfileTypes) s.Profs.Add(new FwProfile { Type = t, Name = Fw.ProfileName(t), Enabled = true, InboundBlock = true, Current = t == 2 });
            s.Pc = new NetInfo { Lan = "192.168.0.10", Own = { "192.168.0.10" }, Profile = 2, Gateways = { "192.168.0.1" }, Dns = { "192.168.0.1" }, Subnets = { (IPAddress.Parse("192.168.0.10"), 24) } };
            s.RuleList.Add(R("FarHand", true, Dir.In, Far, 6, "48300")); s.RuleList.Add(R("Web", true, Dir.In, Web, 6, "8080")); s.RuleList.Add(R("Old", false, Dir.Out, Web, 6, "", "198.51.100.1"));
            s.Procs.Add((10, Far)); s.Entries.Add(E(Far, 10, 48300, "LISTEN")); s.Procs.Add((11, Web)); s.Entries.Add(E(Web, 11, 8080, "LISTEN")); return s;
        }
        static string Rules(MemSource s) => string.Join("\n", s.RuleList.Select(r => RuleId.Key(r) + r.Enabled + r.Description).OrderBy(x => x, StringComparer.Ordinal)) + string.Join("", s.Profs.Select(p => p.Enabled + "" + p.InboundBlock + p.OutboundBlock));
        sealed class Boom : Exception { }

        public static int Run(Action<string> W, List<string> a)
        {
            int bad = 0, n = 0; void Is(bool c, string what) { n++; if (!c) bad++; W((c ? "PASS " : "FAIL ") + what); }
            bool Throws(Action f) { try { f(); return false; } catch { return true; } }
            var now = new DateTime(2026, 3, 2, 12, 0, 0, DateTimeKind.Local); var boot = now.AddHours(-5); Clock.Source = () => now; Clock.Boot = () => boot; var keepSrc = NowApps.Src;
            string tmp = Path.Combine(Path.GetTempPath(), "fireguard-care-" + Guid.NewGuid().ToString("N"));
            try
            {
                // ── 규칙 알아보기 · 주소 ──
                Is(RuleId.Key(R("x", true, Dir.In, Game, 6, "80, 443", "1.2.3.4/255.255.255.255,10.0.0.0/255.0.0.0")) == RuleId.Key(R("x", true, Dir.In, Game.ToUpperInvariant(), 6, "443,80", "10.0.0.0/8,1.2.3.4", prof: 0x7FFFFFFF)), "rule key: Windows' way of writing addresses, ports and profiles");
                var net = Pc().Pc; bool In(string l, string ip) => AddrMatch.In(l, IPAddress.Parse(ip), net);
                Is(In("*", "8.8.8.8") && In("LocalSubnet", "192.168.0.44") && !In("LocalSubnet", "192.168.1.44") && In("10.0.0.0/8", "10.9.9.9") && !In("10.0.0.0/8", "11.0.0.1") && In("1.1.1.0/255.255.255.0", "1.1.1.9") && In("1.1.1.5-1.1.1.9", "1.1.1.7") && !In("1.1.1.5-1.1.1.9", "1.1.1.10") && In("fe80::/10", "fe80::1") && !In("junk,5.5.5.5", "5.5.5.6") && In("DefaultGateway", "192.168.0.1"), "address lists: any, subnet, mask, range, IPv6, keywords, junk");

                // ── 바꾸기: 기록 · 되돌리기 · 실패 · 도중에 꺼짐 ──
                var s = Pc(); NowApps.Src = s; string zero = Rules(s);
                ChangeSet Mixed() => new ChangeSet { Title = "mixed", Why = "because" }.Add(R("new", false, Dir.Out, Game, grp: "FireGuard")).Do(new[] { Change.Enable(s.RuleList.First(r => r.Name == "Web"), false), Change.Remove(s.RuleList.First(r => r.Name == "Old")), Change.Update(s.RuleList.First(r => r.Name == "FarHand"), R("FarHand", true, Dir.In, Far, 6, "48300,48301")), Change.Default(s.Profs[2], Dir.Out, true), Change.Prof(s.Profs[0], false) });
                var m = Mixed(); Is(m.Lines().Count == 6 && Changes.Commit(m, s) && Rules(s) != zero && s.RuleList.Count == 3, "commit: add, disable, remove, edit, default action, profile");
                var h = Changes.History(s); Is(h.Count == 1 && h[0].Why == "because" && h[0].Items.Count == 6 && s.Safe.Count == 0, "history keeps what, when and why; nothing pending is left");
                Is(Reasons.Of(s.RuleList.First(r => r.Name == "new"), s) == "because" && Reasons.Of(s.RuleList.First(r => r.Name == "FarHand"), s) == "because", "the reason is kept with the rules");
                Changes.Undo(h[0], s); Is(Rules(s) == zero && Changes.History(s)[0].Undone, "undo puts everything back exactly");
                Is(!Changes.Commit(new ChangeSet { Title = "none" }.Do(new[] { Change.Enable(s.RuleList.First(r => r.Name == "Web"), true) }), s) && Changes.History(s).Count == 2, "nothing to change = nothing written");
                for (int at = 1; at <= 6; at++) { m = Mixed(); s.Arm(at); bool t = Throws(() => Changes.Commit(m, s)); s.Arm(-1); Is(t && Rules(s) == zero && s.Safe.Count == 0, "failure at step " + at + " leaves the firewall as it was"); }
                // 꺼짐 흉내: 어느 단계에서든 실행도 되돌리기도 못 한 채 멈춤 → 새로 켠 앱이 되돌림
                for (int at = 1; at <= 6; at++) { var c = new Crash(s, at); m = Mixed(); try { Changes.Commit(m, c); } catch (Boom) { } catch { } string half = Rules(s); bool pend = s.Safe.ContainsKey("pending"); string back = Changes.Recover(s); Is(pend && back != null && Rules(s) == zero && s.Safe.Count == 0, "crash at step " + at + " is rolled back at the next start" + (at > 1 && half == zero ? " (nothing was half done?)" : "")); }
                s.RuleList.First(r => r.Name == "Web").Extra = new Dictionary<string, string> { ["EdgeTraversalOptions"] = "1" }; Changes.Commit(new ChangeSet { Title = "del" }.Do(new[] { Change.Remove(s.RuleList.First(r => r.Name == "Web")) }), s); Changes.Undo(Changes.History(s).Last(), s);
                Is(s.RuleList.First(r => r.Name == "Web").Extra?["EdgeTraversalOptions"] == "1", "a deleted rule comes back with the conditions the list does not show");
                Changes.Commit(new ChangeSet { Title = "a" }.Add(R("later", true, Dir.In, Web, 6, "1")), s); s.RuleList.RemoveAll(r => r.Name == "later"); var no = new List<string>(); Is(Changes.PlanUndo(Changes.History(s).Last(), s.Rules(), no).Items.Count == 0 && no.Count == 1, "undo of a rule somebody else removed says so");
                for (int i = 0; i < 230; i++) Changes.Commit(new ChangeSet { Title = "t" + i }.Do(new[] { Change.Enable(s.RuleList.First(r => r.Name == "Web"), i % 2 == 1) }), s); Is(Changes.History(s).Count == Changes.Keep, "history is limited");

                // ── 이유 ──
                s = Pc(); NowApps.Src = s; var w = s.RuleList.First(r => r.Name == "Web"); Reasons.Set(w, "printer\r\nat home", s); Is(Reasons.Of(w, s) == "printer  at home" && w.Description == "", "a reason can be written on any rule without changing the rule");
                Changes.Commit(new ChangeSet { Title = "e" }.Do(new[] { Change.Update(w, R("Web2", true, Dir.In, Web, 6, "8081")) }), s); Is(Reasons.Of(s.RuleList.First(r => r.Name == "Web2"), s) == "printer  at home", "the reason follows an edited rule");
                Directory.CreateDirectory(tmp); string jf = Path.Combine(tmp, "r.json"); RuleIo.Save(jf, s.RuleList); var back2 = RuleIo.Load(jf); Is(back2.First(r => r.Name == "Web2").Why == "printer  at home", "export and import carry the reason");
                File.WriteAllText(jf, "{\"app\":\"NetNow\",\"format\":1,\"rules\":[{\"name\":\"n\",\"group\":\"NetNow\",\"action\":\"block\"}]}"); Is(RuleIo.Load(jf).Count == 1 && RuleIo.Load(jf)[0].Mine, "files of NetNow still open, and its rules are recognised as ours");

                // ── 갇힘 확인 ──
                s = Pc(); NowApps.Src = s; List<Risk> Ck(params Change[] c) => Guard.Check(new ChangeSet { Title = "t" }.Do(c), s); bool D(params Change[] c) => Guard.Danger(Ck(c));
                FwRule rf = s.RuleList[0], rw = s.RuleList[1];
                Is(D(Change.Enable(rf, false)) && D(Change.Remove(rf)) && !D(Change.Enable(rw, false)), "turning off the rule remote access needs is dangerous, another one is not");
                Is(D(Change.Add(R("b", false, Dir.In, Far))) && D(Change.Add(R("b", false, Dir.Out, Far))) && D(Change.Add(R("b", false, Dir.In, "", 6, "48000-49000"))) && !D(Change.Add(R("b", false, Dir.In, "", 6, "50000-51000"))) && !D(Change.Add(R("b", false, Dir.Out, Game))), "blocking remote access by program or by port range is dangerous, a game is not");
                Is(D(Change.Update(rf, R("FarHand", true, Dir.In, Far, 6, "48300", "192.168.0.99"))) && !D(Change.Update(rf, R("FarHand", true, Dir.In, Far, 6, "48300,48301"))), "narrowing it is dangerous, widening is not");
                s.RuleList.Add(R("FarHand too", true, Dir.In, Far)); Is(!D(Change.Enable(rf, false)), "another rule still lets it in: no false alarm"); s.RuleList.RemoveAt(3);
                Is(D(Change.Add(R("b", false, Dir.Out, "", 17))) && D(Change.Add(R("b", false, Dir.Out, @"%SystemRoot%\System32\svchost.exe"))) && D(Change.Add(R("b", false, Dir.Out, "", 256, "", "192.168.0.1"))) && !D(Change.Add(R("b", false, Dir.Out, "", 256, "", "198.51.100.77"))), "blocking DNS (all UDP, svchost, the router) is dangerous, one outside address is not");
                Is(D(Change.Add(R("b", false, Dir.Out, "", 256, "", "127.0.0.1"))) && D(Change.Default(s.Profs[1], Dir.Out, true)) && !D(Change.Default(s.Profs[0], Dir.Out, true)) == false, "loopback and blocking everything outgoing are dangerous");
                s.Entries.Add(E(Web, 11, 8080, "ESTABLISHED", "192.168.0.30", 50001)); Is(D(Change.Enable(rw, false)) && D(Change.Add(R("b", false, Dir.In, "", 256, "", "192.168.0.30"))) && !D(Change.Add(R("b", false, Dir.In, "", 256, "", "192.168.0.31"))), "somebody connected right now would be cut off");
                Is(D(Change.Add(R("b", false, Dir.Out, @"D:\x\AnyDesk.exe"))) && D(Change.Add(R("b", false, Dir.Out, @"D:\x\tailscaled.exe"))), "known remote programs count even when not running");
                s.Entries.Add(E(Environment.SystemDirectory + @"\svchost.exe", 12, 3389, "LISTEN")); s.RuleList.Add(new FwRule { Name = "RDP", Allow = true, Protocol = 6, LocalPorts = "3389", App = @"%SystemRoot%\system32\svchost.exe", Service = "TermService", Group = "@x" }); Is(D(Change.Enable(s.RuleList.Last(), false)), "Remote Desktop counts too");
                Is(Ck(Change.Add(R("wide", true, Dir.In, ""))).Any(x => x.Level == 1) && Ck(Change.Prof(s.Profs[1], false)).Any(x => x.Level == 1), "opening everything and switching the firewall off are pointed out");
                var tr = new ChangeSet { Title = "cut" }.Do(new[] { Change.Enable(rf, false) }); zero = Rules(s); Changes.CommitTrial(tr, s); Is(Changes.TrialSweep(s) == null && Rules(s) != zero, "a dangerous change waits for the answer"); now = now.AddSeconds(40); Is(Changes.TrialSweep(s) == "cut" && Rules(s) == zero, "no answer in time (or the app died): undone");
                Changes.CommitTrial(new ChangeSet { Title = "cut" }.Do(new[] { Change.Enable(rf, false) }), s); Changes.KeepTrial(s); now = now.AddMinutes(9); Is(Changes.TrialSweep(s) == null && !rf.Enabled, "kept when confirmed");

                // ── 잠깐만 허용 ──
                s = Pc(); NowApps.Src = s; s.RuleList.Add(R("FireGuard: block game.exe (in)", false, Dir.In, Game, grp: "FireGuard")); s.RuleList.Add(R("NetNow: block game.exe (out)", false, Dir.Out, Game, grp: "NetNow")); s.RuleList.Add(R("Foreign", false, Dir.In, Game)); zero = Rules(s);
                ChangeSet Tp(int min = 30, bool any = false) { no = new List<string>(); return TempAllow.Plan(Game, false, 25565, min, any, s, s.Rules(), s.Profs, no); }
                var ta = Tp(); Is(ta.Items.Count == 3 && ta.Items[0].After.RemoteAddresses == "LocalSubnet" && ta.Items[0].After.Profiles == 2 && ta.Items[0].After.LocalPorts == "25565" && no.Any(x => x.Contains("Foreign")), "opens one port, same network, current profile; own blocks (also of NetNow) pause, others are only mentioned");
                TempAllow.Start(ta, now.AddMinutes(30), s); Is(s.RuleList.Count(r => r.Enabled && r.App == Game) == 2 && s.Fuses.Count == 1 && TempAllow.List(s).Count == 1, "open: rule, Windows task and note are there");
                Is(TempAllow.Sweep(s).Count == 0, "still open before the time"); now = now.AddMinutes(30); Is(TempAllow.Sweep(s).Count == 1 && Rules(s) == zero && s.Fuses.Count == 0 && TempAllow.List(s).Count == 0, "closed at the time by FireGuard, blocks back on");
                TempAllow.Start(ta = Tp(), now.AddMinutes(30), s); s.Burn(ta.Id); Is(Rules(s) == zero, "closed by the Windows task alone while FireGuard is not running"); now = now.AddMinutes(31); TempAllow.Sweep(s); Is(Rules(s) == zero && TempAllow.List(s).Count == 0, "FireGuard tidies up afterwards without changing anything");
                TempAllow.Start(Tp(), now.AddMinutes(30), s); boot = now.AddMinutes(5); now = now.AddMinutes(6); Is(TempAllow.Sweep(s).Count == 1 && Rules(s) == zero, "closed after a restart of the PC, before its time");
                boot = now.AddHours(-5); TempAllow.Start(Tp(), now.AddMinutes(30), s); now = now.AddDays(-3); Is(TempAllow.Sweep(s).Count == 1 && Rules(s) == zero, "clock set back: closed rather than open for days"); now = now.AddDays(3);
                TempAllow.Start(Tp(), now.AddMinutes(30), s); s.Safe.Clear(); Is(TempAllow.Sweep(s).Count == 1 && !s.RuleList.Any(r => r.Description.Contains(TempAllow.Tag)), "note lost: the orphaned opening is still removed"); foreach (var r in s.RuleList) r.Enabled = true; s.Fuses.Clear();
                s.FuseFails = true; Is(Throws(() => TempAllow.Start(Tp(), now.AddMinutes(30), s)) && Rules(s) == zero && TempAllow.List(s).Count == 0, "no Windows task, no opening"); s.FuseFails = false;
                s.Arm(2); Is(Throws(() => TempAllow.Start(Tp(), now.AddMinutes(30), s)) && Rules(s) == zero && s.Fuses.Count == 0 && s.Safe.Count == 0, "failure half way: closed again, no task left"); s.Arm(-1);
                { var c = new Crash(s, 2); try { TempAllow.Start(Tp(), now.AddMinutes(30), c); } catch { } Changes.Recover(s); TempAllow.Sweep(s); Is(Rules(s) == zero && TempAllow.List(s).Count == 0 && s.Fuses.Count == 0, "crash while opening: closed at the next start"); }
                Is(Throws(() => Tp(0)) && Throws(() => Tp(24 * 60 + 1)) && Throws(() => TempAllow.Plan("", false, 0, 5, false, s, s.Rules(), s.Profs, no)), "nonsense times and 'everything' are refused");
                s.RuleList.Add(R("FireGuard: odd \"%x%\" name", false, Dir.In, Game, grp: "FireGuard")); Is(Tp().Items.Count == 3 && no.Any(x => x.Contains("odd")), "a rule whose name cannot be passed to Windows safely stays closed");
                var evil = TempAllow.Plan("C:\\T\\a&b;$(x)'한글.exe", false, 1, 5, false, s, s.Rules(), s.Profs, no); Is(TempAllow.Plain(evil.Items[0].After.Name) && evil.Items[0].After.Name.Contains("한글"), "program names are cleaned for the command");
                string xml = Fuse.Xml("abc1", now.AddMinutes(5), TempAllow.Closing(ta)); var x0 = new System.Xml.XmlDocument(); x0.LoadXml(xml); Is(xml.Contains("<BootTrigger>") && xml.Contains("S-1-5-18") && xml.Contains("\\netsh.exe") && x0.GetElementsByTagName("Exec").Count == 4 && x0.GetElementsByTagName("StartWhenAvailable")[0].InnerText == "true", "Windows task: at the time, at start, late if missed, system files only, deletes itself");
                if (a.Contains("--ask-scheduler")) { var why = Fuse.Validate(xml); Is(why == null, "Windows accepts the task (checked, not registered) " + why); }

                // ── 상황 묶음 ──
                s = Pc(); NowApps.Src = s; zero = Rules(s); var cand = Situations.Candidates(s.Rules()); Is(cand.Count == 2 && Guard.KeepsRemote(cand.First(r => r.App == Far)) && !Guard.KeepsRemote(cand.First(r => r.App == Web)), "what 'away' can close; remote access is marked");
                var sit = new Situation { Id = "out", Minutes = 60, Close = { (RuleId.Key(s.RuleList[1]), "Web"), ("gone", "Gone") }, Block = { Game } }; Situations.Save(sit, s); sit = Situations.All(s).First(x => x.Id == "out"); Is(Situations.All(s).Count == 2 && sit.Close.Count == 2 && sit.Block[0] == Game, "situations are saved");
                no = new List<string>(); var sp = Situations.Plan(sit, s.Rules(), no); Is(sp.Items.Count == 2 && no.Count == 1 && sp.Items.All(c => c.Kind == "disable" || c.Kind == "add" && !c.After.Allow), "a situation only closes; a rule that is gone is mentioned");
                Situations.Start(sit, sp, 60, s); Is(Situations.Now(s)?.Id == "out" && !s.RuleList[1].Enabled && s.RuleList.Count == 4, "on"); Is(Situations.Sweep(s) == null, "stays on before its time, and after a restart (closed = safe side)");
                now = now.AddMinutes(61); Is(Situations.Sweep(s) != null && Rules(s) == zero && Situations.Now(s) == null, "time over: exactly as before");
                Situations.Start(sit, Situations.Plan(sit, s.Rules(), no), 0, s); s.RuleList[1].LocalPorts = "9999"; no = Situations.End(s, "x"); Is(no.Count == 1 && !s.RuleList[1].Enabled && !s.RuleList.Any(r => r.Mine), "a rule the user changed meanwhile is left alone"); s.RuleList[1].LocalPorts = "8080"; s.RuleList[1].Enabled = true; Is(Rules(s) == zero, "(test state restored)");
                var g = new Situation { Id = "game", Block = { Web } }; Situations.Start(sit, Situations.Plan(sit, s.Rules(), no), 0, s); Situations.Start(g, Situations.Plan(g, s.Rules(), no), 0, s); Is(Situations.Now(s).Id == "game" && s.RuleList[1].Enabled && s.RuleList.Count(r => r.Mine) == 1, "switching ends the first one"); Situations.End(s, "x"); Is(Rules(s) == zero, "and back to normal");
                s.RuleList[1].Enabled = false; Situations.Start(sit, Situations.Plan(sit, s.Rules(), no), 0, s); Situations.End(s, "x"); Is(!s.RuleList[1].Enabled, "a rule that was off before stays off"); s.RuleList[1].Enabled = true;
                { var c = new Crash(s, 2); try { Situations.Start(sit, Situations.Plan(sit, s.Rules(), no), 0, c); } catch { } Changes.Recover(s); Is(Rules(s) == zero && Situations.Now(s) == null, "crash while switching on: as before, and not shown as on"); }
                Situations.Start(sit, Situations.Plan(sit, s.Rules(), no), 0, s); { var c = new Crash(s, 2); try { Situations.End(c, "x"); } catch { } Changes.Recover(s); Is(Situations.Now(s) != null && !s.RuleList[1].Enabled, "crash while ending: still on and closed"); Situations.End(s, "x"); Is(Rules(s) == zero, "and ending again works"); }
                Situations.Start(sit, Situations.Plan(sit, s.Rules(), no), 0, s); no = new List<string>(); ta = TempAllow.Plan(Game, false, 0, 10, false, s, s.Rules(), s.Profs, no); TempAllow.Start(ta, now.AddMinutes(10), s); Situations.End(s, "x"); s.Burn(ta.Id); now = now.AddMinutes(11); TempAllow.Sweep(s); Is(Rules(s) == zero, "a brief opening inside a situation, ended in the other order");
                Situations.Start(sit, Situations.Plan(sit, s.Rules(), no), 0, s); s.Safe.Clear(); Situations.Sweep(s); Is(!s.RuleList.Any(r => r.Mine), "note lost: its block rules do not stay for ever");

                // ── 옛 이름 ──
                s = Pc(); NowApps.Src = s; s.RuleList.Add(R("NetNow: temp", false, Dir.In, Game, grp: "NetNow")); s.RuleList.Last().Description = "NetNow-temp-until:" + now.AddMinutes(-1).ToUniversalTime().Ticks + " x"; Is(TempBlock.CleanExpired(s) == 1 && s.RuleList.Count == 3, "a temporary block made by NetNow still ends");

                // ── 오늘 · 처음 보는 프로그램 ──
                s = Pc(); NowApps.Src = s; var rd = new Radar(s) { Busy = () => false }; var told = new List<List<Known.Item>>(); rd.Tell = l => { told.Add(l); return true; }; Kit.Set(Radar.TellKey, true); Kit.Set("lab.rewind", null); Kit.Set("lab.practice", null);
                void Go(int sec) { now = now.AddSeconds(sec); rd.Tick(); }
                s.Conns.Add(E(Web, 11, 8080, "LISTEN")); s.Conns.Add(E(Web, 11, 50000, "ESTABLISHED", "203.0.113.5", 443)); s.Conns.Add(E(Web, 11, 8080, "ESTABLISHED", "192.168.0.30", 50001)); s.Conns.Add(E(Web, 11, 50002, "ESTABLISHED", "127.0.0.1", 5)); s.Conns.Add(E(Web, 11, 50003, "ESTABLISHED", "192.168.0.10", 5)); Go(5);
                var ap = rd.Today.Apps; Is(ap.Count == 1 && ap[0].Out == 1 && ap[0].In == 1 && ap[0].Internet == 1 && ap[0].Home == 0, "today: outgoing and incoming told apart, inside this PC ignored");
                Go(5); s.Conns.Add(E(Web, 11, 50009, "ESTABLISHED", "203.0.113.5", 443)); s.Conns.Add(E(Web, 11, 50010, "ESTABLISHED", "192.168.0.40", 445)); Go(5); ap = rd.Today.Apps; Is(ap[0].Out == 3 && ap[0].Internet == 1 && ap[0].Home == 1 && rd.Today.Watched.TotalSeconds == 10, "counted once per connection; watched time only while running");
                Go(3600); Is(rd.Today.Watched.TotalSeconds == 10, "sleep does not count as watched"); rd.Flush(); var again = new Today(s); again.Read(now); Is(again.Apps[0].Out == 3 && again.Apps[0].Peers.Count == 3, "saved and read again");
                Is(rd.Known.New().Count == 0 && told.Count == 0, "first day: learns quietly"); now = now.AddHours(25); Go(5); Is(rd.Today.Apps.Count == 1 && rd.Today.Apps[0].First.Date == now.Date && rd.Today.Apps[0].Out == 3, "new day starts empty, open connections carried over");
                s.Conns.Add(E(@"C:\Test\App\app-1.0.9\app.exe", 20, 50020, "ESTABLISHED", "203.0.113.6", 443)); s.Conns.Add(E(@"C:\Test\Nas\nas.exe", 21, 50021, "ESTABLISHED", "192.168.0.40", 445)); Go(5); Is(rd.Known.New().Count == 1 && told.Count == 0, "a new program is noticed; one that only talks at home is not"); s.Conns.Add(E(@"C:\Test\Two\two.exe", 22, 50022, "ESTABLISHED", "203.0.113.7", 443)); Go(10); Go(10); Is(told.Count == 1 && told[0].Count == 2, "told together, once");
                s.Conns.Add(E(@"C:\Test\Three\three.exe", 23, 50023, "ESTABLISHED", "203.0.113.8", 443)); for (int i = 0; i < 100; i++) Go(5); Is(told.Count == 1, "quiet for half an hour"); rd.Busy = () => true; for (int i = 0; i < 400; i++) Go(5); Is(told.Count == 1, "quiet during full screen"); rd.Busy = () => false; Go(5); Is(told.Count == 2 && told[1].Count == 1, "told afterwards");
                s.Conns.Add(E(@"C:\Test\App\app-1.1.0\app.exe", 24, 50024, "ESTABLISHED", "203.0.113.6", 443)); Go(5); Is(rd.Known.New().Count == 3, "an update into a new version folder is not a new program"); rd.Known.Ok(@"C:\Test\App\app-1.0.9\app.exe"); Is(rd.Known.New().Count == 2 && new Known(s).New().Count == 2, "'OK' is remembered"); rd.Known.Ok(); Is(rd.Known.New().Count == 0, "'OK' for all");
                Kit.Set(Radar.TodayKey, false); string f0 = s.Files2["today.json"]; s.Conns.Add(E(@"C:\Test\Four\four.exe", 25, 50025, "ESTABLISHED", "203.0.113.9", 443)); Go(5); Go(400); Is(s.Files2["today.json"] == f0 && rd.Known.Find(@"C:\Test\Four\four.exe") == null, "switched off = nothing is written"); Kit.Set(Radar.TodayKey, null); Kit.Set(Radar.TellKey, null);

                // ── 되감기 ──
                string rdir = Path.Combine(tmp, "rw"); var rw0 = new Rewind(rdir); now = new DateTime(2026, 3, 10, 9, 0, 0, DateTimeKind.Local); Link L(int id, string exe, string ip) => new Link { Id = id, Path = exe, Ip = IPAddress.Parse(ip), RemotePort = 443, Dir = Dir.Out };
                var l1 = L(1, Web, "203.0.113.5"); var l2 = L(2, @"C:\테스트\한글 앱.exe", "2001:db8::1"); void Beat(int sec, params Link[] open) { for (int i = 0; i < sec; i += 5) { now = now.AddSeconds(5); rw0.Begin(now, open); rw0.Flush(now, false); } }
                rw0.Begin(now, new Link[0]); rw0.Open(l1, now); Beat(600, l1); rw0.Open(l2, now); Beat(300, l1, l2); rw0.Close(l1, now); Beat(300, l2); rw0.Flush(now, true); var d1 = rw0.Read(now);
                Is(d1.Spans.Count == 2 && d1.Spans[0].Ip == "203.0.113.5" && (d1.Spans[0].End - d1.Spans[0].Start).TotalSeconds == 900 && d1.Spans[1].Name == "한글 앱" && d1.Spans[1].Cut && d1.Watched.Count == 1, "rewind: who, where, from when to when");
                Is(Rewind.Between(d1, d1.Date.AddHours(9).AddMinutes(5), d1.Date.AddHours(9).AddMinutes(5)).Single().Name == "web" && Rewind.Between(d1, d1.Date.AddHours(9).AddMinutes(12), d1.Date.AddHours(9).AddMinutes(12)).Count == 2 && Rewind.Between(d1, d1.Date.AddHours(12), d1.Date.AddHours(13)).Count == 0, "what was connected at a moment");
                Is(rw0.Writes <= 12, "written every two minutes only: " + rw0.Writes + " writes, " + rw0.Bytes + " bytes for 20 minutes");
                now = now.AddHours(1); rw0.Begin(now, new[] { L(1, Web, "203.0.113.6") }); Beat(130); File.AppendAllText(Path.Combine(rdir, "2026-03-10.txt"), "+\t4"); d1 = rw0.Read(now); Is(d1.Watched.Count == 2 && d1.Spans.Count == 3 && d1.Spans.Last().Ip == "203.0.113.6", "a pause shows as a gap; numbers used again are told apart; a torn last line does no harm");
                now = new DateTime(2026, 3, 10, 23, 59, 50, DateTimeKind.Local); rw0.Begin(now, new Link[0]); var l3 = L(9, Web, "203.0.113.9"); rw0.Open(l3, now); Beat(200, l3); rw0.Flush(now, true); Is(rw0.Dates().Count() == 2 && rw0.Read(now).Spans.Single().Ip == "203.0.113.9" && rw0.Read(now).Spans[0].Start.TimeOfDay.TotalSeconds < 6 && rw0.Read(now.AddDays(-1)).Spans.Last().End.Hour == 23, "midnight: one file per day");
                Kit.Set(Rewind.DaysKey, 1); rw0.Trim(now); Is(rw0.Dates().Count() == 1, "older days are deleted"); Kit.Set(Rewind.DaysKey, null);
                Kit.Set(Rewind.MbKey, 0.02); rw0.Begin(now, new Link[0]); for (int i = 0; i < 2000; i++) { rw0.Open(L(100 + i, Web, "203.0.113." + i % 250), now); if (i % 40 == 0) { now = now.AddSeconds(125); rw0.Begin(now, new Link[0]); rw0.Flush(now, false); } } rw0.Flush(now, true); Is(rw0.Size() <= 21500 && rw0.Read(now).Full, "the size limit holds: " + rw0.Size()); Kit.Set(Rewind.MbKey, null);
                rw0.Clear(); Is(rw0.Size() == 0 && !rw0.Dates().Any(), "cleared");

                // ── 연습 ──
                s = Pc(); NowApps.Src = s; zero = Rules(s); Labs.Set(Labs.Practice, true); rd = new Radar(s); var p1 = rd.Practice.Add(R("p", false, Dir.Out, Web)); var p2 = rd.Practice.Add(R("q", false, Dir.In, "", 6, "8080", "192.168.0.0/24")); var p3 = rd.Practice.Add(null); s.RuleList.Add(R("out ok", true, Dir.Out, Game)); zero = Rules(s);
                s.Conns.Add(E(Web, 11, 8080, "LISTEN")); s.Conns.Add(E(Web, 11, 50000, "ESTABLISHED", "203.0.113.5", 443)); s.Conns.Add(E(Web, 11, 8080, "ESTABLISHED", "192.168.0.30", 50001)); s.Conns.Add(E(Game, 12, 50002, "ESTABLISHED", "203.0.113.6", 443)); Go(5); Go(5);
                Is(p1.Count == 1 && p2.Count == 1 && p2.Hits.Values.Single().Port == 8080 && p3.Count == 1 && p3.Hits.Values.Single().Name == "web", "practice counts what each rule would have blocked, once per connection"); Is(Rules(s) == zero && Changes.History(s).Count == 0, "practice never touches the firewall");
                rd.Practice.Save(); var pr2 = new Practice(s); Is(pr2.Items.Count == 3 && pr2.Items[0].Count == 1 && pr2.Items[2].AllOut, "practice is saved"); Is(Throws(() => rd.Practice.Add(R("x", true, Dir.Out, Web))), "allow rules cannot be practised"); foreach (var i in pr2.Items) pr2.Remove(i.Id); Is(pr2.Items.Count == 0 && s.Load("practice.json") == null, "removed"); Labs.Set(Labs.Practice, false);

                // ── 진짜 Windows 개체에 값 넣기 (만들기만 하고 방화벽에는 넣지 않음) ──
                if (a.Contains("--com"))
                {
                    var x = R("FireGuard detached test", false, Dir.In, @"C:\Windows\System32\notepad.exe", 6, "80,443", "1.2.3.4,LocalSubnet", "FireGuard", 2); x.Extra = new Dictionary<string, string> { ["InterfaceTypes"] = "Wireless", ["EdgeTraversalOptions"] = "0" }; var y = Fw.Detached(x); W("  " + RuleId.Key(y));
                    Is(RuleId.Key(x) == RuleId.Key(y) && y.Extra["InterfaceTypes"] == "Wireless" && y.Mine, "values survive the trip through the Windows rule object (never added)");
                    var ic = new FwRule { Name = "i", Protocol = 1, Extra = new Dictionary<string, string> { ["IcmpTypesAndCodes"] = "8:*" } }; Is(Fw.Detached(ic).Extra["IcmpTypesAndCodes"] == "8:*", "ICMP types survive");
                }
            }
            catch (Exception ex) { bad++; W("FAIL exception " + ex); }
            finally { Clock.Source = () => DateTime.Now; NowApps.Src = keepSrc; foreach (var k in new[] { Radar.TellKey, Radar.TodayKey, "lab.practice", Rewind.DaysKey, Rewind.MbKey }) Kit.Set(k, null); try { Directory.Delete(tmp, true); } catch { } }
            W(bad == 0 ? "ALL PASS (" + n + ")" : bad + " FAILED of " + n); return bad == 0 ? 0 : 1;
        }

        sealed class ReadOnlyPc : MemSource { public override List<PortEntry> Tcp() => NetNow.Ports.Tcp(); public override string ExeOf(int pid) => NetNow.Ports.ExePath(pid); public long Saved, Saves; public override void Save(string f, string t) { base.Save(f, t); Saves++; Saved += t?.Length ?? 0; } }
        /// <summary>지켜보기가 얼마나 드는지: 이 PC 의 연결 표를 sec 초 동안 읽기만 함 (적은 것은 임시 폴더, 끝나면 지움). 이어서 바쁜 하루 흉내</summary>
        public static int Measure(int sec, Action<string> W)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "fireguard-measure-" + Guid.NewGuid().ToString("N")); var me = System.Diagnostics.Process.GetCurrentProcess(); TimeSpan Cpu() { me.Refresh(); return me.TotalProcessorTime; }
            try
            {
                foreach (bool rew in new[] { false, true })
                {
                    Labs.Set(Labs.Rewind, rew); var s = new ReadOnlyPc(); var r = new Radar(s) { Rewind = new Rewind(tmp) }; r.Tick(); var c0 = Cpu(); int n = 0; var end = DateTime.Now.AddSeconds(sec); while (DateTime.Now < end) { System.Threading.Thread.Sleep(Radar.EverySec * 1000); r.Tick(); n++; }
                    double ms = (Cpu() - c0).TotalMilliseconds; r.Flush(true); W($"rewind {(rew ? "on " : "off")}: {n} looks, {ms / Math.Max(1, n):0.0} ms CPU each = {ms / 10 / Math.Max(1, sec):0.000} % of one core; table {s.Tcp().Count} rows; today file {s.Saved} B in {s.Saves} writes; rewind {r.Rewind.Bytes} B in {r.Rewind.Writes} writes"); r.Rewind.Clear();
                }
                // 바쁜 하루: 연결 24,000번 · 프로그램 40개 · 늘 60개쯤 열려 있음
                { var s = new ReadOnlyPc(); var rw = new Rewind(tmp); var td = new Today(s); var now = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Local); var rnd = new Random(1); var open = new List<Link>(); int id = 0; var c0 = Cpu(); long td0 = 0;
                  for (int t = 0; t < 86400 / 5; t++) { now = now.AddSeconds(5); if (now.Day != 1) break; td.Begin(now, open); rw.Begin(now, open); for (int i = 0; i < 2; i++) if (rnd.Next(100) < 70) { int a = rnd.Next(40); var l = new Link { Id = ++id, Pid = a, Path = @"C:\Program Files\Vendor Name\Some App " + a + @"\app" + a + ".exe", Ip = new IPAddress(new byte[] { 203, 0, (byte)rnd.Next(114), (byte)rnd.Next(1, 255) }), RemotePort = 443, LocalPort = 50000 + id % 15000 }; open.Add(l); td.Add(l, now); rw.Open(l, now); } while (open.Count > 60) { var l = open[rnd.Next(open.Count)]; open.Remove(l); td.Gone(l, now); rw.Close(l, now); } rw.Flush(now, false); if (t % 180 == 0) td.Save(); }
                  rw.Flush(now, true); W($"busy day: {id} connections; rewind file {rw.Size() / 1024} KB in {rw.Writes} writes; today file rewritten {s.Saves} times, {s.Saved / 1048576.0:0.0} MB in all, {(s.Load("today.json") ?? "").Length / 1024} KB at the end; {(Cpu() - c0).TotalSeconds:0.0} s CPU"); var c1 = DateTime.Now; int k = rw.Read(new DateTime(2026, 3, 1)).Spans.Count; W($"reading that day back: {k} connections in {(DateTime.Now - c1).TotalMilliseconds:0} ms"); td0++; }
            }
            finally { Labs.Set(Labs.Rewind, false); try { Directory.Delete(tmp, true); } catch { } }
            return 0;
        }

        /// <summary>창에서: 바꾸기 창 · 경고 · 30초 확인 · 되돌리기 (보이지 않는 데스크톱에서 돌릴 것)</summary>
        public static int Ui(string file)
        {
            var log = new List<string>(); int bad = 0; void Is(bool c, string what) { if (!c) bad++; log.Add((c ? "PASS " : "FAIL ") + what); }
            System.Windows.Forms.Application.EnableVisualStyles(); I18n.Init("ko"); Kit.ApplyTheme(); var s = Pc(); NowApps.Src = s; foreach (var e in s.Entries.ToList()) if (e.LocalPort == 48300) s.Entries.Add(E(Far, 10, 48300, "ESTABLISHED", "192.168.0.30", 50001)); string zero = Rules(s);
            using (var f = new MainForm())
            {
                f.Show(); void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(10); } }
                Pump(1500); IEnumerable<System.Windows.Forms.Control> Deep(System.Windows.Forms.Control c) => c.Controls.Cast<System.Windows.Forms.Control>().SelectMany(x => new[] { x }.Concat(Deep(x)));
                // 떠 있는 창을 차례로 다루는 손: (창 제목 일부, 할 일)
                bool Drive(Func<bool> open, params (string title, string press, bool sure, int wait)[] steps)
                {
                    int i = 0, waited = 0; var t = new System.Windows.Forms.Timer { Interval = 100 };
                    t.Tick += (o, e) =>
                    {
                        if (i >= steps.Length) return; var d = System.Windows.Forms.Application.OpenForms.Cast<System.Windows.Forms.Form>().LastOrDefault(x => x != f && x.Visible); if (d == null || !d.Text.Contains(steps[i].title)) return; if ((waited += 100) < steps[i].wait) return;
                        var b = Deep(d).OfType<NowKit.UI.TButton>().FirstOrDefault(x => x.Text == steps[i].press); var sw = Deep(d).OfType<NowKit.UI.TCheck>().FirstOrDefault(x => x.Visible); if (steps[i].sure && sw != null) sw.Checked = true; if (b == null) return;
                        waited = 0; i++; typeof(System.Windows.Forms.Control).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(b, new object[] { EventArgs.Empty });
                    };
                    t.Start(); bool r = open(); t.Dispose(); if (i < steps.Length) log.Add("  (only " + i + " of " + steps.Length + " steps)"); return r && i == steps.Length;
                }
                ChangeSet Cut() => new ChangeSet { Title = "cut" }.Do(new[] { Change.Enable(s.RuleList[0], false) }); ChangeSet Fine() => new ChangeSet { Title = "fine" }.Do(new[] { Change.Enable(s.RuleList[1], false) });
                Is(!Drive(() => f.Change(Fine(), ""), ("fine", "취소", false, 800)) && Rules(s) == zero, "cancel changes nothing");
                Is(Drive(() => f.Change(Fine(), ""), ("fine", "실행", false, 800)) && !s.RuleList[1].Enabled, "a harmless change needs one press"); Changes.Undo(Changes.History(s).Last(), s);
                bool r1 = Drive(() => f.Change(Cut(), ""), ("cut", "실행", false, 800), ("", "확인", false, 300), ("cut", "취소", false, 300)); Is(Rules(s) == zero, "a dangerous change is refused without the switch");
                Is(Drive(() => f.Change(Cut(), ""), ("cut", "실행", true, 800), ("연결이", "그대로 둠", false, 500)) && !s.RuleList[0].Enabled && s.Safe.Count == 0, "with the switch and 'Keep it' it stays"); Changes.Undo(Changes.History(s).Last(), s);
                Drive(() => f.Change(Cut(), ""), ("cut", "실행", true, 800), ("연결이", "되돌리기", false, 500)); Is(Rules(s) == zero && s.Safe.Count == 0, "'Undo' puts it back");
                var from = DateTime.Now; Drive(() => f.Change(Cut(), ""), ("cut", "실행", true, 800)); Is(Rules(s) == zero && (DateTime.Now - from).TotalSeconds >= 29, "no answer for 30 seconds: put back");
                foreach (var p in f.NavKeys()) { f.ShowPage(p); Pump(700); } Is(true, "every page opens"); f.MarkRebuilding(); f.Close();
            }
            log.Add(bad == 0 ? "ALL PASS (" + log.Count + ")" : bad + " FAILED"); File.WriteAllLines(file, log); return bad;
        }

        /// <summary>at 번째 바꾸기를 한 직후 앱이 사라진 것처럼: 그 뒤로는 아무것도 바꾸지 못하고 적지도 못함</summary>
        sealed class Crash : MemSource
        {
            readonly MemSource _s; readonly int _at; int _n; bool _dead;
            public Crash(MemSource s, int at) { _s = s; _at = at; Profs = s.Profs; Pc = s.Pc; }
            void Do(Action a) { if (_dead) throw new Boom(); a(); if (++_n == _at) { _dead = true; throw new Boom(); } }
            public override List<FwRule> Rules() { if (_dead) throw new Boom(); return _s.Rules(); }
            public override void Add(FwRule r) => Do(() => _s.Add(r)); public override void Remove(FwRule r) => Do(() => _s.Remove(r)); public override void SetEnabled(FwRule r, bool on) => Do(() => _s.SetEnabled(r, on)); public override void Update(FwRule l, FwRule t) => Do(() => _s.Update(l, t));
            public override void SetProfile(int t, bool on) => Do(() => _s.SetProfile(t, on)); public override void SetDefault(int t, Dir d, bool b) => Do(() => _s.SetDefault(t, d, b));
            public override string Load(string f) => _s.Load(f); public override void Save(string f, string t) { if (!_dead) _s.Save(f, t); } public override string GetSafe(string k) => _s.GetSafe(k); public override void SetSafe(string k, string v) { if (_dead) throw new Boom(); _s.SetSafe(k, v); }
            public override void FuseSet(string id, DateTime u, List<string> c) => _s.FuseSet(id, u, c); public override void FuseClear(string id) { if (!_dead) _s.FuseClear(id); }
        }
    }
}
