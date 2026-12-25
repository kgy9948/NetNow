// 스스로 갇히지 않게: 바꾸기 전에 '바꾼 뒤의 방화벽'을 머릿속으로 돌려 보고, 원격 접속 · 인터넷 주소 찾기(DNS) · 주소 받기(DHCP) 가 끊기면 알려 준다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using NowKit;

namespace NetNow
{
    /// <summary>방화벽 규칙의 주소 칸 읽기 ("*", LocalSubnet, 1.2.3.4, 10.0.0.0/8, 10.0.0.0/255.0.0.0, 1.1.1.1-1.1.1.9)</summary>
    public static class AddrMatch
    {
        /// <summary>"24" · "255.255.255.0" → 24. 이상하면 -1</summary>
        public static int Bits(string m)
        {
            if (int.TryParse(m, out int b)) return b >= 0 && b <= 128 ? b : -1;
            if (!IPAddress.TryParse(m, out var ip) || ip.GetAddressBytes().Length != 4) return -1;
            uint v = ip.GetAddressBytes().Aggregate(0u, (a, x) => a << 8 | x); int n = 0; while (n < 32 && (v & 0x80000000u >> n) != 0) n++;
            return n == 32 || v << n == 0 ? n : -1;
        }
        public static bool Within(IPAddress ip, IPAddress net, int bits)
        {
            byte[] a = ip.GetAddressBytes(), b = net.GetAddressBytes(); if (a.Length != b.Length || bits < 0) return false;
            for (int i = 0; i < a.Length && bits > 0; i++, bits -= 8) { int m = bits >= 8 ? 255 : 0xFF00 >> bits & 255; if ((a[i] & m) != (b[i] & m)) return false; }
            return true;
        }
        static int Cmp(IPAddress a, IPAddress b) { byte[] x = a.GetAddressBytes(), y = b.GetAddressBytes(); if (x.Length != y.Length) return x.Length - y.Length; for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return x[i] - y[i]; return 0; }
        public static IPAddress Plain(IPAddress ip) => ip != null && ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;

        public static bool In(string list, IPAddress ip, NetInfo n)
        {
            if (string.IsNullOrWhiteSpace(list) || list.Trim() == "*" || list.Trim().Equals("any", StringComparison.OrdinalIgnoreCase)) return true;
            ip = Plain(ip); if (ip == null) return false;
            foreach (var t0 in list.Split(','))
            {
                string t = t0.Trim(); int s = t.IndexOf('/'), d = t.IndexOf('-');
                if (s > 0) { if (IPAddress.TryParse(t.Substring(0, s), out var net) && Within(ip, net, Bits(t.Substring(s + 1)))) return true; continue; }
                if (d > 0 && IPAddress.TryParse(t.Substring(0, d), out var from) && IPAddress.TryParse(t.Substring(d + 1), out var to)) { if (from.AddressFamily == ip.AddressFamily && Cmp(from, ip) <= 0 && Cmp(ip, to) <= 0) return true; continue; }
                if (IPAddress.TryParse(t, out var one)) { if (one.Equals(ip)) return true; continue; }
                switch (t.ToLowerInvariant())
                {
                    case "localsubnet": case "localsubnet4": case "localsubnet6":
                        if (n != null && n.Subnets.Count > 0 ? n.Subnets.Any(x => Within(ip, x.ip, x.bits)) || ip.IsIPv6LinkLocal : NowApps.IsHome(ip) && !Within(ip, IPAddress.Parse("100.64.0.0"), 10)) return true; break;
                    case "dns": if (n != null && n.Dns.Contains(ip.ToString())) return true; break;
                    case "defaultgateway": case "dhcp": if (n != null && n.Gateways.Contains(ip.ToString())) return true; break;
                    case "intranet": if (NowApps.IsHome(ip)) return true; break;
                    case "internet": if (!NowApps.IsHome(ip)) return true; break;
                }
            }
            return false;
        }
    }

