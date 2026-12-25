// Now 앱 포트: 이 PC 의 NAMU.LABS 앱을 스스로 찾아(설치 정보 · 실행 중인 프로그램) 앱마다 연 포트 · 닿는 범위 · 접속 중인 기기를 정리
// 앱 이름을 소스에 적지 않는다 — 게시자(회사 이름)로만 찾는다. 데이터는 INowSource 를 거쳐 읽어, 시험에서는 가짜 방화벽을 쓴다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32;
using NowKit;

namespace NetNow
{
    /// <summary>닿는 정도. Behind = 이 PC 는 열려 있지만 공유기가 넘겨 준다는 표시가 없음</summary>
    public enum Reach { No, Some, Behind, Yes }

    /// <summary>앱이 받고 있는 포트 하나 (v4 · v6 를 묶음)</summary>
    public sealed class NowPort
    {
        public NowApp App;
        public bool Udp; public int Port, Pid; public string Exe = "";
        public List<PortEntry> Listen = new List<PortEntry>(), Clients = new List<PortEntry>();
        public PortApp File; public PortInfo Info;            // 앱이 알린 내용 (없으면 null)
        public Reach Home, Internet; public string HomeWhy = "", NetWhy = "";
        public List<FwRule> Deciding = new List<FwRule>();    // 결과를 정한 규칙
        public Traffic.Rate Rate;
        public string Proto => Udp ? "UDP" : "TCP";
        public bool V4 => Listen.Any(e => !e.Proto.EndsWith("v6"));
        public bool V6 => Listen.Any(e => e.Proto.EndsWith("v6"));
        public bool PcOnly => Listen.All(e => e.LoopbackOnly);
        public string Purpose => Info == null ? "" : Info.Text(I18n.En);
        public string Key => (Udp ? "udp:" : "tcp:") + Port;
        public string Families => V4 && V6 ? "IPv4 · IPv6" : V6 ? "IPv6" : "IPv4";
        public override bool Equals(object o) => o is NowPort p && p.Udp == Udp && p.Port == Port && string.Equals(p.Exe, Exe, StringComparison.OrdinalIgnoreCase);
        public override int GetHashCode() => Port * 2 + (Udp ? 1 : 0);
    }

