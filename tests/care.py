# 바꾸기 · 되돌리기 · 잠깐만 허용 · 상황 묶음 · 오늘 · 되감기 · 연습을 진짜 FireGuard.exe 로 끝까지 (가짜 방화벽 NETNOW_SIM, 창은 보이지 않는 데스크톱)
#   python tests/care.py <FireGuard.exe 가 있는 폴더>
# 진짜 방화벽 규칙 · 작업 스케줄러 · 레지스트리는 건드리지 않는다.
import ctypes as C, datetime as D, json, os, shutil, subprocess, sys, tempfile, time
from ctypes import wintypes as W
bad = 0
def ok(c, what, extra=''):
    global bad; bad += not c; print(('PASS ' if c else 'FAIL ') + what + ('' if c else '  ' + str(extra)[:700]))
root = tempfile.mkdtemp(prefix='fireguard-care-'); app = os.path.join(root, 'app'); sim = os.path.join(root, 'sim'); os.makedirs(os.path.join(sim, 'ports'))
shutil.copytree(sys.argv[1], app, ignore=shutil.ignore_patterns('data')); open(os.path.join(app, 'portable.txt'), 'w').close(); os.makedirs(os.path.join(app, 'data')); exe = os.path.join(app, 'FireGuard.exe')
P = lambda f: os.path.join(sim, f)
def put(f, o): json.dump(o, open(P(f), 'w', encoding='utf-8'), ensure_ascii=False)
def get(f): return json.load(open(P(f), encoding='utf-8')) if os.path.exists(P(f)) else None
def rules(): return sorted((r['name'], r['enabled'], r['action'], r['localPorts']) for r in get('firewall.json')['rules'])
R = lambda name, act, d, prog, port='', grp='', on=True, desc='': dict(name=name, action=act, direction=d, program=prog, protocol=6 if port else 256, localPorts=port, group=grp, enabled=on, profiles=7, description=desc)
far, web, game = r'C:\Test\FarHand\FarHand.exe', r'C:\Test\Web\web.exe', r'C:\Test\Game\game.exe'
put('pc.json', dict(lan='192.168.0.10', profile=2, gateway='192.168.0.1'))
base = [R('FarHand', 'allow', 'in', far, '48300'), R('Web', 'allow', 'in', web, '8080'), R('NetNow: block game.exe (in)', 'block', 'in', game, grp='NetNow')]
put('firewall.json', dict(app='FireGuard', format=1, rules=base)); zero = rules()
L = lambda exe_, pid, lport, state='ESTABLISHED', remote='0.0.0.0', rport=0: dict(exe=exe_, pid=pid, lport=lport, state=state, remote=remote, rport=rport, local='0.0.0.0' if state == 'LISTEN' else '192.168.0.10')
conns = [L(far, 10, 48300, 'LISTEN'), L(far, 10, 48300, remote='192.168.0.30', rport=50001), L(web, 11, 8080, 'LISTEN'), L(web, 11, 50100, remote='203.0.113.5', rport=443)]; put('conns.json', conns)
env = dict(os.environ, NETNOW_SIM=sim)
def cli(*a, js=True):
    r = subprocess.run([exe, *map(str, a)] + (['--json'] if js else []), env=env, capture_output=True, creationflags=0x08000000, timeout=60); out = r.stdout.decode('utf-8', 'replace').strip()
    try: return r.returncode, json.loads(out) if js and out else out, r.stderr.decode('utf-8', 'replace')
    except ValueError: return r.returncode, out, r.stderr.decode('utf-8', 'replace')

