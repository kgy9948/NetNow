// 지금 열려 있는 포트와 연결: 어떤 프로그램(프로세스 · 서비스)이 어떤 포트를 쓰는지 (IP 도우미 GetExtendedTcpTable · UdpTable)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using NowKit;

namespace NetNow
{
    public sealed class PortEntry
    {
        public string Proto;              // TCP · UDP (v6 는 TCPv6 · UDPv6)
        public IPAddress LocalIp, RemoteIp;
        public int LocalPort, RemotePort, Pid;
        public string State = "";         // LISTEN · ESTABLISHED … (UDP 는 "")
        public string Process = "", Path = "", Services = "";
        public bool Listening => State == "LISTEN" || Proto.StartsWith("UDP");
        /// <summary>모든 네트워크(0.0.0.0 · ::)에서 받음 = 다른 기기에서 접속할 수 있음 (방화벽이 막지 않으면)</summary>
        public bool AllInterfaces => LocalIp.Equals(IPAddress.Any) || LocalIp.Equals(IPAddress.IPv6Any);
        public bool LoopbackOnly => IPAddress.IsLoopback(LocalIp);
        public string Local => (LocalIp.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? "[" + LocalIp + "]" : LocalIp.ToString()) + ":" + LocalPort;
        public string Remote => RemoteIp == null || RemotePort == 0 && (RemoteIp.Equals(IPAddress.Any) || RemoteIp.Equals(IPAddress.IPv6Any)) ? "" :
            (RemoteIp.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? "[" + RemoteIp + "]" : RemoteIp.ToString()) + ":" + RemotePort;
        public string Who => string.IsNullOrEmpty(Services) ? Process : Process + " (" + Services + ")";
        /// <summary>같은 연결인지 (새로 고친 뒤에도 고른 줄을 그대로 두려고)</summary>
        public override bool Equals(object o) => o is PortEntry x && x.Proto == Proto && x.Pid == Pid && x.LocalPort == LocalPort && x.RemotePort == RemotePort && Equals(x.LocalIp, LocalIp) && Equals(x.RemoteIp, RemoteIp);
        public override int GetHashCode() => ((Proto ?? "").GetHashCode() * 31 + Pid) * 31 + LocalPort * 7 + RemotePort + (LocalIp?.GetHashCode() ?? 0) + (RemoteIp?.GetHashCode() ?? 0) * 3;
        /// <summary>연결 하나를 가리키는 글 (새 연결 찾기 · 기록용)</summary>
        public string Key => Proto + "|" + Pid + "|" + Local + "|" + Remote;
    }

