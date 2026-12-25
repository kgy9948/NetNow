// 연결을 가볍게 지켜봄 (5초마다 TCP 표만 읽음). 오늘 누가 나갔나 · 처음 보는 프로그램 · 연결 되감기 · 연습 모드가 함께 쓴다.
//   모두 이 PC 안에서만. 주소를 인터넷에 묻지 않는다 (이름 찾기는 사용자가 누를 때만).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace NetNow
{
    /// <summary>연결 하나 (로컬 주소 끼리의 연결은 빠짐)</summary>
    public sealed class Link
    {
        public int Pid, LocalPort, RemotePort; public IPAddress Ip; public Dir Dir; public string Path = ""; public DateTime Start; public int Id;
        public string Name => Path == "" ? (Pid == 4 ? "System" : "PID " + Pid) : System.IO.Path.GetFileNameWithoutExtension(Path);
    }

    public sealed class Radar
    {
        public const string TodayKey = "today.on", TellKey = "first.tell"; public const int EverySec = 5;
        readonly INowSource _src; System.Threading.Timer _timer; int _busy;
        readonly Dictionary<(int pid, int lport, IPAddress ip, int rport), Link> _open = new Dictionary<(int, int, IPAddress, int), Link>();
        readonly Dictionary<int, string> _exe = new Dictionary<int, string>(); int _id;
        HashSet<string> _own = new HashSet<string>(); DateTime _ownAt, _saved; NetInfo _net = new NetInfo();
        public readonly Today Today; public readonly Known Known; public Rewind Rewind; public readonly Practice Practice;
        /// <summary>처음 보는 프로그램을 모아서 알릴 때 (아무 스레드). 받는 쪽이 보여 줬으면 true</summary>
        public Func<List<Known.Item>, bool> Tell; public Func<bool> Busy = Quiet.Now;
        DateTime _told = DateTime.MinValue;

        public Radar(INowSource src) { _src = src; Today = new Today(src); Known = new Known(src); Rewind = new Rewind(src); Practice = new Practice(src); }
        public static bool TodayOn => Kit.GetBool(TodayKey, true);
        bool Any => TodayOn || Labs.On(Labs.Rewind) || Labs.On(Labs.Practice);

        public void Start(int firstMs = 4000) { _timer = new System.Threading.Timer(_ => { try { Tick(); } catch (Exception ex) { Kit.Log("연결 지켜보기 실패: " + ex.Message); } }, null, firstMs, EverySec * 1000); }
        public void Stop() { _timer?.Dispose(); _timer = null; SpinWait.SpinUntil(() => _busy == 0, 2000); Flush(true); }

        public void Flush(bool end = false)
        {
            try { if (TodayOn) { Today.Save(); Known.Save(); } } catch (Exception ex) { Kit.Log("오늘 기록 저장 실패: " + ex.Message); }
            try { Rewind.Flush(Clock.Now, end); } catch (Exception ex) { Kit.Log("되감기 저장 실패: " + ex.Message); }
            try { Practice.Save(); } catch (Exception ex) { Kit.Log("연습 기록 저장 실패: " + ex.Message); }
            _saved = Clock.Now;
        }

        public void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                if (!Any) { if (_open.Count > 0) { _open.Clear(); Flush(true); } return; }
                var now = Clock.Now; var all = _src.Tcp();
                if ((now - _ownAt).TotalMinutes >= 2 || now < _ownAt) { _ownAt = now; ReadOwn(all); }
                bool today = TodayOn, rew = Labs.On(Labs.Rewind), prac = Labs.On(Labs.Practice);
                if (today) Today.Begin(now, _open.Values);
                if (rew) Rewind.Begin(now, _open.Values); else Rewind.Flush(now, true);
                if (prac) Practice.Begin(now, _net);

                var listen = new HashSet<int>(); foreach (var e in all) if (e.State == "LISTEN") listen.Add(e.LocalPort);
                var seen = new HashSet<(int, int, IPAddress, int)>(); var pids = new HashSet<int>();
                foreach (var e in all)
                {
                    if (e.State != "ESTABLISHED" && e.State != "CLOSE_WAIT") continue;
                    var ip = AddrMatch.Plain(e.RemoteIp); if (ip == null || IPAddress.IsLoopback(ip) || _own.Contains(ip.ToString())) continue;
                    var k = (e.Pid, e.LocalPort, ip, e.RemotePort); seen.Add(k); pids.Add(e.Pid);
                    if (_open.ContainsKey(k)) continue;
                    if (!_exe.TryGetValue(e.Pid, out var exe)) _exe[e.Pid] = exe = _src.ExeOf(e.Pid) ?? "";
                    var l = _open[k] = new Link { Pid = e.Pid, LocalPort = e.LocalPort, RemotePort = e.RemotePort, Ip = ip, Path = exe, Start = now, Id = ++_id, Dir = listen.Contains(e.LocalPort) ? Dir.In : Dir.Out };
                    if (today) { Today.Add(l, now); if (l.Dir == Dir.Out && l.Path != "" && !NowApps.IsHome(ip)) Known.Meet(l.Path, now); }
                    if (rew) Rewind.Open(l, now); if (prac) Practice.See(l, now);
                }
                foreach (var k in _open.Keys.Where(k => !seen.Contains(k)).ToList()) { var l = _open[k]; _open.Remove(k); if (today) Today.Gone(l, now); if (rew) Rewind.Close(l, now); }
                foreach (var p in _exe.Keys.Where(p => !pids.Contains(p)).ToList()) _exe.Remove(p);   // 번호가 다른 프로그램에게 다시 쓰일 수 있음
                if (today) Tells(now);
                if ((now - _saved).TotalMinutes >= 15 || now < _saved) Flush(); else if (rew) Rewind.Flush(now, false);
            }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
        void ReadOwn(List<PortEntry> all)
        {
            // 주소만 있으면 되므로 표에 나온 로컬 주소로 충분 (연습 모드의 '같은 네트워크' 판단에만 어댑터 정보를 읽음)
            _own = new HashSet<string>(all.Where(e => !e.LoopbackOnly && !e.AllInterfaces).Select(e => AddrMatch.Plain(e.LocalIp).ToString()));
            if (Labs.On(Labs.Practice)) try { _net = _src.Net(); } catch { }
        }

        // 처음 보는 프로그램: 20초 동안 모으고, 전체 화면 (게임 · 영상 · 발표) 중에는 기다리고, 한 번 알리면 30분은 조용히
        void Tells(DateTime now)
        {
            if (!Kit.GetBool(TellKey, false) || Tell == null) return;
            var l = Known.Untold(); if (l.Count == 0 || (now - l.Min(x => x.First)).TotalSeconds < 20 || (now - _told).TotalMinutes < 30 && now >= _told || Busy()) return;
            if (Tell(l)) { _told = now; Known.Told(l); }
        }
    }

    /// <summary>지금 방해하면 안 되는지 (전체 화면 게임 · 영상 · 발표 · 방해 금지)</summary>
    public static class Quiet
    {
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        struct RECT { public int L, T, R, B; }
        public static bool Now()
        {
            try
            {
                if (SHQueryUserNotificationState(out int s) == 0 && s != 5) return true;      // 5 = 알림을 받아도 되는 때
                var h = GetForegroundWindow(); if (h == IntPtr.Zero || !GetWindowRect(h, out var r)) return false;
                var c = new StringBuilder(64); GetClassName(h, c, 64); if (c.ToString() == "Progman" || c.ToString() == "WorkerW" || c.ToString() == "Shell_TrayWnd") return false;
                var b = System.Windows.Forms.Screen.FromHandle(h).Bounds;                       // 테두리 없는 창 모드의 게임
                return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom;
            }
            catch { return false; }
        }
    }

    /// <summary>오늘 누가 나갔나: 프로그램마다 언제 · 몇 번 · 어디로. 오늘 것만 두고 날이 바뀌면 지움</summary>
    public sealed class Today
    {
        public sealed class Peer { public string Ip = ""; public int Port, Count; public DateTime Last; public bool In; }
        public sealed class App { public string Path = "", Name = ""; public DateTime First, Last; public int Out, In; public Dictionary<string, Peer> Peers = new Dictionary<string, Peer>(); public bool More;
            public int Internet => Peers.Values.Where(p => !p.In && IPAddress.TryParse(p.Ip, out var ip) && !NowApps.IsHome(ip)).Select(p => p.Ip).Distinct().Count();
            public int Home => Peers.Values.Where(p => !p.In && IPAddress.TryParse(p.Ip, out var ip) && NowApps.IsHome(ip)).Select(p => p.Ip).Distinct().Count(); }
        const string File_ = "today.json"; const int MaxPeers = 100;
        readonly INowSource _src; readonly object _l = new object(); Dictionary<string, App> _apps = new Dictionary<string, App>(); DateTime _day, _last; double _watched; bool _dirty, _loaded;
        public Today(INowSource src) { _src = src; }

        public DateTime Day => _day; public TimeSpan Watched { get { lock (_l) return TimeSpan.FromSeconds(_watched); } }
        public List<App> Apps { get { lock (_l) return _apps.Values.Select(a => { var c = new App { Path = a.Path, Name = a.Name, First = a.First, Last = a.Last, Out = a.Out, In = a.In, More = a.More }; foreach (var p in a.Peers) c.Peers[p.Key] = new Peer { Ip = p.Value.Ip, Port = p.Value.Port, Count = p.Value.Count, Last = p.Value.Last, In = p.Value.In }; return c; }).OrderByDescending(a => a.Last).ToList(); } }

        /// <summary>파일에서 읽음 (오늘 것이 아니면 빈 채로)</summary>
        public void Read(DateTime now)
        {
            lock (_l)
            {
                _loaded = true; _apps = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase); _day = now.Date; _watched = 0; _last = DateTime.MinValue;
                var o = DataFile.Json(_src.Load(File_)); if (MiniJson.Str(o, "day") != _day.ToString("yyyy-MM-dd")) return;
                _watched = MiniJson.Num(o, 0, "watched"); DateTime At(object x, string k) => _day.AddSeconds(MiniJson.Num(x, 0, k));
                foreach (var x in MiniJson.Arr(MiniJson.Get(o, "apps")) ?? new List<object>())
                {
                    var a = new App { Path = MiniJson.Str(x, "path") ?? "", Name = MiniJson.Str(x, "name") ?? "", First = At(x, "first"), Last = At(x, "last"), Out = (int)MiniJson.Num(x, 0, "out"), In = (int)MiniJson.Num(x, 0, "in"), More = MiniJson.Bool(x, false, "more") };
                    foreach (var p in MiniJson.Arr(MiniJson.Get(x, "peers")) ?? new List<object>()) { var q = new Peer { Ip = MiniJson.Str(p, "ip") ?? "", Port = (int)MiniJson.Num(p, 0, "port"), Count = (int)MiniJson.Num(p, 0, "n"), Last = At(p, "last"), In = MiniJson.Bool(p, false, "in") }; a.Peers[Key(q.Ip, q.Port, q.In)] = q; }
                    _apps[a.Path + "|" + a.Name] = a;
                }
            }
        }
        static string Key(string ip, int port, bool inn) => (inn ? "<" : ">") + ip + "|" + port;
        public void Save()
        {
            string text;
            lock (_l)
            {
                if (!_dirty) return; _dirty = false; double S(DateTime t) => Math.Max(0, Math.Round((t - _day).TotalSeconds));
                text = MiniJson.Write(MiniJson.O("day", _day.ToString("yyyy-MM-dd"), "watched", Math.Round(_watched), "apps", _apps.Values.Select(a =>
                {
                    var o = MiniJson.O("path", a.Path, "name", a.Name, "first", S(a.First), "last", S(a.Last), "out", (double)a.Out, "in", (double)a.In,
                        "peers", a.Peers.Values.Select(p => { var q = MiniJson.O("ip", p.Ip, "port", (double)p.Port, "n", (double)p.Count, "last", S(p.Last)); if (p.In) q["in"] = true; return (object)q; }).ToList());
                    if (a.More) o["more"] = true; return (object)o;
                }).ToList()));
            }
            _src.Save(File_, text);
        }
        public void Clear() { lock (_l) { _apps.Clear(); _watched = 0; _dirty = false; } _src.Save(File_, null); }

        internal void Begin(DateTime now, IEnumerable<Link> open)
        {
            lock (_l)
            {
                if (!_loaded || now.Date != _day) { bool roll = _loaded; Read(now); if (roll) { _dirty = true; foreach (var l in open) Add(l, now); } }
                double gap = (now - _last).TotalSeconds; if (gap > 0 && gap < Radar.EverySec * 6) _watched += gap; _last = now;   // 잠자기 · 꺼짐은 보지 않은 시간
            }
        }
        internal void Add(Link l, DateTime now)
        {
            lock (_l)
            {
                string k = l.Path + "|" + l.Name; if (!_apps.TryGetValue(k, out var a)) _apps[k] = a = new App { Path = l.Path, Name = l.Name, First = now };
                a.Last = now; if (l.Dir == Dir.Out) a.Out++; else a.In++; _dirty = true;
                string ip = l.Ip.ToString(), pk = Key(ip, l.Dir == Dir.Out ? l.RemotePort : l.LocalPort, l.Dir == Dir.In);
                if (!a.Peers.TryGetValue(pk, out var p)) { if (a.Peers.Count >= MaxPeers) { a.More = true; return; } a.Peers[pk] = p = new Peer { Ip = ip, Port = l.Dir == Dir.Out ? l.RemotePort : l.LocalPort, In = l.Dir == Dir.In }; }
                p.Count++; p.Last = now;
            }
        }
        internal void Gone(Link l, DateTime now) { lock (_l) if (_apps.TryGetValue(l.Path + "|" + l.Name, out var a)) { a.Last = now; _dirty = true; } }
    }

    /// <summary>한 번이라도 인터넷에 나간 프로그램. 판 번호가 든 폴더는 같은 것으로 봐서 업데이트할 때마다 '처음'이 되지 않게 함</summary>
    public sealed class Known
    {
        public sealed class Item { public string Key = "", Path = "", Maker = ""; public DateTime First; public bool Seen, Told; }
        const string File_ = "known.json"; const int Max = 3000;
        /// <summary>처음 이만큼은 외우기만 함 (원래 쓰던 프로그램을 '처음'이라고 하지 않으려고)</summary>
        public static readonly TimeSpan Learn = TimeSpan.FromHours(24);
        readonly INowSource _src; readonly object _l = new object(); Dictionary<string, Item> _d; DateTime _since; bool _dirty;
        public Known(INowSource src) { _src = src; }
        public static string KeyOf(string path) => Regex.Replace(path.ToLowerInvariant(), @"(?<=[\\_\-. ])v?\d+(\.\d+)+(?=[\\_\-. ])", "*");

        void Load()
        {
            if (_d != null) return; _d = new Dictionary<string, Item>(); var o = DataFile.Json(_src.Load(File_)); _since = TempAllow.T(MiniJson.Str(o, "since")); if (_since == DateTime.MinValue) _since = Clock.Now;
            foreach (var x in MiniJson.Arr(MiniJson.Get(o, "apps")) ?? new List<object>()) { var i = new Item { Path = MiniJson.Str(x, "path") ?? "", Maker = MiniJson.Str(x, "maker") ?? "", First = TempAllow.T(MiniJson.Str(x, "first")), Seen = MiniJson.Bool(x, true, "seen"), Told = true }; i.Key = KeyOf(i.Path); _d[i.Key] = i; }
        }
        public void Save()
        {
            string t; lock (_l) { if (!_dirty) return; _dirty = false; t = MiniJson.Write(MiniJson.O("since", _since.ToString("o"), "apps", _d.Values.Select(i => (object)MiniJson.O("path", i.Path, "maker", i.Maker, "first", i.First.ToString("o"), "seen", i.Seen)).ToList())); }
            _src.Save(File_, t);
        }
        public bool Learning { get { lock (_l) { Load(); return Clock.Now - _since < Learn; } } }
        public DateTime LearnUntil { get { lock (_l) { Load(); return _since + Learn; } } }
        internal void Meet(string path, DateTime now, string maker = null)
        {
            string k = KeyOf(path); lock (_l) { Load(); if (_d.ContainsKey(k)) return; }
            if (maker == null) try { var v = FileVersionInfo.GetVersionInfo(path); maker = PortFile.Clean((v.CompanyName ?? "").Trim(), 60); } catch { maker = ""; }
            lock (_l)
            {
                bool learn = now - _since < Learn; _d[k] = new Item { Key = k, Path = path, Maker = maker, First = now, Seen = learn, Told = learn }; _dirty = true;
                if (_d.Count > Max) foreach (var x in _d.Values.OrderBy(x => x.First).Take(_d.Count - Max).ToList()) _d.Remove(x.Key);
            }
        }
        public List<Item> New() { lock (_l) { Load(); return _d.Values.Where(i => !i.Seen).OrderByDescending(i => i.First).ToList(); } }
        public Item Find(string path) { lock (_l) { Load(); return _d.TryGetValue(KeyOf(path), out var i) ? i : null; } }
        internal List<Item> Untold() { lock (_l) { Load(); return _d.Values.Where(i => !i.Seen && !i.Told).ToList(); } }
        internal void Told(List<Item> l) { lock (_l) foreach (var i in l) i.Told = true; }
        /// <summary>'알겠음' (path 가 null 이면 모두)</summary>
        public void Ok(string path = null) { lock (_l) { Load(); foreach (var i in _d.Values.Where(i => !i.Seen && (path == null || i.Key == KeyOf(path)))) { i.Seen = i.Told = true; _dirty = true; } } Save(); }
        /// <summary>외운 것을 지우고 처음부터</summary>
        public void Forget() { lock (_l) { _d = new Dictionary<string, Item>(); _since = Clock.Now; _dirty = false; } _src.Save(File_, null); }
    }
}
