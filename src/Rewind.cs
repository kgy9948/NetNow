// 🧪 연결 되감기: 언제 어떤 프로그램이 어디에 연결돼 있었는지 (프로그램 · 주소 · 포트 · 시각만, 이 PC 에만).
//   하루에 파일 하나. 새 줄을 모아 두었다가 2분마다 이어 쓰기만 하므로 디스크를 거의 쓰지 않는다.
//     P <번호> <경로>          프로그램
//     + <초> <연결> <프로그램> <i|o> <주소> <포트>   생김      - <초> <연결>   끊김
//     S <초>  보기 시작 (그 전에 열려 있던 연결은 모두 끝난 것으로 봄)   H <초>  여기까지 보고 있었음   X  그날 한도를 다 씀
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using NowKit;

namespace NetNow
{
    public sealed class Rewind
    {
        public const string DaysKey = "rewind.days", MbKey = "rewind.mb"; public const int DefDays = 3, DefMb = 5;
        public static readonly int[] DayChoices = { 1, 3, 7, 14 }, MbChoices = { 2, 5, 20, 50 };
        public sealed class Span { public string Path = "", Ip = ""; public Dir Dir; public int Port; public DateTime Start, End; public bool Cut; public string Name => Path == "" ? "?" : Path.IndexOf('\\') < 0 ? Path : System.IO.Path.GetFileNameWithoutExtension(Path); }
        public sealed class Day { public DateTime Date; public List<Span> Spans = new List<Span>(); public List<(DateTime from, DateTime to)> Watched = new List<(DateTime, DateTime)>(); public bool Full; }

        readonly string _dir; readonly StringBuilder _buf = new StringBuilder(); readonly Dictionary<string, int> _apps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); readonly HashSet<int> _live = new HashSet<int>();
        readonly object _l = new object(); DateTime _day, _wrote, _beat; bool _on, _full; public long Bytes, Writes;   // 이번에 쓴 양 (재 보려고)
        static int Days => (int)Kit.GetNum(DaysKey, DefDays); static long Cap => (long)(Kit.GetNum(MbKey, DefMb) * 1024 * 1024);

        public Rewind(INowSource src) : this(src is RealSource ? Path.Combine(Kit.DataDir, "rewind") : src is SimSource s ? s.Sub("rewind") : null) { }
        public Rewind(string dir) { _dir = dir; }
        string FileOf(DateTime d) => Path.Combine(_dir, d.ToString("yyyy-MM-dd") + ".txt");
        static int Sec(DateTime t) => (int)t.TimeOfDay.TotalSeconds;

        internal void Begin(DateTime now, IEnumerable<Link> open)
        {
            if (_dir == null) return;
            lock (_l)
            {
                bool gap = _on && (now - _beat).TotalSeconds > Radar.EverySec * 6;   // 잠자기에서 깨어남
                if (_on && now.Date == _day && !gap && now >= _beat) { _beat = now; return; }
                if (_on) { if (now.Date != _day && !gap && now > _beat) _beat = _day.AddDays(1).AddSeconds(-1); Write(true); }
                Trim(now); _on = true; _day = now.Date; _beat = _wrote = now; _apps.Clear(); _live.Clear(); _full = Size() >= Cap * 0.98;
                if (File.Exists(FileOf(_day))) foreach (var line in File.ReadLines(FileOf(_day)).Where(x => x.StartsWith("P\t"))) { var p = line.Split('\t'); if (p.Length == 3 && int.TryParse(p[1], out int n)) _apps[p[2]] = n; }
                _buf.Append("S\t").Append(Sec(now)).Append('\n');
                if (_full) { try { Directory.CreateDirectory(_dir); File.AppendAllText(FileOf(_day), "X\n"); } catch { } }
                foreach (var l in open.ToList()) Open(l, now);
            }
        }
        internal void Open(Link l, DateTime now)
        {
            if (_dir == null || _full) return;
            lock (_l)
            {
                string path = l.Path == "" ? l.Name : l.Path; if (!_apps.TryGetValue(path, out int a)) { _apps[path] = a = _apps.Count + 1; _buf.Append("P\t").Append(a).Append('\t').Append(path).Append('\n'); }
                _live.Add(l.Id); _buf.Append("+\t").Append(Sec(now)).Append('\t').Append(l.Id).Append('\t').Append(a).Append('\t').Append(l.Dir == Dir.In ? 'i' : 'o').Append('\t').Append(l.Ip).Append('\t').Append(l.Dir == Dir.In ? l.LocalPort : l.RemotePort).Append('\n');
            }
        }
        internal void Close(Link l, DateTime now) { if (_dir == null) return; lock (_l) if (_live.Remove(l.Id) && !_full) _buf.Append("-\t").Append(Sec(now)).Append('\t').Append(l.Id).Append('\n'); }

