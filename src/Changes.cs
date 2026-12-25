// FireGuard 가 방화벽을 바꾸는 단 하나의 길: 무엇을 바꾸는지 적고 → 실행하고 → 실패하면 되돌리고 → 이유와 함께 기록 (나중에 되돌릴 수 있게)
//   실행하기 전에 할 일을 먼저 적어 두므로, 도중에 앱이나 PC 가 꺼져도 다음에 켤 때 처음 상태로 돌아간다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using NowKit;

namespace NetNow
{
    /// <summary>지금 시각 (시험에서 바꿔 끼움)</summary>
    public static class Clock
    {
        public static Func<DateTime> Source = () => DateTime.Now;
        public static DateTime Now => Source();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        /// <summary>이 PC 가 켜진 시각</summary>
        public static Func<DateTime> Boot = () => DateTime.Now.AddMilliseconds(-(double)GetTickCount64());
    }

    /// <summary>데이터 파일: 쓰다가 꺼져도 옛 내용이 남도록 새 파일에 쓰고 바꿔 끼움</summary>
    public static class DataFile
    {
        public static string Load(string path) { try { return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null; } catch { return null; } }
        public static void Save(string path, string text)
        {
            if (text == null) { try { File.Delete(path); } catch { } return; }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp"; File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
        public static object Json(string text) { if (string.IsNullOrEmpty(text)) return null; try { return MiniJson.Parse(text); } catch { return null; } }
    }

    /// <summary>규칙을 다시 알아보는 법. Windows 는 같은 주소도 다르게 적어 돌려주므로 (1.2.3.4 → 1.2.3.4/255.255.255.255) 맞춰서 비교</summary>
    public static class RuleId
    {
        static string Ports(FwRule r, string s) => r.Protocol != 6 && r.Protocol != 17 || string.IsNullOrWhiteSpace(s) || s.Trim() == "*" ? "" : string.Join(",", s.Split(',').Select(x => x.Trim().ToLowerInvariant()).OrderBy(x => x, StringComparer.Ordinal));
        internal static string Addr(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Trim() == "*" || s.Trim().Equals("any", StringComparison.OrdinalIgnoreCase)) return "";
            return string.Join(",", s.Split(',').Select(x =>
            {
                x = x.Trim().ToLowerInvariant(); int i = x.IndexOf('/'); if (i < 0) return x;
                string ip = x.Substring(0, i), m = x.Substring(i + 1); int bits = AddrMatch.Bits(m);
                if (bits < 0) return x; return bits == (ip.Contains(":") ? 128 : 32) ? ip : ip + "/" + bits;
            }).OrderBy(x => x, StringComparer.Ordinal));
        }
        static int Prof(int p) => (p & 7) == 7 ? 7 : p & 7;
        /// <summary>켜짐 · 설명을 뺀 나머지가 모두 같으면 같은 글자</summary>
        public static string Key(FwRule r) => string.Join("|", r.Name, (int)r.Direction, r.Allow ? "a" : "b", r.Protocol, Fw.Expand(r.App).ToLowerInvariant(), (r.Service ?? "").ToLowerInvariant(), Ports(r, r.LocalPorts), Ports(r, r.RemotePorts), Addr(r.LocalAddresses), Addr(r.RemoteAddresses), Prof(r.Profiles), r.Package);
        /// <summary>기억해 둔 규칙이 지금 목록의 어느 것인지 (없으면 null). 같은 것이 여럿이면 설명 · 켜짐까지 같은 것 먼저</summary>
        public static FwRule Find(IEnumerable<FwRule> rules, FwRule r)
        {
            string k = Key(r);
            return rules.Where(x => x.Name == r.Name && Key(x) == k).OrderByDescending(x => (x.Description == r.Description ? 2 : 0) + (x.Enabled == r.Enabled ? 1 : 0)).FirstOrDefault();
        }
    }

