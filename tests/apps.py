# Now 앱 포트 시험: 가짜 앱(127.0.0.1 만 받는 작은 프로그램)과 가짜 방화벽(NETNOW_SIM)으로 'fireguard apps' 를 끝까지 돌려 봄
#   python tests/apps.py <NetNow.exe 가 있는 폴더> [작업 폴더]
# 진짜 방화벽 규칙 · 이 PC 의 설정은 바꾸지 않는다. NetNow 는 작업 폴더에 복사한 포터블로 돌린다 (설정 파일도 거기에).
import json, os, shutil, socket, subprocess, sys, tempfile, time
SRC = r'''
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Threading;
[assembly: AssemblyCompany("@COMPANY@")] [assembly: AssemblyProduct("@NAME@")] [assembly: AssemblyInformationalVersion("1.2.3")]
static class P {
  static string Dir = AppDomain.CurrentDomain.BaseDirectory, Ctl = Path.Combine(Dir, "ctl.txt"), Exe = Process.GetCurrentProcess().MainModule.FileName;
  static int Main(string[] a) {
    if (a.Length == 3 && a[0] == "set") { if (a[2] == "7") return 5; File.WriteAllText(Ctl, a[2]); return 0; }
    if (a.Length == 1 && a[0] == "stop") { File.WriteAllText(Ctl, "stop"); return 0; }
    // run <포트> <알림 파일 ('-' = 쓰지 않음)>
    int port = int.Parse(a[1]); TcpListener l = Open(port); Say(a[2], port); var keep = new List<TcpClient>();
    var end = DateTime.Now.AddMinutes(3);
    while (DateTime.Now < end) {
      if (l != null) while (l.Pending()) keep.Add(l.AcceptTcpClient());
      if (File.Exists(Ctl)) { string c = File.ReadAllText(Ctl); File.Delete(Ctl); if (l != null) l.Stop(); if (c == "stop") return 0; port = int.Parse(c); l = Open(port); Say(a[2], port); }
      Thread.Sleep(50);
    }
    return 0;
  }
  static TcpListener Open(int port) { try { var l = new TcpListener(IPAddress.Loopback, port); l.ExclusiveAddressUse = true; l.Start(); return l; } catch { return null; } }
  static void Say(string file, int port) {
    if (file == "-") return;
    string id = Path.GetFileNameWithoutExtension(file);
    File.WriteAllText(file, "{\"v\":1,\"id\":\"" + id + "\",\"name\":\"" + id + "\",\"pid\":" + Process.GetCurrentProcess().Id + ",\"exe\":\"" + Exe.Replace("\\", "\\\\") + "\",\"setPort\":\"set port {port}\",\"stop\":\"stop\",\"ports\":[{\"port\":" + port + ",\"purpose\":\"웹 화면\",\"purposeEn\":\"Web page\",\"web\":{\"path\":\"/ui\",\"title\":\"t\"}}]}");
  }
}
'''
bad = 0
def ok(c, what, extra=''):
    global bad; bad += not c; print(('PASS ' if c else 'FAIL ') + what + ('' if c else '  ' + str(extra)[:600]))
def free():
    with socket.socket() as s: s.bind(('127.0.0.1', 0)); return s.getsockname()[1]
def low():   # 임시 포트 범위 밖의 빈 포트
    for p in range(21000 + os.getpid() % 5000, 40000):
        with socket.socket() as s:
            try: s.bind(('127.0.0.1', p)); return p
            except OSError: pass

root = os.path.realpath(sys.argv[2] if len(sys.argv) > 2 else tempfile.mkdtemp(prefix='netnow-apps-'))
if os.path.isdir(root) and os.listdir(root) and not {'sim', 'netnow'} <= set(os.listdir(root)): sys.exit('작업 폴더가 비어 있지 않습니다: ' + root)   # 남의 폴더를 지우지 않게
shutil.rmtree(root, ignore_errors=True); os.makedirs(root, exist_ok=True)
nn = os.path.join(root, 'netnow'); shutil.copytree(sys.argv[1], nn, ignore=shutil.ignore_patterns('data')); open(os.path.join(nn, 'portable.txt'), 'w').close()
sim = os.path.join(root, 'sim'); os.makedirs(os.path.join(sim, 'ports'))
csc = os.path.join(os.environ['WINDIR'], r'Microsoft.NET\Framework64\v4.0.30319\csc.exe')
def build(name, company='NAMU.LABS'):
    d = os.path.join(sim, name); os.makedirs(d); cs = os.path.join(root, name + '.cs'); exe = os.path.join(d, name + '.exe')
    open(cs, 'w', encoding='utf-8-sig').write(SRC.replace('@COMPANY@', company).replace('@NAME@', name))
    subprocess.run([csc, '/nologo', '/target:winexe', '/out:' + exe, cs], check=True, stdout=subprocess.DEVNULL, creationflags=0x08000000); return exe