    /// <summary>연결 하나에 대한 물음: 이 프로그램이 이 상대와 이 포트로</summary>
    public struct Flow { public string Exe, Service; public bool Udp; public Dir Dir; public int LocalPort, RemotePort; public IPAddress Remote; }

    public sealed class Risk { public int Level; public string Text = ""; }   // 2 = 갇힐 수 있음 · 1 = 알아 둘 것

    public static class Guard
    {
        /// <summary>끊기면 이 PC 에 손댈 길이 없어질 수 있는 프로그램 (원격 접속 · 원격으로 닿게 해 주는 VPN)</summary>
        static readonly HashSet<string> RemoteNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "farhand", "remotenow", "tailscaled", "tailscale", "tailscale-ipn", "teamviewer", "teamviewer_service", "tv_w32", "tv_x64", "anydesk", "rustdesk", "parsecd", "pservice", "sunshine", "sunshinesvc", "remoting_host", "sshd",
            "wireguard", "openvpn", "openvpnserv", "zerotier-one", "zerotier-one_x64", "winvnc", "winvnc4", "vncserver", "tvnserver", "hamachi-2", "srserver", "srmanager", "srservice", "nxserver", "nxd", "dwagsvc", "dwagent", "screenconnect.clientservice", "claude",
        };
        public static bool IsRemote(string exe) { if (string.IsNullOrEmpty(exe)) return false; string n; try { n = Path.GetFileNameWithoutExtension(exe); } catch { return false; } return RemoteNames.Contains(n); }
        static bool IsSvchost(string exe) => !string.IsNullOrEmpty(exe) && exe.EndsWith("\\svchost.exe", StringComparison.OrdinalIgnoreCase);
        static readonly string Svchost = Path.Combine(Environment.SystemDirectory, "svchost.exe");

        // ── 규칙이 이 연결에 걸리는지 · 지나가는지 ──
        public static bool Match(FwRule r, Flow q, int profile, NetInfo net)
        {
            if (!r.Enabled || r.Direction != q.Dir || (r.Profiles & profile) == 0 || !string.IsNullOrEmpty(r.Package)) return false;
            if (r.Protocol != 256 && r.Protocol != (q.Udp ? 17 : 6)) return false;
            if (r.Protocol != 256 && (!NowApps.PortIn(r.LocalPorts, q.LocalPort) || !NowApps.PortIn(r.RemotePorts, q.RemotePort))) return false;
            if (!string.IsNullOrEmpty(r.App) && !(r.App.Equals("System", StringComparison.OrdinalIgnoreCase) ? string.IsNullOrEmpty(q.Exe) : string.Equals(r.AppFull, q.Exe, StringComparison.OrdinalIgnoreCase))) return false;
            if (!string.IsNullOrEmpty(r.Service) && (!IsSvchost(q.Exe) || r.Service != "*" && q.Service != null && !r.Service.Equals(q.Service, StringComparison.OrdinalIgnoreCase))) return false;
            return AddrMatch.In(r.RemoteAddresses, q.Remote, net);
        }
        /// <summary>이 방화벽에서 지나가는지 (차단 규칙 → 허용 규칙 → 기본 동작)</summary>
        public static bool Passes(FwProfile p, List<FwRule> rules, Flow q, NetInfo net)
        {
            if (!p.Enabled) return true; if (q.Dir == Dir.In && p.BlockAllInbound) return false;
            bool allow = false;
            foreach (var r in rules) if (Match(r, q, p.Type, net)) { if (!r.Allow) return false; allow = true; }
            return allow || !(q.Dir == Dir.In ? p.InboundBlock : p.OutboundBlock);
        }

