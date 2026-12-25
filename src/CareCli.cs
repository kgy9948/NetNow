// fireguard today · temp · situation · history · note · rewind · practice 와, 바꾸는 명령이 함께 쓰는 실행 (미리 보기 · 갇힘 확인 · 이유)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using NowKit;

namespace NetNow
{
    public static class CareCli
    {
        static INowSource Src => NowApps.Src;
        static bool Admin() { if (Src.CanEdit) return true; Cli.Err(I18n.T("관리자 권한이 필요합니다 (관리자 터미널에서 실행)")); return false; }
        static object J(IEnumerable<string> l) => l.Select(x => (object)x).ToList();

        /// <summary>--dry-run 이면 보여만 주고, 원격 접속이 끊길 만하면 --force 없이는 하지 않음 (3). --why "이유"</summary>
        public static int Commit(ChangeSet set, string[] argv, bool show = true, List<string> notes = null, Action run = null)
        {
            bool dry = argv.Contains("--dry-run"), force = argv.Contains("--force"); int w = Array.IndexOf(argv, "--why"); if (w >= 0 && w + 1 < argv.Length) set.Why = argv[w + 1]; set.By = "cli";
            if (!dry && !Admin()) return 1;
            var risks = Guard.Check(set, Src); bool stop = Guard.Danger(risks) && !force && !dry;
            if (Cli.Json && show) Cli.JsonOut(MiniJson.O("ok", !stop, "dryRun", dry, "plan", J(set.Lines()), "notes", J(notes ?? new List<string>()), "risks", risks.Select(r => (object)MiniJson.O("level", (double)r.Level, "text", r.Text)).ToList()));
            else { if (show) foreach (var l in set.Lines()) Cli.Out(l); foreach (var n in notes ?? new List<string>()) Cli.Out("  ※ " + n); foreach (var r in risks) Cli.Err((r.Level >= 2 ? "⚠ " : "※ ") + r.Text); }
            if (stop) { Cli.Err(I18n.T("바꾸지 않았습니다. 끊겨도 괜찮으면 --force 를 붙이세요.")); return 3; }
            if (dry) return 0; if (run != null) run(); else Changes.Commit(set, Src); return 0;
        }

        static int Minutes(string s)
        {
            if (string.IsNullOrEmpty(s)) return -1; s = s.ToLowerInvariant(); int mul = s.EndsWith("h") ? 60 : 1; s = s.TrimEnd('m', 'h');
            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 && n < 100000 ? n * mul : -1;
        }

