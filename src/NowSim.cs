// 시험 · 시연용 데이터: 가짜 방화벽 · 가짜 설치 정보. 진짜 방화벽 규칙은 절대 건드리지 않는다.
//   MemSource  = 메모리 안의 값 (자체 시험 · 화면 시연)
//   SimSource  = NETNOW_SIM=<폴더> 의 firewall.json · apps.json · ... 을 쓰고, 포트는 그 폴더 안의 프로그램이 정말 연 것만 봄 (tests/apps.py)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace NetNow
{
    public class MemSource : INowSource
    {
        public List<(string, string, string, string)> Inst = new List<(string, string, string, string)>();
        public List<(int, string)> Procs = new List<(int, string)>();
        public List<PortEntry> Entries = new List<PortEntry>();
        public List<FwProfile> Profs = new List<FwProfile>(); public List<FwRule> RuleList = new List<FwRule>();
        public NetInfo Pc = new NetInfo();
        public List<(int, int)> Res = new List<(int, int)>(); public List<Mapping> Maps;
        public Dictionary<string, string> Store = new Dictionary<string, string>();
        public int FailAt = -1; int _n;                       // (시험) 몇 번째 바꾸기에서 실패할지
        void Step() { if (++_n == FailAt) throw new InvalidOperationException("simulated failure"); }
        public void Arm(int at) { _n = 0; FailAt = at; }

        public bool Simulated => true;
        public bool CanEdit => true;
        public virtual List<(string name, string dir, string exe, string version)> Installed() => Inst;
        public virtual List<(int pid, string exe)> Processes() => Procs;
        public virtual List<PortEntry> Ports() => Entries;
        public List<FwProfile> Profiles() => Profs;
        public virtual List<FwRule> Rules() => RuleList.ToList();
        public NetInfo Net() => Pc;
        public List<(int from, int to)> Reserved(bool udp) => Res;
        public List<Mapping> Mappings() => Maps;
        public virtual bool Ours(string exe) => true;
        public Func<string, bool> There = File.Exists; public List<PortApp> Notes = new List<PortApp>();
        public bool Exists(string file) => There(file);
        public virtual List<PortApp> Files(Func<int, string> exeOf, ICollection<string> owned) { foreach (var a in Notes) foreach (var p in a.Ports) p.Owned = owned.Contains(PortFile.Key(p.Proto, p.Port, a.Pid)); return Notes; }
        public virtual void Add(FwRule r) { Step(); RuleList.Add(r); }
        public virtual void Remove(FwRule r) { Step(); if (!RuleList.Remove(r)) throw new InvalidOperationException("no such rule"); }
        public virtual void SetEnabled(FwRule r, bool on) { Step(); r.Enabled = on; }
        public virtual void Update(FwRule live, FwRule to)
        {
            Step(); live.Name = to.Name; live.Description = to.Description; live.App = to.App; live.Service = to.Service; live.Protocol = to.Protocol; live.LocalPorts = to.LocalPorts; live.RemotePorts = to.RemotePorts;
            live.LocalAddresses = to.LocalAddresses; live.RemoteAddresses = to.RemoteAddresses; live.Direction = to.Direction; live.Allow = to.Allow; live.Profiles = to.Profiles; live.Enabled = to.Enabled;
        }
        public virtual void SetProfile(int type, bool on) { Step(); Profs.First(p => p.Type == type).Enabled = on; }
        public virtual void SetDefault(int type, Dir d, bool block) { Step(); var p = Profs.First(x => x.Type == type); if (d == Dir.In) p.InboundBlock = block; else p.OutboundBlock = block; }
        public Dictionary<string, string> Extras(FwRule live) => live.Extra ?? new Dictionary<string, string>();
        public Dictionary<string, string> Files2 = new Dictionary<string, string>(), Safe = new Dictionary<string, string>();
        public virtual string Load(string file) => Files2.TryGetValue(file, out var v) ? v : null;
        public virtual void Save(string file, string text) => Files2[file] = text;
        public virtual string GetSafe(string key) => Safe.TryGetValue(key, out var v) ? v : "";
        public virtual void SetSafe(string key, string value) { if (string.IsNullOrEmpty(value)) Safe.Remove(key); else Safe[key] = value; }
        public Dictionary<string, (DateTime until, List<string> netsh)> Fuses = new Dictionary<string, (DateTime, List<string>)>(); public bool FuseFails;
        public virtual void FuseSet(string id, DateTime until, List<string> netsh) { if (FuseFails) throw new InvalidOperationException("no task scheduler"); Fuses[id] = (until, netsh); }
        public virtual void FuseClear(string id) => Fuses.Remove(id);
        public List<PortEntry> Conns = new List<PortEntry>();
        public virtual List<PortEntry> Tcp() => Conns.ToList();
        public virtual string ExeOf(int pid) => Conns.FirstOrDefault(c => c.Pid == pid)?.Path ?? Procs.FirstOrDefault(p => p.Item1 == pid).Item2 ?? "";

        /// <summary>(시험) Windows 작업이 하는 일 흉내: 적어 둔 netsh 명령을 가짜 규칙에 적용</summary>
        public void Burn(string id)
        {
            foreach (var c in Fuses[id].netsh)
            {
                string A(string n) { int i = c.IndexOf(n + "=", StringComparison.Ordinal); if (i < 0) return null; i += n.Length + 1; return c[i] == '"' ? c.Substring(i + 1, c.IndexOf('"', i + 1) - i - 1) : c.Substring(i).Split(' ')[0]; }
                var hit = RuleList.Where(r => r.Name == A("name") && (A("dir") == null || A("dir") == (r.Direction == Dir.In ? "in" : "out")) && (A("program") == null || A("program").Equals(r.App, StringComparison.OrdinalIgnoreCase))).ToList();
                if (c.StartsWith("advfirewall firewall delete rule ")) foreach (var r in hit) RuleList.Remove(r);
                else if (c.StartsWith("advfirewall firewall set rule ") && c.EndsWith(" new enable=yes")) foreach (var r in hit) r.Enabled = true;
                else throw new InvalidOperationException(c);
            }
            Fuses.Remove(id); Kept();
        }
        protected virtual void Kept() { }
        public virtual string Get(string key) => Store.TryGetValue(key, out var v) ? v : "";
        public virtual void Set(string key, string value) => Store[key] = value;
    }

    public sealed class SimSource : MemSource
    {
        readonly string _dir;
        public static SimSource FromEnvironment()
        {
            string d = Environment.GetEnvironmentVariable("NETNOW_SIM");
            return string.IsNullOrEmpty(d) || !Directory.Exists(d) ? null : new SimSource(Path.GetFullPath(d));
        }
        string P(string f) => Path.Combine(_dir, f);
        public string Mark => Math.Abs(_dir.ToLowerInvariant().Aggregate(17, (h, c) => unchecked(h * 31 + c)) % 1000000).ToString(); public string Sub(string f) => P(f);
        object J(string f) => File.Exists(P(f)) ? MiniJson.Parse(File.ReadAllText(P(f), Encoding.UTF8)) : null;
        SimSource(string dir)
        {
            _dir = dir; PortFile.UseFolder(P("ports"));
            foreach (var o in MiniJson.Arr(J("apps.json")) ?? new List<object>()) Inst.Add((MiniJson.Str(o, "name"), MiniJson.Str(o, "dir"), MiniJson.Str(o, "exe"), MiniJson.Str(o, "version") ?? ""));
            var pc = J("pc.json");
            foreach (int t in Fw.ProfileTypes) { bool cur = t == (int)MiniJson.Num(pc, 2, "profile"); Profs.Add(new FwProfile { Type = t, Name = Fw.ProfileName(t), Enabled = true, InboundBlock = true, Current = cur }); }
            Pc = new NetInfo { Lan = MiniJson.Str(pc, "lan") ?? "", Own = new List<string> { MiniJson.Str(pc, "lan") ?? "" }, Profile = (int)MiniJson.Num(pc, 2, "profile") };
            if (MiniJson.Str(pc, "gateway") is string gw) { Pc.Gateways.Add(gw); Pc.Dns.Add(gw); }
            foreach (var o in MiniJson.Arr(J("profiles.json")) ?? new List<object>()) { var x = Profs.First(p => p.Type == (int)MiniJson.Num(o, 0, "type")); x.Enabled = MiniJson.Bool(o, true, "on"); x.InboundBlock = MiniJson.Bool(o, true, "in"); x.OutboundBlock = MiniJson.Bool(o, false, "out"); }
            foreach (var k in MiniJson.Obj(J("safe.json")) ?? new Dictionary<string, object>()) Safe[k.Key] = k.Value as string ?? "";
            foreach (var k in MiniJson.Obj(J("fuses.json")) ?? new Dictionary<string, object>()) Fuses[k.Key] = (new DateTime((long)MiniJson.Num(k.Value, 0, "until"), DateTimeKind.Utc).ToLocalTime(), MiniJson.Arr(MiniJson.Get(k.Value, "netsh")).OfType<string>().ToList());
            foreach (var o in MiniJson.Arr(MiniJson.Get(pc, "reserved")) ?? new List<object>()) { var r = MiniJson.Arr(o); Res.Add(((int)(double)r[0], (int)(double)r[1])); }
            if (MiniJson.Arr(MiniJson.Get(pc, "mappings")) is List<object> m) Maps = m.Select(o => new Mapping { Udp = MiniJson.Bool(o, false, "udp"), External = (int)MiniJson.Num(o, 0, "external"), Internal = (int)MiniJson.Num(o, 0, "internal"), Client = MiniJson.Str(o, "client") ?? "" }).ToList();
            if (File.Exists(P("firewall.json"))) RuleList = RuleIo.Load(P("firewall.json"));
            if (MiniJson.Obj(J("store.json")) is Dictionary<string, object> s) foreach (var k in s) Store[k.Key] = k.Value as string ?? "";
        }
        void Save() => RuleIo.Save(P("firewall.json"), RuleList);
        protected override void Kept() { Save(); SaveFuses(); }
        void SaveFuses() => File.WriteAllText(P("fuses.json"), MiniJson.Write(Fuses.ToDictionary(k => k.Key, k => (object)MiniJson.O("until", (double)k.Value.until.ToUniversalTime().Ticks, "netsh", k.Value.netsh.Select(x => (object)x).ToList()))));
        public override void FuseSet(string id, DateTime until, List<string> netsh) { base.FuseSet(id, until, netsh); SaveFuses(); }
        public override void FuseClear(string id) { base.FuseClear(id); SaveFuses(); }
        public override void SetSafe(string key, string value) { base.SetSafe(key, value); File.WriteAllText(P("safe.json"), MiniJson.Write(Safe.ToDictionary(k => k.Key, k => (object)k.Value))); }
        public override string Load(string file) => DataFile.Load(P(file));
        public override void Save(string file, string text) => DataFile.Save(P(file), text);
        public override void Update(FwRule live, FwRule to) { base.Update(live, to); Save(); }
        void SaveProfiles() => File.WriteAllText(P("profiles.json"), MiniJson.Write(Profs.Select(p => (object)MiniJson.O("type", (double)p.Type, "on", p.Enabled, "in", p.InboundBlock, "out", p.OutboundBlock)).ToList()));
        public override void SetProfile(int type, bool on) { base.SetProfile(type, on); SaveProfiles(); }
        public override void SetDefault(int type, Dir d, bool block) { base.SetDefault(type, d, block); SaveProfiles(); }
        // 연결은 진짜 이 PC 의 것 대신 폴더에 적어 둔 것 (conns.json)
        public override List<PortEntry> Tcp()
        {
            try
            {
                Conns = (MiniJson.Arr(J("conns.json")) ?? new List<object>()).Select(o => new PortEntry { Proto = "TCP", Pid = (int)MiniJson.Num(o, 0, "pid"), Path = MiniJson.Str(o, "exe") ?? "", State = MiniJson.Str(o, "state") ?? "ESTABLISHED",
                    LocalIp = System.Net.IPAddress.Parse(MiniJson.Str(o, "local") ?? "192.168.0.10"), LocalPort = (int)MiniJson.Num(o, 0, "lport"), RemoteIp = System.Net.IPAddress.Parse(MiniJson.Str(o, "remote") ?? "0.0.0.0"), RemotePort = (int)MiniJson.Num(o, 0, "rport") }).ToList();
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException) { }
            return Conns.ToList();
        }
        public override void Add(FwRule r) { base.Add(r); Save(); }
        public override void Remove(FwRule r) { base.Remove(r); Save(); }
        public override void SetEnabled(FwRule r, bool on) { base.SetEnabled(r, on); Save(); }
        public override void Set(string key, string value) { base.Set(key, value); File.WriteAllText(P("store.json"), MiniJson.Write(Store.ToDictionary(k => k.Key, k => (object)k.Value))); }

        // 시험 폴더 안의 프로그램만 (이 PC 에서 도는 다른 앱이 시험 결과에 섞이지 않게)
        public override bool Ours(string exe) => PortFile.IsOurs(exe);
        public override List<PortApp> Files(Func<int, string> exeOf, ICollection<string> owned) => PortFile.Read(exeOf, owned);
        public override List<(int pid, string exe)> Processes() => System.Diagnostics.Process.GetProcesses().Select(p => { using (p) return (p.Id, NetNow.Ports.ExePath(p.Id)); }).Where(x => NowApps.Inside(x.Item2, _dir)).ToList();
        public override List<PortEntry> Ports() => NetNow.Ports.All(false).Where(e => NowApps.Inside(e.Path, _dir)).Concat(Tcp().Select(e => { e.Process = Path.GetFileNameWithoutExtension(e.Path); return e; })).ToList();
    }
}