    public static class Ports
    {
        [DllImport("iphlpapi.dll", SetLastError = true)] static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int cls, uint reserved);
        [DllImport("iphlpapi.dll", SetLastError = true)] static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool order, int af, int cls, uint reserved);
        const int AF_INET = 2, AF_INET6 = 23, TCP_TABLE_OWNER_PID_ALL = 5, UDP_TABLE_OWNER_PID = 1;

        static readonly string[] TcpStates = { "", "CLOSED", "LISTEN", "SYN_SENT", "SYN_RCVD", "ESTABLISHED", "FIN_WAIT1", "FIN_WAIT2", "CLOSE_WAIT", "CLOSING", "LAST_ACK", "TIME_WAIT", "DELETE_TCB" };
        public static string StateText(string s) => s == "LISTEN" ? I18n.T("받는 중") : s == "ESTABLISHED" ? I18n.T("연결됨") : s == "TIME_WAIT" || s == "CLOSE_WAIT" || s.StartsWith("FIN") ? I18n.T("닫는 중") : s == "SYN_SENT" ? I18n.T("연결 시도") : s == "" ? I18n.T("받는 중") : s;

        static IntPtr Table(bool tcp, int af, int cls)
        {
            int size = 0;
            if (tcp) GetExtendedTcpTable(IntPtr.Zero, ref size, true, af, cls, 0); else GetExtendedUdpTable(IntPtr.Zero, ref size, true, af, cls, 0);
            for (int i = 0; i < 4; i++)
            {
                var buf = Marshal.AllocHGlobal(size += 4096);
                uint r = tcp ? GetExtendedTcpTable(buf, ref size, true, af, cls, 0) : GetExtendedUdpTable(buf, ref size, true, af, cls, 0);
                if (r == 0) return buf;
                Marshal.FreeHGlobal(buf);
                if (r != 122) break;   // ERROR_INSUFFICIENT_BUFFER 이면 다시
            }
            return IntPtr.Zero;
        }

        static int Port(uint netOrder) => ((int)(netOrder & 0xFF) << 8) | (int)((netOrder >> 8) & 0xFF);

        public static List<PortEntry> All() => All(true);
        /// <summary>services = false 이면 svchost 안 서비스 이름(WMI, 느림)을 건너뜀 — 자주 도는 감시용</summary>
        public static List<PortEntry> All(bool services)
        {
            var list = new List<PortEntry>();
            Read(list, true); Name(list, services);
            return list;
        }

        static void Read(List<PortEntry> list, bool withUdp)
        {
            // TCP v4: state, localAddr, localPort, remoteAddr, remotePort, pid (6 × 4 바이트)
            var t = Table(true, AF_INET, TCP_TABLE_OWNER_PID_ALL);
            if (t != IntPtr.Zero) try
                {
                    int n = Marshal.ReadInt32(t);
                    for (int i = 0; i < n; i++)
                    {
                        var p = t + 4 + i * 24;
                        list.Add(new PortEntry
                        {
                            Proto = "TCP", State = TcpStates[Math.Min(TcpStates.Length - 1, Marshal.ReadInt32(p))],
                            LocalIp = new IPAddress((uint)Marshal.ReadInt32(p + 4)), LocalPort = Port((uint)Marshal.ReadInt32(p + 8)),
                            RemoteIp = new IPAddress((uint)Marshal.ReadInt32(p + 12)), RemotePort = Port((uint)Marshal.ReadInt32(p + 16)),
                            Pid = Marshal.ReadInt32(p + 20)
                        });
                    }
                }
                finally { Marshal.FreeHGlobal(t); }
            // TCP v6: localAddr[16], localScope, localPort, remoteAddr[16], remoteScope, remotePort, state, pid (56 바이트)
            t = Table(true, AF_INET6, TCP_TABLE_OWNER_PID_ALL);
            if (t != IntPtr.Zero) try
                {
                    int n = Marshal.ReadInt32(t);
                    for (int i = 0; i < n; i++)
                    {
                        var p = t + 4 + i * 56;
                        list.Add(new PortEntry
                        {
                            Proto = "TCPv6", LocalIp = V6(p), LocalPort = Port((uint)Marshal.ReadInt32(p + 20)),
                            RemoteIp = V6(p + 24), RemotePort = Port((uint)Marshal.ReadInt32(p + 44)),
                            State = TcpStates[Math.Min(TcpStates.Length - 1, Marshal.ReadInt32(p + 48))], Pid = Marshal.ReadInt32(p + 52)
                        });
                    }
                }
                finally { Marshal.FreeHGlobal(t); }
            if (!withUdp) return;
            // UDP v4: localAddr, localPort, pid (12 바이트)
            t = Table(false, AF_INET, UDP_TABLE_OWNER_PID);
            if (t != IntPtr.Zero) try
                {
                    int n = Marshal.ReadInt32(t);
                    for (int i = 0; i < n; i++)
                    {
                        var p = t + 4 + i * 12;
                        list.Add(new PortEntry { Proto = "UDP", LocalIp = new IPAddress((uint)Marshal.ReadInt32(p)), LocalPort = Port((uint)Marshal.ReadInt32(p + 4)), Pid = Marshal.ReadInt32(p + 8) });
                    }
                }
                finally { Marshal.FreeHGlobal(t); }
            // UDP v6: localAddr[16], localScope, localPort, pid (28 바이트)
            t = Table(false, AF_INET6, UDP_TABLE_OWNER_PID);
            if (t != IntPtr.Zero) try
                {
                    int n = Marshal.ReadInt32(t);
                    for (int i = 0; i < n; i++)
                    {
                        var p = t + 4 + i * 28;
                        list.Add(new PortEntry { Proto = "UDPv6", LocalIp = V6(p), LocalPort = Port((uint)Marshal.ReadInt32(p + 20)), Pid = Marshal.ReadInt32(p + 24) });
                    }
                }
                finally { Marshal.FreeHGlobal(t); }
        }

        /// <summary>TCP 연결만, 이름 · 경로 없이 (몇 초마다 도는 기록용)</summary>
        public static List<PortEntry> Tcp() { var l = new List<PortEntry>(); Read(l, false); return l; }

        static IPAddress V6(IntPtr p) { var b = new byte[16]; Marshal.Copy(p, b, 0, 16); return new IPAddress(b); }

        // ── 프로세스 이름 · 경로 · 서비스 ──
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder buf, ref int size);

        public static string ExePath(int pid)
        {
            if (pid <= 4) return "";
            var h = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return "";
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : ""; }
            finally { CloseHandle(h); }
        }

        static Dictionary<int, string> ServicesByPid()
        {
            var d = new Dictionary<int, List<string>>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, ProcessId FROM Win32_Service WHERE ProcessId > 0"))
                    foreach (ManagementObject o in s.Get())
                    {
                        int pid = Convert.ToInt32(o["ProcessId"]);
                        if (!d.TryGetValue(pid, out var l)) d[pid] = l = new List<string>();
                        l.Add(Convert.ToString(o["Name"]));
                    }
            }
            catch { }
            return d.ToDictionary(k => k.Key, v => string.Join(", ", v.Value.Take(3)) + (v.Value.Count > 3 ? " …" : ""));
        }

        static void Name(List<PortEntry> list, bool services)
        {
            var svc = services ? ServicesByPid() : new Dictionary<int, string>();
            var names = new Dictionary<int, (string name, string path)>();
            foreach (var e in list)
            {
                if (!names.TryGetValue(e.Pid, out var np))
                {
                    string path = ExePath(e.Pid), name;
                    if (e.Pid == 0) name = I18n.T("시스템 유휴");
                    else if (e.Pid == 4) name = "System";
                    else if (path != "") name = System.IO.Path.GetFileNameWithoutExtension(path);
                    else { try { using (var p = Process.GetProcessById(e.Pid)) name = p.ProcessName; } catch { name = "PID " + e.Pid; } }
                    names[e.Pid] = np = (name, path);
                }
                e.Process = np.name; e.Path = np.path;
                if (svc.TryGetValue(e.Pid, out var s)) e.Services = s;
            }
        }

        // ── 프로그램 끝내기 ──
        static readonly string[] Critical = { "system", "registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "svchost", "dwm", "fontdrvhost", "memory compression", "secure system", "mpdefendercoreservice", "msmpeng" };
        /// <summary>끝내면 안 되는 프로그램이면 그 까닭, 끝내도 되면 null</summary>
        public static string WhyNotKill(int pid, string name)
        {
            if (pid <= 4) return I18n.T("Windows 시스템은 끝낼 수 없습니다.");
            if (pid == System.Diagnostics.Process.GetCurrentProcess().Id) return I18n.T("FireGuard 자신입니다. 창을 닫으세요.");
            if (Critical.Contains((name ?? "").ToLowerInvariant())) return I18n.F("{0} 은(는) Windows 가 꼭 필요로 하는 프로그램이라 끝내면 PC 가 멈추거나 다시 시작될 수 있습니다. 서비스라면 Windows '서비스' 관리에서 멈추세요.", name);
            return null;
        }
        public static void Kill(int pid)
        {
            using (var p = System.Diagnostics.Process.GetProcessById(pid))
            {
                string n = p.ProcessName;
                p.Kill();
                p.WaitForExit(3000);
                Kit.Log($"프로그램 끝냄: {n} (PID {pid})");
            }
        }

        /// <summary>이 프로그램(경로)에 걸린 방화벽 규칙: 허용 · 차단 개수 (켜진 것만)</summary>
        public static (int allowIn, int blockIn, int allowOut, int blockOut) RulesFor(string path, IEnumerable<FwRule> rules)
        {
            int ai = 0, bi = 0, ao = 0, bo = 0;
            if (string.IsNullOrEmpty(path)) return (0, 0, 0, 0);
            foreach (var r in rules)
            {
                if (!r.Enabled || string.IsNullOrEmpty(r.App)) continue;
                if (!string.Equals(r.AppFull, path, StringComparison.OrdinalIgnoreCase)) continue;
                if (r.Direction == Dir.In) { if (r.Allow) ai++; else bi++; } else { if (r.Allow) ao++; else bo++; }
            }
            return (ai, bi, ao, bo);
        }
    }
}
