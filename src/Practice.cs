// 🧪 연습 모드: 막는 규칙을 방화벽에 넣지 않고, 넣었다면 무엇이 막혔을지만 적어 둔다. 실제로는 아무것도 막지 않는다.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using NowKit;

namespace NetNow
{
    public sealed class Practice
    {
        public sealed class Hit { public string Path = "", Name = "", Ip = ""; public int Port, Count; public DateTime Last; }
        public sealed class Item { public string Id = ""; public FwRule Rule; public DateTime Since; public int Count; public Dictionary<string, Hit> Hits = new Dictionary<string, Hit>();
            /// <summary>'나가는 연결을 기본으로 막기' 연습 (규칙 하나가 아니라 기본 동작)</summary>
            public bool AllOut => Rule == null; public string Title => AllOut ? I18n.T("허용 규칙이 없는 나가는 연결 모두") : Rule.Name; }
        const string File_ = "practice.json"; const int MaxHits = 300; public const int MaxItems = 20;
        readonly INowSource _src; readonly object _l = new object(); List<Item> _items; bool _dirty; NetInfo _net = new NetInfo(); List<FwProfile> _profs; List<FwRule> _allows; DateTime _read;
        public Practice(INowSource src) { _src = src; }

        void Load()
        {
            if (_items != null) return; _items = new List<Item>();
            foreach (var o in MiniJson.Arr(DataFile.Json(_src.Load(File_))) ?? new List<object>())
            {
                var i = new Item { Id = MiniJson.Str(o, "id") ?? "", Since = TempAllow.T(MiniJson.Str(o, "since")), Count = (int)MiniJson.Num(o, 0, "count") }; if (MiniJson.Get(o, "rule") is object r) { i.Rule = RuleIo.FromObj(r); if (i.Rule == null) continue; }
                foreach (var h in MiniJson.Arr(MiniJson.Get(o, "hits")) ?? new List<object>()) { var x = new Hit { Path = MiniJson.Str(h, "path") ?? "", Name = MiniJson.Str(h, "name") ?? "", Ip = MiniJson.Str(h, "ip") ?? "", Port = (int)MiniJson.Num(h, 0, "port"), Count = (int)MiniJson.Num(h, 0, "n"), Last = TempAllow.T(MiniJson.Str(h, "last")) }; i.Hits[Key(x)] = x; }
                _items.Add(i);
            }
        }
        static string Key(Hit h) => h.Path + "|" + h.Ip + "|" + h.Port;
        public void Save()
        {
            string t; lock (_l) { if (!_dirty || _items == null) return; _dirty = false; t = _items.Count == 0 ? null : MiniJson.Write(_items.Select(i => { var o = MiniJson.O("id", i.Id, "since", i.Since.ToString("o"), "count", (double)i.Count, "hits", i.Hits.Values.Select(h => (object)MiniJson.O("path", h.Path, "name", h.Name, "ip", h.Ip, "port", (double)h.Port, "n", (double)h.Count, "last", h.Last.ToString("o"))).ToList()); if (i.Rule != null) o["rule"] = RuleIo.ToObj(i.Rule); return (object)o; }).ToList()); }
            _src.Save(File_, t);
        }
        public List<Item> Items { get { lock (_l) { Load(); return _items.ToList(); } } }
        /// <summary>연습에 넣음 (rule 이 null 이면 '나가는 연결 기본 차단' 연습). 방화벽은 바꾸지 않음</summary>
        public Item Add(FwRule rule)
        {
            if (rule != null && rule.Allow) throw new ArgumentException(I18n.T("연습은 막는 규칙만 됩니다"));
            Item i; lock (_l)
            {
                Load(); if (_items.Count >= MaxItems) throw new InvalidOperationException(I18n.F("연습은 {0}개까지 둘 수 있습니다", MaxItems)); if (rule == null && _items.Any(x => x.AllOut)) return _items.First(x => x.AllOut);
                i = new Item { Id = Changes.NewId(), Rule = rule?.Clone(), Since = Clock.Now }; if (i.Rule != null) { i.Rule.Com = null; i.Rule.Enabled = true; } _items.Add(i); _dirty = true;
            }
            Save(); return i;
        }
        public void Remove(string id) { lock (_l) { Load(); _items.RemoveAll(i => i.Id == id); _dirty = true; } Save(); }

        internal void Begin(DateTime now, NetInfo net)
        {
            lock (_l)
            {
                Load(); _net = net; if (_items.Count == 0 || _profs != null && (now - _read).TotalMinutes < 10 && now >= _read) return;
                _read = now; try { _profs = _src.Profiles(); _allows = _items.Any(i => i.AllOut) ? _src.Rules().Where(r => r.Enabled && r.Allow && r.Direction == Dir.Out).ToList() : null; } catch (Exception ex) { Kit.Log("연습 모드: 방화벽을 읽지 못함: " + ex.Message); _profs = _profs ?? new List<FwProfile>(); }
            }
        }
        internal void See(Link l, DateTime now)
        {
            lock (_l)
            {
                if (_items == null || _items.Count == 0) return; int prof = _profs?.Where(p => p.Current).Aggregate(0, (m, p) => m | p.Type) ?? 0; if (prof == 0) prof = 7;
                var q = new Flow { Exe = l.Path, Dir = l.Dir, LocalPort = l.LocalPort, RemotePort = l.RemotePort, Remote = l.Ip };
                foreach (var i in _items)
                {
                    if (i.AllOut && _allows == null) { try { _allows = _src.Rules().Where(r => r.Enabled && r.Allow && r.Direction == Dir.Out).ToList(); } catch { continue; } }
                    bool hit = i.AllOut ? l.Dir == Dir.Out && !_allows.Any(r => Guard.Match(r, q, prof, _net)) : Guard.Match(i.Rule, q, prof, _net); if (!hit) continue;
                    var h = new Hit { Path = l.Path, Name = l.Name, Ip = l.Ip.ToString(), Port = l.Dir == Dir.Out ? l.RemotePort : l.LocalPort }; string k = Key(h);
                    if (i.Hits.TryGetValue(k, out var old)) h = old; else { if (i.Hits.Count >= MaxHits) i.Hits.Remove(i.Hits.OrderBy(x => x.Value.Last).First().Key); i.Hits[k] = h; }
                    h.Count++; h.Last = now; i.Count++; _dirty = true;
                }
            }
        }
    }
}