    /// <summary>바꾸는 일 하나</summary>
    public sealed class Change
    {
        public string Kind = "";              // add · remove · enable · disable · update · profile · default
        public FwRule Before, After;          // add 는 After 만, remove · enable · disable 은 Before 만
        public int Profile; public Dir Dir = Dir.In; public bool On, Was;   // profile: 켜짐 · default: On = 차단

        static FwRule Copy(FwRule r) { if (r == null) return null; var c = r.Clone(); c.Com = null; return c; }
        public static Change Add(FwRule r) => new Change { Kind = "add", After = Copy(r) };
        public static Change Remove(FwRule r) => new Change { Kind = "remove", Before = Copy(r) };
        public static Change Enable(FwRule r, bool on) => new Change { Kind = on ? "enable" : "disable", Before = Copy(r) };
        public static Change Update(FwRule r, FwRule to) => new Change { Kind = "update", Before = Copy(r), After = Copy(to) };
        public static Change Prof(FwProfile p, bool on) => new Change { Kind = "profile", Profile = p.Type, On = on, Was = p.Enabled };
        public static Change Default(FwProfile p, Dir d, bool block) => new Change { Kind = "default", Profile = p.Type, Dir = d, On = block, Was = d == Dir.In ? p.InboundBlock : p.OutboundBlock };

        /// <summary>반대로 하는 일</summary>
        public Change Reverse()
        {
            switch (Kind)
            {
                case "add": return new Change { Kind = "remove", Before = After };
                case "remove": return new Change { Kind = "add", After = Before };
                case "enable": case "disable": { var b = Copy(Before); b.Enabled = Kind == "enable"; return new Change { Kind = Kind == "enable" ? "disable" : "enable", Before = b }; }
                case "update": return new Change { Kind = "update", Before = After, After = Before };
                default: return new Change { Kind = Kind, Profile = Profile, Dir = Dir, On = Was, Was = On };
            }
        }

        static string D(FwRule r) => $"{r.Name}  [{(r.Direction == Dir.In ? I18n.T("들어오는") : I18n.T("나가는"))} · {(r.Allow ? I18n.T("허용") : I18n.T("차단"))} · {r.AppText} · {(r.Protocol == 256 ? I18n.T("모든 포트") : r.ProtocolText + " " + r.PortsText)} · {((r.Profiles & 7) == 7 ? I18n.T("모든 네트워크") : r.ProfilesText)} · {NowApps.RemoteText(r)}]";
        /// <summary>사람이 읽는 한 줄 (고치기는 바뀐 칸마다 전 → 후)</summary>
        public string Line()
        {
            switch (Kind)
            {
                case "add": return "+ " + I18n.T("만들기") + ": " + D(After);
                case "remove": return "− " + I18n.T("지우기") + ": " + D(Before);
                case "enable": return "● " + I18n.T("켜기") + ": " + D(Before);
                case "disable": return "○ " + I18n.T("끄기") + ": " + D(Before);
                case "update":
                {
                    var l = new List<string>(); string Any(string s) => string.IsNullOrEmpty(s) || s == "*" ? I18n.T("모두") : s;
                    void X(string what, string a, string b) { if (a != b) l.Add(I18n.T(what) + " " + a + " → " + b); }
                    X("이름", Before.Name, After.Name); X("방향", Before.Direction == Dir.In ? I18n.T("들어오는") : I18n.T("나가는"), After.Direction == Dir.In ? I18n.T("들어오는") : I18n.T("나가는"));
                    X("동작", Before.Allow ? I18n.T("허용") : I18n.T("차단"), After.Allow ? I18n.T("허용") : I18n.T("차단")); X("프로그램", Any(Before.App), Any(After.App)); X("프로토콜", Before.ProtocolText, After.ProtocolText);
                    X("이 PC 포트", Any(Before.LocalPorts), Any(After.LocalPorts)); X("상대 포트", Any(Before.RemotePorts), Any(After.RemotePorts)); X("상대 주소", Any(RuleId.Addr(Before.RemoteAddresses)), Any(RuleId.Addr(After.RemoteAddresses)));
                    X("프로필", Before.ProfilesText, After.ProfilesText); X("켜짐", Before.Enabled ? "●" : "○", After.Enabled ? "●" : "○"); X("설명", Before.Description, After.Description);
                    return "✎ " + I18n.T("고치기") + ": " + Before.Name + (l.Count == 0 ? "" : "  (" + string.Join(" · ", l) + ")");
                }
                case "profile": return "◆ " + I18n.F("'{0}' 프로필의 방화벽", Fw.ProfileName(Profile)) + ": " + (Was ? I18n.T("켜짐") : I18n.T("꺼짐")) + " → " + (On ? I18n.T("켜짐") : I18n.T("꺼짐"));
                default: return "◆ " + I18n.F("'{0}' 프로필에서 규칙이 없는 {1} 연결", Fw.ProfileName(Profile), Dir == Dir.In ? I18n.T("들어오는") : I18n.T("나가는")) + ": " + (Was ? I18n.T("차단") : I18n.T("허용")) + " → " + (On ? I18n.T("차단") : I18n.T("허용"));
            }
        }

