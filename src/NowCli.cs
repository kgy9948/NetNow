// netnow apps …: Now 앱 포트를 명령줄에서 (보기는 일반 권한, 규칙 바꾸기는 관리자)
using System;
using System.Collections.Generic;
using System.Linq;
using NowKit;

namespace NetNow
{
    public static class NowCli
    {
        const string Usage = "fireguard apps [list|show|allow|block|reset|conflicts|leftovers|check|setport|stop]";

        public static int Run(List<string> a)
        {
            bool json = Cli.Json;
            string port = Cli.Opt(a, "--port"), profile = Cli.Opt(a, "--profile"), from = Cli.Opt(a, "--from");
            bool udp = Cli.Flag(a, "--udp"), dry = Cli.Flag(a, "--dry-run"), all = Cli.Flag(a, "--all"), router = Cli.Flag(a, "--router"), remove = Cli.Flag(a, "--remove");
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "list"; if (a.Count > 0) a.RemoveAt(0);
            var bad = a.FirstOrDefault(x => x.StartsWith("--")); if (bad != null) { Cli.Err(I18n.F("알 수 없는 옵션: {0}", bad)); return 2; }
            var src = NowApps.Src;
            if (src.Simulated && !json) Cli.Err(I18n.T("(시험용 가짜 방화벽 — 이 PC 의 규칙은 바뀌지 않습니다)"));
            if (router && src is RealSource real) real.AskRouter(10000);
            var s = NowApps.Read(src);
            if (s.RuleError != null) Cli.Err(I18n.T("방화벽 정보를 읽지 못했습니다: ") + s.RuleError);

            NowApp App()
            {
                if (a.Count == 0) { Cli.Err(I18n.T("앱 이름을 넣으세요") + ": fireguard apps " + sub + " <id>"); return null; }
                var x = s.Apps.FirstOrDefault(y => y.Id == a[0].ToLowerInvariant()) ?? (s.Apps.Count(y => y.Name.Equals(a[0], StringComparison.OrdinalIgnoreCase)) == 1 ? s.Apps.First(y => y.Name.Equals(a[0], StringComparison.OrdinalIgnoreCase)) : null);
                if (x == null) Cli.Err(I18n.F("'{0}' 앱을 찾지 못했습니다. 'fireguard apps' 로 이름을 확인하세요.", a[0]));
                return x;
            }
            // 고를 포트: --port (와 --udp), 없으면 앱의 모든 포트
            List<NowPort> Pick(NowApp x)
            {
                var l = sub == "setport" ? x.Ports.Concat(x.Wishes).ToList() : x.Ports.ToList();   // 열지 못한 포트도 바꿀 수 있음
                if (port != null) { if (!int.TryParse(port, out int n)) { Cli.Err(I18n.T("1 ~ 65535 사이의 번호를 넣으세요.")); return null; } l = l.Where(p => p.Port == n && p.Udp == udp).ToList(); }
                else if (udp) l = l.Where(p => p.Udp).ToList();
                if (l.Count == 0) Cli.Err(I18n.F("{0} 이(가) 받고 있는 그런 포트가 없습니다.", x.Name));
                return l.Count == 0 ? null : l;
            }
            NowPort One(NowApp x) { var l = Pick(x); if (l == null) return null; if (l.Count > 1) { Cli.Err(I18n.T("포트가 여럿입니다. --port 로 하나를 고르세요") + ": " + string.Join(", ", l.Select(p => p.Proto + " " + p.Port))); return null; } return l[0]; }

            switch (sub)
            {
                case "list":
                {
                    if (json) { Cli.JsonOut(MiniJson.O("network", MiniJson.O("profile", NowApps.Active(s).FirstOrDefault()?.Name ?? "", "routerChecked", s.Maps != null), "apps", s.Apps.Select(x => (object)AppJson(x, s)).ToList())); return 0; }
                    foreach (var x in s.Apps.Where(x => all || x.Ports.Count > 0)) Print(x, s);
                    var quiet = s.Apps.Where(x => x.Ports.Count == 0).ToList();
                    if (!all && quiet.Count > 0) Cli.Out(I18n.F("받는 포트가 없는 앱 {0}개: {1}", quiet.Count, string.Join(", ", quiet.Select(x => x.Name))));
                    if (s.Apps.Count == 0) Cli.Out(I18n.T("이 PC 에서 Now 앱을 찾지 못했습니다."));
                    return 0;
                }
                case "show": { var x = App(); if (x == null) return 1; if (json) Cli.JsonOut(AppJson(x, s)); else Print(x, s, true); return 0; }
                case "allow": case "block": case "reset":
                {
                    if (from != null && from != "home" && from != "any") { Cli.Err("--from home|any"); return 2; }
                    int mask = sub == "allow" ? 2 : 7;
                    if (profile != null)
                    {
                        mask = 0;
                        foreach (var t in profile.ToLowerInvariant().Split(',')) { int m = t == "domain" ? 1 : t == "private" ? 2 : t == "public" ? 4 : t == "all" ? 7 : 0; if (m == 0) { Cli.Err("--profile private,domain,public|all"); return 2; } mask |= m; }
                    }
                    var x = App(); if (x == null) return 1;
                    var plan = new FwPlan();
                    if (sub == "reset") plan = NowApps.PlanReset(x, s, src);
                    else
                    {
                        var l = Pick(x); if (l == null) return 1;
                        foreach (var p in l) Merge(plan, sub == "allow" ? NowApps.PlanAllow(p, s, mask, from == "any") : NowApps.PlanBlock(p, s, mask));
                    }
                    if (!json) { foreach (var t in plan.Lines()) Cli.Out(t); foreach (var t in plan.Notes.Distinct()) Cli.Out("  ※ " + t); }
                    if (plan.Empty) { if (json) Cli.JsonOut(MiniJson.O("ok", true, "changed", 0.0)); else Cli.Out(I18n.T("바꿀 규칙이 없습니다.")); return 0; }
                    if (!dry)
                    {
                        if (!src.CanEdit) { Cli.Err(I18n.T("관리자 권한이 필요합니다 (관리자 터미널에서 실행)")); return 1; }
                        // 인터넷까지 여는 것은 조용히 하지 않음
                        if (sub == "allow" && from == "any" && !Cli.Yes && !(!Console.IsInputRedirected && Cli.Confirm(I18n.T("집 밖(인터넷)에서 오는 접속도 방화벽이 들여보냅니다. 계속할까요?")))) { Cli.Err(I18n.T("바꾸지 않았습니다. 정말 열려면 --yes 를 붙이세요.")); return 1; }
                        NowApps.Apply(plan, src);
                    }
                    if (json) Cli.JsonOut(MiniJson.O("ok", true, "dryRun", dry, "changed", dry ? 0.0 : plan.Add.Count + plan.Remove.Count + plan.Disable.Count + plan.Enable.Count, "plan", plan.Lines().Select(t => (object)t).ToList(), "notes", plan.Notes.Distinct().Select(t => (object)t).ToList()));
                    else Cli.Out(dry ? I18n.T("(시험 — 바꾸지 않음)") : I18n.T("방화벽 규칙을 바꿨습니다."));
                    return 0;
                }
                case "conflicts":
                {
                    var l = NowApps.Conflicts(s, src);
                    if (json) { Cli.JsonOut(l.Select(c => (object)MiniJson.O("kind", c.Kind, "app", c.App.Id, "proto", c.Udp ? "udp" : "tcp", "port", (double)c.Port, "serious", c.Serious, "freePort", c.Free == 0 ? null : (object)(double)c.Free, "text", c.Text)).ToList()); return l.Any(c => c.Serious) ? 3 : 0; }
                    foreach (var c in l) Cli.Out((c.Serious ? "✕ " : "! ") + c.Text + (c.Free > 0 ? " " + I18n.F("비어 있는 포트: {0}", c.Free) : ""));
                    if (l.Count == 0) Cli.Out(I18n.T("부딪히는 포트가 없습니다."));
                    return l.Any(c => c.Serious) ? 3 : 0;
                }
                case "leftovers":
                {
                    var l = NowApps.Leftovers(s, src);
                    if (remove)
                    {
                        var go = l.Where(x => x.Sure || all).ToList();
                        if (go.Count > 0 && !dry) { if (!src.CanEdit) { Cli.Err(I18n.T("관리자 권한이 필요합니다 (관리자 터미널에서 실행)")); return 1; } NowApps.Apply(new FwPlan { Remove = go.Select(x => x.Rule).ToList() }, src); }
                        if (json) Cli.JsonOut(MiniJson.O("ok", true, "dryRun", dry, "removed", go.Select(x => (object)x.Rule.Name).ToList())); else Cli.Out((dry ? I18n.T("(시험 — 바꾸지 않음) ") : "") + I18n.F("남은 규칙 {0}개를 지웠습니다.", go.Count));
                        return 0;
                    }
                    if (json) { Cli.JsonOut(l.Select(x => (object)MiniJson.O("rule", x.Rule.Name, "program", x.Rule.App, "sure", x.Sure, "why", x.Why)).ToList()); return 0; }
                    foreach (var x in l) Cli.Out((x.Sure ? "● " : "? ") + x.Rule.Name + "  [" + x.Rule.App + "]  " + x.Why);
                    Cli.Out(l.Count == 0 ? I18n.T("지운 앱이 남긴 규칙이 없습니다.") : I18n.T("지우려면 --remove (? 표시까지 지우려면 --remove --all)"));
                    return 0;
                }
                case "check":
                {
                    var x = App(); if (x == null) return 1; var l = Pick(x); if (l == null) return 1;
                    var res = l.Select(p => (p, NowApps.Check(p, s))).ToList();
                    if (json) { Cli.JsonOut(res.Select(r => (object)MiniJson.O("proto", r.p.Proto.ToLowerInvariant(), "port", (double)r.p.Port, "steps", r.Item2.Select(t => (object)MiniJson.O("ok", t.State < 0 ? null : (object)(t.State == 1), "text", t.Text)).ToList())).ToList()); return 0; }
                    foreach (var r in res) { Cli.Out($"{r.p.Proto} {r.p.Port}"); foreach (var t in r.Item2) Cli.Out((t.State == 1 ? "  ✓ " : t.State == 0 ? "  ✕ " : "  · ") + t.Text); }
                    return 0;
                }
                case "setport":
                {
                    var x = App(); if (x == null) return 1;
                    if (a.Count < 2 || !int.TryParse(a[1], out int to)) { Cli.Err("fireguard apps setport <id> <" + I18n.T("새 포트") + "> [--port " + I18n.T("지금 포트") + "] [--udp]"); return 2; }
                    var p = One(x); if (p == null) return 1;
                    return Done(NowApps.SetPort(p, to, s, src), I18n.F("{0} 의 포트를 {1} 번으로 바꿨습니다.", x.Name, to), json);
                }
                case "stop": { var x = App(); if (x == null) return 1; var p = One(x); return p == null ? 1 : Done(NowApps.Stop(p, src), I18n.F("{0} 의 {1} 번 포트를 닫았습니다.", x.Name, p.Port), json); }
                default: Cli.Err(I18n.F("알 수 없는 명령: {0}", "apps " + sub)); Cli.Err(Usage); return 2;
            }
        }

