// 🧪 실험실 2차 — 시스템 튜닝 (Windows 네트워크 설정을 바꿈) · 연결 품질 측정
// 시스템 튜닝은 바꾸기 '전에' 원래 값을 lab-backup.json 에 적어 두고, 끄거나 '모두 되돌리기'를 누르면 정확히 원래대로 돌린다.
// 앱을 지운 뒤를 위해 같은 내용의 lab-restore.reg 도 데이터 폴더에 둔다 (두 번 눌러 실행하면 원래 값으로).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;
using NowKit;

namespace NetNow
{
    /// <summary>바꿀 레지스트리 값 하나 (newValue: 지금 값(없으면 null) → 넣을 값)</summary>
    public sealed class RegTarget
    {
        public string Path, Name, Label = "";
        public RegistryValueKind Kind = RegistryValueKind.DWord;
        public Func<object, object> NewValue;
    }

    /// <summary>시스템 튜닝 한 가지</summary>
    public sealed class Tweak
    {
        public string Key, Title, Desc, Risk;
        public bool Reboot = true;
        public Func<List<RegTarget>> Targets;
    }

    public static class Tweaks
    {
        public const string LowLatency = "lowLatency", NoThrottle = "noThrottle", NicNoSleep = "nicNoSleep";

        /// <summary>시험용: 설정하면 HKLM 대신 HKCU\Software\NowTest\NetNow\HKLM\... 아래만 건드린다 (백업 파일도 따로)</summary>
        public static string TestRoot;

        const string Tcpip = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";
        const string NetClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
        const string MmProfile = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";

        /// <summary>시험용 가짜 어댑터 (TestRoot 일 때만)</summary>
        public static List<(string id, string name)> TestNics;