# 보이지 않는 데스크톱에서 창 켜기
u, k = C.windll.user32, C.windll.kernel32; u.CreateDesktopW.restype = C.c_void_p; u.CreateDesktopW.argtypes = [W.LPCWSTR, C.c_void_p, C.c_void_p, W.DWORD, W.DWORD, C.c_void_p]; DESK = 'fgcare%d' % os.getpid(); desk = u.CreateDesktopW(DESK, None, None, 0, 0x10000000, None); assert desk
class SI(C.Structure): _fields_ = [('cb', W.DWORD), ('a', W.LPWSTR), ('desk', W.LPWSTR), ('t', W.LPWSTR), ('n', W.DWORD * 7), ('fl', W.DWORD), ('sw', W.WORD), ('c2', W.WORD), ('r2', C.c_void_p), ('h', W.HANDLE * 3)]
class PI(C.Structure): _fields_ = [('hp', W.HANDLE), ('ht', W.HANDLE), ('pid', W.DWORD), ('tid', W.DWORD)]
class Gui:
    def __init__(s):
        os.environ['NETNOW_SIM'] = sim; si = SI(); si.cb = C.sizeof(SI); si.desk = DESK; s.p = PI(); assert k.CreateProcessW(None, C.create_unicode_buffer('"%s"' % exe), None, None, False, 0, None, app, C.byref(si), C.byref(s.p)), k.GetLastError()
    def kill(s): k.TerminateProcess(s.p.hp, 1); k.WaitForSingleObject(s.p.hp, 5000)
    def close(s):
        found = []; F = C.WINFUNCTYPE(C.c_bool, W.HWND, W.LPARAM)
        def each(h, _):
            pid = W.DWORD(); u.GetWindowThreadProcessId(h, C.byref(pid))
            if pid.value == s.p.pid and u.IsWindowVisible(h): found.append(h)
            return True
        u.EnumDesktopWindows(C.c_void_p(desk), F(each), 0)
        for h in found: u.PostMessageW(h, 0x10, 0, 0)
        return k.WaitForSingleObject(s.p.hp, 15000) == 0
def until(f, sec=25):
    e = time.time() + sec
    while time.time() < e:
        try:
            if f(): return True
        except Exception: pass
        time.sleep(.3)
    return False
