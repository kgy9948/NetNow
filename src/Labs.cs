// 상대 주소 이름(역방향 DNS) · 실험실 기능 (새로 열린 포트 알림 · 연결 기록 · 일시 차단 · 차단된 연결 기록)
// 실험실 기능은 설정 키 lab.<이름> 이 켜져 있을 때만 돈다 — 꺼져 있으면 아무것도 하지 않는다.
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace NetNow
{
    /// <summary>상대 주소 → 이름 (역방향 DNS). 결과는 기억해 두고, 한 번에 8개까지만 묻는다</summary>
    public static class Rdns
    {
        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();
        static readonly HashSet<string> Pending = new HashSet<string>();
        static readonly SemaphoreSlim Gate = new SemaphoreSlim(8);
        /// <summary>새 이름을 알아냈을 때 (아무 스레드)</summary>
        public static event Action Resolved;

        public static bool Skip(IPAddress ip) => ip == null || IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None);

        /// <summary>아는 이름 (모르면 "" 를 주고 뒤에서 찾기 시작)</summary>
        public static string Name(IPAddress ip)
        {
            if (Skip(ip)) return "";
            string k = ip.ToString();
            lock (Cache)
            {
                if (Cache.TryGetValue(k, out var n)) return n;
                if (!Pending.Add(k)) return "";
            }
            Task.Run(async () =>
            {
                string name = "";
                await Gate.WaitAsync();
                try
                {
                    var t = Dns.GetHostEntryAsync(ip);
                    if (await Task.WhenAny(t, Task.Delay(3000)) == t && t.Status == TaskStatus.RanToCompletion)
                    {
                        name = t.Result.HostName ?? "";
                        if (name == k) name = "";
                    }
                }
                catch { }
                finally { Gate.Release(); }
                lock (Cache) { Cache[k] = name; Pending.Remove(k); }
                if (name != "") Resolved?.Invoke();
            });
            return "";
        }
    }

    public static class Labs
    {
        public const string ListenAlert = "listenAlert", ConnLog = "connLog", TempBlock = "tempBlock", BlockedLog = "blockedLog", Quality = "quality", Rewind = "rewind", Practice = "practice";
        /// <summary>모든 실험 기능 키 ('모두 되돌리기'에서 끔)</summary>
        public static string[] AllKeys => new[] { ListenAlert, ConnLog, Rewind, Practice, TempBlock, BlockedLog, Quality }.Concat(Tweaks.All.Select(t => t.Key)).ToArray();
        public static bool On(string name) => Kit.GetBool("lab." + name, false);
        public static void Set(string name, bool on) => Kit.Set("lab." + name, on);
    }

    /// <summary>🧪 감시: 새로 열린 포트 · 새 연결을 찾는다 (실험실 '새로 열린 포트 알림' · '연결 기록'이 켜졌을 때만)</summary>
    public sealed class Watch
    {
        public sealed class Conn { public DateTime Time; public string Process = "", Path = "", Proto = "", Local = "", Remote = "", RemoteIp = ""; public int Pid, RemotePort; }

        HashSet<string> _listen, _conns;
        public readonly List<Conn> Log = new List<Conn>();
        public const int MaxLog = 5000;
        int _busy;
        /// <summary>감시를 멈췄다가 다시 켤 때 옛 기준으로 '새로 열림'을 잘못 알리지 않게</summary>
        public void Reset() { _listen = null; _conns = null; }

        /// <summary>한 번 살펴봄. 새로 '모든 네트워크에서 받는' 포트 목록을 돌려줌 (처음 한 번은 기준만 잡고 빈 목록)</summary>
        public async Task<List<PortEntry>> Tick(bool listen, bool conns)
        {
            var fresh = new List<PortEntry>();
            if (Interlocked.Exchange(ref _busy, 1) == 1) return fresh;
            try
            {
                var all = await Task.Run(() => Ports.All(false));
                var nowListen = new HashSet<string>(all.Where(x => x.Listening && x.AllInterfaces && x.Pid > 4).Select(x => x.Proto.Replace("v6", "") + "|" + x.LocalPort + "|" + x.Path));
                if (listen && _listen != null)
                    foreach (var x in all.Where(x => x.Listening && x.AllInterfaces && x.Pid > 4))
                        if (!_listen.Contains(x.Proto.Replace("v6", "") + "|" + x.LocalPort + "|" + x.Path) && !fresh.Any(f => f.Pid == x.Pid && f.LocalPort == x.LocalPort)) fresh.Add(x);
                _listen = nowListen;

                var est = all.Where(x => x.State == "ESTABLISHED" && x.RemoteIp != null && !IPAddress.IsLoopback(x.RemoteIp)).ToList();
                var nowConns = new HashSet<string>(est.Select(x => x.Key));
                if (conns && _conns != null)
                    lock (Log)
                    {
                        foreach (var x in est.Where(x => !_conns.Contains(x.Key)))
                            Log.Add(new Conn { Time = DateTime.Now, Process = x.Process, Path = x.Path, Pid = x.Pid, Proto = x.Proto, Local = x.Local, Remote = x.Remote, RemoteIp = x.RemoteIp.ToString(), RemotePort = x.RemotePort });
                        if (Log.Count > MaxLog) Log.RemoveRange(0, Log.Count - MaxLog);
                    }
                _conns = nowConns;
            }
            catch (Exception ex) { Kit.Log("감시 실패: " + ex.Message); }
            finally { Interlocked.Exchange(ref _busy, 0); }
            return fresh;
        }

        public void SaveCsv(string file)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", I18n.T("시각"), I18n.T("프로그램"), "PID", I18n.T("프로토콜"), I18n.T("로컬 주소"), I18n.T("원격 주소"), I18n.T("원격 이름"), I18n.T("경로")));
            lock (Log)
                foreach (var c in Log)
                    sb.AppendLine(string.Join(",", new[] { c.Time.ToString("yyyy-MM-dd HH:mm:ss"), c.Process, c.Pid.ToString(), c.Proto, c.Local, c.Remote, Rdns.Name(IPAddress.TryParse(c.RemoteIp, out var ip) ? ip : null), c.Path }.Select(Csv.Cell)));
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
        }
    }

    public static class Csv
    {
        public static string Cell(string s) => s == null ? "" : s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    /// <summary>🧪 일시 차단: 정한 시각까지만 걸리는 차단 규칙. 설명 칸에 끝나는 시각을 적어 두고, 지나면 NetNow 가 지운다</summary>
    public static class TempBlock
    {
        const string Tag = "FireGuard-temp-until:", OldTag = "NetNow-temp-until:";   // 옛 이름으로 걸어 둔 일시 차단도 제때 풀어야 함

        public static DateTime? Until(FwRule r)
        {
            if (!r.Mine || r.Description == null) return null;
            string tag = r.Description.IndexOf(Tag, StringComparison.Ordinal) >= 0 ? Tag : OldTag;
            int i = r.Description.IndexOf(tag, StringComparison.Ordinal);
            if (i < 0) return null;
            var s = r.Description.Substring(i + tag.Length).Trim().Split(' ')[0];
            return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) ? new DateTime(ticks, DateTimeKind.Utc).ToLocalTime() : (DateTime?)null;
        }

        public static List<FwRule> Active(List<FwRule> rules) => rules.Where(r => Until(r) != null).ToList();

        /// <summary>이 프로그램의 들어오고 나가는 연결을 minutes 분 동안 막는 규칙 두 개</summary>
        public static ChangeSet Plan(string app, int minutes)
        {
            var until = Clock.Now.AddMinutes(minutes); var set = new ChangeSet { Title = I18n.F("잠시 차단: {0} ({1} 까지)", Path.GetFileName(app), until.ToString("HH:mm")) };
            foreach (var d in new[] { Dir.In, Dir.Out })
                set.Add(new FwRule
                {
                    Name = $"FireGuard: temp block {Path.GetFileName(app)} ({(d == Dir.In ? "in" : "out")}) until {until:HH:mm}",
                    Description = Tag + until.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) + " — " + I18n.F("FireGuard 실험실 '일시 차단': {0} 에 풀립니다", until.ToString("g")),
                    App = app, Direction = d, Allow = false, Group = Fw.MyGroup,
                });
            return set;
        }

        /// <summary>시각이 지난 일시 차단 규칙을 지움. 지운 수</summary>
        public static int CleanExpired(INowSource src)
        {
            var old = Active(src.Rules()).Where(r => Until(r) <= Clock.Now).ToList(); if (old.Count == 0) return 0;
            Changes.Commit(new ChangeSet { By = "auto", Title = I18n.T("일시 차단 풀림 (시각 지남)") }.Do(old.Select(Change.Remove)), src);
            return old.Count;
        }
    }

    /// <summary>🧪 차단된 연결: Windows 보안 로그의 이벤트 5157 (필터링 플랫폼이 연결을 막음). 감사 정책이 켜져 있어야 기록된다</summary>
    public static class BlockedLog
    {
        // '필터링 플랫폼 연결' 감사 하위 범주
        const string Sub = "{0CCE9226-69AE-11D9-BED3-505054503030}";

        public sealed class Item { public DateTime Time; public string App = "", Dir = "", Proto = "", Source = "", Dest = ""; }

        /// <summary>실패(차단) 감사가 켜져 있는지. 알 수 없으면 null</summary>
        public static bool? AuditOn()
        {
            try
            {
                if (Kit.Run("auditpol.exe", "/get /subcategory:" + Sub + " /r", out var o, 10000) != 0) return null;
                var line = o.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Skip(1).FirstOrDefault();
                if (line == null) return null;
                var cols = line.Split(',');
                // Machine Name,Policy Target,Subcategory,Subcategory GUID,Inclusion Setting,Exclusion Setting (설정 글은 Windows 언어를 따르므로 GUID 다음 칸을 본다)
                int gi = Array.FindIndex(cols, c => c.Trim().Equals(Sub, StringComparison.OrdinalIgnoreCase));
                if (gi < 0 || gi + 1 >= cols.Length) return null;
                var set = cols[gi + 1].Trim().ToLowerInvariant();
                return set.Contains("failure") || set.Contains("실패");
            }
            catch { return null; }
        }

        /// <summary>감사 정책 바꾸기 (Windows 시스템 설정 — 관리자)</summary>
        public static bool SetAudit(bool on)
        {
            int r = Kit.Run("auditpol.exe", "/set /subcategory:" + Sub + " /failure:" + (on ? "enable" : "disable"), out var o, 15000);
            Kit.Log($"감사 정책 '필터링 플랫폼 연결' 실패 기록: {(on ? "켬" : "끔")} → {r} {o.Trim()}");
            return r == 0;
        }

        static string ProtoName(string p) => p == "6" ? "TCP" : p == "17" ? "UDP" : p == "1" ? "ICMP" : p == "58" ? "ICMPv6" : p;

        /// <summary>최근 차단 기록 (최근 것부터, 최대 max 개)</summary>
        public static List<Item> Read(int max = 500)
        {
            var list = new List<Item>();
            var q = new EventLogQuery("Security", PathType.LogName, "*[System[(EventID=5157)]]") { ReverseDirection = true };
            using (var rd = new EventLogReader(q))
                for (EventRecord e; list.Count < max && (e = rd.ReadEvent()) != null;)
                    using (e)
                    {
                        try
                        {
                            var p = e.Properties.Select(x => Convert.ToString(x.Value, CultureInfo.InvariantCulture)).ToList();
                            // 5157: ProcessID, Application, Direction, SourceAddress, SourcePort, DestAddress, DestPort, Protocol, …
                            if (p.Count < 8) continue;
                            string dir = p[2].Contains("14592") ? I18n.T("들어오는") : p[2].Contains("14593") ? I18n.T("나가는") : p[2];
                            list.Add(new Item
                            {
                                Time = e.TimeCreated ?? DateTime.MinValue, App = DevicePath(p[1]), Dir = dir, Proto = ProtoName(p[7]),
                                Source = p[3] + ":" + p[4], Dest = p[5] + ":" + p[6],
                            });
                        }
                        catch { }
                    }
            return list;
        }

        /// <summary>\device\harddiskvolume3\x.exe → C:\x.exe</summary>
        static Dictionary<string, string> _vols;
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint QueryDosDevice(string dev, StringBuilder buf, int max);
        static string DevicePath(string p)
        {
            if (string.IsNullOrEmpty(p) || !p.StartsWith(@"\device\", StringComparison.OrdinalIgnoreCase)) return p ?? "";
            if (_vols == null)
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var drv in Environment.GetLogicalDrives())
                {
                    var sb = new StringBuilder(260); string l = drv.TrimEnd('\\');
                    if (QueryDosDevice(l, sb, 260) > 0) d[sb.ToString()] = l;
                }
                _vols = d;
            }
            foreach (var kv in _vols) if (p.StartsWith(kv.Key + "\\", StringComparison.OrdinalIgnoreCase)) return kv.Value + p.Substring(kv.Key.Length);
            return p;
        }
    }
}