        internal object ToObj()
        {
            var o = MiniJson.O("kind", Kind);
            if (Before != null) o["before"] = RuleIo.ToObj(Before); if (After != null) o["after"] = RuleIo.ToObj(After);
            if (Profile != 0) { o["profile"] = (double)Profile; o["dir"] = Dir == Dir.In ? "in" : "out"; o["on"] = On; o["was"] = Was; }
            return o;
        }
        internal static Change FromObj(object o)
        {
            var c = new Change { Kind = MiniJson.Str(o, "kind") ?? "", Profile = (int)MiniJson.Num(o, 0, "profile"), Dir = MiniJson.Str(o, "dir") == "out" ? Dir.Out : Dir.In, On = MiniJson.Bool(o, false, "on"), Was = MiniJson.Bool(o, false, "was") };
            if (MiniJson.Get(o, "before") is object b) c.Before = RuleIo.FromObj(b); if (MiniJson.Get(o, "after") is object a) c.After = RuleIo.FromObj(a);
            bool ok = c.Kind == "add" ? c.After != null : c.Kind == "remove" || c.Kind == "enable" || c.Kind == "disable" ? c.Before != null : c.Kind == "update" ? c.Before != null && c.After != null : (c.Kind == "profile" || c.Kind == "default") && Fw.ProfileTypes.Contains(c.Profile);
            return ok ? c : null;
        }
    }

    /// <summary>한 번에 바꾸는 묶음 (제목 · 이유 · 바꾼 것들)</summary>
    public sealed class ChangeSet
    {
        public string Id = "", Title = "", Why = "", Kind = "", By = "app"; public DateTime Time; public bool Undone;
        public List<Change> Items = new List<Change>();
        public ChangeSet Add(FwRule r) { Items.Add(Change.Add(r)); return this; }
        public ChangeSet Do(IEnumerable<Change> c) { Items.AddRange(c); return this; }
        public List<string> Lines() => Items.Select(i => i.Line()).ToList();
        internal Dictionary<string, object> ToObj() => MiniJson.O("id", Id, "time", Time.ToString("o"), "title", Title, "why", Why, "kind", Kind, "by", By, "undone", Undone, "items", Items.Select(i => i.ToObj()).ToList());
        internal static ChangeSet FromObj(object o)
        {
            if (MiniJson.Str(o, "id") == null || !(MiniJson.Arr(MiniJson.Get(o, "items")) is List<object> l)) return null;
            DateTime.TryParse(MiniJson.Str(o, "time"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t);
            var s = new ChangeSet { Id = MiniJson.Str(o, "id"), Time = t, Title = MiniJson.Str(o, "title") ?? "", Why = MiniJson.Str(o, "why") ?? "", Kind = MiniJson.Str(o, "kind") ?? "", By = MiniJson.Str(o, "by") ?? "", Undone = MiniJson.Bool(o, false, "undone") };
            s.Items = l.Select(Change.FromObj).ToList(); return s.Items.Contains(null) ? null : s;
        }
    }