        static int Done(string err, string ok, bool json)
        {
            if (json) Cli.JsonOut(err == null ? MiniJson.O("ok", true) : MiniJson.O("ok", false, "error", err)); else if (err == null) Cli.Out(ok); else Cli.Err(err);
            return err == null ? 0 : 1;
        }
        static void Merge(FwPlan to, FwPlan p)
        {
            to.Add.AddRange(p.Add); to.Remove.AddRange(p.Remove.Where(r => !to.Remove.Contains(r))); to.Disable.AddRange(p.Disable.Where(r => !to.Disable.Contains(r))); to.Enable.AddRange(p.Enable); to.Notes.AddRange(p.Notes);
        }
        static Dictionary<string, object> AppJson(NowApp x, NowApps.Snapshot s) => MiniJson.O("id", x.Id, "name", x.Name, "version", x.Version, "installed", x.Installed, "running", x.Running, "exe", x.Exe,
            "ports", x.Ports.Select(p => (object)MiniJson.O("proto", p.Proto.ToLowerInvariant(), "port", (double)p.Port, "ipv4", p.V4, "ipv6", p.V6, "pid", (double)p.Pid, "purpose", p.Purpose, "listen", p.Listen.Select(e => (object)e.Local).ToList(),
                "home", NowApps.ReachKey(p.Home), "homeWhy", p.HomeWhy, "internet", NowApps.ReachKey(p.Internet), "internetWhy", p.NetWhy, "address", NowApps.Address(p, s.Net), "url", NowApps.OpenUrl(p),
                "clients", p.Clients.Select(c => (object)MiniJson.O("address", c.RemoteIp.ToString(), "from", new[] { "pc", "home", "internet" }[NowApps.Where(c, s.Net)])).ToList(),
                "canSetPort", NowApps.CanSetPort(p), "canStop", NowApps.CanStop(p))).ToList());
        static void Print(NowApp x, NowApps.Snapshot s, bool detail = false)
        {
            Cli.Out($"{x.Name} {x.Version}  ({x.Id}{(x.Installed ? "" : " · " + I18n.T("포터블"))}{(x.Running ? "" : " · " + I18n.T("꺼져 있음"))})");
            foreach (var p in x.Ports)
            {
                string who = NowApps.ClientsText(p, s.Net);
                Cli.Out($"  {p.Proto} {p.Port,-5}  {I18n.T("집 네트워크")}: {NowApps.ReachText(p.Home)}  {I18n.T("인터넷")}: {NowApps.ReachText(p.Internet)}  {NowApps.Address(p, s.Net)}{(p.Purpose == "" ? "" : "  — " + p.Purpose)}{(who == "" ? "" : "  · " + I18n.T("접속 중") + ": " + who)}");
                if (detail) { Cli.Out("      " + I18n.T("집 네트워크") + " — " + p.HomeWhy); Cli.Out("      " + I18n.T("인터넷") + " — " + p.NetWhy); Cli.Out("      " + p.Exe + " (PID " + p.Pid + ")"); }
            }
            if (x.Ports.Count == 0) Cli.Out("  " + I18n.T("받는 포트 없음"));
        }
        public static void Help()
        {
            Cli.Out("  apps [--all] [--router]               " + I18n.T("Now 앱마다 연 포트와 닿는 범위 (--router = 공유기의 포트 전달도 확인)"));
            Cli.Out("  apps show|check <id> [--port n] [--udp]   " + I18n.T("자세히 · 접속 확인 (이 PC 안에서만)"));
            Cli.Out("  apps allow <id> [--port n] [--udp] [--profile private,domain,public] [--from home|any] [--dry-run]   " + I18n.T("허용, 기본은 개인 프로필의 같은 네트워크만 (관리자)"));
            Cli.Out("  apps block|reset <id> [--port n] [--udp] [--dry-run]   " + I18n.T("막기 · 이 화면이 바꾼 규칙 되돌리기 (관리자)"));
            Cli.Out("  apps conflicts                        " + I18n.T("부딪히는 포트와 비어 있는 포트"));
            Cli.Out("  apps leftovers [--remove]             " + I18n.T("지운 앱이 남긴 규칙"));
            Cli.Out("  apps setport <id> <" + I18n.T("새 포트") + "> [--port n] · stop <id>   " + I18n.T("앱이 지원할 때만"));
        }
    }
}