        /// <summary>모은 줄을 이어 씀 (2분마다 · 끝날 때)</summary>
        internal void Flush(DateTime now, bool end)
        {
            if (_dir == null) return;
            lock (_l) { if (!_on || !end && (now - _wrote).TotalSeconds < 120 && now >= _wrote) return; Write(end); _wrote = now; }
        }
        void Write(bool end)
        {
            if (_full && !end) return;
            if (!_full) _buf.Append("H\t").Append(Sec(_beat)).Append('\n');
            var b = Encoding.UTF8.GetBytes(_buf.ToString()); _buf.Clear(); if (end) _on = false; if (b.Length == 0) return;
            Directory.CreateDirectory(_dir);
            if (!_full && Size() + b.Length > Cap) { Trim(_day, b.Length); if (Size() + b.Length > Cap) { _full = true; b = Encoding.UTF8.GetBytes("H\t" + Sec(_beat) + "\nX\n"); Kit.Log("연결 되감기: 오늘은 정한 크기를 다 써서 멈춤"); } }
            using (var f = new FileStream(FileOf(_day), FileMode.Append, FileAccess.Write, FileShare.Read)) f.Write(b, 0, b.Length);
            Bytes += b.Length; Writes++;
        }

        public IEnumerable<DateTime> Dates() => _dir == null || !Directory.Exists(_dir) ? new DateTime[0] : Directory.GetFiles(_dir, "????-??-??.txt").Select(f => DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d) ? d : DateTime.MinValue).Where(d => d != DateTime.MinValue).OrderBy(d => d).ToArray();
        public long Size() => _dir == null || !Directory.Exists(_dir) ? 0 : Directory.GetFiles(_dir, "????-??-??.txt").Sum(f => new FileInfo(f).Length);
        /// <summary>정한 날수를 넘긴 날 · 크기를 넘기면 오래된 날부터 지움 (오늘은 남김)</summary>
        public void Trim(DateTime today, long need = 0)
        {
            foreach (var d in Dates().Where(d => d <= today.Date.AddDays(-Days) || d > today.Date.AddDays(1))) try { File.Delete(FileOf(d)); } catch { }
            foreach (var d in Dates().Where(d => d < today.Date)) { if (Size() + need <= Cap) break; try { File.Delete(FileOf(d)); } catch { } }
        }
        public void Clear() { lock (_l) { _buf.Clear(); _on = false; _full = false; if (_dir != null && Directory.Exists(_dir)) foreach (var d in Dates()) File.Delete(FileOf(d)); } }

        /// <summary>하루를 읽음. 아직 쓰지 않은 줄까지 보려면 먼저 Flush</summary>
        public Day Read(DateTime date)
        {
            var day = new Day { Date = date.Date }; string f = _dir == null ? "" : FileOf(date); if (!File.Exists(f)) return day;
            var apps = new Dictionary<int, string>(); var open = new Dictionary<int, Span>(); DateTime? from = null; DateTime last = day.Date;
            void Stop() { foreach (var s in open.Values) { s.End = last; s.Cut = true; day.Spans.Add(s); } open.Clear(); if (from != null) day.Watched.Add((from.Value, last)); from = null; }
            using (var st = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var r = new StreamReader(st, Encoding.UTF8))
                for (string line; (line = r.ReadLine()) != null;)
                {
                    var p = line.Split('\t'); if (p[0] == "X") { day.Full = true; continue; }
                    if (p.Length < 2 || !int.TryParse(p[1], out int n)) continue;   // 쓰다 만 줄
                    if (p[0] == "P") { if (p.Length == 3) apps[n] = p[2]; continue; }
                    if (n < 0 || n > 86400) continue; var t = day.Date.AddSeconds(n);
                    if (p[0] == "S") { Stop(); from = last = t; continue; }
                    if (t > last) last = t;
                    if (p[0] == "+" && p.Length == 7 && int.TryParse(p[2], out int id) && int.TryParse(p[3], out int a) && int.TryParse(p[6], out int port)) open[id] = new Span { Path = apps.TryGetValue(a, out var path) ? path : "", Dir = p[4] == "i" ? Dir.In : Dir.Out, Ip = p[5], Port = port, Start = t };
                    else if (p[0] == "-" && p.Length == 3 && int.TryParse(p[2], out id) && open.TryGetValue(id, out var s)) { s.End = t; day.Spans.Add(s); open.Remove(id); }
                }
            Stop(); day.Spans.Sort((x, y) => x.Start.CompareTo(y.Start)); return day;
        }
        /// <summary>그 사이에 연결돼 있던 것</summary>
        public static List<Span> Between(Day d, DateTime from, DateTime to) => d.Spans.Where(s => s.Start <= to && s.End >= from).ToList();
    }
}