    public static class Changes
    {
        const string File_ = "history.json", Pending = "pending"; public const int Keep = 200;
        /// <summary>방화벽이 바뀐 뒤 (아무 스레드)</summary>
        public static event Action Done;

        // 창 · 명령줄 · 저절로 켜진 FireGuard 가 동시에 바꾸지 않게
        static IDisposable Lock(INowSource src)
        {
            var m = new Mutex(false, @"Global\FireGuard.change" + (src is SimSource s ? ".sim" + s.Mark : src.Simulated ? ".mem" + src.GetHashCode() : ""));
            bool got; try { got = m.WaitOne(20000); } catch (AbandonedMutexException) { got = true; }
            if (!got) { m.Dispose(); throw new InvalidOperationException(I18n.T("다른 FireGuard 가 방화벽을 바꾸는 중입니다. 잠시 뒤 다시 하세요.")); }
            return new Unlock { M = m };
        }
        sealed class Unlock : IDisposable { public Mutex M; public void Dispose() { try { M.ReleaseMutex(); } catch { } M.Dispose(); } }

        static void One(Change c, List<FwRule> rules, INowSource src)
        {
            FwRule Live(FwRule r) => RuleId.Find(rules, r) ?? throw new InvalidOperationException(I18n.F("'{0}' 규칙이 그 사이에 바뀌었거나 없어졌습니다", r.Name));
            switch (c.Kind)
            {
                case "add": { var r = c.After.Clone(); r.Com = null; src.Add(r); break; }
                case "remove": { var r = Live(c.Before); src.Remove(r); rules.Remove(r); break; }
                case "enable": case "disable": src.SetEnabled(Live(c.Before), c.Kind == "enable"); break;
                case "update": src.Update(Live(c.Before), c.After); break;
                case "profile": src.SetProfile(c.Profile, c.On); break;
                case "default": src.SetDefault(c.Profile, c.Dir, c.On); break;
                default: throw new InvalidOperationException(c.Kind);
            }
        }

        /// <summary>
        /// 묶음을 실행. 하나라도 실패하면 한 일을 되돌리고 예외를 던진다. 이미 그 상태인 것은 빼고, 바꿀 것이 없으면 아무것도 적지 않고 false.
        /// </summary>
        public static bool Commit(ChangeSet set, INowSource src, bool log = true)
        {
            using (Lock(src))
            {
                Recover(src, false);
                var rules = src.Rules(); var profs = set.Items.Any(i => i.Profile != 0) ? src.Profiles() : null;
                // 같은 규칙을 만들고 지우는 것이 함께 들어 있으면 (다시 허용하기) 둘 다 뺌
                foreach (var i in set.Items.Where(i => i.Kind == "add").ToList())
                    if (RuleId.Find(rules, i.After) is FwRule had && had.Enabled == i.After.Enabled && had.Description == i.After.Description && set.Items.FirstOrDefault(x => x.Kind == "remove" && ReferenceEquals(RuleId.Find(rules, x.Before), had)) is Change gone) { set.Items.Remove(i); set.Items.Remove(gone); }
                set.Items.RemoveAll(i =>
                {
                    if (i.Kind == "add") return RuleId.Find(rules, i.After) is FwRule same && same.Enabled == i.After.Enabled && same.Description == i.After.Description;
                    if (i.Kind == "enable" || i.Kind == "disable") return RuleId.Find(rules, i.Before) is FwRule x && x.Enabled == (i.Kind == "enable");
                    var p = profs?.FirstOrDefault(x => x.Type == i.Profile);
                    return i.Kind == "profile" && p.Enabled == i.On || i.Kind == "default" && (i.Dir == Dir.In ? p.InboundBlock : p.OutboundBlock) == i.On;
                });
                if (set.Items.Count == 0) return false;
                foreach (var i in set.Items.Where(i => i.Kind == "remove")) if (RuleId.Find(rules, i.Before) is FwRule live) i.Before.Extra = src.Extras(live);
                set.Time = Clock.Now; if (set.Id == "") set.Id = NewId();
                src.SetSafe(Pending + ".step", "0"); src.SetSafe(Pending, MiniJson.Write(set.ToObj()));
                int n = 0;
                try { foreach (var c in set.Items) { if (n > 0) src.SetSafe(Pending + ".step", n.ToString()); One(c, rules, src); n++; } }
                catch (Exception ex)
                {
                    Kit.Log("바꾸기 실패, 되돌림: " + set.Title + " — " + ex.GetBaseException().Message);
                    if (Rollback(set, n, src)) Forget(src);   // 되돌리지 못했으면 다음에 켤 때 한 번 더
                    throw;
                }
                foreach (var c in set.Items) Reasons.Follow(c, set.Why, src);
                if (log) Append(set, src);
                Forget(src);
                Kit.Log("방화벽: " + set.Title + " (" + set.Items.Count + ")");
            }
            try { Done?.Invoke(); } catch { }
            return true;
        }
        static void Forget(INowSource src) { src.SetSafe(Pending, null); src.SetSafe(Pending + ".step", null); }
        public static string NewId() => (Clock.Now.ToUniversalTime().Ticks / 10000000 & 0xFFFFFFFF).ToString("x") + Guid.NewGuid().ToString("N").Substring(0, 5);