    public sealed class NowApp
    {
        public string Id = "", Name = "", Dir = "", Exe = "", Version = "";
        public bool Installed;
        public List<int> Pids = new List<int>();
        public List<NowPort> Ports = new List<NowPort>();
        public List<PortApp> Files = new List<PortApp>();
        /// <summary>앱이 쓰려고 하지만 열지 못한 포트 (다른 프로그램이 차지했거나 Windows 가 잡아 둠)</summary>
        public List<NowPort> Wishes = new List<NowPort>();
        public bool Running => Pids.Count > 0;
        public override bool Equals(object o) => o is NowApp a && a.Id == Id;
        public override int GetHashCode() => Id.GetHashCode();
        /// <summary>이 앱의 프로그램인지 (설치 폴더 안 · 같은 실행 파일)</summary>
        public bool Owns(string exe) => !string.IsNullOrEmpty(exe) && (string.Equals(exe, Exe, StringComparison.OrdinalIgnoreCase) || NowApps.Inside(exe, Dir) && (Installed || Path.GetDirectoryName(exe).Equals(Dir, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>이 PC 의 네트워크 주소 (집 네트워크 쪽)</summary>
    public sealed class NetInfo
    {
        public string Lan = "";                      // 공유기에 이어진 어댑터의 IPv4
        public List<string> Own = new List<string>();
        public bool PublicV4, GlobalV6;              // 공유기 없이 바로 인터넷 주소를 받음 · 공인 IPv6 주소가 있음
        public int Profile;                          // 그 네트워크의 프로필 (1 · 2 · 4, 0 = 모름)
        public List<string> Gateways = new List<string>(), Dns = new List<string>();
        public List<(IPAddress ip, int bits)> Subnets = new List<(IPAddress, int)>();
    }
    /// <summary>공유기의 포트 전달 하나 (UPnP)</summary>
    public sealed class Mapping { public bool Udp; public int External, Internal; public string Client = ""; }

    public interface INowSource
    {
        bool Simulated { get; }
        bool CanEdit { get; }
        List<(string name, string dir, string exe, string version)> Installed();
        List<(int pid, string exe)> Processes();
        List<PortEntry> Ports();
        List<FwProfile> Profiles();
        List<FwRule> Rules();
        NetInfo Net();
        List<(int from, int to)> Reserved(bool udp);
        /// <summary>null = 공유기가 알려 주지 않음 · 아직 묻지 않음</summary>
        List<Mapping> Mappings();
        bool Ours(string exe);
        bool Exists(string file);
        /// <summary>앱이 쓴 포트 알림 (확인한 것만)</summary>
        List<PortApp> Files(Func<int, string> exeOf, ICollection<string> owned);
        void Add(FwRule r); void Remove(FwRule r); void SetEnabled(FwRule r, bool on);
        string Get(string key); void Set(string key, string value);
        /// <summary>규칙 고치기 · 프로필 켜기/끄기 · 기본 동작 (바꾸기는 모두 Changes.Commit 을 거쳐 여기로 옴)</summary>
        void Update(FwRule live, FwRule to); void SetProfile(int type, bool on); void SetDefault(int type, Dir d, bool block);
        /// <summary>지우기 전에, 똑같이 되살리는 데 필요한 나머지 조건을 읽음</summary>
        Dictionary<string, string> Extras(FwRule live);
        /// <summary>데이터 폴더의 파일 (없으면 null)</summary>
        string Load(string file); void Save(string file, string text);
        /// <summary>묻지 않고 저절로 되돌리는 데 쓰는 값. 진짜 PC 에서는 관리자만 쓸 수 있는 곳에 둠 (다른 프로그램이 고쳐 규칙을 열게 하지 못하도록)</summary>
        string GetSafe(string key); void SetSafe(string key, string value);
        /// <summary>FireGuard 가 꺼져 있어도 시각이 되거나 PC 를 다시 시작하면 Windows 가 스스로 할 netsh 명령</summary>
        void FuseSet(string id, DateTime until, List<string> netsh); void FuseClear(string id);
        /// <summary>지금 TCP 연결 (이름 · 경로 없이, 가볍게)</summary>
        List<PortEntry> Tcp(); string ExeOf(int pid);
    }

    /// <summary>진짜 이 PC</summary>
    public sealed class RealSource : INowSource
    {
        public bool Simulated => false;
        public bool CanEdit => Kit.IsAdmin;

        List<(string, string, string, string)> _inst; DateTime _instAt;
        public List<(string name, string dir, string exe, string version)> Installed()
        {
            if (_inst != null && (DateTime.Now - _instAt).TotalSeconds < 30) return _inst;
            var list = new List<(string, string, string, string)>();
            foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
                try
                {
                    using (var h = RegistryKey.OpenBaseKey(hive, view)) using (var u = h.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                        foreach (var n in u?.GetSubKeyNames() ?? new string[0])
                            try
                            {
                                using (var k = u.OpenSubKey(n))
                                {
                                    if (((k?.GetValue("Publisher") as string) ?? "").Trim() != PortFile.Publisher) continue;
                                    string exe = ((k.GetValue("DisplayIcon") as string) ?? "").Trim(), dir = ((k.GetValue("InstallLocation") as string) ?? "").Trim().Trim('"');
                                    int c = exe.LastIndexOf(','); if (c > 2) exe = exe.Substring(0, c); exe = exe.Trim('"');
                                    if (dir == "" && exe != "") dir = Path.GetDirectoryName(exe);
                                    if (dir == "" || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                                    list.Add((PortFile.Clean(k.GetValue("DisplayName") as string ?? n, 40), dir.TrimEnd('\\'), exe, PortFile.Clean(k.GetValue("DisplayVersion") as string, 20)));
                                }
                            }
                            catch { }
                }
                catch { }
            _inst = list.GroupBy(x => x.Item2.ToLowerInvariant()).Select(g => g.First()).ToList(); _instAt = DateTime.Now;
            return _inst;
        }

        public List<(int pid, string exe)> Processes()
        {
            var l = new List<(int, string)>();
            foreach (var p in Process.GetProcesses()) using (p) { string e = NetNow.Ports.ExePath(p.Id); if (e != "") l.Add((p.Id, e)); }
            return l;
        }
        public List<PortEntry> Ports() => NetNow.Ports.All(false);
        public List<FwProfile> Profiles() => Fw.Profiles();
        public List<FwRule> Rules() => Fw.Rules();
        public void Add(FwRule r) => Fw.Add(r);
        public void Remove(FwRule r) => Fw.Remove(r);
        public void SetEnabled(FwRule r, bool on) => Fw.SetRuleEnabled(r, on);
        public void Update(FwRule live, FwRule to) => Fw.Update(live, to);
        public void SetProfile(int type, bool on) => Fw.SetEnabled(type, on);
        public void SetDefault(int type, Dir d, bool block) => Fw.SetDefault(type, d, block);
        public Dictionary<string, string> Extras(FwRule live) => Fw.Extras(live);
        public string Load(string file) => DataFile.Load(Path.Combine(Kit.DataDir, file));
        public void Save(string file, string text) => DataFile.Save(Path.Combine(Kit.DataDir, file), text);
        const string SafeKey = @"SOFTWARE\NAMU.LABS\FireGuard";
        public string GetSafe(string key) { try { using (var h = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var k = h.OpenSubKey(SafeKey)) return k?.GetValue(key) as string ?? ""; } catch { return ""; } }
        public void SetSafe(string key, string value)
        {
            using (var h = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                if (!string.IsNullOrEmpty(value)) { using (var k = h.CreateSubKey(SafeKey)) k.SetValue(key, value); return; }
                bool empty = false;
                using (var k = h.OpenSubKey(SafeKey, true)) if (k != null) { k.DeleteValue(key, false); empty = k.ValueCount == 0 && k.SubKeyCount == 0; }
                if (empty) h.DeleteSubKey(SafeKey, false);   // 남길 것이 없으면 자리도 치움
            }
        }
        public void FuseSet(string id, DateTime until, List<string> netsh) => Fuse.Register(id, until, netsh);
        public void FuseClear(string id) => Fuse.Delete(id);
        public List<PortEntry> Tcp() => NetNow.Ports.Tcp();
        public string ExeOf(int pid) => NetNow.Ports.ExePath(pid);
        public string Get(string key) => Kit.Get(key, "");
        public void Set(string key, string value) => Kit.Set(key, value);

        readonly Dictionary<string, bool> _ours = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public bool Ours(string exe)
        {
            if (exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return false;
            string k; try { k = exe + "|" + File.GetLastWriteTimeUtc(exe).Ticks; } catch { return false; }
            lock (_ours) { if (!_ours.TryGetValue(k, out var b)) _ours[k] = b = PortFile.IsOurs(exe); return b; }
        }

        public bool Exists(string file) => File.Exists(file);
        public List<PortApp> Files(Func<int, string> exeOf, ICollection<string> owned) => PortFile.Read(exeOf, owned);

        public NetInfo Net() => ReadNet();
        static NetInfo ReadNet()
        {
            var n = new NetInfo(); int index = -1;
            try
            {
                foreach (var a in NetworkInterface.GetAllNetworkInterfaces().Where(a => a.OperationalStatus == OperationalStatus.Up && a.NetworkInterfaceType != NetworkInterfaceType.Loopback))
                {
                    var ip = a.GetIPProperties();
                    foreach (var g in ip.GatewayAddresses) if (!g.Address.Equals(IPAddress.Any)) n.Gateways.Add(new IPAddress(g.Address.GetAddressBytes()).ToString());
                    foreach (var d in ip.DnsAddresses) n.Dns.Add(new IPAddress(d.GetAddressBytes()).ToString());
                    bool gate = ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                    foreach (var u in ip.UnicastAddresses)
                    {
                        n.Own.Add(new IPAddress(u.Address.GetAddressBytes()).ToString());
                        try { n.Subnets.Add((new IPAddress(u.Address.GetAddressBytes()), u.PrefixLength)); } catch { }
                        if (u.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            if (gate && n.Lan == "") { n.Lan = u.Address.ToString(); try { index = ip.GetIPv4Properties().Index; } catch { } }
                            if (gate && !NowApps.IsHome(u.Address)) n.PublicV4 = true;
                        }
                        else if ((u.Address.GetAddressBytes()[0] & 0xE0) == 0x20) n.GlobalV6 = true;
                    }
                }
            }
            catch { }
            if (index >= 0)
                try
                {
                    using (var s = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2", "SELECT NetworkCategory FROM MSFT_NetConnectionProfile WHERE InterfaceIndex=" + index))
                        foreach (System.Management.ManagementObject o in s.Get()) { int c = Convert.ToInt32(o["NetworkCategory"]); n.Profile = c == 1 ? 2 : c == 2 ? 1 : 4; }
                }
                catch { }
            return n;
        }

        // Windows(Hyper-V · WSL 등)가 미리 잡아 둔 포트 범위
        readonly Dictionary<bool, List<(int, int)>> _res = new Dictionary<bool, List<(int, int)>>();
        public List<(int from, int to)> Reserved(bool udp)
        {
            lock (_res)
            {
                if (_res.TryGetValue(udp, out var l)) return l;
                l = new List<(int, int)>();
                foreach (var v in new[] { "ipv4", "ipv6" })
                    if (Kit.Run("netsh.exe", "interface " + v + " show excludedportrange protocol=" + (udp ? "udp" : "tcp"), out string o, 8000) == 0) l.AddRange(NowApps.ParseReserved(o));
                return _res[udp] = l.Distinct().OrderBy(x => x.Item1).ToList();
            }
        }

        // 공유기의 포트 전달 (읽기만). 공유기를 찾느라 몇 초 걸려 뒤에서 한 번 묻고 5분 동안 기억
        List<Mapping> _maps; DateTime _mapsAt; bool _asking;
        public List<Mapping> Mappings() { lock (_res) return _maps; }
        public bool AskRouter(int waitMs)
        {
            lock (_res) { if (_asking || (DateTime.Now - _mapsAt).TotalMinutes < 5) return _maps != null; _asking = true; }
            List<Mapping> got = null;
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    var type = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
                    dynamic nat = Activator.CreateInstance(type), all = nat.StaticPortMappingCollection;
                    if (all == null) return;
                    var l = new List<Mapping>();
                    foreach (dynamic m in all) { try { if ((bool)m.Enabled) l.Add(new Mapping { Udp = (string)m.Protocol == "UDP", External = (int)m.ExternalPort, Internal = (int)m.InternalPort, Client = (string)m.InternalClient }); } catch { } if (l.Count >= 500) break; }
                    got = l;
                }
                catch { }
            }) { IsBackground = true };
            t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join(waitMs);
            lock (_res) { _asking = false; _mapsAt = DateTime.Now; _maps = got; return _maps != null; }
        }
    }

    public static partial class NowApps
    {
        static INowSource _src;
        public static INowSource Src { get => _src ?? (_src = SimSource.FromEnvironment() ?? (INowSource)new RealSource()); set => _src = value; }

        /// <summary>한 번 읽은 결과</summary>
        public sealed class Snapshot
        {
            public List<NowApp> Apps = new List<NowApp>();
            public List<PortEntry> All = new List<PortEntry>();
            public List<FwRule> Rules = new List<FwRule>(); public List<FwProfile> Profiles = new List<FwProfile>();
            public NetInfo Net = new NetInfo(); public List<Mapping> Maps;
            public string RuleError;
            public IEnumerable<NowPort> Ports => Apps.SelectMany(a => a.Ports);
        }

        public static bool Inside(string file, string dir) => !string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(file) && file.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        /// <summary>설치 폴더로 쓰기에 너무 넓은 곳 (드라이브 맨 위 · Program Files 자체)</summary>
        static bool TooWide(string dir)
        {
            string d = dir.TrimEnd('\\');
            return d.Count(c => c == '\\') < 1 || d.StartsWith(@"\\") || new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData }
                .Any(x => string.Equals(Environment.GetFolderPath(x), d, StringComparison.OrdinalIgnoreCase));
        }

        static string Slug(string s) { var b = new StringBuilder(); foreach (char c in s.ToLowerInvariant()) if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9') b.Append(c); else if (b.Length > 0 && b[b.Length - 1] != '-') b.Append('-'); var r = b.ToString().Trim('-'); return r == "" ? "app" : r; }

        /// <summary>
        /// 앱 · 포트 · 닿는 범위를 읽음. rules = null 이면 규칙도 새로 읽음 (느림) — 자동 새로 고침에서는 지난번 것을 넘김
        /// </summary>
        public static Snapshot Read(INowSource src, Snapshot old = null, Traffic traffic = null)
        {
            var s = new Snapshot { All = src.Ports(), Net = old?.Net ?? src.Net(), Maps = src.Mappings() };
            if (old != null && old.RuleError == null) { s.Rules = old.Rules; s.Profiles = old.Profiles; }
            else try { s.Profiles = src.Profiles(); s.Rules = src.Rules(); } catch (Exception ex) { s.RuleError = ex.GetBaseException().Message; }
            string self = Kit.ExePath;
            var procs = src.Processes();
            foreach (var (name, dir, exe, ver) in src.Installed())
                if (!TooWide(dir) && !string.Equals(exe, self, StringComparison.OrdinalIgnoreCase)) s.Apps.Add(new NowApp { Name = name, Dir = dir, Exe = exe, Version = ver, Installed = true });
            // 실행 중인 것: 설치 폴더 안이면 그 앱, 아니면 포터블 (회사 이름이 우리 것일 때만, 폴더마다 하나)
            foreach (var (pid, exe) in procs)
            {
                if (string.Equals(exe, self, StringComparison.OrdinalIgnoreCase)) continue;
                var a = s.Apps.Where(x => x.Installed && x.Owns(exe)).OrderByDescending(x => x.Dir.Length).FirstOrDefault();
                if (a == null)
                {
                    if (!src.Ours(exe)) continue;
                    string dir = Path.GetDirectoryName(exe);
                    a = s.Apps.FirstOrDefault(x => !x.Installed && string.Equals(x.Dir, dir, StringComparison.OrdinalIgnoreCase));
                    if (a == null)
                    {
                        string nm = "", ver = ""; try { var v = FileVersionInfo.GetVersionInfo(exe); nm = v.ProductName; ver = v.ProductVersion; } catch { }
                        nm = PortFile.Clean(nm, 40); ver = PortFile.Clean(ver, 20); int plus = ver.IndexOf('+'); if (plus > 0) ver = ver.Substring(0, plus);
                        s.Apps.Add(a = new NowApp { Name = nm == "" ? Path.GetFileNameWithoutExtension(exe) : nm, Dir = dir, Exe = exe, Version = ver });
                    }
                }
                a.Pids.Add(pid);
            }
            foreach (var g in s.Apps.OrderByDescending(a => a.Installed).ThenBy(a => a.Dir, StringComparer.OrdinalIgnoreCase).GroupBy(a => Slug(a.Name)))
            { int n = 1; foreach (var a in g) a.Id = n++ == 1 ? g.Key : g.Key + "-" + (n - 1); }

            var exes = procs.GroupBy(p => p.pid).ToDictionary(g => g.Key, g => g.First().exe);
            var owned = new HashSet<string>(s.All.Where(e => e.Listening).Select(e => PortFile.Key(e.Proto.StartsWith("UDP") ? "udp" : "tcp", e.LocalPort, e.Pid)));
            var files = src.Files(pid => exes.TryGetValue(pid, out var x) ? x : "", owned);
            foreach (var a in s.Apps)
            {
                var pids = new HashSet<int>(a.Pids);
                a.Files = files.Where(f => pids.Contains(f.Pid)).ToList();
                foreach (var f in a.Files) foreach (var i in f.Ports.Where(i => !i.Owned)) a.Wishes.Add(new NowPort { App = a, File = f, Info = i, Udp = i.Proto == "udp", Port = i.Port, Pid = f.Pid, Exe = f.Exe });
                foreach (var g in s.All.Where(e => e.Listening && pids.Contains(e.Pid)).GroupBy(e => (udp: e.Proto.StartsWith("UDP"), e.LocalPort, e.Pid)))
                {
                    var p = new NowPort { App = a, Udp = g.Key.udp, Port = g.Key.LocalPort, Pid = g.Key.Pid, Exe = exes.TryGetValue(g.Key.Pid, out var x) ? x : a.Exe, Listen = g.ToList() };
                    foreach (var f in a.Files.Where(f => f.Pid == p.Pid)) { var i = f.Ports.FirstOrDefault(q => q.Owned && q.Port == p.Port && q.Proto == (p.Udp ? "udp" : "tcp")); if (i != null) { p.File = f; p.Info = i; break; } }
                    if (!p.Udp) p.Clients = s.All.Where(e => e.State == "ESTABLISHED" && e.Pid == p.Pid && e.LocalPort == p.Port && e.Proto.StartsWith("TCP")).ToList();
                    Judge(p, s);
                    a.Ports.Add(p);
                }
                // 받기만 하는 임시 UDP 포트(이름 찾기 등)는 앱이 알렸을 때만 보임
                a.Ports.RemoveAll(p => p.Udp && p.Info == null && p.Port >= 49152);
                a.Ports = a.Ports.OrderBy(p => p.Info == null).ThenBy(p => p.Udp).ThenBy(p => p.Port).ToList();
            }
            s.Apps = s.Apps.OrderBy(a => a.Ports.Count == 0).ThenBy(a => !a.Running).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            traffic?.Update(s.Ports);
            return s;
        }

        // ── 주소 ──
        /// <summary>집 · 회사 안쪽 주소 (사설 · 링크 로컬 · VPN 의 100.64/10)</summary>
        public static bool IsHome(IPAddress ip)
        {
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            var b = ip.GetAddressBytes();
            if (b.Length == 4) return b[0] == 10 || b[0] == 172 && (b[1] & 0xF0) == 16 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 127 || b[0] == 100 && (b[1] & 0xC0) == 64;
            return IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC;
        }
        /// <summary>접속한 기기가 어디 있는지: 0 이 PC · 1 집 네트워크 · 2 인터넷</summary>
        public static int Where(PortEntry c, NetInfo n)
        {
            var ip = c.RemoteIp.IsIPv4MappedToIPv6 ? c.RemoteIp.MapToIPv4() : c.RemoteIp;
            return IPAddress.IsLoopback(ip) || n.Own.Contains(ip.ToString()) ? 0 : IsHome(ip) ? 1 : 2;
        }
        public static string ClientsText(NowPort p, NetInfo n)
        {
            if (p.Udp) return "";
            var c = p.Clients.GroupBy(x => Where(x, n)).ToDictionary(g => g.Key, g => g.Select(x => x.RemoteIp.ToString()).Distinct().Count());
            int V(int k) => c.TryGetValue(k, out var v) ? v : 0;
            var parts = new List<string>();
            if (V(2) > 0) parts.Add(I18n.F("인터넷 {0}대", V(2)));
            if (V(1) > 0) parts.Add(I18n.F("집 {0}대", V(1)));
            if (V(0) > 0) parts.Add(I18n.T("이 PC"));
            return string.Join(" · ", parts);
        }
        /// <summary>다른 기기에 알려 줄 주소 (이 PC 만 받는 포트면 127.0.0.1)</summary>
        public static string Address(NowPort p, NetInfo n)
        {
            string host = p.PcOnly ? (p.V4 ? "127.0.0.1" : "::1") : p.Listen.Any(e => e.AllInterfaces) ? (n.Lan == "" ? "127.0.0.1" : n.Lan)
                : p.Listen.Where(e => !e.LoopbackOnly).Select(e => e.LocalIp.ToString()).First();
            return p.Info?.Url(host) ?? (host.Contains(":") ? "[" + host + "]" : host) + ":" + p.Port;
        }
        /// <summary>이 PC 의 브라우저로 열 주소 (웹 화면이 없으면 null)</summary>
        public static string OpenUrl(NowPort p) => p.Info?.WebPath == null ? null
            : p.Info.Url(p.Listen.Any(e => e.LoopbackOnly || e.AllInterfaces) ? (p.V4 ? "127.0.0.1" : "::1") : p.Listen[0].LocalIp.ToString());

        // ── 방화벽 판단 ──
        /// <summary>규칙의 포트 칸이 이 포트를 담는지 ("80,443", "5000-5010", "*")</summary>
        public static bool PortIn(string list, int port)
        {
            if (string.IsNullOrWhiteSpace(list) || list.Trim() == "*") return true;
            foreach (var t in list.Split(','))
            {
                var r = t.Trim().Split('-');
                if (r.Length == 1 ? int.TryParse(r[0], out int a) && a == port : r.Length == 2 && int.TryParse(r[0], out a) && int.TryParse(r[1], out int b) && a <= port && port <= b) return true;
            }
            return false;
        }
        /// <summary>규칙의 상대 주소가 덮는 곳: 집 전체 · 인터넷 전체 · 일부만</summary>
        public static (bool home, bool net, bool some) RemoteOf(FwRule r)
        {
            string x = (r.RemoteAddresses ?? "").Trim();
            if (x == "" || x == "*" || x.Equals("Any", StringComparison.OrdinalIgnoreCase)) return (true, true, false);
            bool home = x.Split(',').Any(t => t.Trim().StartsWith("LocalSubnet", StringComparison.OrdinalIgnoreCase)), some = x.Split(',').Any(t => !t.Trim().StartsWith("LocalSubnet", StringComparison.OrdinalIgnoreCase));
            return (home, false, some);
        }
        /// <summary>들어오는 규칙이 이 프로그램 · 포트에 걸리는지 (프로필은 따로)</summary>
        public static bool Hits(FwRule r, string exe, bool udp, int port, List<string> own)
        {
            if (!r.Enabled || r.Direction != Dir.In || !string.IsNullOrEmpty(r.Package) || !string.IsNullOrEmpty(r.Service)) return false;
            if (r.Protocol != 256 && r.Protocol != (udp ? 17 : 6)) return false;
            if (r.Protocol != 256 && !PortIn(r.LocalPorts, port)) return false;
            if (!string.IsNullOrEmpty(r.App) && !string.Equals(r.AppFull, exe, StringComparison.OrdinalIgnoreCase)) return false;
            string l = (r.LocalAddresses ?? "").Trim();
            if (l != "" && l != "*" && own != null && l.Split(',').All(t => IPAddress.TryParse(t.Trim().Split('/')[0], out var ip) && (!t.Contains("/") || t.Trim().EndsWith("/255.255.255.255") || t.Trim().EndsWith("/32")) && !own.Contains(ip.ToString()))) return false;
            return true;
        }

        public sealed class Verdict { public bool Home, Net, Some; public string Why = ""; public List<FwRule> Rules = new List<FwRule>(); }
        /// <summary>프로필 하나에서 방화벽이 어디까지 들여보내는지. 차단 규칙이 허용 규칙보다 먼저</summary>
        public static Verdict Firewall(FwProfile prof, IEnumerable<FwRule> rules, string exe, bool udp, int port, List<string> own = null)
        {
            var v = new Verdict();
            if (!prof.Enabled) { v.Home = v.Net = true; v.Why = I18n.F("'{0}' 프로필의 방화벽이 꺼져 있습니다", prof.Name); return v; }
            if (prof.BlockAllInbound) { v.Why = I18n.F("'{0}' 프로필이 들어오는 연결을 모두 막습니다", prof.Name); return v; }
            var hit = rules.Where(r => (r.Profiles & prof.Type) != 0 && Hits(r, exe, udp, port, own)).ToList();
            bool blockHome = false, blockNet = false;
            foreach (var r in hit.Where(r => !r.Allow)) { var (h, n, _) = RemoteOf(r); if (h || n) { blockHome |= h; blockNet |= n; v.Rules.Add(r); } }
            if (blockHome && blockNet) { v.Why = I18n.F("차단 규칙: {0}", v.Rules[0].Name); return v; }
            if (!prof.InboundBlock) { v.Home = !blockHome; v.Net = !blockNet; v.Why = I18n.F("'{0}' 프로필이 규칙 없는 연결도 들여보냅니다", prof.Name); return v; }
            foreach (var r in hit.Where(r => r.Allow))
            {
                var (h, n, some) = RemoteOf(r);
                v.Home |= h && !blockHome; v.Net |= n && !blockNet; v.Some |= some && !h;
                v.Rules.Add(r);
            }
            v.Some &= !v.Home;
            var allow = v.Rules.FirstOrDefault(r => r.Allow);
            v.Why = allow == null ? I18n.T("허용 규칙이 없어 방화벽이 막습니다") : v.Some ? I18n.F("정해 둔 주소만 허용: {0}", allow.Name) : I18n.F("허용 규칙: {0}", allow.Name);
            return v;
        }

        /// <summary>지금 쓰는 집 네트워크의 프로필 (모르면 켜진 것 중 가장 열린 쪽으로 보려고 모두)</summary>
        public static List<FwProfile> Active(Snapshot s)
        {
            var l = s.Profiles.Where(p => p.Type == s.Net.Profile).ToList();
            if (l.Count == 0) l = s.Profiles.Where(p => p.Current).ToList();
            return l;
        }

        static void Judge(NowPort p, Snapshot s)
        {
            if (p.PcOnly) { p.HomeWhy = I18n.T("이 PC 안에서만 받습니다 (127.0.0.1)"); p.NetWhy = p.HomeWhy; return; }
            if (s.RuleError != null) { p.HomeWhy = p.NetWhy = I18n.T("방화벽 정보를 읽지 못했습니다: ") + s.RuleError; p.Home = p.Internet = Reach.Some; return; }
            var act = Active(s);
            if (act.Count == 0) { p.HomeWhy = p.NetWhy = I18n.T("지금 연결된 네트워크가 없습니다."); return; }
            var v = act.Select(x => Firewall(x, s.Rules, p.Exe, p.Udp, p.Port, s.Net.Own)).OrderByDescending(x => (x.Net ? 4 : 0) + (x.Home ? 2 : 0) + (x.Some ? 1 : 0)).First();
            p.Deciding = v.Rules;
            p.Home = v.Home ? Reach.Yes : v.Some ? Reach.Some : Reach.No; p.HomeWhy = v.Why;
            var map = s.Maps?.FirstOrDefault(m => m.Udp == p.Udp && m.Internal == p.Port && s.Net.Own.Contains(m.Client));
            if (!v.Net)
            {
                p.Internet = v.Some ? Reach.Some : Reach.No;
                p.NetWhy = map != null ? I18n.F("공유기는 {0} 번 포트를 넘겨 주지만 방화벽이 막습니다", map.External) : v.Home ? I18n.T("방화벽이 같은 네트워크의 기기만 들여보냅니다") : v.Why;
            }
            else if (map != null) { p.Internet = Reach.Yes; p.NetWhy = I18n.F("공유기가 바깥의 {0} 번 포트를 이 PC 로 넘겨 줍니다 (UPnP)", map.External); }
            else if (s.Net.PublicV4 && p.V4) { p.Internet = Reach.Yes; p.NetWhy = I18n.T("이 PC 가 공유기 없이 인터넷 주소를 바로 씁니다"); }
            else
            {
                p.Internet = Reach.Behind;
                p.NetWhy = (s.Maps == null ? I18n.T("공유기가 포트 전달 목록을 알려 주지 않아 확인하지 못했습니다") : I18n.T("공유기에 자동 포트 전달(UPnP)이 없습니다. 직접 만든 포트 포워딩은 여기서 보이지 않습니다"))
                    + (s.Net.GlobalV6 && p.V6 ? " · " + I18n.T("공인 IPv6 주소가 있어 공유기 설정에 따라 닿을 수 있습니다") : "");
            }
        }
        public static string ReachText(Reach r) => r == Reach.Yes ? I18n.T("열림") : r == Reach.Some ? I18n.T("일부만") : r == Reach.Behind ? I18n.T("공유기 뒤") : I18n.T("막힘");
        public static string ReachKey(Reach r) => r == Reach.Yes ? "open" : r == Reach.Some ? "partly" : r == Reach.Behind ? "behind-router" : "closed";

        /// <summary>netsh … show excludedportrange 의 표에서 '시작 끝' 줄만 (언어와 상관없이 숫자로)</summary>
        public static List<(int, int)> ParseReserved(string text)
        {
            var l = new List<(int, int)>();
            foreach (var line in (text ?? "").Split('\n'))
            {
                var t = line.Replace("*", " ").Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length == 2 && int.TryParse(t[0], out int a) && int.TryParse(t[1], out int b) && a > 0 && b >= a && b <= 65535) l.Add((a, b));
            }
            return l;
        }
    }
}
