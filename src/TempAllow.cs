// 잠깐만 허용: 정한 시간만 열고 저절로 닫음.
//   닫는 일은 FireGuard 에만 맡기지 않는다. 열기 전에 Windows 작업(SYSTEM 이 netsh 로 그 규칙만 지움)을 먼저 걸어 두고, 못 걸면 열지 않는다.
//   → FireGuard 가 꺼져 있거나 죽어도 시각이 되면 닫히고, 그 전에 PC 를 다시 시작하면 그때 닫힌다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using NowKit;

namespace NetNow
{
    public sealed class TempOpen { public string Id = "", Title = ""; public DateTime Since, Until; public ChangeSet Set; }

    public static class TempAllow
    {
        internal const string Tag = "FireGuard-temp-allow:"; const string Safe = "temps";
        public static readonly TimeSpan Max = TimeSpan.FromHours(24);

        // netsh 와 작업 스케줄러에 그대로 넘겨도 안전한 글자만 (따옴표 · % · $( 는 안 됨)
        internal static bool Plain(string s) => !string.IsNullOrEmpty(s) && s.Length < 260 && !Regex.IsMatch(s, "[\"%$|<>\\r\\n\\t]") && !s.EndsWith("\\");

        /// <summary>
        /// exe 가 port 로 들어오는 연결을 받게 하는 계획 (port 0 = 이 프로그램의 모든 포트). FireGuard 가 만든 이 프로그램의 차단 규칙은 그동안만 끈다.
        /// 남이 만든 차단 규칙은 건드리지 않고 notes 로 알린다.
        /// </summary>
        public static ChangeSet Plan(string exe, bool udp, int port, int minutes, bool anywhere, INowSource src, List<FwRule> rules, List<FwProfile> profs, List<string> notes)
        {
            if (string.IsNullOrEmpty(exe) && port == 0) throw new ArgumentException(I18n.T("프로그램이나 포트를 고르세요"));
            if (minutes < 1 || minutes > Max.TotalMinutes) throw new ArgumentException(I18n.T("1분 ~ 24시간 사이로 고르세요"));
            string id = Changes.NewId(), file = string.IsNullOrEmpty(exe) ? "" : Path.GetFileName(exe); var until = Clock.Now.AddMinutes(minutes);
            string what = Regex.Replace(file, @"[^\w.\-() ]", "_") + (port > 0 ? (file == "" ? "" : " ") + (udp ? "UDP " : "TCP ") + port : "");
            var set = new ChangeSet { Id = id, Kind = "temp:" + id, Title = I18n.F("잠깐만 허용: {0} ({1} 까지)", what, until.ToString("HH:mm")) };
            string desc = Tag + id + " — " + I18n.F("{0} 까지만 열어 둠 (FireGuard '잠깐만 허용')", until.ToString("g"));
            int cur = profs.Where(p => p.Current).Aggregate(0, (m, p) => m | p.Type); if (cur == 0) cur = 2;
            var add = new FwRule { Name = "FireGuard: temp allow " + what + " " + id, Description = desc, App = exe ?? "", Protocol = port > 0 ? udp ? 17 : 6 : 256, LocalPorts = port > 0 ? port.ToString() : "", RemoteAddresses = anywhere ? "*" : "LocalSubnet", Direction = Dir.In, Allow = true, Profiles = cur, Group = Fw.MyGroup };
            set.Add(add);
            if (!string.IsNullOrEmpty(exe) && profs.Any(p => p.Current && p.Enabled && p.OutboundBlock) )
            { var o = add.Clone(); o.Name = add.Name + " out"; o.Direction = Dir.Out; o.Protocol = 256; o.LocalPorts = ""; o.RemoteAddresses = "*"; set.Add(o); }
            foreach (var r in rules.Where(r => r.Enabled && !r.Allow && (r.Profiles & cur) != 0 && string.IsNullOrEmpty(r.Package) && string.IsNullOrEmpty(r.Service)))
            {
                bool own = !string.IsNullOrEmpty(exe) && string.Equals(r.AppFull, Fw.Expand(exe), StringComparison.OrdinalIgnoreCase), all = string.IsNullOrEmpty(r.App);
                bool hits = r.Direction == Dir.Out ? own : (own || all && (r.RemoteAddresses ?? "*") == "*") && (r.Protocol == 256 || port == 0 || r.Protocol == (udp ? 17 : 6) && NowApps.PortIn(r.LocalPorts, port));
                if (!hits) continue;
                if (own && r.Mine && Plain(r.Name) && Plain(r.App)) set.Items.Add(Change.Enable(r, false));
                else notes.Add(I18n.F("차단 규칙 '{0}' 은(는) 그대로 둡니다. 이 규칙 때문에 계속 막힐 수 있습니다.", r.Name));
            }
            foreach (var p in profs.Where(p => p.Current && p.BlockAllInbound)) notes.Add(I18n.F("'{0}' 프로필이 들어오는 연결을 모두 막습니다", p.Name));
            return set;
        }

