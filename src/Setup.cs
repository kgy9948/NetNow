// 첫 실행 설정 마법사: 처음 켤 때(데이터 폴더에 설정이 없을 때) 한 번 뜨고, 설정 › '처음 설정 다시'로 언제든 다시 연다.
// 단계: ① 모양 → ② 시작 → ③ 포트 보기 → ④ 네트워크 점검 → ⑤ 실험실 → ⑥ 끝.
// 고른 값은 '다음'을 누를 때 저장하고, '건너뛰기'는 그 단계를 그대로 둔다. 아무것도 안 고르면 아무 설정도 바뀌지 않는다.
// 키보드: Tab 이동 · Space 고르기 · ←/→ 바꾸기 · Enter 다음 · Backspace 이전 · Esc 닫기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace NetNow
{
    public sealed class SetupWizard : ThemedForm
    {
        public const string DoneKey = "setup.done";
        /// <summary>이번 실행이 처음인가 (데이터 폴더에 settings.json 이 없었음)</summary>
        public static bool Fresh;
        /// <summary>테마 · 언어를 바꿔 창을 다시 만든 뒤 이어서 열 단계 (-1 = 없음)</summary>
        public static int ResumeStep = -1;
        /// <summary>마법사에서 바꾼 것 (끝 단계 요약 · 창을 다시 만들어도 이어짐): (무엇, 값) — 한국어로 두고 보일 때 번역</summary>
        static readonly List<(string what, string val)> Changes = new List<(string, string)>();

        /// <summary>GUI 를 열기 전에 한 번: 설정 파일이 없으면 처음, 있는데 완료 표시가 없으면(이전 버전에서 업데이트) 완료로 적고 띄우지 않음</summary>
        public static void CheckFirstRun()
        {
            if (Kit.GetBool(DoneKey, false)) return;
            if (File.Exists(Path.Combine(Kit.DataDir, "settings.json"))) Kit.Set(DoneKey, true);
            else Fresh = true;
        }
        public static bool Pending => ResumeStep >= 0 || Fresh && !Kit.GetBool(DoneKey, false);

        static readonly string[] StepNames = { "모양", "시작", "포트 보기", "네트워크", "실험실", "끝" }, StepNamesEn = { "Appearance", "Startup", "Port view", "Network", "Labs", "Done" };
        /// <summary>짧은 낱말은 영어 표에 넣으면 다른 문장 조각까지 바꿔 버리므로 여기서 직접</summary>
        static string E(string ko, string en) => I18n.En ? en : ko;
        static string OnOff(string v) => v == "켬" ? E("켬", "On") : v == "끔" ? E("끔", "Off") : I18n.T(v);
        public const int Last = 5;
        static readonly string[] Themes = Kit.ThemeChoices, Langs = { "auto", "ko", "en" }, Starts = { "home", "ports", "apps", "rules" };
        static readonly string[] LangLabels = { "자동 (Windows 언어)", "한국어", "English" };
        static readonly string[] StartLabels = { "상태", "포트 · 프로그램", "Now 앱", "방화벽 규칙" };
        static readonly string[] ModeLabels = { "받는 중인 포트만", "연결까지 모두", "다른 기기에서 접속 가능한 것만" };
        static readonly string[] AutoLabels = { "끔", "2초", "5초", "10초" };
        static string[] AutoShown => new[] { E("끔", "Off"), "2초", "5초", "10초" };
        static readonly (string key, string title, string desc)[] PlainLabs =
        {
            (Labs.ListenAlert, "새로 열린 포트 알림", "창이 열려 있는 동안 어떤 프로그램이 다른 기기에서 접속할 수 있는 포트를 새로 열면 알려 줍니다."),
            (Labs.ConnLog, "연결 기록", "창이 열려 있는 동안 새로 맺어진 연결을 모아 두고 CSV 로 저장할 수 있습니다."),
            (Labs.Rewind, "연결 되감기", "어떤 프로그램이 언제 어디에 연결돼 있었는지 이 PC 에만 적어 두고 되돌아봅니다."),
            (Labs.Practice, "연습 모드", "막는 규칙을 진짜로 넣기 전에 무엇이 막혔을지 적어 봅니다."),
            (Labs.TempBlock, "일시 차단", "프로그램의 연결을 15분 ~ 8시간만 막고, 시간이 지나면 규칙을 지웁니다."),
            (Labs.BlockedLog, "차단된 연결 보기", "Windows 방화벽이 막은 연결을 보안 로그에서 읽어 보여 줍니다."),
            (Labs.Quality, "연결 품질 측정", "ping 30번으로 지연 · 흔들림(지터) · 손실을 잽니다."),
        };

        readonly MainForm _host;   // null = 화면 찍기 · 시험
        int _step;
        /// <summary>테마 · 언어가 바뀌어 창을 다시 만들어야 함: 다시 만든 뒤 열 단계</summary>
        public int RebuildAt = -1;
        /// <summary>마지막까지 '시작하기'로 끝냄</summary>
        public bool Finished;

        // 고르는 중인 값 (다음을 누르면 저장)
        int _theme, _lang, _start, _mode, _auto;
        bool _upAuto, _upInstall, _rdns;
        readonly Dictionary<string, bool> _labs = new Dictionary<string, bool>();

        readonly Panel _stepper, _content, _foot;
        Control _page;

        public SetupWizard(MainForm host, int step)
        {
            _host = host;
            T.DpiScale = T.FormScale(this);
            var t = T.Cur;
            Text = Kit.Meta.Name + " — " + I18n.T("처음 설정");
            ShowMinMax = false; MinimizeBox = MaximizeBox = false; ShowInTaskbar = host == null;
            StartPosition = host == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(T.Dpi(820), wa.Width - 40), Math.Min(T.Dpi(640), wa.Height - 40));
            MinimumSize = new Size(Math.Min(T.Dpi(640), wa.Width - 40), Math.Min(T.Dpi(480), wa.Height - 40));
            KeyPreview = true;

            _stepper = new Panel { Dock = DockStyle.Top, Height = T.Fh(64), BackColor = t.Window };
            _stepper.Paint += PaintStepper;
            _foot = new Panel { Dock = DockStyle.Bottom, Height = Math.Max(T.Fh(62), T.Ch(32) + T.Dpi(30)), BackColor = t.Window, Padding = new Padding(T.Dpi(24), T.Dpi(14), T.Dpi(20), T.Dpi(14)) };
            _foot.Paint += (s, e) => { using (var p = new Pen(t.Border)) e.Graphics.DrawLine(p, 0, 0, _foot.Width, 0); };
            _content = new Panel { Dock = DockStyle.Fill, BackColor = t.Window };
            Controls.Add(_content); Controls.Add(_foot); Controls.Add(_stepper);

            if (step == 0) Changes.Clear();
            LoadValues();
            Go(Math.Max(0, Math.Min(Last, step)));
        }

        void LoadValues()
        {
            _theme = Math.Max(0, Array.IndexOf(Themes, Kit.Get("theme", "auto")));
            _lang = Math.Max(0, Array.IndexOf(Langs, Kit.Get("lang", "auto")));
            _start = Math.Max(0, Array.IndexOf(Starts, Kit.Get(MainForm.StartPageKey, "home")));
            _upAuto = Updater.AutoCheck; _upInstall = Updater.AutoInstall;
            _mode = Math.Max(0, Math.Min(2, (int)Kit.GetNum("ports.mode", 0)));
            _auto = Math.Max(0, Math.Min(3, (int)Kit.GetNum("ports.auto", 0)));
            _rdns = Kit.GetBool("ports.rdns", true);
            foreach (var l in PlainLabs) _labs[l.key] = Labs.On(l.key);
            foreach (var tw in Tweaks.All) _labs[tw.Key] = !MainForm.IsDemo && Tweaks.Applied(tw.Key);
        }

        // ── 단계 이동 ──
        void Go(int step)
        {
            _step = step;
            _stepper.Invalidate();
            NoFlicker.Freeze(this, () =>
            {
                SuspendLayout();
                if (_page != null) { _content.Controls.Remove(_page); _page.Dispose(); }
                _page = KitForm.CardHost(Build);
                _content.Controls.Add(_page);
                BuildFoot();
                ResumeLayout(true);
                if (_page.Tag is Action relayout) relayout();
            });
            CollectFocus();
        }
        public void Next()
        {
            if (_step == Last) { Finished = true; Close(); return; }
            if (!Apply(_step)) return;
            if (RebuildAt >= 0) { Close(); return; }
            Go(_step + 1);
        }
        public void Skip() { LoadValues(); Go(Math.Min(Last, _step + 1)); }   // 이 단계에서 고른 것은 버림
        public void Prev() { if (_step > 0) { LoadValues(); Go(_step - 1); } }
        public int Step => _step;

        static void Note(string what, string val)
        {
            Changes.RemoveAll(c => c.what == what);
            Changes.Add((what, val));
            Kit.Log("처음 설정: " + what + " = " + val);
        }

        /// <summary>이 단계에서 고른 값을 저장 (지금 값과 다른 것만). false = 이 단계에 머묾</summary>
        bool Apply(int step)
        {
            switch (step)
            {
                case 0:
                {
                    bool re = false;
                    if (Themes[_theme] != Kit.Get("theme", "auto")) { Kit.Set("theme", Themes[_theme]); Note("테마", Kit.ThemeLabel(Themes[_theme])); re = true; }
                    if (Langs[_lang] != Kit.Get("lang", "auto")) { Kit.Set("lang", Langs[_lang]); Note("언어", LangLabels[_lang]); re = true; }
                    if (re) RebuildAt = 1;
                    return true;
                }
                case 1:
                    if (Starts[_start] != Kit.Get(MainForm.StartPageKey, "home")) { Kit.Set(MainForm.StartPageKey, Starts[_start]); Note("처음 열 화면", StartLabels[_start]); }
                    if (_upAuto != Updater.AutoCheck) { Kit.Set("update.auto", _upAuto); Note("업데이트 자동 확인", _upAuto ? "켬" : "끔"); }
                    if (_upInstall != Updater.AutoInstall) { Kit.Set("update.install", _upInstall); Note("창을 닫을 때 자동 설치", _upInstall ? "켬" : "끔"); }
                    return true;
                case 2:
                    if (_mode != (int)Kit.GetNum("ports.mode", 0)) { Kit.Set("ports.mode", _mode); Note("포트 보기", ModeLabels[_mode]); }
                    if (_auto != (int)Kit.GetNum("ports.auto", 0)) { Kit.Set("ports.auto", _auto); Note("자동 새로 고침", AutoLabels[_auto]); }
                    if (_rdns != Kit.GetBool("ports.rdns", true)) { Kit.Set("ports.rdns", _rdns); Note("주소 이름 찾기", _rdns ? "켬" : "끔"); }
                    return true;
                case 4:
                {
                    foreach (var l in PlainLabs)
                        if (_labs[l.key] != Labs.On(l.key)) { Labs.Set(l.key, _labs[l.key]); Kit.Log($"실험실 {l.key}: {(_labs[l.key] ? "켬" : "끔")}"); Note("🧪 " + l.title, _labs[l.key] ? "켬" : "끔"); }
                    // Windows 설정을 바꾸는 실험 기능: 실험실 페이지와 똑같은 경고 창 · 백업 · 되돌리기를 거침
                    foreach (var tw in Tweaks.All)
                    {
                        bool now = !MainForm.IsDemo && Tweaks.Applied(tw.Key);
                        if (_labs[tw.Key] == now) continue;
                        bool ok = _host != null && !MainForm.IsDemo && (_labs[tw.Key] ? _host.TweakOn(tw, this) : _host.TweakOff(tw, this));
                        if (!ok) { _labs[tw.Key] = now; Go(_step); return false; }   // 취소 · 실패: 스위치를 되돌리고 이 단계에 머묾
                        Note("🧪 " + tw.Title, _labs[tw.Key] ? "켬" : "끔");
                    }
                    return true;
                }
                default: return true;
            }
        }

        // ── 화면 ──
        static TSegment Seg(int sel, Action<int> set, params string[] items)
        {
            var s = new TSegment(items) { SelectedIndex = sel, Tag = items.Length };
            s.SelectedIndexChanged += (o, e) => set(s.SelectedIndex);
            return s;
        }
        TCombo ThemeCombo()
        {
            var c = new TCombo(280, Themes.Select(k => (object)I18n.T(Kit.ThemeLabel(k))).ToArray()) { SelectedIndex = _theme };
            c.SelectedIndexChanged += (o, e) => _theme = c.SelectedIndex;
            return c;
        }
        static TCheck Check(string text, bool on, Action<bool> set)
        {
            var c = new TCheck(text) { Checked = on };
            c.CheckedChanged += (o, e) => set(c.Checked);
            return c;
        }
        static Label Sub(string s) => KitForm.Sub(s);

        void Build(FlowLayoutPanel f)
        {
            var t = T.Cur;
            switch (_step)
            {
                case 0:
                {
                    KitForm.Header(f, "FireGuard 에 오신 것을 환영합니다", "몇 가지만 고르면 바로 쓸 수 있습니다. 지금 값이 골라져 있으니, 그대로 두려면 '다음'이나 '건너뛰기'를 누르세요.");
                    var c = new TCard(E("모양", "Appearance"), "화면 색과 언어");
                    KitForm.Row(c, "테마", ThemeCombo());
                    KitForm.Full(c, Sub("자동은 Windows 의 밝은/어두운 모드를 따라 심플 라이트 · 심플 다크로 바뀝니다."));
                    KitForm.Row(c, "언어", Seg(_lang, i => _lang = i, E("자동", "Auto"), "한국어", "English"));
                    KitForm.Full(c, Sub("자동은 Windows 언어를 따릅니다. 바꾸면 '다음'을 누를 때 창이 새 모양으로 다시 열립니다."));
                    f.Controls.Add(c);
                    break;
                }
                case 1:
                {
                    KitForm.Header(f, E("시작", "Startup"), "FireGuard 를 열 때와 새 버전에 관한 설정입니다.");
                    var c = new TCard("처음 열 화면", "창을 열면 바로 보일 화면");
                    KitForm.Row(c, "처음 열 화면", Seg(_start, i => _start = i, StartLabels));
                    f.Controls.Add(c);
                    f.Controls.Add(AutoStart.Card(this));
                    var a = new TCard("관리자 권한");
                    KitForm.Full(a, L.Text("FireGuard 는 방화벽과 규칙을 바꾸기 때문에 실행할 때마다 관리자 권한(UAC)을 묻습니다. 허용해야 실행됩니다.", true, 900));
                    f.Controls.Add(a);
                    var u = new TCard("업데이트", "GitHub 릴리스에서 새 버전을 확인합니다");
                    KitForm.Full(u, Check("자동으로 확인 (하루 한 번)", _upAuto, v => _upAuto = v));
                    KitForm.Full(u, Check("받아 둔 새 버전을 창을 닫을 때 자동 설치", _upInstall, v => _upInstall = v));
                    f.Controls.Add(u);
                    break;
                }
                case 2:
                {
                    KitForm.Header(f, "포트 · 프로그램 화면", "자주 바꾸는 보기 설정입니다. 포트 · 프로그램 화면 위쪽에서도 언제든 바꿀 수 있습니다.");
                    var c = new TCard(E("보기", "View"), "목록에 보일 줄");
                    for (int i = 0; i < ModeLabels.Length; i++)
                    {
                        int k = i;
                        var r = new TCheck(ModeLabels[i], true, "setup.mode") { Checked = _mode == i };
                        r.CheckedChanged += (o, e) => { if (r.Checked) _mode = k; };
                        KitForm.Full(c, r);
                    }
                    KitForm.Full(c, Sub("'받는 중'은 다른 기기의 접속을 기다리는 포트입니다. '다른 기기에서 접속 가능한 것만'은 모든 네트워크에서 받는(0.0.0.0 · ::) 포트만 보여 줍니다."));
                    f.Controls.Add(c);
                    var r2 = new TCard("새로 고침");
                    KitForm.Row(r2, "자동 새로 고침", Seg(_auto, i => _auto = i, AutoShown));
                    KitForm.Full(r2, Sub("켜면 정해진 시간마다 목록을 다시 읽고, 새로 생긴 연결은 강조색으로 보입니다."));
                    f.Controls.Add(r2);
                    var n = new TCard("주소 이름");
                    KitForm.Full(n, Check("주소 이름 찾기", _rdns, v => _rdns = v));
                    KitForm.Full(n, Sub("상대 주소의 이름(역방향 DNS)을 찾아 '원격 이름' 열에 보여 줍니다. 끄면 이름을 묻지 않습니다."));
                    f.Controls.Add(n);
                    break;
                }
                case 3: BuildNetwork(f); break;
                case 4:
                {
                    KitForm.Header(f, "실험실", "아직 다듬는 중인 기능입니다. 모두 기본으로 꺼져 있고, 나중에 '실험실' 페이지에서도 켜고 끌 수 있습니다.");
                    var w = new TCard("⚠ 실험 기능");
                    KitForm.Full(w, L.Text("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요.", false, 900));
                    f.Controls.Add(w);
                    var c = new TCard("🧪 실험 기능");
                    foreach (var l in PlainLabs)
                    {
                        var k = l.key;
                        KitForm.Full(c, Check("🧪 " + l.title, _labs[k], v => _labs[k] = v));
                        var d = Sub(l.desc); KitForm.Full(c, d); d.Margin = new Padding(T.Dpi(50), 0, 0, T.Dpi(6));
                    }
                    f.Controls.Add(c);
                    var s = new TCard("🧪 ⚙ Windows 설정을 바꾸는 실험 기능");
                    KitForm.Full(s, L.Color_("켜고 '다음'을 누르면 실험실 페이지와 똑같이, 바꿀 값 · 생길 수 있는 문제 · 되돌리는 법을 보여 주고 '이해했고 켭니다'를 눌러야 켜집니다.", t.Warn));
                    foreach (var tw in Tweaks.All)
                    {
                        var k = tw.Key;
                        KitForm.Full(s, Check("🧪 " + tw.Title, _labs[k], v => _labs[k] = v));
                        var d = Sub(tw.Desc); KitForm.Full(s, d); d.Margin = new Padding(T.Dpi(50), 0, 0, T.Dpi(6));
                    }
                    f.Controls.Add(s);
                    break;
                }
                default:
                {
                    KitForm.Header(f, "준비가 끝났습니다", "FireGuard 를 쓸 준비가 됐습니다. '시작하기'를 누르세요.");
                    var c = new TCard("이번에 바꾼 것");
                    if (Changes.Count == 0) KitForm.Full(c, L.Text("바꾼 것이 없습니다 — 지금 기본값 그대로 씁니다.", true, 900));
                    foreach (var ch in Changes) KitForm.Row(c, ch.what, L.Text(OnOff(ch.val)));
                    f.Controls.Add(c);
                    var h = new TCard("나중에 바꾸려면");
                    KitForm.Full(h, L.Text("모든 값은 설정에서 언제든 바꿀 수 있습니다. 이 안내는 설정 › '처음 설정 다시'로 다시 열 수 있습니다.", false, 900));
                    KitForm.Full(h, Sub("포트 보기는 포트 · 프로그램 화면 위쪽, 실험 기능은 실험실 페이지, 테마 · 언어 · 업데이트는 설정에 있습니다."));
                    f.Controls.Add(h);
                    break;
                }
            }
        }

        /// <summary>④ 네트워크 점검: 지금 방화벽 상태 · 열린 포트 (보기만, 바꾸는 것은 버튼을 누를 때만)</summary>
        void BuildNetwork(FlowLayoutPanel f)
        {
            var t = T.Cur;
            KitForm.Header(f, "네트워크 점검", "이 PC 의 방화벽 상태입니다. 여기서는 보기만 하며, 바꾸는 것은 버튼을 누를 때뿐입니다.");
            var pc = new TCard("방화벽 프로필", "네트워크 종류마다 방화벽이 켜져 있는지");
            try
            {
                var ps = MainForm.Profiles();
                foreach (var p in ps)
                {
                    string st = (p.Enabled ? I18n.T("켜짐") : I18n.T("꺼짐")) + " · " + I18n.T("들어오는 연결") + ": " + (p.InboundBlock ? I18n.T("차단") : I18n.T("허용"));
                    KitForm.Row(pc, I18n.T(p.Name) + (p.Current ? I18n.T("  · 지금 사용 중") : ""), p.Enabled ? L.Text(st) : L.Color_("⚠ " + st, t.Warn, true));
                }
                var off = ps.Where(p => !p.Enabled).ToList();
                if (off.Count == 0) KitForm.Full(pc, Sub("모든 프로필에서 방화벽이 켜져 있습니다."));
                else
                {
                    var on = new TButton("꺼진 프로필 모두 켜기", BtnKind.Primary, "");
                    on.Click += (s, e) =>
                    {
                        if (!Dialogs.Confirm(this, I18n.F("{0} 프로필의 방화벽을 켭니다. 다른 보안 프로그램(백신 · VPN)이 방화벽을 대신 맡고 있다면 켜지 않아도 됩니다.", string.Join(" · ", off.Select(p => I18n.T(p.Name)))), "켜기", "취소")) return;
                        if (!MainForm.CanEdit) { Dialogs.Error(this, "관리자 권한이 필요합니다. FireGuard 를 관리자 권한으로 다시 실행하세요."); return; }
                        try { if (!MainForm.IsDemo) NetNow.Changes.Commit(new ChangeSet { Title = I18n.T("방화벽 켜기") }.Do(off.Select(p => Change.Prof(p, true))), NowApps.Src); Note("방화벽", "꺼진 프로필을 켬"); }
                        catch (Exception ex) { Kit.Log("방화벽 켜기 실패: " + ex.GetBaseException().Message); Dialogs.Error(this, I18n.T("방화벽 켜기") + " — " + ex.GetBaseException().Message); }
                        Go(_step);
                    };
                    KitForm.Full(pc, L.Row(on, L.Text("다른 보안 프로그램(백신 · VPN)이 방화벽을 대신 맡고 있다면 그대로 두어도 됩니다.", true)));
                }
            }
            catch (Exception ex) { KitForm.Full(pc, Sub("방화벽 정보를 읽지 못했습니다: " + ex.Message)); }
            f.Controls.Add(pc);

            var oc = new TCard("다른 기기에서 접속할 수 있는 포트", "모든 네트워크에서 받는(0.0.0.0 · ::) 프로그램");
            try
            {
                var all = MainForm.PortList();
                var open = all.Where(x => x.Listening && x.AllInterfaces && x.Pid > 4 && x.LocalPort < 49152).GroupBy(x => x.Pid).Select(g => g.First()).ToList();
                if (open.Count == 0) KitForm.Full(oc, Sub("없습니다."));
                foreach (var x in open.Take(5))
                {
                    var ports = string.Join(", ", all.Where(y => y.Pid == x.Pid && y.Listening && y.AllInterfaces).Select(y => y.Proto.Replace("v6", "") + " " + y.LocalPort).Distinct().Take(6));
                    KitForm.Row(oc, x.Who, L.Text(ports));
                }
                if (open.Count > 5) KitForm.Full(oc, Sub(I18n.F("(외 {0}개)", open.Count - 5)));
                KitForm.Full(oc, Sub("모르는 프로그램이 있으면 '포트 · 프로그램' 화면에서 '이 프로그램 차단'으로 막을 수 있습니다."));
            }
            catch (Exception ex) { KitForm.Full(oc, Sub(ex.Message)); }
            f.Controls.Add(oc);

            var bc = new TCard("규칙 백업", "바꾸기 전에 지금 규칙을 파일로");
            var ex2 = new TButton("규칙 내보내기…", BtnKind.Normal, "");
            var res = L.Text("", true);
            ex2.Click += (s, e) =>
            {
                using (var d = new SaveFileDialog { Filter = "FireGuard JSON|*.json", FileName = "FireGuard-rules-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".json" })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { var rs = MainForm.Rules(); RuleIo.Save(d.FileName, rs); res.Text = I18n.F("규칙 {0}개를 저장했습니다: {1}", rs.Count, d.FileName); Note("규칙 백업", d.FileName); }
                    catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                }
            };
            KitForm.Full(bc, L.Text("지금 방화벽 규칙을 파일로 저장해 두면, 나중에 '방화벽 규칙 › 가져오기'로 다시 만들 수 있습니다.", false, 900));
            KitForm.Full(bc, L.Row(ex2, res));
            f.Controls.Add(bc);
        }

        void BuildFoot()
        {
            _foot.Controls.Clear();
            var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
            if (_step < Last)
            {
                var all = new TButton("모두 건너뛰기", BtnKind.Normal, "");
                all.Click += (s, e) => Close();
                left.Controls.Add(all);
            }
            left.Controls.Add(new Label { Text = I18n.T(_step < Last ? "Tab 이동 · Space 고르기 · Enter 다음 · Esc 닫기" : "Enter 시작하기"), AutoSize = true, ForeColor = T.Cur.SubText, Font = T.Cur.Small, BackColor = Color.Transparent, Margin = new Padding(T.Dpi(6), T.Dpi(9), 0, 0) });
            if (_step > 0) { var b = new TButton("‹ 이전", BtnKind.Normal, ""); b.Click += (s, e) => Prev(); right.Controls.Add(b); }
            if (_step < Last) { var b = new TButton("건너뛰기", BtnKind.Normal, ""); b.Click += (s, e) => Skip(); right.Controls.Add(b); }
            var n = new TButton(_step < Last ? "다음 ›" : "시작하기", BtnKind.Primary, ""); n.Click += (s, e) => Next(); n.Margin = Padding.Empty;
            right.Controls.Add(n);
            _foot.Controls.Add(left); _foot.Controls.Add(right);
        }

        void PaintStepper(object sender, PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int n = StepNames.Length, x0 = T.Dpi(28), w = (_stepper.Width - x0 * 2) / n, cy = T.Dpi(22), r = T.Dpi(11);
            using (var line = new Pen(t.Border, T.Dpi(2)))
                for (int i = 0; i < n - 1; i++) g.DrawLine(line, x0 + i * w + w / 2 + r + T.Dpi(4), cy, x0 + (i + 1) * w + w / 2 - r - T.Dpi(4), cy);
            for (int i = 0; i < n; i++)
            {
                int cx = x0 + i * w + w / 2;
                var rc = new Rectangle(cx - r, cy - r, r * 2, r * 2);
                bool cur = i == _step, done = i < _step;
                using (var b = new SolidBrush(cur || done ? t.Accent : t.Surface)) g.FillEllipse(b, rc);
                if (!cur && !done) using (var p = new Pen(t.Border)) g.DrawEllipse(p, rc);
                TextRenderer.DrawText(g, done ? "✓" : (i + 1).ToString(), t.Small, rc, cur || done ? t.AccentText : t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, E(StepNames[i], StepNamesEn[i]), cur ? t.Bold : t.Small, new Rectangle(cx - w / 2, cy + r + T.Dpi(4), w, T.Fh(20)), cur ? t.Text : t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        // ── 키보드: Tab 으로 옮겨 다니는 고리 (Now 공용 컨트롤은 포커스를 받지 않으므로 마법사가 직접 그림) ──
        readonly List<Control> _foc = new List<Control>();
        readonly HashSet<Control> _ringHooked = new HashSet<Control>();
        int _fi = -1;
        Control Focused_ => _fi >= 0 && _fi < _foc.Count ? _foc[_fi] : null;

        void CollectFocus()
        {
            _foc.Clear(); _fi = -1;
            void Walk(Control c) { foreach (Control k in c.Controls) { if (k is TCheck || k is TSegment || k is TCombo || k is TButton) { if (k.Enabled) _foc.Add(k); } else Walk(k); } }
            Walk(_page); Walk(_foot);
            foreach (var c in _foc)
                if (c.Parent != null && _ringHooked.Add(c.Parent)) { var par = c.Parent; par.Paint += (s, e) => PaintRing(par, e.Graphics); }
        }
        void PaintRing(Control parent, Graphics g)
        {
            var c = Focused_;
            if (c == null || c.Parent != parent || c.IsDisposed) return;
            var r = c.Bounds; r.Inflate(T.Dpi(2), T.Dpi(2));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(T.Cur.Accent, T.Dpi(2))) using (var path = Theme.RoundRect(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), T.Dpi(6))) g.DrawPath(p, path);
        }
        void MoveFocus(int d)
        {
            if (_foc.Count == 0) return;
            var old = Focused_;
            _fi = _fi < 0 ? (d > 0 ? 0 : _foc.Count - 1) : (_fi + d + _foc.Count) % _foc.Count;
            old?.Parent?.Invalidate();
            var c = Focused_;
            c.Parent?.Invalidate();
            if (_page is ScrollableControl sc && c.FindForm() == this && IsChildOf(c, _page)) sc.ScrollControlIntoView(c);
        }
        static bool IsChildOf(Control c, Control root) { for (var p = c.Parent; p != null; p = p.Parent) if (p == root) return true; return false; }

        /// <summary>키 하나 처리 (true = 처리함). 시험에서도 부름</summary>
        public bool Key(Keys k)
        {
            var c = Focused_;
            switch (k)
            {
                case Keys.Tab: MoveFocus(1); return true;
                case Keys.Shift | Keys.Tab: MoveFocus(-1); return true;
                case Keys.Escape: Close(); return true;
                case Keys.Back: case Keys.Alt | Keys.Left: Prev(); return true;
                case Keys.Space:
                    if (c is TCheck ck) { if (ck.Radio) ck.Checked = true; else ck.Checked = !ck.Checked; return true; }
                    if (c is TButton bt) { InvokeOnClick(bt, EventArgs.Empty); return true; }
                    if (c is TSegment sg) { sg.SelectedIndex = (sg.SelectedIndex + 1) % (int)sg.Tag; return true; }
                    if (c is TCombo cb) { cb.SelectedIndex = (cb.SelectedIndex + 1) % cb.Items.Count; return true; }
                    return true;
                case Keys.Left: case Keys.Right:
                    if (c is TSegment s2) { int n = (int)s2.Tag; s2.SelectedIndex = Math.Max(0, Math.Min(n - 1, s2.SelectedIndex + (k == Keys.Right ? 1 : -1))); return true; }
                    if (c is TCombo c2) { c2.SelectedIndex = Math.Max(0, Math.Min(c2.Items.Count - 1, c2.SelectedIndex + (k == Keys.Right ? 1 : -1))); return true; }
                    if (c is TCheck r2 && r2.Radio) { MoveFocus(k == Keys.Right ? 1 : -1); return true; }
                    return false;
                case Keys.Up: case Keys.Down:
                    if (c != null) { MoveFocus(k == Keys.Down ? 1 : -1); return true; }
                    return false;
                case Keys.Enter:
                    if (c is TButton b2) { InvokeOnClick(b2, EventArgs.Empty); return true; }
                    Next(); return true;
            }
            return false;
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => Key(keyData) || base.ProcessCmdKey(ref msg, keyData);
    }
}

namespace NetNow
{
    /// <summary>(개발 · 검수용) 마법사를 화면 밖에서 띄워 찍고 · 키보드로 끝까지 눌러 보는 시험. 포터블 사본에서만 쓸 것 (설정을 바꿈)</summary>
    static class SetupDev
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
        static readonly Point Away = new Point(-32000 + 2000, -32000 + 2000);

        static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(15); } }
        static void Shot(Form f, string path)
        {
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                using (var g = Graphics.FromImage(bmp)) { var h = g.GetHdc(); bool ok = PrintWindow(f.Handle, h, 2); g.ReleaseHdc(h); if (!ok) f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size)); }
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        static T Offscreen<T>(T f) where T : Form { f.StartPosition = FormStartPosition.Manual; f.Location = Away; f.ShowInTaskbar = false; return f; }

        /// <summary>NetNow.exe --shot-setup &lt;폴더&gt; [--en] : 단계마다 라이트 · 다크 PNG + 설정 페이지</summary>
        public static void Shots(string[] args)
        {
            string dir = args[1]; Directory.CreateDirectory(dir);
            DevShot.On = true;
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            I18n.Init(args.Contains("--en") ? "en" : "ko");
            string lang = args.Contains("--en") ? "en" : "ko";
            MainForm.Demo();
            string keep = Kit.Get("theme", "auto");
            try
            {
                foreach (var th in new[] { "light", "dark", "claude-light" })
                {
                    Kit.Set("theme", th); Kit.ApplyTheme();
                    for (int i = 0; i <= SetupWizard.Last; i++)
                        using (var w = Offscreen(new SetupWizard(null, i)))
                        {
                            w.Show(); Pump(500);
                            if (i == 2) { w.Key(Keys.Tab); w.Key(Keys.Tab); Pump(200); }   // 키보드 고리도 한 장에
                            Shot(w, Path.Combine(dir, $"setup-{i + 1}-{lang}-{th}.png"));
                            w.Close();
                        }
                    using (var f = Offscreen(new MainForm()))
                    {
                        f.Show(); Pump(500); f.ShowPage("settings"); Pump(500);
                        Shot(f, Path.Combine(dir, $"settings-{lang}-{th}.png"));
                        f.MarkRebuilding(); f.Close();
                    }
                }
            }
            finally { Kit.Set("theme", keep); }
        }

        /// <summary>NetNow.exe --selftest-setup &lt;결과.txt&gt; : 처음 실행 판정 · 아무것도 안 고르면 그대로 · 키보드로 고르고 저장 · Esc</summary>
        public static int SelfTest(string[] args)
        {
            var log = new System.Text.StringBuilder(); bool ok = true;
            void Check(bool c, string what) { log.AppendLine((c ? "PASS " : "FAIL ") + what); ok &= c; }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            DevShot.On = true;
            string setPath = Path.Combine(Kit.DataDir, "settings.json");
            try
            {
                log.AppendLine("data=" + Kit.DataDir + " portable=" + Kit.Portable);
                if (!Kit.Portable) { log.AppendLine("FAIL 포터블 사본에서만 (portable.txt) — 실제 설정을 바꾸지 않으려고 멈춤"); File.WriteAllText(args[1], log.ToString()); return 2; }
                bool existed = File.Exists(setPath);
                SetupWizard.CheckFirstRun();
                Check(SetupWizard.Fresh == !existed, $"first run detection (settings existed={existed}, fresh={SetupWizard.Fresh})");
                Check(SetupWizard.Pending == !existed, "pending only on a fresh data folder");
                if (existed) Check(Kit.GetBool(SetupWizard.DoneKey, false), "existing settings (update) → marked done, no wizard");
                I18n.Init(Kit.Get("lang", "auto")); Kit.ApplyTheme();
                MainForm.Demo();

                // 1) 아무것도 고르지 않고 Enter 로 끝까지 → 설정 파일이 그대로
                string Snap() => File.Exists(setPath) ? File.ReadAllText(setPath) : "";
                string before = Snap();
                using (var w = Offscreen(new SetupWizard(null, 0)))
                {
                    w.Show(); Pump(300);
                    for (int i = 0; i < 6 && !w.IsDisposed && w.Visible; i++) { w.Key(Keys.Enter); Pump(150); }
                    Check(w.Finished, "Enter ×6 reaches the end and 'Start' closes");
                }
                Check(Snap() == before, "no choices → settings unchanged");

                // 2) 키보드로 고르기: 테마 → 라이트 (Tab, →) → 다음 → 창을 다시 만들어야 함 (단계 2부터)
                using (var w = Offscreen(new SetupWizard(null, 0)))
                {
                    w.Show(); Pump(300);
                    string th0 = Kit.Get("theme", "auto");
                    w.Key(Keys.Tab); w.Key(Keys.Right); w.Key(Keys.Enter); Pump(150);
                    Check(Kit.Get("theme", "auto") == (th0 == "auto" ? "light" : th0 == "light" ? "dark" : "dark"), "Tab + → + Enter changes theme: " + Kit.Get("theme", "auto"));
                    Check(w.RebuildAt == 1, "theme change asks to rebuild and resume at step 2");
                    if (!w.IsDisposed) w.Close();
                }
                // 3) 단계 2 '건너뛰기' (Tab 으로 버튼까지 가서 Space) → 단계 3 에서 자동 새로 고침 2초 → 다음 → 저장됨
                using (var w = Offscreen(new SetupWizard(null, 1)))
                {
                    w.Show(); Pump(300);
                    w.Key(Keys.Tab); w.Key(Keys.Right);   // 처음 열 화면 → 포트 (고르기만)
                    w.Key(Keys.Shift | Keys.Tab); w.Key(Keys.Shift | Keys.Tab);   // 맨 끝에서 거꾸로: 다음 → 건너뛰기
                    w.Key(Keys.Space); Pump(150);
                    Check(w.Step == 2, "Skip button by keyboard → step 3");
                    Check(Kit.Get(MainForm.StartPageKey, "home") == "home", "skipped step is not saved (start page still home)");
                    for (int i = 0; i < 4; i++) w.Key(Keys.Tab);   // 라디오 3개 → 새로 고침 칸
                    w.Key(Keys.Right); w.Key(Keys.Enter); Pump(150);
                    Check((int)Kit.GetNum("ports.auto", 0) == 1, "auto refresh 2 s saved by keyboard");
                    Check(w.Step == 3, "→ step 4 (network check)");
                    w.Key(Keys.Enter); Pump(150);
                    Check(w.Step == 4, "→ step 5 (labs)");
                    w.Key(Keys.Tab); w.Key(Keys.Space); w.Key(Keys.Enter); Pump(150);
                    Check(Labs.On(Labs.ListenAlert), "first lab turned on by keyboard");
                    Check(w.Step == 5, "→ step 6 (end)");
                    w.Key(Keys.Back); Pump(100);
                    Check(w.Step == 4, "Backspace → previous step");
                    w.Key(Keys.Enter); w.Key(Keys.Enter); Pump(150);
                    Check(w.Finished, "Start closes the wizard");
                }
                // 4) 시스템을 바꾸는 실험 기능: 화면만 고르고 (host 없음) 다음 → 켜지지 않고 그 단계에 머묾
                using (var w = Offscreen(new SetupWizard(null, 4)))
                {
                    w.Show(); Pump(300);
                    for (int i = 0; i < 6; i++) w.Key(Keys.Tab);   // 실험 5개 다음 = 첫 시스템 튜닝
                    w.Key(Keys.Space); w.Key(Keys.Enter); Pump(150);
                    Check(w.Step == 4 && !Labs.On(Tweaks.All[0].Key), "system tweak is not applied without its warning (stays on step)");
                    w.Key(Keys.Escape); Pump(100);
                    Check(w.IsDisposed || !w.Visible, "Esc closes");
                }
                // 되돌리기 (포터블 시험 폴더라도 깨끗하게)
                Labs.Set(Labs.ListenAlert, false); Kit.Set("ports.auto", null); Kit.Set("theme", null);
            }
            catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); ok = false; }
            log.AppendLine(ok ? "ALL PASS" : "SOME FAILED");
            File.WriteAllText(args[1], log.ToString());
            return ok ? 0 : 1;
        }
    }
}
