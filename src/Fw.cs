// Windows 방화벽 (HNetCfg.FwPolicy2 · INetFwRule): 프로필 상태 · 기본 동작 · 규칙 읽기/추가/수정/삭제
// 읽기는 일반 권한으로도 되고, 바꾸기는 관리자 권한이 필요하다 (NetNow 는 관리자로 실행).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NowKit;

namespace NetNow
{
    public enum Dir { In = 1, Out = 2 }

    /// <summary>방화벽 규칙 하나 (읽어 온 값 + 원본 COM 개체)</summary>
    public sealed class FwRule
    {
        public string Name = "", Description = "", App = "", Service = "", Group = "";
        public int Protocol = 256;          // 6 TCP · 17 UDP · 1 ICMPv4 · 58 ICMPv6 · 256 모두
        public string LocalPorts = "", RemotePorts = "", LocalAddresses = "*", RemoteAddresses = "*";
        public Dir Direction = Dir.In;
        public bool Allow = true, Enabled = true;
        public int Profiles = 0x7FFFFFFF;    // 1 도메인 · 2 개인 · 4 공용
        public string Package = "";          // 스토어 앱 규칙이면 그 앱의 SID (프로그램 경로가 비어 있어도 모든 프로그램 규칙이 아님)
        /// <summary>화면에 없는 조건 (엣지 통과 · 인터페이스 종류 · 허용한 사용자 …). 지운 규칙을 똑같이 되살릴 때만 읽어 둠</summary>
        public Dictionary<string, string> Extra;
        /// <summary>적어 둔 이유 (파일에서 가져온 규칙에만 잠깐 담김. 평소에는 Reasons 에서 찾음)</summary>
        public string Why = "";
        internal object Com;

        public bool Mine => Group == Fw.MyGroup || Group == Fw.OldGroup;
        public string ProtocolText => Fw.ProtocolName(Protocol);
        public string PortsText => string.IsNullOrEmpty(LocalPorts) || LocalPorts == "*" ? (string.IsNullOrEmpty(RemotePorts) || RemotePorts == "*" ? I18n.T("모두") : I18n.T("원격 ") + RemotePorts) : LocalPorts;
        public string ProfilesText => Fw.ProfilesName(Profiles);
        public string AppText => !string.IsNullOrEmpty(App) ? Path.GetFileName(App) : !string.IsNullOrEmpty(Service) ? I18n.T("서비스 ") + Service : I18n.T("모든 프로그램");
        public string AppFull => Fw.Expand(App);
        public FwRule Clone() => (FwRule)MemberwiseClone();
    }

    public sealed class FwProfile
    {
        public int Type; public string Name; public bool Enabled, Current;
        public bool InboundBlock, OutboundBlock, BlockAllInbound;
    }