        /// <summary>Windows 작업이 할 일 (닫기): 연 규칙 지우기 · 꺼 둔 차단 다시 켜기</summary>
        public static List<string> Closing(ChangeSet set)
        {
            var l = new List<string>();
            foreach (var c in set.Items)
                if (c.Kind == "add") l.Add($"advfirewall firewall delete rule name=\"{c.After.Name}\"");
                else if (c.Kind == "disable") l.Add($"advfirewall firewall set rule name=\"{c.Before.Name}\" dir={(c.Before.Direction == Dir.In ? "in" : "out")} program=\"{Fw.Expand(c.Before.App)}\" new enable=yes");
            return l;
        }

        /// <summary>실제로 엶: 닫는 장치 먼저 → 적어 두기 → 규칙. 어느 하나라도 안 되면 열지 않음</summary>
        public static void Start(ChangeSet set, DateTime until, INowSource src)
        {
            if (set.Items.Any(c => c.Kind != "add" && c.Kind != "disable" || !Plain((c.After ?? c.Before).Name))) throw new InvalidOperationException("name");
            try { src.FuseSet(set.Id, until, Closing(set)); }
            catch (Exception ex) { throw new InvalidOperationException(I18n.T("시간이 되면 닫아 줄 Windows 작업을 만들지 못해 열지 않았습니다.") + " " + ex.GetBaseException().Message, ex); }
            var t = new TempOpen { Id = set.Id, Title = set.Title, Since = Clock.Now, Until = until, Set = set };
            try { Store(List(src).Concat(new[] { t }), src); Changes.Commit(set, src); }
            catch { try { Store(List(src).Where(x => x.Id != set.Id), src); } catch { } try { src.FuseClear(set.Id); } catch { } throw; }
        }

        public static List<TempOpen> List(INowSource src) => (MiniJson.Arr(DataFile.Json(src.GetSafe(Safe))) ?? new List<object>()).Select(o => new TempOpen
        {
            Id = MiniJson.Str(o, "id") ?? "", Title = MiniJson.Str(o, "title") ?? "", Since = T(MiniJson.Str(o, "since")), Until = T(MiniJson.Str(o, "until")), Set = ChangeSet.FromObj(MiniJson.Get(o, "set"))
        }).Where(t => t.Id != "" && t.Set != null).ToList();
        internal static void Forget(string id, INowSource src) { Store(List(src).Where(x => x.Id != id), src); try { src.FuseClear(id); } catch { } }
        internal static DateTime T(string s) => DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t : DateTime.MinValue;
        static void Store(IEnumerable<TempOpen> l, INowSource src)
        {
            var a = l.Select(t => (object)MiniJson.O("id", t.Id, "title", t.Title, "since", t.Since.ToString("o"), "until", t.Until.ToString("o"), "set", t.Set.ToObj())).ToList();
            src.SetSafe(Safe, a.Count == 0 ? null : MiniJson.Write(a));
        }

        /// <summary>지금 닫음 (이미 닫혀 있는 것은 넘어감)</summary>
        public static void End(string id, INowSource src, string how)
        {
            var t = List(src).FirstOrDefault(x => x.Id == id); if (t == null) return;
            var rules = src.Rules(); var set = new ChangeSet { Kind = "temp-end", Title = t.Title, Why = "", By = "auto" };
            set.Title = I18n.F("닫음: {0} — {1}", t.Title, how);
            foreach (var r in rules.Where(r => r.Mine && (r.Description ?? "").StartsWith(Tag + id + " ", StringComparison.Ordinal))) set.Items.Add(Change.Remove(r));
            foreach (var c in t.Set.Items.Where(c => c.Kind == "disable")) { var live = RuleId.Find(rules, c.Before); if (live != null && !live.Enabled) set.Items.Add(Change.Enable(live, true)); }
            Changes.Commit(set, src);
            Store(List(src).Where(x => x.Id != id), src);
            try { src.FuseClear(id); } catch (Exception ex) { Kit.Log("닫기 작업 치우기 실패: " + ex.Message); }   // 남아 있어도 없는 규칙을 지우려 할 뿐
        }