        public static int Run(string cmd, List<string> a, string[] argv)
        {
            bool json = Cli.Json; foreach (var f in new[] { "--dry-run", "--force" }) Cli.Flag(a, f); Cli.Opt(a, "--why");
            if (Src.Simulated && !json) Cli.Err(I18n.T("(시험용 가짜 방화벽 — 이 PC 의 규칙은 바뀌지 않습니다)"));
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "";
            switch (cmd)
            {
                case "today":
                {
                    var t = new Today(Src); t.Read(Clock.Now); var k = new Known(Src); var l = t.Apps.Where(x => x.Out > 0).ToList();
                    if (json) { Cli.JsonOut(MiniJson.O("day", t.Day.ToString("yyyy-MM-dd"), "watchedMinutes", Math.Round(t.Watched.TotalMinutes), "apps", l.Select(x => (object)MiniJson.O("name", x.Name, "path", x.Path, "first", x.First.ToString("HH:mm:ss"), "last", x.Last.ToString("HH:mm:ss"), "connections", (double)x.Out, "internet", (double)x.Internet, "home", (double)x.Home, "new", x.Path != "" && k.Find(x.Path)?.Seen == false)).ToList())); return 0; }
                    Cli.Table(new[] { "프로그램", "처음", "마지막", "연결", "인터넷", "집" }, l.Select(x => (IList<string>)new[] { (x.Path != "" && k.Find(x.Path)?.Seen == false ? "★ " : "") + x.Name, x.First.ToString("HH:mm"), x.Last.ToString("HH:mm"), x.Out.ToString(), x.Internet.ToString(), x.Home.ToString() }));
                    Cli.Out(I18n.F("오늘 {0} 동안 지켜봄 (FireGuard 가 켜져 있던 동안만)", I18n.F("{0}분", (int)t.Watched.TotalMinutes))); return 0;
                }
                case "temp":
                {
                    if (sub == "" || sub == "list")
                    {
                        var l = TempAllow.List(Src); if (json) { Cli.JsonOut(l.Select(t => (object)MiniJson.O("id", t.Id, "title", t.Title, "until", t.Until.ToString("o"), "open", t.Set.Items.Any(c => c.Kind == "add" && RuleId.Find(Src.Rules(), c.After) != null))).ToList()); return 0; }
                        foreach (var t in l) Cli.Out($"{t.Id}  {t.Title}"); if (l.Count == 0) Cli.Out(I18n.T("잠깐 열어 둔 것이 없습니다.")); return 0;
                    }
                    if (sub == "sweep" || sub == "end")
                    {
                        if (!Admin()) return 1; if (sub == "sweep") { Changes.Recover(Src); Changes.TrialSweep(Src); foreach (var t in TempAllow.Sweep(Src)) Cli.Out(I18n.F("닫았습니다: {0}", t)); var s = Situations.Sweep(Src); if (s != null) Cli.Out(I18n.F("상황 묶음 '{0}' 이(가) 시간이 지나 끝났습니다.", s)); return 0; }
                        if (a.Count < 2) { Cli.Err("fireguard temp end <id>|all"); return 2; } var hit = TempAllow.List(Src).Where(t => a[1] == "all" || t.Id == a[1]).ToList(); if (hit.Count == 0 && a[1] != "all") { Cli.Err(I18n.T("잠깐 열어 둔 것이 없습니다.")); return 1; }
                        foreach (var t in hit) { TempAllow.End(t.Id, Src, I18n.T("직접 끝냄")); Cli.Out(I18n.F("닫았습니다: {0}", t.Title)); } return 0;
                    }
                    if (sub != "allow" || a.Count < 2) { Cli.Err("fireguard temp allow <exe|port> --for 30m [--port n] [--udp] [--from home|any] | temp list | temp end <id>|all"); return 2; }
                    int min = Minutes(Cli.Opt(a, "--for", "30m")); string from = Cli.Opt(a, "--from", "home"), ps = Cli.Opt(a, "--port"); bool udp = Cli.Flag(a, "--udp"), isPort = a[1].All(char.IsDigit); int port = 0;
                    if (min < 0 || from != "home" && from != "any" || (isPort || ps != null) && (!int.TryParse(isPort ? a[1] : ps, out port) || port < 1 || port > 65535)) { Cli.Err("--for 30m|2h · --from home|any · 1-65535"); return 2; }
                    if (from == "any" && !Cli.Yes && !argv.Contains("--dry-run")) { Cli.Err(I18n.T("바꾸지 않았습니다. 정말 열려면 --yes 를 붙이세요.")); return 1; }
                    var notes = new List<string>(); var set = TempAllow.Plan(isPort ? "" : Path.GetFullPath(a[1]), udp, port, min, from == "any", Src, Src.Rules(), Src.Profiles(), notes);
                    return Commit(set, argv, true, notes, () => TempAllow.Start(set, Clock.Now.AddMinutes(min), Src));
                }
                case "situation":
                {
                    var on = Situations.Now(Src); var all = Situations.All(Src);
                    if (sub == "" || sub == "status" || sub == "list")
                    {
                        if (json) { Cli.JsonOut(MiniJson.O("on", on?.Id ?? "", "until", on?.Until?.ToString("o") ?? "", "all", all.Select(s => (object)MiniJson.O("id", s.Id, "name", s.Title, "close", J(s.Close.Select(c => c.name)), "block", J(s.Block), "minutes", (double)s.Minutes)).ToList())); return 0; }
                        Cli.Out((on == null ? "● " : "○ ") + I18n.T("평소 (집)")); foreach (var s in all) Cli.Out((on?.Id == s.Id ? "● " : "○ ") + s.Id + "  " + s.Title + "  — " + (s.Empty ? I18n.T("아직 고른 것 없음") : I18n.F("끌 규칙 {0}개 · 막을 프로그램 {1}개", s.Close.Count, s.Block.Count))); return 0;
                    }
                    if (sub == "off") { if (on == null) { Cli.Out(I18n.T("바꿀 것이 없습니다.")); return 0; } var n = new List<string>(); return Commit(Situations.PlanEnd(on, Src.Rules(), n), argv, true, n, () => Situations.End(Src, I18n.T("직접 끝냄"))); }
                    if (sub != "on" || a.Count < 2) { Cli.Err("fireguard situation [status] | on <id> [--for 2h] | off"); return 2; }
                    string len = Cli.Opt(a, "--for"); var x = all.FirstOrDefault(s => s.Id == a[1] || s.Title.Equals(a[1], StringComparison.OrdinalIgnoreCase)); if (x == null) { Cli.Err(I18n.F("그런 묶음이 없습니다: {0}", a[1])); return 1; }
                    if (x.Empty) { Cli.Err(I18n.T("묶음이 비어 있습니다. FireGuard 창의 '상태 › 묶음 고치기'에서 닫을 것을 고르세요.")); return 1; } int m = len == null ? x.Minutes : Minutes(len); if (m < 0) { Cli.Err("--for 30m|2h"); return 2; }
                    var no = new List<string>(); var plan = Situations.Plan(x, Src.Rules(), no); return Commit(plan, argv, true, no, () => Situations.Start(x, plan, m, Src));
                }
                case "history":
                {
                    var l = Changes.History(Src);
                    if (sub == "undo")
                    {
                        if (a.Count < 2) { Cli.Err("fireguard history undo <id>"); return 2; } var s = l.FirstOrDefault(x => x.Id == a[1]); if (s == null || s.Undone || s.Kind.EndsWith("-end")) { Cli.Err(I18n.T("되돌릴 수 있는 기록이 아닙니다.")); return 1; }
                        if (s.Kind.StartsWith("temp:") || s.Kind.StartsWith("situation:")) { if (!Admin()) return 1; Changes.Undo(s, Src, "cli"); return 0; }
                        var n = new List<string>(); var u = Changes.PlanUndo(s, Src.Rules(), n); return Commit(u, argv, true, n, () => { Changes.Commit(u, Src); Changes.MarkUndone(s.Id, Src); });
                    }
                    if (json) { Cli.JsonOut(l.Select(s => (object)MiniJson.O("id", s.Id, "time", s.Time.ToString("o"), "title", s.Title, "why", s.Why, "by", s.By, "undone", s.Undone, "changes", J(s.Lines()))).ToList()); return 0; }
                    foreach (var s in l) Cli.Out($"{s.Id}  {s.Time:MM-dd HH:mm}  {s.Title}{(s.Why == "" ? "" : "  — " + s.Why)}{(s.Undone ? "  (" + I18n.T("되돌림") + ")" : "")}"); return 0;
                }
                case "note":
                {
                    if (a.Count == 0) { Cli.Err($"fireguard note <{I18n.T("규칙 이름")}> [\"{I18n.T("이유")}\"]"); return 2; } var hit = Src.Rules().Where(r => r.Name == a[0]).ToList(); if (hit.Count == 0) { Cli.Err(I18n.T("그 이름의 규칙이 없습니다")); return 1; }
                    if (a.Count > 1) foreach (var r in hit) Reasons.Set(r, a[1], Src); foreach (var r in hit) Cli.Out(r.Name + "  — " + Reasons.Of(r, Src)); return 0;
                }
                case "rewind":
                {
                    var rw = new Rewind(Src); string date = Cli.Opt(a, "--date"), at = Cli.Opt(a, "--at"), wide = Cli.Opt(a, "--around", "5"); var d = Clock.Now.Date;
                    if (sub == "clear") { if (!Cli.Yes) { Cli.Err(I18n.T("바꾸지 않았습니다. 정말 지우려면 --yes 를 붙이세요.")); return 1; } rw.Clear(); return 0; }
                    if (date != null && !DateTime.TryParseExact(date, "yyyy-MM-dd", null, DateTimeStyles.None, out d)) { Cli.Err("--date yyyy-MM-dd"); return 2; } var day = rw.Read(d); var from = d; var to = d.AddDays(1);
                    if (at != null) { if (!TimeSpan.TryParseExact(at, @"hh\:mm", null, out var ts) || Minutes(wide) < 0) { Cli.Err("--at HH:mm --around 5"); return 2; } from = d + ts - TimeSpan.FromMinutes(Minutes(wide)); to = d + ts + TimeSpan.FromMinutes(Minutes(wide)); }
                    var l = Rewind.Between(day, from, to); if (json) { Cli.JsonOut(l.Select(s => (object)MiniJson.O("start", s.Start.ToString("HH:mm:ss"), "end", s.End.ToString("HH:mm:ss"), "program", s.Path, "direction", s.Dir == Dir.In ? "in" : "out", "address", s.Ip, "port", (double)s.Port)).ToList()); return 0; }
                    foreach (var s in l) Cli.Out($"{s.Start:HH:mm:ss} ~ {s.End:HH:mm:ss}  {(s.Dir == Dir.In ? "IN " : "OUT")} {s.Name}  {s.Ip}  {s.Port}"); Cli.Out(I18n.F("{0}개", l.Count)); return 0;
                }
                default:
                {
                    var l = new Practice(Src).Items; if (json) { Cli.JsonOut(l.Select(i => (object)MiniJson.O("id", i.Id, "title", i.Title, "since", i.Since.ToString("o"), "wouldBlock", (double)i.Count, "hits", i.Hits.Values.Select(h => (object)MiniJson.O("program", h.Path, "address", h.Ip, "port", (double)h.Port, "count", (double)h.Count)).ToList())).ToList()); return 0; }
                    foreach (var i in l) { Cli.Out($"{i.Title}  — " + I18n.F("{0} 부터 · 막혔을 연결 {1}번", i.Since.ToString("MM-dd HH:mm"), i.Count)); foreach (var h in i.Hits.Values.OrderByDescending(h => h.Count).Take(10)) Cli.Out($"    {h.Name}  {h.Ip}  {h.Port}  ×{h.Count}"); }
                    if (l.Count == 0) Cli.Out(I18n.T("연습 중인 규칙이 없습니다.")); return 0;
                }
            }
        }

        public static void Help()
        {
            Cli.Out("  today                                 " + I18n.T("오늘 밖으로 연결한 프로그램"));
            Cli.Out("  temp allow <exe|port> --for 30m [--port n] [--udp] [--from home|any]   " + I18n.T("잠깐만 허용 (관리자)"));
            Cli.Out("  temp list | temp end <id>|all         " + I18n.T("잠깐 연 것 보기 · 지금 닫기"));
            Cli.Out("  situation [status] | on <id> [--for 2h] | off   " + I18n.T("상황 묶음 (관리자)"));
            Cli.Out("  history [undo <id>]                   " + I18n.T("FireGuard 가 바꾼 기록 · 되돌리기"));
            Cli.Out("  note <" + I18n.T("규칙 이름") + "> [\"" + I18n.T("이유") + "\"]          " + I18n.T("규칙에 이유 적기"));
            Cli.Out("  rewind [--date yyyy-MM-dd] [--at HH:mm --around 5] | practice   " + I18n.T("🧪 되감기 · 연습 결과"));
            Cli.Out("  " + I18n.T("바꾸는 명령에 함께: --dry-run (보기만) · --why \"이유\" · --force (끊길 수 있다는 경고를 넘김)"));
        }
    }
}