json.dump({'setup.done': True, 'boot.off': True}, open(os.path.join(app, 'data', 'settings.json'), 'w'))
g = None
try:
    # 바꾸기: 미리 보기 · 이유 · 되돌리기 · 갇힘
    c, o, e = cli('block', game, '--out', '--dry-run'); ok(c == 0 and o['dryRun'] and len(o['plan']) == 1 and rules() == zero, '--dry-run only shows', (c, o, e))
    c, o, e = cli('block', game, '--out', '--why', 'updates only at night'); h = cli('history')[1]; ok(c == 0 and len(rules()) == 4 and h[-1]['why'] == 'updates only at night' and h[-1]['by'] == 'cli', 'block with a reason is in the history', (c, o, h))
    n = [r for r in cli('rules')[1] if r['name'].endswith('(out)')]; ok(cli('note', 'FireGuard: block game.exe (out)', js=False)[1].endswith('updates only at night'), 'the reason is on the rule', n)
    c, o, e = cli('history', 'undo', h[-1]['id']); ok(c == 0 and rules() == zero and cli('history')[1][0]['undone'], 'undo', (c, o, e))
    c, o, e = cli('block', far); ok(c == 3 and any(r['level'] == 2 for r in o['risks']) and rules() == zero, 'blocking the remote program somebody uses is refused', (c, o, e))
    c, o, e = cli('disable', 'FarHand'); ok(c == 3 and rules() == zero, 'so is switching off its rule', (c, o)); c, o, e = cli('disable', 'FarHand', '--force'); ok(c == 0 and rules() != zero, '--force does it'); cli('enable', 'FarHand')
    c, o, e = cli('block', '53', '--udp', '--out'); ok(c == 0, 'block local port 53 outgoing is harmless', (c, o)); cli('history', 'undo', cli('history')[1][-1]['id']); ok(rules() == zero, 'back to the start', rules())
    c, o, e = cli('note', 'Web', 'photo page', js=False); c, o2, e = cli('export', P('x.json'), js=False); ok('photo page' in open(P('x.json'), encoding='utf-8').read(), 'export carries reasons')
    # 잠깐만 허용
    c, o, e = cli('temp', 'allow', game, '--port', 25565, '--for', '10m', '--from', 'any'); ok(c == 1 and rules() == zero, 'opening to the internet needs --yes')
    c, o, e = cli('temp', 'allow', game, '--port', 25565, '--for', '10m'); t = cli('temp')[1]; f = get('fuses.json'); ok(c == 0 and len(t) == 1 and t[0]['open'] and len(f) == 1 and any(r[0] == 'NetNow: block game.exe (in)' and not r[1] for r in rules()), 'opened, old block paused, Windows task set', (c, o, e, t, f))
    cmds = list(f.values())[0]['netsh']; ok(len(cmds) == 2 and cmds[0].startswith('advfirewall firewall delete rule name="FireGuard: temp allow') and 'dir=in program="' + game + '" new enable=yes' in cmds[1], 'the task closes exactly this', cmds)
    c, o, e = cli('temp', 'end', 'all'); ok(c == 0 and rules() == zero and get('fuses.json') == {}, 'closed by hand', rules())
    # 앱이 죽은 동안 시간이 지남 → 다시 켜면 닫음
    cli('temp', 'allow', game, '--port', 25565, '--for', '10m'); s = get('safe.json'); x = json.loads(s['temps']); x[0]['until'] = (D.datetime.now() - D.timedelta(minutes=1)).astimezone().isoformat(); s['temps'] = json.dumps(x); put('safe.json', s)
    g = Gui(); ok(until(lambda: rules() == zero), 'opened before a crash, time over: closed when the app starts', rules()); g.kill(); g = None
    # 바꾸는 도중에 꺼짐: 적어 둔 할 일이 남아 있음
    half = dict(id='abc', time='2026-01-01T00:00:00', title='half', why='', kind='', by='app', undone=False, items=[dict(kind='add', after=R('Half', 'allow', 'in', game, '1', 'FireGuard')), dict(kind='disable', before=base[1])])
    fw = get('firewall.json'); fw['rules'].append(R('Half', 'allow', 'in', game, '1', 'FireGuard')); put('firewall.json', fw); put('safe.json', {'pending': json.dumps(half), 'pending.step': '1'})
    g = Gui(); ok(until(lambda: rules() == zero and not get('safe.json')), 'half done change is rolled back when the app starts', (rules(), get('safe.json'))); g.kill(); g = None
    # 상황 묶음
    key = 'Web|1|a|6|' + web.lower() + '||8080||||7|'; put('situations.json', [dict(id='out', name='', minutes=0, close=[dict(key=key, name='Web')], block=[game])])
    c, o, e = cli('situation', 'on', 'out', '--for', '2h'); r = rules(); ok(c == 0 and ('Web', False, 'allow', '8080') in r and len(r) == 4 and cli('situation')[1]['on'] == 'out', 'situation on', (c, o, e, r))
    g = Gui(); time.sleep(8); ok(rules() == r, 'still on (closed) after a crash or restart'); g.kill(); g = None
    s = get('safe.json'); x = json.loads(s['situation']); x['until'] = (D.datetime.now() - D.timedelta(minutes=1)).astimezone().isoformat(); s['situation'] = json.dumps(x); put('safe.json', s)
    g = Gui(); ok(until(lambda: rules() == zero), 'time over: back to normal when the app starts', rules()); g.kill(); g = None
    # 오늘 · 되감기 · 연습 (창이 도는 동안)
    st = json.load(open(os.path.join(app, 'data', 'settings.json'), encoding='utf-8')); st.update({'lab.rewind': True, 'lab.practice': True}); json.dump(st, open(os.path.join(app, 'data', 'settings.json'), 'w'))
    put('practice.json', [dict(id='p1', since='2026-01-01T00:00:00', count=0, hits=[], rule=R('try', 'block', 'out', web))])
    g = Gui(); time.sleep(14); put('conns.json', conns + [L(game, 12, 50200, remote='198.51.100.7', rport=27015)]); time.sleep(12); put('conns.json', conns); time.sleep(8); ok(g.close(), 'window closes normally'); g = None
    a = {x['name']: x for x in cli('today')[1]['apps']}; ok(a.get('web', {}).get('internet') == 1 and a.get('game', {}).get('connections') == 1 and 'FarHand' not in a, 'today: who went out (incoming only is not listed)', a)
    w = cli('rewind')[1]; gm = [x for x in w if x['program'] == game]; sec = lambda t: sum(int(p) * m for p, m in zip(t.split(':'), (3600, 60, 1))); ok(len(gm) == 1 and 5 <= sec(gm[0]['end']) - sec(gm[0]['start']) <= 16 and any(x['direction'] == 'in' and x['port'] == 48300 for x in w), 'rewind: from when to when', w)
    p = cli('practice')[1]; ok(p[0]['wouldBlock'] == 1 and p[0]['hits'][0]['address'] == '203.0.113.5' and rules() == zero, 'practice counted, nothing was blocked', p)
    c, o, e = cli('rewind', 'clear', js=False); ok(c == 1 and cli('rewind')[1], 'clearing needs --yes'); cli('rewind', 'clear', '--yes'); ok(cli('rewind')[1] == [], 'cleared')
    ok(cli('temp', 'nonsense')[0] == 2 and cli('situation', 'on', 'nope')[0] == 1 and cli('temp', 'allow', game, '--for', '99h')[0] == 1, 'nonsense is refused')
finally:
    if g: g.kill()
    u.CloseDesktop(C.c_void_p(desk)); shutil.rmtree(root, ignore_errors=True)
print('ALL PASS' if not bad else f'{bad} FAILED'); sys.exit(bad > 0)