        /// <summary>
        /// 시각이 지났거나 · 그 사이에 PC 를 다시 시작했거나 · 시계가 이상하면 닫음. 적어 둔 것이 사라진 채 남은 규칙도 지움. 닫은 것들의 제목
        /// </summary>
        public static List<string> Sweep(INowSource src, bool deep = true)
        {
            var done = new List<string>(); var now = Clock.Now; var boot = Clock.Boot(); var open = List(src);
            foreach (var t in open.Where(t => now >= t.Until || t.Until - now > Max + TimeSpan.FromMinutes(5) || boot > t.Since.AddMinutes(1)))
                try { End(t.Id, src, now >= t.Until ? I18n.T("시간이 지남") : I18n.T("PC 를 다시 시작함")); done.Add(t.Title); } catch (Exception ex) { Kit.Log("잠깐 허용 닫기 실패: " + ex.GetBaseException().Message); }
            if (!deep) return done;   // 자주 도는 확인에서는 규칙을 모두 읽지 않음
            var lost = src.Rules().Where(r => r.Mine && (r.Description ?? "").StartsWith(Tag, StringComparison.Ordinal) && !open.Any(t => r.Description.StartsWith(Tag + t.Id + " ", StringComparison.Ordinal))).ToList();
            if (lost.Count > 0) try { Changes.Commit(new ChangeSet { Kind = "temp-end", By = "auto", Title = I18n.T("주인 없는 '잠깐만 허용' 규칙 지우기") }.Do(lost.Select(Change.Remove)), src); done.AddRange(lost.Select(r => r.Name)); } catch (Exception ex) { Kit.Log("잠깐 허용 닫기 실패: " + ex.GetBaseException().Message); }
            return done;
        }
    }

    /// <summary>FireGuard 없이도 닫히게 하는 Windows 작업. Windows 폴더의 netsh.exe · schtasks.exe 만 부르므로 다른 프로그램이 바꿔치기할 수 없다</summary>
    public static class Fuse
    {
        const string Folder = "NAMU.LABS"; static string TaskName(string id) => "FireGuard close " + id;
        static string E(string s) => SecurityElement.Escape(s);
        public static string Xml(string id, DateTime until, List<string> netsh)
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string Exec(string exe, string args) => "<Exec><Command>" + E(Path.Combine(sys, exe)) + "</Command><Arguments>" + E(args) + "</Arguments></Exec>";
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Author>NAMU.LABS</Author><Description>" + E("FireGuard — closes a temporary firewall opening (" + id + ") at its end time or when the computer starts, then removes itself") + "</Description></RegistrationInfo>\r\n" +
                "  <Triggers><TimeTrigger><StartBoundary>" + until.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") + "</StartBoundary><Enabled>true</Enabled></TimeTrigger><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable>" +
                "<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle>" +
                "<WakeToRun>false</WakeToRun><ExecutionTimeLimit>PT5M</ExecutionTimeLimit><Priority>5</Priority></Settings>\r\n" +
                "  <Actions Context=\"Author\">" + string.Concat(netsh.Select(a => Exec("netsh.exe", a))) + Exec("schtasks.exe", "/Delete /TN \"\\" + Folder + "\\" + TaskName(id) + "\" /F") + "</Actions>\r\n</Task>\r\n";
        }
        static object Call(object o, string m, params object[] a) { try { return o.GetType().InvokeMember(m, System.Reflection.BindingFlags.InvokeMethod, null, o, a); } catch (System.Reflection.TargetInvocationException ex) { throw ex.InnerException ?? ex; } }
        static object Root() { var s = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("0f87369f-a4e5-4cfc-bd3e-73e6154572dd"))); Call(s, "Connect"); return Call(s, "GetFolder", "\\"); }
        /// <summary>(시험) 작업 스케줄러에게 XML 이 맞는지만 물어봄 (TASK_VALIDATE_ONLY — 등록하지 않음). 맞으면 null</summary>
        public static string Validate(string xml) { try { Call(Root(), "RegisterTask", "FireGuard validate", xml, 1, null, null, 5, null); return null; } catch (Exception ex) { return ex.Message; } }
        public static void Register(string id, DateTime until, List<string> netsh)
        {
            var root = Root(); object dir;
            try { dir = Call(root, "GetFolder", "\\" + Folder); } catch { dir = Call(root, "CreateFolder", Folder, Type.Missing); }
            Call(dir, "RegisterTask", TaskName(id), Xml(id, until, netsh), 6, null, null, 5, null);   // 6 = 만들기 · 덮어쓰기, 5 = 서비스 계정
        }
        public static void Delete(string id)
        {
            try { Call(Call(Root(), "GetFolder", "\\" + Folder), "DeleteTask", TaskName(id), 0); }
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex.HResult == unchecked((int)0x80070002) || ex.HResult == unchecked((int)0x80070003)) { }   // 이미 스스로 지워짐
        }
    }
}