alpha, beta, gamma, other = build('Alpha'), build('Beta'), build('Gamma'), build('Stranger', 'Someone')
J = lambda f, o: json.dump(o, open(os.path.join(sim, f), 'w', encoding='utf-8'), ensure_ascii=False)
J('apps.json', [{'name': n, 'dir': os.path.dirname(e), 'exe': e, 'version': '1.0'} for n, e in (('Alpha', alpha), ('Beta', beta))])
J('pc.json', {'lan': '192.168.0.10', 'profile': 2, 'reserved': [[7000, 7100]]})
env = dict(os.environ, NETNOW_SIM=sim)
def cli(*a, js=True):
    r = subprocess.run([os.path.join(nn, 'FireGuard.exe'), 'apps', *map(str, a)] + (['--json'] if js else []), env=env, capture_output=True, creationflags=0x08000000, timeout=60)
    out = r.stdout.decode('utf-8', 'replace').strip()
    try: return r.returncode, json.loads(out) if js and out else out, r.stderr.decode('utf-8', 'replace')
    except ValueError: return r.returncode, out, r.stderr.decode('utf-8', 'replace')
procs = []
def run(exe, port, file): p = subprocess.Popen([exe, 'run', str(port), file], creationflags=0x08000000); procs.append(p); return p
def rules(): f = os.path.join(sim, 'firewall.json'); return json.load(open(f, encoding='utf-8'))['rules'] if os.path.exists(f) else []
def app(l, i): return next((x for x in l['apps'] if x['id'] == i), None)
def note(n): return os.path.join(sim, 'ports', n + '.json')
def until(f, sec=8):
    e = time.time() + sec
    while time.time() < e:
        if f(): return True
        time.sleep(.1)
    return False
def listens(port):
    try: socket.create_connection(('127.0.0.1', port), .5).close(); return True
    except OSError: return False
