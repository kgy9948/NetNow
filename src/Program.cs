using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using NowKit;

namespace NetNow
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "FireGuard", OldNames = new[] { "NetNow" }, Repo = "kgy9948/FireGuard", Brand = Color.FromArgb(0x36, 0x47, 0xC9), BrandDark = Color.FromArgb(0x86, 0x91, 0xDF),
                DescKo = "방화벽 상태 · 포트를 쓰는 프로그램 · 방화벽 규칙 관리", DescEn = "Firewall status, ports by program and firewall rules",
                UpdateKo = "만들어 둔 방화벽 규칙은 바뀌지 않습니다. FireGuard 프로그램만 새 버전으로 바뀝니다.",
                UpdateEn = "Your firewall rules are not changed. Only the FireGuard program itself is updated.",
                NeedsAdmin = true, ExtraThemes = false, Cli = true, TrayArg = "--autostart admin-uac",
                Auto = new AutoStartSpec
                {
                    Testing = true,
                    Notes = { ["normal"] = "보기 전용입니다. 규칙을 바꾸거나 시간이 지난 일시 차단을 풀 수 없습니다.", ["admin-quiet"] = "확인 창 없이 켜져 규칙을 바로 바꿀 수 있고, 시간이 지난 일시 차단도 제때 풉니다 (지금 한 번만 확인).", ["admin-notify"] = "위와 같고, 켜졌다고 알림을 한 번 보여 줍니다.", ["admin-uac"] = "허용하면 규칙까지 바꿀 수 있습니다. 취소하면 켜지지 않습니다." },
                    NoBoot = "만들어 둔 방화벽 규칙은 FireGuard 를 켜지 않아도 Windows 가 부팅 때부터 지킵니다. 그래서 이 방식은 필요 없습니다.", OldRun = a => "admin-uac",
                },
            };
            if (Updater.HandleApplyUpdate(args)) return 0;
            if (AutoStart.Handle(args, out int ac)) return ac;
            if (args.Length > 0 && args[0] == "--unregister") { Leave(); return AutoStart.RemoveAll() ? 0 : 1; }   // 제거 프로그램이 부름 (방화벽 규칙은 남김)
            if (args.Length >= 2 && args[0] == "--shot-setup") { SetupDev.Shots(args); return 0; }
            if (args.Length >= 2 && args[0] == "--selftest-setup") return SetupDev.SelfTest(args);
            if (args.Length >= 2 && args[0] == "--selftest-care-ui") return CareTests.Ui(args[1]);
            if (args.Length >= 2 && args[0] == "--shot") { DevShot.Run(args, () => { MainForm.Demo(); return new MainForm(); }); return 0; }
            if (args.Length > 0 && !args[0].StartsWith("--") || args.Length > 0 && (args[0] == "--help" || args[0] == "-h")) return CliMain(args);
            // 시험용 가짜 방화벽(NETNOW_SIM)이면 권한을 묻지 않음 — 관리자가 아니라 이 PC 의 규칙은 바꿀 수 없음
            var auto = AutoStart.Begin(args);
            if (!NowApps.Src.Simulated && (AutoStart.Gate(args, auto, true) || !Kit.SingleInstance())) return 0;
            SetupWizard.CheckFirstRun(); MainForm.Started = auto;
            Kit.RunGui(() => new MainForm());
            return Kit.ExitCode;
        }

        /// <summary>제거하기 전에: 잠깐 연 것은 닫고, 켜져 있는 상황 묶음은 평소대로 (되돌릴 앱이 없어지므로)</summary>
        static void Leave()
        {
            var src = NowApps.Src; if (!src.CanEdit) return;
            foreach (var f in new Action[] { () => Changes.Recover(src), () => { foreach (var t in TempAllow.List(src)) TempAllow.End(t.Id, src, I18n.T("FireGuard 를 지움")); }, () => Situations.End(src, I18n.T("FireGuard 를 지움")), () => Changes.KeepTrial(src) })
                try { f(); } catch (Exception ex) { Kit.Log("제거 전 정리 실패: " + ex.GetBaseException().Message); }
        }

        // ── CLI ──
        static int CliMain(string[] argv)
        {
            Cli.Begin();
            var a = Cli.Parse(argv);
            bool json = argv.Contains("--json");
            string cmd = a.Count > 0 ? a[0].ToLowerInvariant() : "help"; if (a.Count > 0) a.RemoveAt(0);
            string Opt(string name) { int i = Array.IndexOf(argv, name); return i >= 0 && i + 1 < argv.Length ? argv[i + 1] : null; }
            try
            {
                switch (cmd)
                {
                    case "autostart": return AutoStart.Cli(a);
                    case "status":
                    {
                        var ps = NowApps.Src.Profiles();
                        if (json) { Cli.Out(MiniJson.Write(ps.Select(p => (object)MiniJson.O("profile", p.Name, "current", p.Current, "enabled", p.Enabled, "inboundBlock", p.InboundBlock, "outboundBlock", p.OutboundBlock)).ToList())); return 0; }
                        foreach (var p in ps)
                            Cli.Out($"{(p.Current ? "▶" : " ")} {p.Name,-4} {(p.Enabled ? I18n.T("켜짐") : I18n.T("꺼짐"))}   {I18n.T("들어오는 연결")}: {(p.InboundBlock ? I18n.T("차단") : I18n.T("허용"))}   {I18n.T("나가는 연결")}: {(p.OutboundBlock ? I18n.T("차단") : I18n.T("허용"))}");
                        return 0;
                    }
                    case "ports":
                    {
                        bool listen = argv.Contains("--listen"); string app = Opt("--app");
                        var list = Ports.All().Where(p => (!listen || p.Listening) && (app == null || p.Process.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0 || p.Services.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0))
                            .OrderBy(p => p.Process).ThenBy(p => p.LocalPort).ToList();
                        if (json) { Cli.Out(MiniJson.Write(list.Select(p => (object)MiniJson.O("proto", p.Proto, "local", p.Local, "remote", p.Remote, "state", p.State, "pid", (double)p.Pid, "process", p.Process, "path", p.Path, "services", p.Services)).ToList())); return 0; }
                        foreach (var p in list) Cli.Out($"{p.Proto,-6} {p.Local,-28} {p.Remote,-28} {Ports.StateText(p.State),-6} {p.Pid,6}  {p.Who}");
                        Cli.Out(I18n.F("{0}개", list.Count));
                        return 0;
                    }
                    case "rules":
                    {
                        string app = Opt("--app"), find = Opt("--search");
                        var list = NowApps.Src.Rules().Where(r => (!argv.Contains("--in") || r.Direction == Dir.In) && (!argv.Contains("--out") || r.Direction == Dir.Out)
                            && (!argv.Contains("--enabled") || r.Enabled) && (!argv.Contains("--mine") || r.Mine)
                            && (app == null || r.App.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0)
                            && (find == null || r.Name.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0 || r.App.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                        if (json) { Cli.Out(MiniJson.Write(list.Select(r => (object)MiniJson.O("name", r.Name, "enabled", r.Enabled, "direction", r.Direction == Dir.In ? "in" : "out", "action", r.Allow ? "allow" : "block", "program", r.App, "service", r.Service, "protocol", r.ProtocolText, "localPorts", r.LocalPorts, "remotePorts", r.RemotePorts, "reason", Reasons.Of(r), "remoteAddresses", r.RemoteAddresses, "profiles", r.ProfilesText, "group", r.Group)).ToList())); return 0; }
                        foreach (var r in list) Cli.Out($"{(r.Enabled ? "●" : "○")} {(r.Direction == Dir.In ? "IN " : "OUT")} {(r.Allow ? I18n.T("허용") : I18n.T("차단"))}  {r.Name}  [{r.AppText} · {r.ProtocolText} {r.PortsText} · {r.ProfilesText}]");
                        Cli.Out(I18n.F("{0}개", list.Count));
                        return 0;
                    }
                    case "block": case "allow":
                    {
                        if (a.Count == 0) { Cli.Err($"fireguard {cmd} <{I18n.T("프로그램 경로")}|{I18n.T("포트")}> [--in|--out] [--udp]"); return 2; }
                        bool isPort = a[0].All(c => char.IsDigit(c) || c == '-' || c == ',');
                        var dirs = argv.Contains("--out") ? new[] { Dir.Out } : argv.Contains("--in") ? new[] { Dir.In } : isPort ? new[] { Dir.In } : new[] { Dir.In, Dir.Out };
                        var set = new ChangeSet { Title = "" };
                        foreach (var d in dirs)
                        {
                            var r = new FwRule { Direction = d, Allow = cmd == "allow", Enabled = true };
                            if (isPort) { r.Protocol = argv.Contains("--udp") ? 17 : 6; r.LocalPorts = a[0]; r.Name = Opt("--name") ?? $"FireGuard: {(r.Allow ? "allow" : "block")} {r.ProtocolText} {a[0]}"; }
                            else { r.App = System.IO.Path.GetFullPath(a[0]); r.Name = Opt("--name") ?? $"FireGuard: {(r.Allow ? "allow" : "block")} {System.IO.Path.GetFileName(r.App)} ({(d == Dir.In ? "in" : "out")})"; }
                            r.Group = Fw.MyGroup; set.Add(r); set.Title = I18n.F(r.Allow ? "{0} 허용" : "{0} 차단", isPort ? r.ProtocolText + " " + a[0] : System.IO.Path.GetFileName(r.App));
                        }
                        int code = CareCli.Commit(set, argv); if (code == 0 && !json && !argv.Contains("--dry-run")) foreach (var i in set.Items) Cli.Out(I18n.F("규칙을 만들었습니다: {0}", i.After.Name));
                        return code;
                    }
                    case "enable": case "disable": case "delete":
                    {
                        if (a.Count == 0) { Cli.Err($"fireguard {cmd} <{I18n.T("규칙 이름")}>"); return 2; }
                        var hits = NowApps.Src.Rules().Where(r => r.Name == a[0]).ToList();
                        if (hits.Count == 0) { Cli.Err(I18n.T("그 이름의 규칙이 없습니다")); return 1; }
                        if (hits.Count > 1 && !argv.Contains("--all")) { Cli.Err(I18n.F("같은 이름의 규칙이 {0}개 있습니다. 모두 바꾸려면 --all", hits.Count)); return 1; }
                        var set = new ChangeSet { Title = I18n.F(cmd == "delete" ? "규칙 {0}개 지우기" : cmd == "enable" ? "규칙 {0}개 켜기" : "규칙 {0}개 끄기", hits.Count) }.Do(hits.Select(r => cmd == "delete" ? Change.Remove(r) : Change.Enable(r, cmd == "enable")));
                        int code = CareCli.Commit(set, argv); if (code == 0 && !json) Cli.Out(I18n.F("{0}개 처리했습니다", argv.Contains("--dry-run") ? 0 : hits.Count));
                        return code;
                    }
                    case "export":
                    {
                        if (a.Count == 0) { Cli.Err($"fireguard export <{I18n.T("파일")}.json> [--mine] [--in|--out] [--search x]"); return 2; }
                        string find = Opt("--search");
                        var list = NowApps.Src.Rules().Where(r => (!argv.Contains("--in") || r.Direction == Dir.In) && (!argv.Contains("--out") || r.Direction == Dir.Out) && (!argv.Contains("--mine") || r.Mine)
                            && (find == null || r.Name.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0 || r.App.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                        RuleIo.Save(System.IO.Path.GetFullPath(a[0]), list);
                        Cli.Out(I18n.F("규칙 {0}개를 저장했습니다: {1}", list.Count, System.IO.Path.GetFullPath(a[0])));
                        return 0;
                    }
                    case "import":
                    {
                        bool dry = argv.Contains("--dry-run");
                        if (!dry && !NowApps.Src.CanEdit) { Cli.Err(I18n.T("관리자 권한이 필요합니다 (관리자 터미널에서 실행)")); return 1; }
                        if (a.Count == 0) { Cli.Err($"fireguard import <{I18n.T("파일")}.json> [--dry-run]"); return 2; }
                        var inc = RuleIo.Load(a[0]);
                        var plan = RuleIo.PlanImport(inc, NowApps.Src.Rules()); int n = plan.set.Items.Count;
                        int code = CareCli.Commit(plan.set, argv, false); if (code != 0) return code;
                        Cli.Out((dry ? I18n.T("(시험 — 바꾸지 않음) ") : "") + I18n.F("규칙 {0}개를 만들었습니다 · 같은 규칙 {1}개는 건너뛰었습니다.", n, plan.skipped));
                        return 0;
                    }
                    case "kill":
                    {
                        if (a.Count == 0 || !int.TryParse(a[0], out int pid)) { Cli.Err("fireguard kill <PID>"); return 2; }
                        string name; try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) name = p.ProcessName; } catch { Cli.Err(I18n.F("PID {0} 인 프로그램이 없습니다", pid)); return 1; }
                        var why = Ports.WhyNotKill(pid, name);
                        if (why != null) { Cli.Err(why); return 1; }
                        Ports.Kill(pid);
                        Cli.Out(I18n.F("{0} (PID {1}) 을(를) 끝냈습니다", name, pid));
                        return 0;
                    }
                    case "labs":
                    {
                        if (a.Count > 0 && a[0].ToLowerInvariant() == "revert")
                        {
                            if (!Kit.IsAdmin) { Cli.Err(I18n.T("관리자 권한이 필요합니다 (관리자 터미널에서 실행)")); return 1; }
                            var errs = Tweaks.RevertAll();
                            foreach (var k in Labs.AllKeys) Labs.Set(k, Tweaks.Applied(k));
                            foreach (var e in errs) Cli.Err(e);
                            Cli.Out(errs.Count == 0 ? I18n.T("실험실을 모두 되돌렸습니다. 네트워크 설정은 Windows 를 다시 시작하면 원래대로 적용됩니다.") : I18n.T("일부 값을 되돌리지 못했습니다. 다시 시도하세요."));
                            return errs.Count == 0 ? 0 : 1;
                        }
                        foreach (var k in new[] { Labs.ListenAlert, Labs.ConnLog, Labs.Rewind, Labs.Practice, Labs.TempBlock, Labs.BlockedLog, Labs.Quality }) Cli.Out($"{(Labs.On(k) ? "●" : "○")} lab.{k}");
                        foreach (var t in Tweaks.All) { int n = Tweaks.AppliedCount(t.Key); Cli.Out($"{(n > 0 ? "●" : "○")} lab.{t.Key}  ⚙ {I18n.T(t.Title)}{(n > 0 ? "  — " + I18n.F("바뀐 값 {0}개", n) : "")}"); }
                        return 0;
                    }
                    case "apps": return NowCli.Run(a);
                    case "today": case "temp": case "situation": case "history": case "note": case "rewind": case "practice": return CareCli.Run(cmd, a, argv);
                    case "selftest-measure": return CareTests.Measure(a.Count > 0 ? int.Parse(a[0]) : 60, s => Cli.Out(s));
                    case "selftest-care": return CareTests.Run(s => Cli.Out(s), a);
                    case "selftest-apps": return NowTests.Run(s => Cli.Out(s));
                    case "selftest-tweaks": return Tweaks.SelfTest(s => Cli.Out(s));
                    case "selftest": return SelfTest(Opt("--out"));
                    case "update": return Updater.Command(a);
                    case "version": Cli.Out("FireGuard " + Kit.Version); return 0;
                    case "help": case "-h": case "--help": case "/?": Help(); return 0;
                    default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (Exception ex) { Cli.Err(ex.GetBaseException().Message); return 1; }
        }

        /// <summary>(개발 · 관리자) 꺼진 시험 규칙을 만들고 → 고치고 → 켜고 끄고 → 지운 뒤, 단계마다 방화벽에서 다시 읽어 확인</summary>
        static int SelfTest(string outFile)
        {
            var log = new System.Text.StringBuilder();
            void W(string s) { log.AppendLine(s); Cli.Out(s); }
            bool ok = true;
            void Check(bool c, string what) { W((c ? "PASS " : "FAIL ") + what); ok &= c; }
            string name = "FireGuard selftest " + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                W("admin=" + Kit.IsAdmin);
                Fw.Add(new FwRule { Name = name, Direction = Dir.In, Allow = true, Protocol = 6, LocalPorts = "65431", Enabled = false, Profiles = 2 });
                var r = Fw.Rules().SingleOrDefault(x => x.Name == name);
                Check(r != null && !r.Enabled && r.Protocol == 6 && r.LocalPorts == "65431" && r.Profiles == 2 && r.Group == Fw.MyGroup, "add (disabled TCP 65431, private, group FireGuard)");
                var u = r.Clone(); u.Protocol = 17; u.LocalPorts = "65432"; u.Allow = false; u.Direction = Dir.Out; u.Description = "edited"; u.Profiles = 0x7FFFFFFF; u.Enabled = false;
                Fw.Update(r, u);
                r = Fw.Rules().SingleOrDefault(x => x.Name == name);
                Check(r != null && r.Protocol == 17 && r.LocalPorts == "65432" && !r.Allow && r.Direction == Dir.Out && r.Description == "edited" && !r.Enabled, "update (UDP 65432, block, out, all profiles)");
                var v = r.Clone(); v.Protocol = 1; v.LocalPorts = ""; v.RemotePorts = ""; Fw.Update(r, v);
                r = Fw.Rules().SingleOrDefault(x => x.Name == name);
                Check(r != null && r.Protocol == 1, "update to ICMPv4 (ports cleared)");
                Fw.SetRuleEnabled(r, true); r = Fw.Rules().SingleOrDefault(x => x.Name == name); Check(r != null && r.Enabled, "enable");
                Fw.SetRuleEnabled(r, false); r = Fw.Rules().SingleOrDefault(x => x.Name == name); Check(r != null && !r.Enabled, "disable");
                // 같은 이름 규칙 두 개 중 하나만 지우기
                Fw.Add(new FwRule { Name = name, Direction = Dir.In, Allow = true, Protocol = 6, LocalPorts = "65433", Enabled = false });
                var two = Fw.Rules().Where(x => x.Name == name).ToList();
                Check(two.Count == 2, "duplicate name created");
                Fw.Remove(two.First(x => x.LocalPorts == "65433"));
                var left = Fw.Rules().Where(x => x.Name == name).ToList();
                Check(left.Count == 1 && left[0].Protocol == 1, "remove one of two same-named rules (the right one)");
                Fw.Remove(left[0]);
                Check(!Fw.Rules().Any(x => x.Name == name || x.Name.StartsWith("FireGuard-delete-")), "remove, nothing left behind");
            }
            catch (Exception ex) { W("FAIL exception: " + ex.GetBaseException().Message); ok = false; try { foreach (var x in Fw.Rules().Where(x => x.Name == name || x.Name.StartsWith("FireGuard-delete-"))) Fw.Remove(x); } catch { } }
            W(ok ? "ALL PASS" : "SOME FAILED");
            if (outFile != null) System.IO.File.WriteAllText(outFile, log.ToString());
            return ok ? 0 : 1;
        }

        static void Help()
        {
            Cli.Out("FireGuard " + Kit.Version + " — " + I18n.T("방화벽 상태 · 포트를 쓰는 프로그램 · 방화벽 규칙 관리"));
            Cli.Out("");
            Cli.Out("  status                                " + I18n.T("방화벽 켜짐 · 기본 동작 (프로필마다)"));
            Cli.Out("  ports [--listen] [--app " + I18n.T("이름") + "]          " + I18n.T("포트를 쓰는 프로그램 (--listen = 받는 중인 것만)"));
            Cli.Out("  rules [--in|--out] [--enabled] [--mine] [--app x] [--search x]");
            Cli.Out("  block <" + I18n.T("프로그램") + ".exe|" + I18n.T("포트") + "> [--in|--out] [--udp] [--name x]   " + I18n.T("차단 규칙 만들기 (관리자)"));
            Cli.Out("  allow <" + I18n.T("프로그램") + ".exe|" + I18n.T("포트") + "> [--in|--out] [--udp] [--name x]   " + I18n.T("허용 규칙 만들기 (관리자)"));
            Cli.Out("  enable|disable|delete <" + I18n.T("규칙 이름") + "> [--all]   " + I18n.T("(관리자)"));
            Cli.Out("  export <" + I18n.T("파일") + ".json> [--mine] [--in|--out] [--search x]   " + I18n.T("규칙을 파일로 내보내기"));
            Cli.Out("  import <" + I18n.T("파일") + ".json> [--dry-run]   " + I18n.T("파일의 규칙 가져오기, 같은 규칙은 건너뜀 (관리자)"));
            Cli.Out("  kill <PID>                            " + I18n.T("프로그램 끝내기 (Windows 핵심 프로그램은 거부)"));
            NowCli.Help(); CareCli.Help();
            Cli.Out("  " + AutoStart.CliHelp); Cli.Out("                                        " + I18n.T("Windows 와 함께 켜기 (관리자 방식은 확인 창이 한 번 뜸)"));
            Cli.Out("  labs [revert]                         " + I18n.T("실험 기능 상태 · 실험실이 바꾼 Windows 설정을 모두 원래대로 (관리자)"));
            Cli.Out("  --json   " + I18n.T("status · ports · rules · apps 를 JSON 으로"));
        }
    }
}