        /// <summary>done 개까지 끝났고 그다음 하나는 됐는지 모름 → 거꾸로 되돌림. 모두 되돌렸으면 true</summary>
        static bool Rollback(ChangeSet set, int done, INowSource src)
        {
            bool ok = true; var rules = src.Rules();
            // 지우는 도중 (이름만 바뀐 채) 멈췄으면 이름을 돌려놓음
            foreach (var t in rules.Where(r => r.Name.StartsWith("FireGuard-delete-", StringComparison.Ordinal)).ToList())
                foreach (var i in set.Items.Where(i => i.Kind == "remove")) { var c = t.Clone(); c.Name = i.Before.Name; if (RuleId.Key(c) == RuleId.Key(i.Before)) { try { src.Update(t, i.Before); } catch { ok = false; } break; } }
            for (int k = Math.Min(done, set.Items.Count - 1); k >= 0; k--)
            {
                var c = set.Items[k]; rules = src.Rules();
                try
                {
                    if (c.Kind == "remove") { if (RuleId.Find(rules, c.Before) != null) continue; }
                    else if (c.After != null) { if (RuleId.Find(rules, c.After) == null) continue; }          // add · update 가 아직 안 됨
                    One(c.Reverse(), rules, src);
                }
                catch (Exception ex) { ok = false; Kit.Log("되돌리기 실패: " + c.Kind + " — " + ex.GetBaseException().Message); }
            }
            return ok;
        }

        /// <summary>바꾸는 도중에 꺼졌으면 처음대로. 되돌린 묶음의 제목 (없으면 null)</summary>
        public static string Recover(INowSource src, bool take = true)
        {
            using (take ? Lock(src) : null)
            {
                string p = src.GetSafe(Pending); if (p == "") return null;
                var set = ChangeSet.FromObj(DataFile.Json(p)); int.TryParse(src.GetSafe(Pending + ".step"), out int step);
                if (set == null || Rollback(set, step, src)) Forget(src);
                if (set == null) return null;
                if (set.Kind.StartsWith("situation:")) Situations.Forget(set.Id, src); if (set.Kind.StartsWith("temp:")) TempAllow.Forget(set.Id, src);
                Kit.Log("끝내지 못한 바꾸기를 되돌림: " + set.Title); set.Title = I18n.F("{0} (도중에 꺼져서 되돌림)", set.Title); set.Undone = true; Append(set, src);
                return set.Title;
            }
        }