        /// <summary>켜져 있는 실제 유선 · 무선 어댑터 (가상 · 터널 · 루프백 제외)</summary>
        public static List<(string id, string name)> Nics()
        {
            if (TestRoot != null && TestNics != null) return TestNics;
            var list = new List<(string, string)>();
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    var t = n.NetworkInterfaceType;
                    if (t != NetworkInterfaceType.Ethernet && t != NetworkInterfaceType.Wireless80211 && t != NetworkInterfaceType.GigabitEthernet && t != NetworkInterfaceType.FastEthernetT) continue;
                    string d = (n.Description ?? "").ToLowerInvariant();
                    if (d.Contains("virtual") || d.Contains("hyper-v") || d.Contains("vpn") || d.Contains("tap-") || d.Contains("wintun") || d.Contains("loopback") || d.Contains("vmware") || d.Contains("virtualbox")) continue;
                    list.Add((n.Id, n.Name + " (" + n.Description + ")"));
                }
            }
            catch (Exception ex) { Kit.Log("어댑터 목록 실패: " + ex.Message); }
            return list;
        }

        public static readonly Tweak[] All =
        {
            new Tweak
            {
                Key = LowLatency, Title = "게임 · 원격 지연 줄이기 (Nagle 끄기)",
                Desc = "작은 패킷을 모았다 보내지 않고 바로 보내고, 받은 것도 바로 응답(ACK)하게 합니다. 온라인 게임 · 원격 데스크톱 · SSH 의 반응 지연이 줄 수 있습니다.",
                Risk = "작은 패킷이 많아져 아주 느린 회선에서 큰 파일 전송이 조금 느려지거나 CPU 사용이 조금 늘 수 있습니다. 효과는 프로그램마다 다릅니다.",
                Targets = () => Nics().SelectMany(n => new[]
                {
                    new RegTarget { Path = Tcpip + n.id, Name = "TcpAckFrequency", Label = n.name, NewValue = _ => 1 },
                    new RegTarget { Path = Tcpip + n.id, Name = "TCPNoDelay", Label = n.name, NewValue = _ => 1 },
                }).ToList(),
            },
            new Tweak
            {
                Key = NoThrottle, Title = "멀티미디어 재생 중 네트워크 제한 풀기",
                Desc = "Windows 는 음악 · 영상을 재생하는 동안 소리가 끊기지 않게 네트워크 처리량을 일부러 줄입니다(초당 패킷 제한). 이 제한을 풀어 재생 중 다운로드 · 게임 속도를 지킵니다.",
                Risk = "느린 PC 에서 큰 다운로드 중에 소리 · 영상이 끊길 수 있습니다. 그러면 끄세요.",
                Targets = () => new List<RegTarget> { new RegTarget { Path = MmProfile, Name = "NetworkThrottlingIndex", NewValue = _ => unchecked((int)0xFFFFFFFF) } },
            },
            new Tweak
            {
                Key = NicNoSleep, Title = "네트워크 어댑터 절전 끄기",
                Desc = "'전원을 절약하기 위해 컴퓨터가 이 장치를 끌 수 있음'을 꺼서, 한동안 쓰지 않거나 절전에서 깨어난 뒤 인터넷이 끊기거나 늦게 붙는 문제를 줄입니다.",
                Risk = "노트북은 배터리를 조금 더 씁니다. 어댑터 드라이버에 따라 효과가 없을 수 있습니다.",
                Targets = NicPowerTargets,
            },
        };

        public static Tweak Get(string key) => All.FirstOrDefault(t => t.Key == key);

        static List<RegTarget> NicPowerTargets()
        {
            var ids = Nics().ToDictionary(n => n.id, n => n.name, StringComparer.OrdinalIgnoreCase);
            var list = new List<RegTarget>();
            using (var cls = Open(NetClass, false))
            {
                if (cls == null) return list;
                foreach (var sub in cls.GetSubKeyNames().Where(s => s.Length == 4 && s.All(char.IsDigit)))
                    try
                    {
                        using (var k = cls.OpenSubKey(sub))
                        {
                            var id = k?.GetValue("NetCfgInstanceId") as string;
                            if (id != null && ids.TryGetValue(id, out var name))
                                list.Add(new RegTarget { Path = NetClass + "\\" + sub, Name = "PnPCapabilities", Label = name, NewValue = old => old is int o ? o | 0x18 : 0x18 });
                        }
                    }
                    catch { }   // 'Properties' 같은 읽을 수 없는 키
            }
            return list;
        }

        // ── 레지스트리 (HKLM, 64비트 보기) ──
        static string Real(string path) => TestRoot == null ? path : TestRoot + @"\HKLM\" + path;
        static RegistryKey Open(string path, bool write)
        {
            var root = TestRoot == null ? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64) : RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
            using (root) return root.OpenSubKey(Real(path), write);
        }

        static string Encode(object v, RegistryValueKind k)
        {
            switch (k)
            {
                case RegistryValueKind.DWord: return unchecked((uint)(int)v).ToString(CultureInfo.InvariantCulture);
                case RegistryValueKind.QWord: return unchecked((ulong)(long)v).ToString(CultureInfo.InvariantCulture);
                case RegistryValueKind.MultiString: return string.Join("\0", (string[])v);
                case RegistryValueKind.Binary: return Convert.ToBase64String((byte[])v);
                default: return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }
        static object Decode(string s, RegistryValueKind k)
        {
            switch (k)
            {
                case RegistryValueKind.DWord: return unchecked((int)uint.Parse(s, CultureInfo.InvariantCulture));
                case RegistryValueKind.QWord: return unchecked((long)ulong.Parse(s, CultureInfo.InvariantCulture));
                case RegistryValueKind.MultiString: return s.Length == 0 ? new string[0] : s.Split('\0');
                case RegistryValueKind.Binary: return Convert.FromBase64String(s);
                default: return s;
            }
        }

        // ── 백업 파일 ──
        static string BackupFile => System.IO.Path.Combine(Kit.DataDir, TestRoot == null ? "lab-backup.json" : "lab-backup-test.json");
        public static string RestoreRegFile => System.IO.Path.Combine(Kit.DataDir, TestRoot == null ? "lab-restore.reg" : "lab-restore-test.reg");
        static readonly object Gate = new object();

        static Dictionary<string, object> LoadBackup()
        {
            try { if (File.Exists(BackupFile)) return MiniJson.Obj(MiniJson.Parse(File.ReadAllText(BackupFile, Encoding.UTF8))) ?? new Dictionary<string, object>(); }
            catch (Exception ex) { Kit.Log("백업 파일 읽기 실패: " + ex.Message); }
            return new Dictionary<string, object>();
        }
        static void SaveBackup(Dictionary<string, object> b)
        {
            Directory.CreateDirectory(Kit.DataDir);
            var tmp = BackupFile + ".tmp";
            File.WriteAllText(tmp, MiniJson.Write(b), new UTF8Encoding(false));
            if (File.Exists(BackupFile)) File.Replace(tmp, BackupFile, null); else File.Move(tmp, BackupFile);
            WriteRestoreReg(b);
        }

        static List<Dictionary<string, object>> Entries(Dictionary<string, object> b, string key) =>
            (MiniJson.Arr(b.TryGetValue(key, out var v) ? v : null) ?? new List<object>()).OfType<Dictionary<string, object>>().ToList();

        /// <summary>이 튜닝이 지금 적용돼 있는지 (= 되돌릴 백업이 있는지)</summary>
        public static bool Applied(string key) { lock (Gate) return Entries(LoadBackup(), key).Count > 0; }
        public static int AppliedCount(string key) { lock (Gate) return Entries(LoadBackup(), key).Count; }
        /// <summary>되돌릴 것이 하나라도 있는지 (시스템 튜닝 · 감사 정책)</summary>
        public static bool AnyBackup() { lock (Gate) return LoadBackup().Count > 0; }

        /// <summary>바뀔 값 미리 보기: (경로\이름, 설명, 지금 값, 새 값)</summary>
        public static List<(string where, string label, string now, string next)> Preview(Tweak t)
        {
            var list = new List<(string, string, string, string)>();
            foreach (var x in t.Targets())
            {
                object cur = null;
                try { using (var k = Open(x.Path, false)) cur = k?.GetValue(x.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); } catch { }
                var nv = x.NewValue(cur);
                list.Add(("HKLM\\" + x.Path + "\\" + x.Name, x.Label, cur == null ? I18n.T("(없음)") : Show(cur), Show(nv)));
            }
            return list;
        }
        static string Show(object v) => v is int i ? "0x" + unchecked((uint)i).ToString("X") + " (" + unchecked((uint)i) + ")" : Convert.ToString(v, CultureInfo.InvariantCulture);

        /// <summary>적용: 원래 값을 먼저 백업 파일에 적고 나서 바꾼다. 이미 백업이 있는 값은 백업을 덮어쓰지 않는다 (처음 원래 값 유지). 바꾼 수</summary>
        public static int Apply(Tweak t)
        {
            lock (Gate)
            {
                var targets = t.Targets();
                if (targets.Count == 0) throw new InvalidOperationException(I18n.T("바꿀 대상이 없습니다 (켜져 있는 유선 · 무선 어댑터가 없음)"));
                var b = LoadBackup();
                var ent = Entries(b, t.Key);
                var plan = new List<(RegTarget x, object nv)>();
                foreach (var x in targets)
                {
                    using (var k = Open(x.Path, false))
                    {
                        if (k == null) { Kit.Log("튜닝 건너뜀 (키 없음): " + x.Path); continue; }
                        bool known = ent.Any(e => Same(e, x));
                        object cur = k.GetValue(x.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (!known)
                        {
                            var kind = cur == null ? x.Kind : k.GetValueKind(x.Name);
                            ent.Add(MiniJson.O("path", x.Path, "name", x.Name, "existed", cur != null, "kind", kind.ToString(), "old", cur == null ? "" : Encode(cur, kind)));
                        }
                        plan.Add((x, x.NewValue(cur)));
                    }
                }
                if (plan.Count == 0) throw new InvalidOperationException(I18n.T("바꿀 레지스트리 키가 없습니다"));
                b[t.Key] = ent.Cast<object>().ToList();
                SaveBackup(b);                                   // ← 먼저 백업
                foreach (var (x, nv) in plan)
                    using (var k = Open(x.Path, true)) { k.SetValue(x.Name, nv, x.Kind); Kit.Log($"튜닝 {t.Key}: HKLM\\{x.Path}\\{x.Name} = {Show(nv)}"); }
                return plan.Count;
            }
        }

        static bool Same(Dictionary<string, object> e, RegTarget x) =>
            string.Equals(MiniJson.Str(e, "path"), x.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(MiniJson.Str(e, "name"), x.Name, StringComparison.OrdinalIgnoreCase);

        /// <summary>이 튜닝이 바꾸는 값인가. 백업 파일은 일반 프로그램도 고칠 수 있으므로, 관리자 권한으로 아무 레지스트리 값이나 쓰게 되지 않도록 정해진 자리만 받음</summary>
        internal static bool Known(string key, string path, string name)
        {
            const string Guid = @"\{[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}\}";
            bool P(string re) => System.Text.RegularExpressions.Regex.IsMatch(path ?? "", "^" + re + "\\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            bool N(params string[] n) => n.Contains(name, StringComparer.OrdinalIgnoreCase);
            string E(string s) => System.Text.RegularExpressions.Regex.Escape(s);
            return key == LowLatency ? P(E(Tcpip) + Guid) && N("TcpAckFrequency", "TCPNoDelay") : key == NoThrottle ? P(E(MmProfile)) && N("NetworkThrottlingIndex") : key == NicNoSleep && P(E(NetClass) + @"\\[0-9]{4}") && N("PnPCapabilities");
        }

        /// <summary>되돌리기: 백업에 적힌 값을 정확히 원래대로 (없던 값은 지움). 실패한 항목은 백업에 남겨 다시 시도할 수 있게. 오류 목록</summary>
        public static List<string> Revert(string key)
        {
            var errs = new List<string>();
            lock (Gate)
            {
                var b = LoadBackup();
                var left = new List<object>();
                foreach (var e in Entries(b, key))
                {
                    string path = MiniJson.Str(e, "path"), name = MiniJson.Str(e, "name");
                    if (!Known(key, path, name)) { Kit.Log("되돌리기: 이 튜닝의 값이 아니라 건드리지 않음 " + path + "\\" + name); continue; }
                    try
                    {
                        using (var k = Open(path, true))
                        {
                            if (k == null) { Kit.Log("되돌리기: 키가 없어 건너뜀 " + path); continue; }   // 어댑터가 사라짐 → 되돌릴 것 없음
                            if (MiniJson.Bool(e, false, "existed"))
                            {
                                var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), MiniJson.Str(e, "kind"));
                                k.SetValue(name, Decode(MiniJson.Str(e, "old") ?? "", kind), kind);
                            }
                            else k.DeleteValue(name, false);
                            Kit.Log($"튜닝 되돌림 {key}: HKLM\\{path}\\{name}");
                        }
                    }
                    catch (Exception ex) { errs.Add(path + "\\" + name + " — " + ex.Message); left.Add(e); }
                }
                if (left.Count > 0) b[key] = left; else b.Remove(key);
                SaveBackup(b);
            }
            return errs;
        }

        // ── 감사 정책 (1.1.0 '차단된 연결 보기'의 Windows 기록 켜기) 도 원래 상태를 적어 두고 '모두 되돌리기'에서 돌린다 ──
        public static void NoteAuditOn(bool wasOn)
        {
            lock (Gate) { var b = LoadBackup(); if (!b.ContainsKey("_audit")) { b["_audit"] = MiniJson.O("wasOn", wasOn); SaveBackup(b); } }
        }
        public static void ForgetAudit() { lock (Gate) { var b = LoadBackup(); if (b.Remove("_audit")) SaveBackup(b); } }

        /// <summary>모두 되돌리기: 모든 시스템 튜닝 · 감사 정책을 원래대로. 오류 목록</summary>
        public static List<string> RevertAll()
        {
            var errs = new List<string>();
            foreach (var t in All) errs.AddRange(Revert(t.Key));
            Dictionary<string, object> b; lock (Gate) b = LoadBackup();
            if (b.TryGetValue("_audit", out var a) && !MiniJson.Bool(a, true, "wasOn") && TestRoot == null)
            {
                if (BlockedLog.SetAudit(false)) ForgetAudit(); else errs.Add(I18n.T("감사 정책을 바꾸지 못했습니다."));
            }
            else ForgetAudit();
            return errs;
        }

        /// <summary>앱을 지운 뒤에도 쓸 수 있는 되돌리기 .reg (백업이 비면 지움)</summary>
        static void WriteRestoreReg(Dictionary<string, object> b)
        {
            var all = All.SelectMany(t => Entries(b, t.Key)).ToList();
            if (all.Count == 0) { try { File.Delete(RestoreRegFile); } catch { } return; }
            var sb = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n; FireGuard 실험실 — 원래 값으로 되돌리기 (FireGuard restore original values)\r\n");
            string hive = TestRoot == null ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER\\" + TestRoot + "\\HKLM";
            foreach (var g in all.GroupBy(e => MiniJson.Str(e, "path"), StringComparer.OrdinalIgnoreCase))
            {
                sb.Append("\r\n[").Append(hive).Append('\\').Append(g.Key).Append("]\r\n");
                foreach (var e in g)
                {
                    sb.Append('"').Append(Esc(MiniJson.Str(e, "name"))).Append("\"=");
                    if (!MiniJson.Bool(e, false, "existed")) { sb.Append("-\r\n"); continue; }
                    var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), MiniJson.Str(e, "kind"));
                    var v = Decode(MiniJson.Str(e, "old") ?? "", kind);
                    switch (kind)
                    {
                        case RegistryValueKind.DWord: sb.Append("dword:").Append(unchecked((uint)(int)v).ToString("x8")); break;
                        case RegistryValueKind.String: sb.Append('"').Append(Esc((string)v)).Append('"'); break;
                        case RegistryValueKind.QWord: sb.Append("hex(b):").Append(Hex(BitConverter.GetBytes((long)v))); break;
                        case RegistryValueKind.ExpandString: sb.Append("hex(2):").Append(Hex(Encoding.Unicode.GetBytes((string)v + "\0"))); break;
                        case RegistryValueKind.MultiString: sb.Append("hex(7):").Append(Hex(Encoding.Unicode.GetBytes(string.Concat(((string[])v).Select(s => s + "\0")) + "\0"))); break;
                        default: sb.Append("hex:").Append(Hex((byte[])v)); break;
                    }
                    sb.Append("\r\n");
                }
            }
            File.WriteAllText(RestoreRegFile, sb.ToString(), Encoding.Unicode);
        }
        static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        static string Hex(byte[] b) => string.Join(",", b.Select(x => x.ToString("x2")));

        // ── 시험 (임시 키 HKCU\Software\NowTest\NetNow 에서만, 끝나면 지움) ──
        public static int SelfTest(Action<string> w)
        {
            bool ok = true;
            void Check(bool c, string what) { w((c ? "PASS " : "FAIL ") + what); ok &= c; }
            const string root = @"Software\NowTest\FireGuard";
            TestRoot = root;
            var fake = "{00000000-0000-4000-8000-00000000AB01}";
            TestNics = new List<(string, string)> { (fake, "Test NIC") };
            try
            {
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default))
                {
                    hk.DeleteSubKeyTree(root, false);
                    using (var k = hk.CreateSubKey(root + @"\HKLM\" + Tcpip + fake)) k.SetValue("TCPNoDelay", 0, RegistryValueKind.DWord);   // 하나는 원래 있던 값, 하나는 없던 값
                    using (var k = hk.CreateSubKey(root + @"\HKLM\" + MmProfile)) k.SetValue("NetworkThrottlingIndex", 10, RegistryValueKind.DWord);
                    using (var k = hk.CreateSubKey(root + @"\HKLM\" + NetClass + @"\0007")) { k.SetValue("NetCfgInstanceId", fake); k.SetValue("PnPCapabilities", 0x100, RegistryValueKind.DWord); }
                    using (var k = hk.CreateSubKey(root + @"\HKLM\" + NetClass + @"\0003")) k.SetValue("NetCfgInstanceId", "{other}");
                }
                try { File.Delete(BackupFile); } catch { }
                RegistryKey K(string p) => Open(p, false);

                Check(Apply(Get(LowLatency)) == 2, "lowLatency apply (2 values)");
                using (var k = K(Tcpip + fake)) Check((int)k.GetValue("TcpAckFrequency") == 1 && (int)k.GetValue("TCPNoDelay") == 1, "lowLatency values set");
                Check(Applied(LowLatency) && File.Exists(RestoreRegFile), "backup + restore .reg written");
                Apply(Get(LowLatency));   // 두 번 켜도 원래 값 백업이 덮이지 않아야 함
                Check(AppliedCount(LowLatency) == 2, "re-apply keeps original backup");
                Check(Apply(Get(NoThrottle)) == 1, "noThrottle apply");
                using (var k = K(MmProfile)) Check(unchecked((uint)(int)k.GetValue("NetworkThrottlingIndex")) == 0xFFFFFFFF, "noThrottle = 0xFFFFFFFF");
                Check(Apply(Get(NicNoSleep)) == 1, "nicNoSleep apply (only matching adapter)");
                using (var k = K(NetClass + @"\0007")) Check((int)k.GetValue("PnPCapabilities") == (0x100 | 0x18), "PnPCapabilities = old | 0x18");
                using (var k = K(NetClass + @"\0003")) Check(k.GetValue("PnPCapabilities") == null, "other adapter untouched");
                var reg = File.ReadAllText(RestoreRegFile, Encoding.Unicode);
                Check(reg.Contains("\"TcpAckFrequency\"=-") && reg.Contains("\"TCPNoDelay\"=dword:00000000") && reg.Contains("\"NetworkThrottlingIndex\"=dword:0000000a") && reg.Contains("\"PnPCapabilities\"=dword:00000100"), ".reg has exact originals");
                // .reg 를 실제로 가져와 보기 (시험 키는 HKCU 라 관리자 필요 없음) → 원래 값으로 돌아와야 함
                Check(Kit.Run("reg.exe", "import " + Kit.Quote(RestoreRegFile), out _, 15000) == 0, "reg import of restore file");
                using (var k = K(Tcpip + fake)) Check(k.GetValue("TcpAckFrequency") == null && (int)k.GetValue("TCPNoDelay") == 0, ".reg restores lowLatency");
                using (var k = K(MmProfile)) Check((int)k.GetValue("NetworkThrottlingIndex") == 10, ".reg restores noThrottle");
                using (var k = K(NetClass + @"\0007")) Check((int)k.GetValue("PnPCapabilities") == 0x100, ".reg restores PnPCapabilities");

                Check(Known(LowLatency, Tcpip + fake, "TCPNoDelay") && Known(NicNoSleep, NetClass + @"\0007", "PnPCapabilities") && Known(NoThrottle, MmProfile, "NetworkThrottlingIndex"), "known values accepted");
                Check(!Known(LowLatency, @"SYSTEM\CurrentControlSet\Services\evil", "ImagePath") && !Known(LowLatency, Tcpip + fake, "ImagePath") && !Known(LowLatency, Tcpip + fake + @"\..\x", "TCPNoDelay") && !Known(NicNoSleep, MmProfile, "NetworkThrottlingIndex") && !Known("x", MmProfile, "NetworkThrottlingIndex") && !Known(NoThrottle, MmProfile + "\n", "NetworkThrottlingIndex"), "foreign registry paths in the backup file refused");
                Check(Revert(LowLatency).Count == 0, "lowLatency revert");
                using (var k = K(Tcpip + fake)) Check(k.GetValue("TcpAckFrequency") == null && (int)k.GetValue("TCPNoDelay") == 0, "lowLatency exact restore (deleted / back to 0)");
                Check(!Applied(LowLatency) && Applied(NoThrottle), "other tweak still applied");
                Check(RevertAll().Count == 0, "revert all");
                using (var k = K(MmProfile)) Check((int)k.GetValue("NetworkThrottlingIndex") == 10, "noThrottle restored to 10");
                using (var k = K(NetClass + @"\0007")) Check((int)k.GetValue("PnPCapabilities") == 0x100, "PnPCapabilities restored to 0x100");
                Check(!AnyBackup() && !File.Exists(RestoreRegFile), "backup empty, .reg removed");
            }
            catch (Exception ex) { w("FAIL exception: " + ex); ok = false; }
            finally
            {
                try { using (var hk = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default)) { hk.DeleteSubKeyTree(root, false); using (var p = hk.OpenSubKey(@"Software\NowTest", true)) if (p != null && p.SubKeyCount == 0 && p.ValueCount == 0) hk.DeleteSubKey(@"Software\NowTest", false); } } catch { }
                try { File.Delete(BackupFile); File.Delete(RestoreRegFile); } catch { }
                TestRoot = null; TestNics = null;
            }
            w("test key removed: " + (RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default).OpenSubKey(root) == null));
            return ok ? 0 : 1;
        }
    }

    /// <summary>🧪 연결 품질 측정: ping 여러 번 → 최소 · 평균 · 최대 · 흔들림(지터) · 손실</summary>
    public static class Quality
    {
        public sealed class Result
        {
            public string Host; public DateTime Time; public int Sent, Lost; public double Min, Avg, Max, Jitter;
            public string Text => Lost == Sent ? I18n.F("{0}: 응답 없음 ({1}번 모두 손실)", Host, Sent)
                : I18n.F("{0}: 평균 {1:0.#} ms · 최소 {2:0.#} · 최대 {3:0.#} · 흔들림 {4:0.#} ms · 손실 {5:0.#}%", Host, Avg, Min, Max, Jitter, 100.0 * Lost / Sent);
        }

        /// <summary>기본 게이트웨이 (공유기) 주소</summary>
        public static string Gateway()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))?.ToString() ?? "";
            }
            catch { return ""; }
        }

        public static async Task<Result> Measure(string host, int count, Action<int> progress)
        {
            var times = new List<double>();
            int lost = 0;
            using (var p = new Ping())
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var r = await p.SendPingAsync(host, 2000);
                        if (r.Status == IPStatus.Success) times.Add(r.RoundtripTime); else lost++;
                    }
                    catch (PingException ex) when (i == 0) { throw new InvalidOperationException(ex.GetBaseException().Message); }
                    catch { lost++; }
                    progress?.Invoke(i + 1);
                    await Task.Delay(200);
                }
            var res = new Result { Host = host, Time = DateTime.Now, Sent = count, Lost = lost };
            if (times.Count > 0)
            {
                res.Min = times.Min(); res.Max = times.Max(); res.Avg = times.Average();
                res.Jitter = times.Count > 1 ? times.Zip(times.Skip(1), (a, b) => Math.Abs(a - b)).Average() : 0;
            }
            return res;
        }
    }
}