        /// <summary>바꾼 뒤의 규칙 · 프로필 (진짜는 그대로)</summary>
        public static (List<FwRule> rules, List<FwProfile> profs) After(ChangeSet set, List<FwRule> rules, List<FwProfile> profs)
        {
            var l = rules.ToList(); var ps = profs.Select(p => new FwProfile { Type = p.Type, Name = p.Name, Enabled = p.Enabled, Current = p.Current, InboundBlock = p.InboundBlock, OutboundBlock = p.OutboundBlock, BlockAllInbound = p.BlockAllInbound }).ToList();
            foreach (var c in set.Items)
            {
                if (c.Kind == "add") { l.Add(c.After); continue; }
                if (c.Profile != 0) { var p = ps.FirstOrDefault(x => x.Type == c.Profile); if (p == null) continue; if (c.Kind == "profile") p.Enabled = c.On; else if (c.Dir == Dir.In) p.InboundBlock = c.On; else p.OutboundBlock = c.On; continue; }
                var live = RuleId.Find(l, c.Before); if (live == null) continue;
                int at = l.IndexOf(live); l.RemoveAt(at); if (c.Kind == "remove") continue;
                var n = c.Kind == "update" ? c.After : live.Clone(); if (c.Kind != "update") n.Enabled = c.Kind == "enable";
                l.Insert(at, n);
            }
            return (l, ps);
        }

        static IPAddress Ip(string s) => IPAddress.TryParse(s, out var ip) ? ip : null;
        static readonly IPAddress Internet = IPAddress.Parse("203.0.113.7"), Mesh = IPAddress.Parse("100.100.100.9");
        static IPAddress Neighbour(NetInfo n) { var g = Ip(n.Gateways.FirstOrDefault(x => x.Contains(".")) ?? n.Lan); if (g == null) return IPAddress.Parse("192.168.0.77"); var b = g.GetAddressBytes(); b[3] = (byte)(b[3] == 77 ? 78 : 77); return new IPAddress(b); }