        // ── 지켜보며 바꾸기: 원격 접속이 끊길 만한 일은, 바꾼 뒤 '그대로 둠'을 누르지 않으면 되돌림 (화면 해상도를 바꿀 때처럼) ──
        const string Trial = "trial"; public const int TrialSec = 30;
        public static bool CommitTrial(ChangeSet set, INowSource src, Action run = null)
        {
            if (set.Id == "") set.Id = NewId();
            src.SetSafe(Trial, set.Id + "|" + Clock.Now.AddSeconds(TrialSec).ToString("o"));
            try { if (run != null) { run(); return true; } if (Commit(set, src)) return true; KeepTrial(src); return false; } catch { KeepTrial(src); throw; }
        }
        public static void KeepTrial(INowSource src) => src.SetSafe(Trial, null);
        /// <summary>대답을 못 받은 채 시간이 지났으면 되돌림 (앱이 도중에 꺼졌다가 다시 켜진 때도). 되돌린 제목</summary>
        public static string TrialSweep(INowSource src, bool now = false)
        {
            var p = src.GetSafe(Trial).Split('|'); if (p.Length != 2) return null; var until = TempAllow.T(p[1]);
            if (!now && Clock.Now < until.AddSeconds(5) && until - Clock.Now < TimeSpan.FromMinutes(5)) return null;
            var s = History(src).LastOrDefault(x => x.Id == p[0] && !x.Undone); KeepTrial(src); if (s == null) return null;
            Undo(s, src, "auto"); return s.Title;
        }

        // ── 기록 ──
        public static List<ChangeSet> History(INowSource src) => (MiniJson.Arr(DataFile.Json(src.Load(File_))) ?? new List<object>()).Select(ChangeSet.FromObj).Where(x => x != null).ToList();
        static void Append(ChangeSet s, INowSource src) { var l = History(src); l.RemoveAll(x => x.Id == s.Id); l.Add(s); Store(l, src); }
        static void Store(List<ChangeSet> l, INowSource src)
        {
            l = l.Skip(Math.Max(0, l.Count - Keep)).ToList(); int left = 4000;   // 아주 큰 가져오기가 파일을 부풀리지 않게 오래된 것부터 뺌
            for (int i = l.Count - 1; i >= 0; i--) if ((left -= l[i].Items.Count) < 0 && i < l.Count - 1) { l = l.Skip(i + 1).ToList(); break; }
            try { src.Save(File_, MiniJson.Write(l.Select(x => (object)x.ToObj()).ToList())); } catch (Exception ex) { Kit.Log("바꾼 기록 저장 실패: " + ex.Message); }
        }
        public static void MarkUndone(string id, INowSource src) { var l = History(src); foreach (var s in l.Where(x => x.Id == id)) s.Undone = true; Store(l, src); }

        /// <summary>되돌리는 묶음. 그 뒤에 규칙이 바뀌어 되돌릴 수 없는 것은 빼고 notes 에 적음</summary>
        public static ChangeSet PlanUndo(ChangeSet s, List<FwRule> rules, List<string> notes)
        {
            var u = new ChangeSet { Title = I18n.F("되돌리기: {0}", s.Title), Kind = "undo:" + s.Id };
            foreach (var c in Enumerable.Reverse(s.Items))
            {
                var r = c.Reverse();
                if (r.Before != null && RuleId.Find(rules, r.Before) == null) { notes.Add(I18n.F("'{0}' 규칙은 그 뒤에 바뀌었거나 없어져서 그대로 둡니다.", r.Before.Name)); continue; }
                u.Items.Add(r);
            }
            return u;
        }
        /// <summary>묶음 하나를 되돌림 (잠깐 허용 · 상황 묶음은 그쪽의 '끝내기'로)</summary>
        public static bool Undo(ChangeSet s, INowSource src, string by = "app")
        {
            if (s.Kind.StartsWith("temp:")) { if (TempAllow.List(src).Any(t => t.Id == s.Kind.Substring(5))) { TempAllow.End(s.Kind.Substring(5), src, I18n.T("직접 끝냄")); return true; } }
            if (s.Kind.StartsWith("situation:") && Situations.Now(src) is SituationOn on && on.Set.Id == s.Id) { Situations.End(src, I18n.T("직접 끝냄")); return true; }
            var u = PlanUndo(s, src.Rules(), new List<string>()); u.By = by;
            bool ok = Commit(u, src); MarkUndone(s.Id, src); return ok;
        }
    }

