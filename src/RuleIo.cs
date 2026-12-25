// 방화벽 규칙 내보내기 · 가져오기 (JSON) — 다른 PC 로 옮기거나, 바꾸기 전에 백업
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace NetNow
{
    public static class RuleIo
    {
        public const int FormatVersion = 1;

        public static string ToJson(IEnumerable<FwRule> rules) => MiniJson.Write(MiniJson.O(
            "app", "FireGuard", "format", (double)FormatVersion, "exported", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            "rules", rules.Select(r => (object)ToObj(r)).ToList()));

        /// <summary>규칙 하나를 JSON 개체로 (이유를 적어 두었으면 함께)</summary>
        public static Dictionary<string, object> ToObj(FwRule r)
        {
            var o = MiniJson.O(
                "name", r.Name, "description", r.Description, "program", r.App, "service", r.Service, "group", r.Group,
                "protocol", (double)r.Protocol, "localPorts", r.LocalPorts, "remotePorts", r.RemotePorts,
                "localAddresses", r.LocalAddresses, "remoteAddresses", r.RemoteAddresses,
                "direction", r.Direction == Dir.In ? "in" : "out", "action", r.Allow ? "allow" : "block",
                "enabled", r.Enabled, "profiles", (double)r.Profiles);
            if (!string.IsNullOrEmpty(r.Package)) o["package"] = r.Package;
            if (r.Extra != null && r.Extra.Count > 0) o["extra"] = r.Extra.ToDictionary(k => k.Key, k => (object)k.Value);
            string why = Reasons.Of(r); if (why != "") o["reason"] = why;
            return o;
        }
        public static FwRule FromObj(object o)
        {
            string name = MiniJson.Str(o, "name");
            if (string.IsNullOrWhiteSpace(name)) return null;
            int proto = (int)MiniJson.Num(o, 256, "protocol");
            return new FwRule
            {
                Name = name.Trim(), Description = MiniJson.Str(o, "description") ?? "", App = MiniJson.Str(o, "program") ?? "", Service = MiniJson.Str(o, "service") ?? "",
                Group = MiniJson.Str(o, "group") ?? "", Protocol = proto,
                LocalPorts = proto == 6 || proto == 17 ? MiniJson.Str(o, "localPorts") ?? "" : "", RemotePorts = proto == 6 || proto == 17 ? MiniJson.Str(o, "remotePorts") ?? "" : "",
                LocalAddresses = MiniJson.Str(o, "localAddresses") ?? "*", RemoteAddresses = MiniJson.Str(o, "remoteAddresses") ?? "*",
                Direction = MiniJson.Str(o, "direction") == "out" ? Dir.Out : Dir.In, Allow = MiniJson.Str(o, "action") != "block",
                Enabled = MiniJson.Bool(o, true, "enabled"), Profiles = (int)MiniJson.Num(o, 0x7FFFFFFF, "profiles"), Package = MiniJson.Str(o, "package") ?? "",
                Extra = MiniJson.Obj(MiniJson.Get(o, "extra"))?.Where(k => k.Value is string).ToDictionary(k => k.Key, k => (string)k.Value),
            };
        }

        public static void Save(string file, IEnumerable<FwRule> rules) => File.WriteAllText(file, ToJson(rules), new UTF8Encoding(false));

        /// <summary>파일에서 규칙 읽기 (형식이 틀리면 예외)</summary>
        public static List<FwRule> Load(string file)
        {
            var root = MiniJson.Parse(File.ReadAllText(file, Encoding.UTF8));
            var arr = MiniJson.Arr(MiniJson.Get(root, "rules")) ?? throw new InvalidDataException(I18n.T("FireGuard 규칙 파일이 아닙니다"));
            var list = new List<FwRule>();
            foreach (var o in arr)
            {
                var r = FromObj(o); if (r == null) continue;
                r.Why = MiniJson.Str(o, "reason") ?? ""; list.Add(r);
            }
            return list;
        }

        static string N(string s) => string.IsNullOrWhiteSpace(s) || s == "*" ? "" : s.Trim().ToLowerInvariant();
        /// <summary>같은 규칙인지 (이름 · 방향 · 동작 · 프로그램 · 프로토콜 · 포트 · 주소가 모두 같음) — 가져올 때 겹치는 것은 건너뜀</summary>
        public static bool Same(FwRule a, FwRule b) =>
            a.Name == b.Name && a.Direction == b.Direction && a.Allow == b.Allow && a.Protocol == b.Protocol
            && N(Fw.Expand(a.App)) == N(Fw.Expand(b.App)) && N(a.Service) == N(b.Service)
            && N(a.LocalPorts) == N(b.LocalPorts) && N(a.RemotePorts) == N(b.RemotePorts) && N(a.RemoteAddresses) == N(b.RemoteAddresses);

        /// <summary>가져올 것을 한 묶음의 바꾸기로. 이미 같은 규칙이 있으면 건너뜀 (건너뛴 수를 함께 돌려줌)</summary>
        public static (ChangeSet set, int skipped) PlanImport(List<FwRule> incoming, List<FwRule> existing)
        {
            int skipped = 0; var have = existing.ToList(); var set = new ChangeSet { Title = I18n.T("규칙 가져오기") };
            foreach (var r in incoming)
            {
                if (have.Any(e => Same(e, r))) { skipped++; continue; }
                if (r.Group.StartsWith("@")) r.Group = Fw.MyGroup;   // Windows 기본 규칙 그룹(리소스 참조)은 다른 PC 에서 뜻이 없음
                set.Add(r); have.Add(r);
            }
            return (set, skipped);
        }
    }
}
