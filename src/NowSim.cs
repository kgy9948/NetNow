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
        object J(string f) => File.Exists(P(f)) ? MiniJson.Parse(File.ReadAllText(P(f), Encoding.UTF8)) : null;
        SimSource(string dir)
        {
            _dir = dir; PortFile.UseFolder(P("ports"));
            foreach (var o in MiniJson.Arr(J("apps.json")) ?? new List<object>()) Inst.Add((MiniJson.Str(o, "name"), MiniJson.Str(o, "dir"), MiniJson.Str(o, "exe"), MiniJson.Str(o, "version") ?? ""));
            var pc = J("pc.json");
            foreach (int t in Fw.ProfileTypes) { bool cur = t == (int)MiniJson.Num(pc, 2, "profile"); Profs.Add(new FwProfile { Type = t, Name = Fw.ProfileName(t), Enabled = true, InboundBlock = true, Current = cur }); }
            Pc = new NetInfo { Lan = MiniJson.Str(pc, "lan") ?? "", Own = new List<string> { MiniJson.Str(pc, "lan") ?? "" }, Profile = (int)MiniJson.Num(pc, 2, "profile") };
            foreach (var o in MiniJson.Arr(MiniJson.Get(pc, "reserved")) ?? new List<object>()) { var r = MiniJson.Arr(o); Res.Add(((int)(double)r[0], (int)(double)r[1])); }
            if (MiniJson.Arr(MiniJson.Get(pc, "mappings")) is List<object> m) Maps = m.Select(o => new Mapping { Udp = MiniJson.Bool(o, false, "udp"), External = (int)MiniJson.Num(o, 0, "external"), Internal = (int)MiniJson.Num(o, 0, "internal"), Client = MiniJson.Str(o, "client") ?? "" }).ToList();
            if (File.Exists(P("firewall.json"))) RuleList = RuleIo.Load(P("firewall.json"));
            if (MiniJson.Obj(J("store.json")) is Dictionary<string, object> s) foreach (var k in s) Store[k.Key] = k.Value as string ?? "";
        }
        void Save() => RuleIo.Save(P("firewall.json"), RuleList);
        public override void Add(FwRule r) { base.Add(r); Save(); }
        public override void Remove(FwRule r) { base.Remove(r); Save(); }
        public override void SetEnabled(FwRule r, bool on) { base.SetEnabled(r, on); Save(); }
        public override void Set(string key, string value) { base.Set(key, value); File.WriteAllText(P("store.json"), MiniJson.Write(Store.ToDictionary(k => k.Key, k => (object)k.Value))); }

        // 시험 폴더 안의 프로그램만 (이 PC 에서 도는 다른 앱이 시험 결과에 섞이지 않게)
        public override bool Ours(string exe) => PortFile.IsOurs(exe);
        public override List<PortApp> Files(Func<int, string> exeOf, ICollection<string> owned) => PortFile.Read(exeOf, owned);
        public override List<(int pid, string exe)> Processes() => System.Diagnostics.Process.GetProcesses().Select(p => { using (p) return (p.Id, NetNow.Ports.ExePath(p.Id)); }).Where(x => NowApps.Inside(x.Item2, _dir)).ToList();
        public override List<PortEntry> Ports() => NetNow.Ports.All(false).Where(e => NowApps.Inside(e.Path, _dir)).ToList();
    }
}