try:
    p1, p2 = low(), None
    a = run(alpha, p1, note('alpha')); until(lambda: listens(p1) and os.path.exists(note('alpha')))
    p2 = low(); g = run(gamma, p2, '-'); until(lambda: listens(p2))
    c, l, e = cli()
    x = app(l, 'alpha')
    ok(c == 0 and x and x['installed'] and x['running'] and [q['port'] for q in x['ports']] == [p1], 'installed app and its real port are found', (c, l, e))
    ok(x['ports'][0]['url'] == f'http://127.0.0.1:{p1}/ui' and x['ports'][0]['purpose'] and x['ports'][0]['canSetPort'] and x['ports'][0]['canStop'], 'purpose, web address and commands from the port file', x)
    ok(app(l, 'gamma') and not app(l, 'gamma')['installed'] and app(l, 'gamma')['ports'][0]['purpose'] == '', 'portable app is found by its publisher, without a port file', l)
    ok(not app(l, 'beta')['running'], 'stopped app is listed', l)
    ok({x['id'] for x in l['apps']} == {'alpha', 'beta', 'gamma'}, 'nothing else is listed', [x['id'] for x in l['apps']])
    s = socket.create_connection(('127.0.0.1', p1)); time.sleep(.2); c, l, e = cli('show', 'alpha'); ok(any(q['from'] == 'pc' for q in l['ports'][0]['clients']), 'who is connected', l); s.close()
    # 거짓 알림
    d = json.load(open(note('alpha'), encoding='utf-8'))
    J('ports/fake.json', dict(d, id='fake', pid=os.getpid())); J('ports/fake2.json', dict(d, id='fake2', exe=other)); J('ports/fake3.json', dict(d, id='fake3', pid=99999999))
    c, l, e = cli(); ok({x['id'] for x in l['apps']} == {'alpha', 'beta', 'gamma'} and len(app(l, 'alpha')['ports']) == 1, 'false port files change nothing', l)
    for f in ('fake', 'fake2', 'fake3'): os.remove(note(f))
    # 규칙
    c, o, e = cli('allow', 'alpha', '--dry-run'); ok(c == 0 and o['changed'] == 0 and not rules(), 'dry run writes nothing', o)
    c, o, e = cli('allow', 'alpha', '--from', 'any'); ok(c == 1 and not rules(), 'opening to the internet needs --yes', (c, o, e))
    c, o, e = cli('allow', 'alpha'); r = rules(); ok(c == 0 and len(r) == 1 and r[0]['remoteAddresses'] == 'LocalSubnet' and r[0]['profiles'] == 2 and r[0]['localPorts'] == str(p1) and r[0]['program'] == alpha, 'allow = same network, private profile, this program and port', r)
    c, o, e = cli('block', 'alpha', '--port', p1); r = rules(); ok(c == 0 and len(r) == 1 and r[0]['action'] == 'block', 'block replaces it', r)
    c, o, e = cli('allow', 'alpha', '--port', 1); ok(c == 1, 'unknown port is refused')
    # 포트 바꾸기
    cli('allow', 'alpha'); n = low()
    c, o, e = cli('setport', 'alpha', 7050); ok(c == 1 and '7050' in o['error'], 'reserved port is refused', o)
    c, o, e = cli('setport', 'alpha', p2); ok(c == 1 and 'Gamma' in o['error'], 'port of another app is refused', o)
    c, o, e = cli('setport', 'alpha', 7); ok(c == 1 and '5' in o['error'], 'refusal of the app is reported', o)
    c, o, e = cli('setport', 'alpha', n); r = rules(); ok(c == 0 and listens(n) and not listens(p1) and len(r) == 1 and r[0]['localPorts'] == str(n), 'port is changed by the app and the rule moves along', (c, o, r))
    c, o, e = cli('setport', 'gamma', low()); ok(c == 1, 'app without the command says so', o)
    # 충돌
    st = run(other, low(), '-'); time.sleep(.3); c, o, e = cli('conflicts'); ok(c == 0 and o == [], 'no conflict', o)
    sp = low(); st2 = run(other, sp, '-'); until(lambda: listens(sp)); b = run(beta, sp, note('beta')); until(lambda: os.path.exists(note('beta')))
    c, o, e = cli('conflicts'); ok(c == 3 and len(o) == 1 and o[0]['kind'] == 'taken' and o[0]['app'] == 'beta' and o[0]['port'] == sp and o[0]['freePort'] > sp, 'an app that could not open its port is a conflict with a free port to use', (c, o))
    n2 = o[0]['freePort']; c, o, e = cli('setport', 'beta', n2); ok(c == 0 and listens(n2) and cli('conflicts')[1] == [], 'the conflict is solved with the free port', o)
    # 접속 확인
    c, o, e = cli('check', 'alpha'); ok(c == 0 and [t['ok'] for t in o[0]['steps']][:2] == [True, True] and o[0]['steps'][-1]['ok'] is False, 'check: open here, not from other devices', o)
    # 멈추기 · 되돌리기 · 남은 규칙
    c, o, e = cli('stop', 'alpha'); ok(c == 0 and not listens(n), 'app stops on request', o)
    c, o, e = cli('reset', 'alpha'); ok(c == 0 and rules() == [], 'reset removes the rules made here', rules())
    cli('allow', 'gamma'); g.kill(); g.wait(); time.sleep(.3); shutil.rmtree(os.path.dirname(gamma))
    c, o, e = cli('leftovers'); ok(len(o) == 1 and o[0]['sure'], 'rule of a removed app is found', o)
    c, o, e = cli('leftovers', '--remove'); ok(c == 0 and rules() == [], 'and removed', rules())
    c, o, e = cli('nonsense'); ok(c == 2, 'unknown command')
    c, o, e = cli(js=False); ok(c == 0 and 'Alpha' in o, 'text output', o)
finally:
    for p in procs:
        if p.poll() is None: p.kill()
print('ALL PASS' if not bad else f'{bad} FAILED'); sys.exit(bool(bad))