    /// <summary>이유 적기: 규칙마다 왜 만들었는지 · 왜 껐는지 한 줄. 방화벽 규칙 자체는 바꾸지 않고 이 PC 의 파일에만 적음 (남이 만든 규칙에도 적을 수 있음)</summary>
    public static class Reasons
    {
        const string File_ = "reasons.json"; const int Max = 2000;
        sealed class Note { public string Text = ""; public DateTime At; }
        static Dictionary<string, Note> _d; static INowSource _of; static string _raw; static int _check; static readonly object L = new object();
        static Dictionary<string, Note> D(INowSource src)
        {
            if (_d != null && ReferenceEquals(_of, src) && Environment.TickCount - _check < 2000) return _d;
            string raw = src.Load(File_); _check = Environment.TickCount;
            if (_d != null && ReferenceEquals(_of, src) && raw == _raw) return _d;
            var d = new Dictionary<string, Note>();
            foreach (var k in MiniJson.Obj(DataFile.Json(raw)) ?? new Dictionary<string, object>()) { DateTime.TryParse(MiniJson.Str(k.Value, "at"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t); d[k.Key] = new Note { Text = MiniJson.Str(k.Value, "text") ?? "", At = t }; }
            _of = src; _raw = raw; return _d = d;
        }
        static void Write(INowSource src)
        {
            if (_d.Count > Max) foreach (var k in _d.OrderBy(x => x.Value.At).Take(_d.Count - Max).Select(x => x.Key).ToList()) _d.Remove(k);
            _raw = MiniJson.Write(_d.ToDictionary(k => k.Key, k => (object)MiniJson.O("text", k.Value.Text, "at", k.Value.At.ToString("o")))); src.Save(File_, _raw);
        }
        static string Clean(string s) { s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim(); return s.Length > 300 ? s.Substring(0, 300) : s; }

        public static string Of(FwRule r, INowSource src = null) { if (!string.IsNullOrEmpty(r.Why)) return r.Why; lock (L) return D(src ?? NowApps.Src).TryGetValue(RuleId.Key(r), out var n) ? n.Text : ""; }
        public static DateTime? At(FwRule r, INowSource src = null) { lock (L) return D(src ?? NowApps.Src).TryGetValue(RuleId.Key(r), out var n) ? n.At : (DateTime?)null; }
        /// <summary>적기 (빈 글이면 지움)</summary>
        public static void Set(FwRule r, string text, INowSource src)
        {
            text = Clean(text); string k = RuleId.Key(r);
            lock (L) { var d = D(src); if (text == "" ? !d.Remove(k) : d.TryGetValue(k, out var old) && old.Text == text) return; if (text != "") d[k] = new Note { Text = text, At = Clock.Now }; Write(src); }
        }
        /// <summary>규칙이 바뀐 뒤: 고친 규칙으로 이유를 옮기고, 새로 적은 이유가 있으면 남김</summary>
        internal static void Follow(Change c, string why, INowSource src)
        {
            try
            {
                if (c.Kind == "update" && RuleId.Key(c.Before) != RuleId.Key(c.After)) { string old = Of(c.Before, src); Set(c.Before, "", src); if (old != "") Set(c.After, old, src); }
                var r = c.After ?? (c.Kind == "remove" ? null : c.Before); if (r == null) return;
                string t = Clean(why); if (t == "") t = c.After?.Why ?? ""; if (t != "") Set(r, t, src);
            }
            catch (Exception ex) { Kit.Log("이유 저장 실패: " + ex.Message); }
        }
    }
}
