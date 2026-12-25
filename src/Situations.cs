// 상황 묶음: '밖' · '게임' 처럼 한 번에 더 닫아 두는 묶음. 평소(집) 상태에서 고른 허용 규칙을 끄고, 고른 프로그램이 나가지 못하게 막는다.
//   묶음은 더 닫기만 하고 절대 더 열지 않는다. 그래서 FireGuard 가 꺼지거나 PC 를 다시 시작해도 '닫힌 채로' 남고 (안전한 쪽),
//   다음에 켤 때 끝낼 시각이 지났으면 묶음이 바꾼 것만 정확히 평소대로 돌린다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NowKit;

namespace NetNow
{
    /// <summary>묶음 하나: 끌 허용 규칙 · 막을 프로그램</summary>
    public sealed class Situation
    {
        public string Id = "", Name = ""; public int Minutes;                     // 0 = 끝낼 때까지
        public List<(string key, string name)> Close = new List<(string, string)>(); public List<string> Block = new List<string>();
        public string Title => Name != "" ? Name : Id == "out" ? I18n.T("밖") : Id == "game" ? I18n.T("게임") : Id;
        public bool Empty => Close.Count + Block.Count == 0;
    }
    /// <summary>켜져 있는 묶음</summary>
    public sealed class SituationOn { public string Id = "", Name = ""; public DateTime Since; public DateTime? Until; public ChangeSet Set; }

    public static class Situations
    {
        internal const string Tag = "FireGuard-situation:"; const string File_ = "situations.json", Safe = "situation"; public const int Max = 6;

        public static List<Situation> All(INowSource src)
        {
            var l = (MiniJson.Arr(DataFile.Json(src.Load(File_))) ?? new List<object>()).Select(o => new Situation
            {
                Id = MiniJson.Str(o, "id") ?? "", Name = MiniJson.Str(o, "name") ?? "", Minutes = (int)MiniJson.Num(o, 0, "minutes"),
                Close = (MiniJson.Arr(MiniJson.Get(o, "close")) ?? new List<object>()).Select(x => (MiniJson.Str(x, "key") ?? "", MiniJson.Str(x, "name") ?? "")).Where(x => x.Item1 != "").ToList(),
                Block = (MiniJson.Arr(MiniJson.Get(o, "block")) ?? new List<object>()).OfType<string>().ToList(),
            }).Where(x => x.Id != "").ToList();
            if (l.All(x => x.Id != "out")) l.Insert(0, new Situation { Id = "out" });
            if (l.All(x => x.Id != "game")) l.Insert(1, new Situation { Id = "game", Minutes = 180 });
            return l;
        }
        public static void Save(Situation s, INowSource src) { var l = All(src); int i = l.FindIndex(x => x.Id == s.Id); if (i >= 0) l[i] = s; else l.Add(s); Write(l, src); }
        public static void Delete(string id, INowSource src) => Write(All(src).Where(x => x.Id != id), src);
        static void Write(IEnumerable<Situation> l, INowSource src) => src.Save(File_, MiniJson.Write(l.Select(s => (object)MiniJson.O("id", s.Id, "name", s.Name, "minutes", (double)s.Minutes,
            "close", s.Close.Select(c => (object)MiniJson.O("key", c.key, "name", c.name)).ToList(), "block", s.Block.Select(b => (object)b).ToList())).ToList()));

        /// <summary>켜는 도중에 꺼져서 규칙을 되돌렸을 때: 켜진 적 없는 것으로</summary>
        internal static void Forget(string setId, INowSource src) { if (Now(src)?.Set.Id == setId) src.SetSafe(Safe, null); }
        public static SituationOn Now(INowSource src)
        {
            var o = DataFile.Json(src.GetSafe(Safe)); var set = ChangeSet.FromObj(MiniJson.Get(o, "set")); if (o == null || set == null) return null;
            string u = MiniJson.Str(o, "until");
            return new SituationOn { Id = MiniJson.Str(o, "id") ?? "", Name = MiniJson.Str(o, "name") ?? "", Since = TempAllow.T(MiniJson.Str(o, "since")), Until = string.IsNullOrEmpty(u) ? (DateTime?)null : TempAllow.T(u), Set = set };
        }