    public static class Fw
    {
        public const string MyGroup = "FireGuard", OldGroup = "NetNow";   // 옛 이름으로 만든 규칙도 이 앱의 것
        static object _policy;
        static object Policy => _policy ?? (_policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)));

        static object Get(object o, string n, params object[] a) => o.GetType().InvokeMember(n, BindingFlags.GetProperty, null, o, a.Length == 0 ? null : a);
        static void Set(object o, string n, object v, params object[] idx)
        {
            var args = idx.Concat(new[] { v }).ToArray();
            try { o.GetType().InvokeMember(n, BindingFlags.SetProperty, null, o, args); }
            catch (TargetInvocationException ex) { throw new InvalidOperationException(n + ": " + ex.InnerException?.Message, ex.InnerException); }
        }
        /// <summary>문자열 속성: 비우면 새 규칙에서는 건드리지 않고, 고칠 때는 null 문자열(BSTR null)로 지운다</summary>
        static void SetStr(object o, string n, string v, bool isNew)
        {
            if (!string.IsNullOrWhiteSpace(v)) Set(o, n, v.Trim());
            else if (!isNew) Set(o, n, new System.Runtime.InteropServices.BStrWrapper(null));
        }
        static object Call(object o, string n, params object[] a) => o.GetType().InvokeMember(n, BindingFlags.InvokeMethod, null, o, a);
        static string S(object o, string n) { try { return Convert.ToString(Get(o, n)) ?? ""; } catch { return ""; } }
        static int I(object o, string n, int def) { try { return Convert.ToInt32(Get(o, n)); } catch { return def; } }
        static bool B(object o, string n) { try { return Convert.ToBoolean(Get(o, n)); } catch { return false; } }

        public static readonly int[] ProfileTypes = { 1, 2, 4 };
        public static string ProfileName(int t) => t == 1 ? I18n.T("도메인") : t == 2 ? I18n.T("개인") : I18n.T("공용");
        public static string ProfilesName(int mask)
        {
            if ((mask & 7) == 7 || mask == 0x7FFFFFFF) return I18n.T("모두");
            return string.Join(" · ", ProfileTypes.Where(t => (mask & t) != 0).Select(ProfileName));
        }
        public static string ProtocolName(int p) => p == 6 ? "TCP" : p == 17 ? "UDP" : p == 1 ? "ICMPv4" : p == 58 ? "ICMPv6" : p == 256 ? I18n.T("모두") : p.ToString();

        public static string Expand(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return Environment.ExpandEnvironmentVariables(path); } catch { return path; }
        }

        // ── 프로필 ──
        public static List<FwProfile> Profiles()
        {
            var p = Policy;
            int cur = I(p, "CurrentProfileTypes", 0);
            return ProfileTypes.Select(t => new FwProfile
            {
                Type = t, Name = ProfileName(t), Current = (cur & t) != 0,
                Enabled = Convert.ToBoolean(Get(p, "FirewallEnabled", t)),
                InboundBlock = Convert.ToInt32(Get(p, "DefaultInboundAction", t)) == 0,
                OutboundBlock = Convert.ToInt32(Get(p, "DefaultOutboundAction", t)) == 0,
                BlockAllInbound = Convert.ToBoolean(Get(p, "BlockAllInboundTraffic", t)),
            }).ToList();
        }

        public static void SetEnabled(int profile, bool on) { Set(Policy, "FirewallEnabled", on, profile); Kit.Log($"방화벽 {ProfileName(profile)}: {(on ? "켬" : "끔")}"); }
        public static void SetDefault(int profile, Dir d, bool block) { Set(Policy, d == Dir.In ? "DefaultInboundAction" : "DefaultOutboundAction", block ? 0 : 1, profile); Kit.Log($"방화벽 {ProfileName(profile)} 기본 {(d == Dir.In ? "들어오는" : "나가는")} 연결: {(block ? "차단" : "허용")}"); }

        // ── 규칙 ──
        public static List<FwRule> Rules()
        {
            var list = new List<FwRule>();
            var rules = Get(Policy, "Rules");
            foreach (var r in (System.Collections.IEnumerable)rules)
            {
                try { list.Add(Read(r)); } catch { }
            }
            return list;
        }

        static FwRule Read(object r) => new FwRule
        {
            Name = S(r, "Name"), Description = S(r, "Description"), App = S(r, "ApplicationName"), Service = S(r, "ServiceName"), Group = S(r, "Grouping"),
            Protocol = I(r, "Protocol", 256), LocalPorts = S(r, "LocalPorts"), RemotePorts = S(r, "RemotePorts"),
            LocalAddresses = S(r, "LocalAddresses"), RemoteAddresses = S(r, "RemoteAddresses"),
            Direction = I(r, "Direction", 1) == 2 ? Dir.Out : Dir.In, Allow = I(r, "Action", 1) == 1, Enabled = B(r, "Enabled"),
            Profiles = I(r, "Profiles", 0x7FFFFFFF), Package = S(r, "LocalAppPackageId"), Com = r
        };

        static void Write(object r, FwRule x, bool isNew)
        {
            // 순서가 중요: 프로토콜을 먼저 (포트는 TCP · UDP 에서만), ICMP · 모두로 바꿀 때는 포트를 먼저 비운다
            if (!isNew && x.Protocol != 6 && x.Protocol != 17) { TrySet(r, "LocalPorts", "*"); TrySet(r, "RemotePorts", "*"); }
            Set(r, "Name", x.Name);
            SetStr(r, "Description", x.Description, isNew);
            Set(r, "Protocol", x.Protocol);
            if (x.Protocol == 6 || x.Protocol == 17)
            {
                Set(r, "LocalPorts", string.IsNullOrWhiteSpace(x.LocalPorts) ? "*" : x.LocalPorts.Trim());
                Set(r, "RemotePorts", string.IsNullOrWhiteSpace(x.RemotePorts) ? "*" : x.RemotePorts.Trim());
            }
            SetStr(r, "ApplicationName", x.App, isNew);
            if (!string.IsNullOrWhiteSpace(x.Service)) Set(r, "ServiceName", x.Service.Trim());
            Set(r, "LocalAddresses", string.IsNullOrWhiteSpace(x.LocalAddresses) ? "*" : x.LocalAddresses.Trim());
            Set(r, "RemoteAddresses", string.IsNullOrWhiteSpace(x.RemoteAddresses) ? "*" : x.RemoteAddresses.Trim());
            Set(r, "Direction", (int)x.Direction);
            Set(r, "Action", x.Allow ? 1 : 0);
            Set(r, "Profiles", x.Profiles == 0 ? 0x7FFFFFFF : x.Profiles);
            if (isNew)
            {
                Set(r, "Grouping", string.IsNullOrEmpty(x.Group) ? MyGroup : x.Group);
                // 조건을 하나라도 못 넣으면 원래보다 넓은 규칙이 되므로 그대로 실패시킴
                if (!string.IsNullOrEmpty(x.Package)) Set(r, "LocalAppPackageId", x.Package);
                foreach (var e in x.Extra ?? new Dictionary<string, string>())
                    if (Array.IndexOf(ExtraNames, e.Key) >= 0) Set(r, e.Key, e.Key == "EdgeTraversal" ? (object)(e.Value == "True") : e.Key == "EdgeTraversalOptions" || e.Key == "SecureFlags" ? (object)int.Parse(e.Value) : e.Value);
            }
            Set(r, "Enabled", x.Enabled);
        }
        static readonly string[] ExtraNames = { "IcmpTypesAndCodes", "InterfaceTypes", "EdgeTraversal", "EdgeTraversalOptions", "LocalUserOwner", "LocalUserAuthorizedList", "RemoteUserAuthorizedList", "RemoteMachineAuthorizedList", "SecureFlags" };
        /// <summary>목록에서는 읽지 않는 조건 (기본값인 것은 뺌)</summary>
        public static Dictionary<string, string> Extras(FwRule x)
        {
            var d = new Dictionary<string, string>(); if (x.Com == null) return d;
            foreach (var n in ExtraNames) { string v = S(x.Com, n); if (v != "" && v != "0" && v != "False" && !(n == "InterfaceTypes" && v == "All") && !(n == "IcmpTypesAndCodes" && v == "*")) d[n] = v; }
            if (d.ContainsKey("EdgeTraversalOptions")) d.Remove("EdgeTraversal");   // 둘은 같은 값의 옛 · 새 이름
            return d;
        }
        /// <summary>(시험) 규칙 개체를 만들어 값을 넣고 다시 읽음. 방화벽에는 넣지 않음</summary>
        internal static FwRule Detached(FwRule x) { var r = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", true)); Write(r, x, true); var y = Read(r); y.Extra = Extras(y); return y; }
        static void TrySet(object o, string n, object v) { try { Set(o, n, v); } catch { } }

        public static FwRule Add(FwRule x)
        {
            if (string.IsNullOrWhiteSpace(x.Name)) throw new ArgumentException(I18n.T("규칙 이름을 넣으세요"));
            var r = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", true));
            Write(r, x, true);
            Call(Get(Policy, "Rules"), "Add", r);
            Kit.Log($"규칙 추가: {x.Name} ({(x.Direction == Dir.In ? "들어오는" : "나가는")} · {(x.Allow ? "허용" : "차단")} · {x.AppText} · {x.ProtocolText} {x.LocalPorts})");
            x.Com = r;
            return x;
        }

        public static void Update(FwRule original, FwRule x)
        {
            if (original.Com == null) throw new InvalidOperationException("rule");
            Write(original.Com, x, false);
            Kit.Log($"규칙 수정: {original.Name} → {x.Name}");
        }

        public static void SetRuleEnabled(FwRule x, bool on) { Set(x.Com, "Enabled", on); x.Enabled = on; Kit.Log($"규칙 {(on ? "켬" : "끔")}: {x.Name}"); }

        /// <summary>
        /// 지우기. INetFwRules.Remove 는 이름으로만 지우는데 같은 이름 규칙이 여럿인 경우가 흔하다 →
        /// 지울 규칙의 이름을 잠깐 고유한 이름으로 바꾼 뒤 그 이름으로 지워서, 고른 그 규칙만 지운다
        /// </summary>
        public static void Remove(FwRule x)
        {
            string tmp = "FireGuard-delete-" + Guid.NewGuid().ToString("N");
            Set(x.Com, "Name", tmp);
            Call(Get(Policy, "Rules"), "Remove", tmp);
            Kit.Log("규칙 삭제: " + x.Name);
        }
    }
}
