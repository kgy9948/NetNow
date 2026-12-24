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
            "rules", rules.Select(r => (object)MiniJson.O(
                "name", r.Name, "description", r.Description, "program", r.App, "service", r.Service, "group", r.Group,
                "protocol", (double)r.Protocol, "localPorts", r.LocalPorts, "remotePorts", r.RemotePorts,
                "localAddresses", r.LocalAddresses, "remoteAddresses", r.RemoteAddresses,
                "direction", r.Direction == Dir.In ? "in" : "out", "action", r.Allow ? "allow" : "block",
                "enabled", r.Enabled, "profiles", (double)r.Profiles)).ToList()));

        public static void Save(string file, IEnumerable<FwRule> rules) => File.WriteAllText(file, ToJson(rules), new UTF8Encoding(false));

        /// <summary>파일에서 규칙 읽기 (형식이 틀리면 예외)</summary>
        public static List<FwRule> Load(string file)
        {
            var root = MiniJson.Parse(File.ReadAllText(file, Encoding.UTF8));
            var arr = MiniJson.Arr(MiniJson.Get(root, "rules")) ?? throw new InvalidDataException(I18n.T("FireGuard 규칙 파일이 아닙니다"));
            var list = new List<FwRule>();
            foreach (var o in arr)
            {
                string name = MiniJson.Str(o, "name");
                if (string.IsNullOrWhiteSpace(name)) continue;
                int proto = (int)MiniJson.Num(o, 256, "protocol");
                list.Add(new FwRule
                {
                    Name = name.Trim(), Description = MiniJson.Str(o, "description") ?? "", App = MiniJson.Str(o, "program") ?? "", Service = MiniJson.Str(o, "service") ?? "",
                    Group = MiniJson.Str(o, "group") ?? "", Protocol = proto,
                    LocalPorts = proto == 6 || proto == 17 ? MiniJson.Str(o, "localPorts") ?? "" : "", RemotePorts = proto == 6 || proto == 17 ? MiniJson.Str(o, "remotePorts") ?? "" : "",
                    LocalAddresses = MiniJson.Str(o, "localAddresses") ?? "*", RemoteAddresses = MiniJson.Str(o, "remoteAddresses") ?? "*",
                    Direction = MiniJson.Str(o, "direction") == "out" ? Dir.Out : Dir.In, Allow = MiniJson.Str(o, "action") != "block",
                    Enabled = MiniJson.Bool(o, true, "enabled"), Profiles = (int)MiniJson.Num(o, 0x7FFFFFFF, "profiles"),
                });
            }
            return list;
        }

        static string N(string s) => string.IsNullOrWhiteSpace(s) || s == "*" ? "" : s.Trim().ToLowerInvariant();
        /// <summary>같은 규칙인지 (이름 · 방향 · 동작 · 프로그램 · 프로토콜 · 포트 · 주소가 모두 같음) — 가져올 때 겹치는 것은 건너뜀</summary>
        public static bool Same(FwRule a, FwRule b) =>
            a.Name == b.Name && a.Direction == b.Direction && a.Allow == b.Allow && a.Protocol == b.Protocol
            && N(Fw.Expand(a.App)) == N(Fw.Expand(b.App)) && N(a.Service) == N(b.Service)
            && N(a.LocalPorts) == N(b.LocalPorts) && N(a.RemotePorts) == N(b.RemotePorts) && N(a.RemoteAddresses) == N(b.RemoteAddresses);

        /// <summary>가져오기: 이미 같은 규칙이 있으면 건너뜀. (만든 수, 건너뛴 수, 실패 메시지)</summary>
        public static (int added, int skipped, List<string> errors) Import(List<FwRule> incoming, List<FwRule> existing, bool dryRun)
        {
            int added = 0, skipped = 0; var errors = new List<string>();
            foreach (var r in incoming)
            {
                if (existing.Any(e => Same(e, r))) { skipped++; continue; }
                if (r.Group.StartsWith("@")) r.Group = Fw.MyGroup;   // Windows 기본 규칙 그룹(리소스 참조)은 다른 PC 에서 뜻이 없음
                try { if (!dryRun) Fw.Add(r); added++; existing.Add(r); }
                catch (Exception ex) { errors.Add(r.Name + ": " + ex.GetBaseException().Message); }
            }
            Kit.Log($"규칙 가져오기{(dryRun ? " (시험)" : "")}: {added}개 만듦 · {skipped}개 건너뜀 · {errors.Count}개 실패");
            return (added, skipped, errors);
        }
    }
}