        /// <summary>고를 만한 허용 규칙: 켜져 있고 다른 기기를 들여보내는 것 (Windows 기본 규칙 · 스토어 앱 규칙은 뺌)</summary>
        public static List<FwRule> Candidates(List<FwRule> rules) => rules.Where(r => r.Enabled && r.Allow && r.Direction == Dir.In && !r.Group.StartsWith("@") && string.IsNullOrEmpty(r.Package) && !(r.Description ?? "").StartsWith(TempAllow.Tag, StringComparison.Ordinal))
            .GroupBy(RuleId.Key).Select(g => g.First()).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        /// <summary>켤 때 바뀌는 것. 이미 꺼져 있거나 없어진 규칙은 빼고 notes 에 적음</summary>
        public static ChangeSet Plan(Situation s, List<FwRule> rules, List<string> notes)
        {
            string id = Changes.NewId(); var set = new ChangeSet { Id = id, Kind = "situation:" + s.Id, Title = I18n.F("상황 묶음 켜기: {0}", s.Title) };
            foreach (var (key, name) in s.Close)
            {
                var hit = rules.Where(r => r.Allow && RuleId.Key(r) == key).ToList();
                if (hit.Count == 0) { notes.Add(I18n.F("'{0}' 규칙이 바뀌었거나 없어져서 건너뜁니다. 묶음을 다시 고르세요.", name)); continue; }
                foreach (var r in hit.Where(r => r.Enabled)) set.Items.Add(Change.Enable(r, false));
            }
            foreach (var app in s.Block)
                set.Add(new FwRule { Name = $"FireGuard: {s.Id} block {Path.GetFileName(app)} (out)", Description = Tag + s.Id + ":" + id + " — " + I18n.F("상황 묶음 '{0}' 이(가) 켜져 있는 동안만", s.Title), App = app, Direction = Dir.Out, Allow = false, Group = Fw.MyGroup });
            return set;
        }

        /// <summary>켬 (다른 묶음이 켜져 있으면 먼저 끝냄). 무엇을 바꿨는지 먼저 적어 두고 바꿈</summary>
        public static void Start(Situation s, ChangeSet set, int minutes, INowSource src)
        {
            if (Now(src) != null) End(src, I18n.F("'{0}' 묶음으로 바꿈", s.Title));
            var now = Clock.Now;
            src.SetSafe(Safe, MiniJson.Write(MiniJson.O("id", s.Id, "name", s.Title, "since", now.ToString("o"), "until", minutes > 0 ? now.AddMinutes(minutes).ToString("o") : "", "set", set.ToObj())));
            try { Changes.Commit(set, src); }
            catch { src.SetSafe(Safe, null); throw; }
            // 이미 그 상태여서 빠진 것은 끝낼 때도 건드리지 않게 다시 적음
            src.SetSafe(Safe, MiniJson.Write(MiniJson.O("id", s.Id, "name", s.Title, "since", now.ToString("o"), "until", minutes > 0 ? now.AddMinutes(minutes).ToString("o") : "", "set", set.ToObj())));
        }

        /// <summary>끝내기 계획: 묶음이 끈 규칙 가운데 아직 꺼져 있는 것만 켜고, 묶음이 만든 차단 규칙만 지움. 그 사이 직접 바꾼 규칙은 그대로</summary>
        public static ChangeSet PlanEnd(SituationOn on, List<FwRule> rules, List<string> notes)
        {
            var set = new ChangeSet { Kind = "situation-end", By = "auto", Title = I18n.F("상황 묶음 끝: {0}", on.Name) };
            foreach (var r in rules.Where(r => r.Mine && (r.Description ?? "").StartsWith(Tag, StringComparison.Ordinal))) set.Items.Add(Change.Remove(r));
            foreach (var c in on.Set.Items.Where(c => c.Kind == "disable"))
            {
                var live = RuleId.Find(rules, c.Before);
                if (live == null) notes.Add(I18n.F("'{0}' 규칙은 그 뒤에 바뀌었거나 없어져서 그대로 둡니다.", c.Before.Name)); else if (!live.Enabled) set.Items.Add(Change.Enable(live, true));
            }
            return set;
        }
        public static List<string> End(INowSource src, string how)
        {
            var notes = new List<string>(); var on = Now(src); if (on == null) return notes;
            var set = PlanEnd(on, src.Rules(), notes); set.Title += " — " + how;
            Changes.Commit(set, src); src.SetSafe(Safe, null);
            return notes;
        }

        /// <summary>끝낼 시각이 지났으면 끝냄 (끝낸 묶음 이름). 적어 둔 것이 사라진 채 남은 차단 규칙도 지움</summary>
        public static string Sweep(INowSource src, bool deep = true)
        {
            var on = Now(src);
            if (on != null) { if (on.Until == null || Clock.Now < on.Until) return null; End(src, I18n.T("시간이 지남")); return on.Name; }
            if (!deep) return null;
            var lost = src.Rules().Where(r => r.Mine && (r.Description ?? "").StartsWith(Tag, StringComparison.Ordinal)).ToList();
            if (lost.Count > 0) Changes.Commit(new ChangeSet { Kind = "situation-end", By = "auto", Title = I18n.T("주인 없는 상황 묶음 규칙 지우기") }.Do(lost.Select(Change.Remove)), src);
            return null;
        }
    }
}