        /// <summary>이 묶음을 실행하면 잃는 것들 (가장 위험한 것부터)</summary>
        public static List<Risk> Check(ChangeSet set, INowSource src, List<FwRule> rules = null)
        {
            var list = new List<Risk>(); void Say(int level, string text) { if (!list.Any(x => x.Text == text)) list.Add(new Risk { Level = level, Text = text }); }
            if (set.Items.Count == 0) return list;
            List<FwProfile> profs; NetInfo net; List<PortEntry> ports; List<(int pid, string exe)> procs;
            try { rules = rules ?? src.Rules(); profs = src.Profiles(); net = src.Net(); ports = src.Ports(); procs = src.Processes(); }
            catch (Exception ex) { Say(2, I18n.T("지금 상태를 읽지 못해, 바꾼 뒤 원격 접속이 끊기는지 확인하지 못했습니다.") + " " + ex.GetBaseException().Message); return list; }
            var (rules2, profs2) = After(set, rules, profs);
            var act = profs.Where(p => p.Current || p.Type == net.Profile).Select(p => p.Type).Distinct().ToList(); if (act.Count == 0) act = Fw.ProfileTypes.ToList();
            // 전에는 지나갔는데 뒤에는 막히는지 (지금 쓰는 네트워크에서)
            bool Lost(Flow q) => act.Any(t => Passes(profs.First(p => p.Type == t), rules, q, net) && !Passes(profs2.First(p => p.Type == t), rules2, q, net));
            var near = Neighbour(net);

            // 1) 다른 기기가 이 PC 로 들어오는 길
            foreach (var g in ports.Where(e => e.Listening && !e.LoopbackOnly).GroupBy(e => e.Pid + "|" + e.Proto.StartsWith("UDP") + "|" + e.LocalPort))
            {
                var e = g.First(); bool udp = e.Proto.StartsWith("UDP"), rdp = e.LocalPort == 3389 && IsSvchost(e.Path), remote = rdp || IsRemote(e.Path != "" ? e.Path : e.Process);
                var here = udp ? new List<IPAddress>() : ports.Where(x => x.Pid == e.Pid && x.LocalPort == e.LocalPort && x.State == "ESTABLISHED" && x.RemoteIp != null && NowApps.Where(x, net) != 0).Select(x => AddrMatch.Plain(x.RemoteIp)).Distinct().Take(20).ToList();
                if (!remote && here.Count == 0) continue;
                Flow F(IPAddress ip) => new Flow { Exe = e.Path, Service = rdp ? "TermService" : null, Udp = udp, Dir = Dir.In, LocalPort = e.LocalPort, RemotePort = 50000, Remote = ip };
                string who = rdp ? I18n.T("원격 데스크톱") : e.Process;
                int cut = here.Count(ip => Lost(F(ip)));
                if (cut > 0) Say(2, I18n.F("지금 {0} 에 접속해 있는 다른 기기 {1}대가 끊깁니다 ({2} {3} 포트). 원격으로 이 PC 를 쓰고 있다면 여기서 갇힙니다.", who, cut, udp ? "UDP" : "TCP", e.LocalPort));
                else if (remote && (Lost(F(near)) || Lost(F(Internet)) || Lost(F(Mesh)))) Say(2, I18n.F("원격 접속 프로그램 {0} 에 다른 기기가 접속하지 못하게 됩니다 ({1} {2} 포트).", who, udp ? "UDP" : "TCP", e.LocalPort));
            }
            // 2) 원격 접속 프로그램이 밖으로 나가는 길 (중계 서버를 쓰는 프로그램은 이것만 막혀도 끊김)
            foreach (var exe in procs.Select(p => p.exe).Where(IsRemote).Distinct(StringComparer.OrdinalIgnoreCase))
                if (new[] { near, Internet, Mesh }.Any(ip => new[] { false, true }.Any(u => Lost(new Flow { Exe = exe, Udp = u, Dir = Dir.Out, LocalPort = 50000, RemotePort = 443, Remote = ip }))))
                    Say(2, I18n.F("원격 접속 프로그램 {0} 이(가) 밖으로 연결하지 못하게 됩니다.", Path.GetFileNameWithoutExtension(exe)));
            // 3) 꺼져 있어도 이름으로 아는 원격 접속 프로그램
            foreach (var c in set.Items)
            {
                var tight = c.Kind == "add" || c.Kind == "update" ? (c.After.Allow || !c.After.Enabled ? null : c.After) : c.Kind == "enable" ? (c.Before.Allow ? null : c.Before) : c.Kind == "remove" || c.Kind == "disable" ? (c.Before.Allow && c.Before.Enabled ? c.Before : null) : null;
                if (tight == null) continue;
                // 허용 규칙을 끄는 일은, 지금 켜져서 받고 있는 프로그램이면 1)에서 이미 정확히 따져 봄
                bool judged = tight.Allow && tight.Direction == Dir.In && ports.Any(e => e.Listening && !e.LoopbackOnly && string.Equals(e.Path, tight.AppFull, StringComparison.OrdinalIgnoreCase));
                if (IsRemote(tight.App) && !judged) Say(2, I18n.F("{0} 은(는) 원격 접속에 쓰는 프로그램입니다. 이 PC 를 밖에서 쓰고 있다면 끊길 수 있습니다.", Path.GetFileNameWithoutExtension(tight.App)));
                if (!tight.Allow && !AddrMatch.In(tight.RemoteAddresses, Internet, net) && (AddrMatch.In(tight.RemoteAddresses, IPAddress.Loopback, net) || AddrMatch.In(tight.RemoteAddresses, IPAddress.IPv6Loopback, net))) Say(2, I18n.T("이 PC 안에서 프로그램끼리 주고받는 주소(127.0.0.1)를 막습니다. 여러 프로그램이 멈출 수 있습니다."));
                if (string.Equals(tight.AppFull, Kit.ExePath, StringComparison.OrdinalIgnoreCase)) Say(1, I18n.T("FireGuard 자신에게 거는 규칙입니다. 업데이트를 받지 못할 수 있습니다."));
            }
            // 4) 인터넷이 되려면 꼭 필요한 것
            var dns = net.Dns.Select(Ip).Where(x => x != null && !IPAddress.IsLoopback(x)).DefaultIfEmpty(near).ToList();
            if (dns.Any(ip => Lost(new Flow { Exe = Svchost, Service = "Dnscache", Udp = true, Dir = Dir.Out, LocalPort = 50000, RemotePort = 53, Remote = ip }))) Say(2, I18n.T("인터넷 주소 찾기(DNS)가 막힙니다. 거의 모든 인터넷 연결이 되지 않습니다."));
            var gate = Ip(net.Gateways.FirstOrDefault(x => x.Contains("."))) ?? near;
            if (Lost(new Flow { Exe = Svchost, Service = "Dhcp", Udp = true, Dir = Dir.Out, LocalPort = 68, RemotePort = 67, Remote = IPAddress.Broadcast }) || Lost(new Flow { Exe = Svchost, Service = "Dhcp", Udp = true, Dir = Dir.In, LocalPort = 68, RemotePort = 67, Remote = gate })) Say(2, I18n.T("공유기에서 IP 주소 받기(DHCP)가 막힙니다. 곧 네트워크가 끊길 수 있습니다."));
            foreach (var c in set.Items)
            {
                if (c.Kind == "default" && c.Dir == Dir.Out && c.On && !c.Was) Say(2, I18n.T("허용 규칙이 없는 모든 프로그램이 인터넷에 접속하지 못합니다. 브라우저 · 게임 · 업데이트도 막힐 수 있습니다."));
                if (c.Kind == "default" && c.Dir == Dir.In && !c.On && c.Was) Say(1, I18n.T("규칙이 없는 포트에도 다른 기기가 접속할 수 있게 됩니다."));
                if (c.Kind == "profile" && !c.On && c.Was) Say(1, I18n.F("{0} 프로필의 방화벽을 끕니다. 이 네트워크의 다른 기기가 PC 의 열린 포트에 바로 접속할 수 있게 됩니다.", Fw.ProfileName(c.Profile)));
                var r = c.Kind == "add" || c.Kind == "update" ? c.After : c.Kind == "enable" ? c.Before : null;
                if (r != null && r.Allow && r.Direction == Dir.In && (r.Enabled || c.Kind == "enable") && string.IsNullOrEmpty(r.App) && string.IsNullOrEmpty(r.Service) && string.IsNullOrEmpty(r.Package) && (r.Protocol == 256 || string.IsNullOrWhiteSpace(r.LocalPorts) || r.LocalPorts.Trim() == "*") && AddrMatch.In(r.RemoteAddresses, Internet, net) && r.Protocol != 1 && r.Protocol != 58)
                    Say(1, I18n.F("'{0}' 규칙은 모든 프로그램의 모든 포트를 누구에게나 엽니다.", r.Name));
                if (c.Before != null && c.Kind != "enable" && c.Before.Mine && (c.Before.Description.Contains(TempAllow.Tag) || c.Before.Description.Contains(Situations.Tag)) && !set.Kind.EndsWith("-end")) Say(1, I18n.F("'{0}' 은(는) FireGuard 가 잠깐 걸어 둔 규칙입니다. 상태 화면에서 끝내는 편이 안전합니다.", c.Before.Name));
            }
            return list.OrderByDescending(x => x.Level).ToList();
        }
        public static bool Danger(List<Risk> l) => l.Any(x => x.Level >= 2);

        /// <summary>이 규칙을 끄거나 막으면 원격 접속이 끊길 만한지 (상황 묶음에서 미리 빼 두려고)</summary>
        public static bool KeepsRemote(FwRule r) => IsRemote(r.App) || r.Service != null && r.Service.Equals("TermService", StringComparison.OrdinalIgnoreCase) || r.Protocol == 6 && r.LocalPorts != null && (r.LocalPorts.Split(',').Any(p => p.Trim() == "3389" || p.Trim() == "22"));
    }
}
