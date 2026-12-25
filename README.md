# FireGuard

(옛 이름: NetNow · formerly NetNow)

Windows 방화벽이 켜져 있는지, **어떤 프로그램이 어떤 포트를 쓰는지**, 그 프로그램에 어떤 방화벽 규칙이 걸려 있는지 한 화면에서 보고 — 규칙을 만들고 · 고치고 · 끄고 · 지웁니다.

🌐 https://kgy9948.github.io/FireGuard/ · ⬇ [릴리스](https://github.com/kgy9948/FireGuard/releases/latest)

## 기능
- 방화벽 상태: 도메인 · 개인 · 공용 프로필마다 켜기 · 끄기, 들어오는/나가는 연결의 기본 동작, 꺼진 프로필 경고
- 다른 기기에서 접속할 수 있는 포트: 모든 네트워크(0.0.0.0 · ::)에서 받는 프로그램과 그 프로그램을 허용하는 규칙
- 포트 · 프로그램: TCP · UDP(IPv4 · IPv6) 받는 중인 포트와 연결, 프로그램 이름 · 경로 · 서비스(svchost 안의 서비스까지), 걸린 규칙 요약
- Now 앱: 설치했거나 실행 중인 Now 앱을 스스로 찾아 앱마다 연 포트 · 용도 · 닿는 범위(이 PC · 집 네트워크 · 인터넷)와 까닭 · 접속 중인 기기 · 오간 양. 허용(같은 네트워크만 권장) · 차단 · 규칙 되돌리기 · 웹으로 열기 · 포트 바꾸기 · 충돌 찾기 · 접속 확인 · 지운 앱이 남긴 규칙
- 방화벽 규칙: 찾기 · 방향 · 차단만 · FireGuard 가 만든 것 거르기, 새 규칙 · 고치기 · 켜기/끄기 · 지우기 (같은 이름 규칙이 여럿이어도 고른 규칙만 정확히)
- 바로 만들기: '이 프로그램 차단'(나가는 · 들어오는), '이 포트 허용', '상대 주소 차단'
- 프로그램 끝내기 (Windows 핵심 프로그램은 거부), 상대 주소 이름(역방향 DNS), 자동 새로 고침 · 새 연결 강조, 목록 CSV 저장
- 규칙 내보내기 · 가져오기 (JSON, 같은 규칙은 건너뜀)
- 오늘 누가 나갔나: 오늘 밖으로 연결한 프로그램 · 시각 · 횟수 · 상대 주소, 처음 보는 프로그램 ★ (이 PC 에만, FireGuard 가 켜져 있던 동안만, 날이 바뀌면 지움)
- 잠깐만 허용: 10분 ~ 8시간만 열고 저절로 닫음 (FireGuard 가 꺼져 있어도 Windows 작업이 닫고, 다시 시작하면 그때 닫힘)
- 상황 묶음: '밖' · '게임' · 직접 만든 묶음으로 고른 허용 규칙을 끄고 프로그램을 막았다가 평소대로 (더 닫기만 하므로 꺼지거나 다시 시작해도 닫힌 채로 남음)
- 바꾼 기록: 모든 바꾸기를 먼저 보여 주고 이유와 함께 남겨 되돌리기. 원격 접속 · DNS · DHCP 가 끊길 만하면 경고하고 30초 안에 확인하지 않으면 되돌림
- 규칙마다 이유 적기 (규칙 자체는 바꾸지 않음)
- 🧪 연결 되감기 (언제 어디에 연결돼 있었나, 날수 · 크기 제한) · 🧪 연습 모드 (막았다면 무엇이 막혔을지만 적음)
- 🧪 실험실 (기본 꺼짐): 새로 열린 포트 알림 · 연결 기록 · 일시 차단 · 차단된 연결 보기(보안 로그 5157) · 연결 품질 측정
- 🧪 ⚙ 시스템 튜닝 (Windows 설정을 바꿈, 켤 때 경고 · 원래 값 백업): 게임 · 원격 지연 줄이기(Nagle 끄기) · 멀티미디어 재생 중 네트워크 제한 풀기 · 네트워크 어댑터 절전 끄기 — '실험실 › 모두 되돌리기' 또는 `fireguard labs revert` 로 정확히 원래대로
- 처음 설정 마법사: 처음 켤 때 모양 · 시작 · 포트 보기 · 네트워크 점검 · 실험실 · 끝 6단계 (모두 건너뛰기 가능, 키보드로 조작), 설정 › '처음 설정 다시'로 언제든
- CLI(`--json`) · 심플 다크/라이트(자동) · 한국어/English · 자체 자동 업데이트 · 버그 리포트 · 문의 · 후원

## CLI
```
fireguard status
fireguard ports --listen [--app chrome]
fireguard rules --in --enabled [--search steam] [--json]
fireguard block "D:\Games\game.exe" --out      # 관리자
fireguard allow 25565                          # 관리자: 들어오는 TCP 25565 허용
fireguard disable "FireGuard: allow TCP 25565"     # 관리자
fireguard export rules.json --mine              # 규칙 내보내기
fireguard import rules.json --dry-run           # 가져오기 시험 (관리자 없이도)
fireguard kill 1234                             # 프로그램 끝내기
fireguard today                                 # 오늘 밖으로 나간 프로그램
fireguard temp allow "D:\Games\server.exe" --port 25565 --for 30m   # 관리자: 30분만 허용
fireguard situation on out --for 2h | off       # 관리자: 상황 묶음
fireguard history [undo <id>]                   # 바꾼 기록 · 되돌리기
fireguard note "규칙 이름" "이유"                 # 규칙에 이유 적기
fireguard rewind --at 14:30 --around 10 | practice   # 실험실: 되감기 · 연습 결과
fireguard apps [--json]                         # Now 앱마다 연 포트와 닿는 범위
fireguard apps allow <앱> --port 8080           # 관리자: 개인 프로필의 같은 네트워크만 허용 (--dry-run 으로 미리 보기)
fireguard apps block|reset <앱>                 # 관리자: 막기 · 바꾼 규칙 되돌리기
fireguard autostart status|off|normal|admin-quiet|admin-notify|admin-uac [--delay 0-300] [--window] [--protected-copy]
fireguard apps conflicts                        # 부딪히는 포트와 비어 있는 포트
fireguard apps check|setport|stop|leftovers     # 접속 확인 · 포트 바꾸기 · 앱에서 닫기 · 남은 규칙
```

## 앱 성격
| 항목 | FireGuard |
|---|---|
| 관리자 권한 | O (규칙 · 설정을 바꿀 때 — 보기는 일반 권한으로도) |
| 자동 실행 | O (로그인하면: 보기 전용 · 관리자 조용히 · 관리자 + 알림 · UAC) |
| NowDock 실행 · 관리 · 업데이트 | O |
| 자체 자동 업데이트 | O |
| 추가 테마 · 클로드 에디션 | O · O |
| CLI | O |

## 빌드
`dotnet build FireGuard.csproj -c Release` (.NET Framework 4.8). 방화벽은 Windows 의 HNetCfg.FwPolicy2, 포트는 IP 도우미(GetExtendedTcpTable · UdpTable).

시험: `FireGuard.exe selftest-apps` · `selftest-care`(메모리 안의 가짜 방화벽), `python tests/care.py <빌드 폴더>`(가짜 방화벽으로 끝까지), `python tests/apps.py <빌드 폴더>`(127.0.0.1 만 받는 가짜 앱과 가짜 방화벽). 모두 이 PC 의 규칙을 바꾸지 않습니다.

## English
FireGuard shows whether Windows Firewall is on for each profile, which program (and which service inside svchost) uses which port, and which firewall rules apply to it — and lets you create, edit, toggle and delete rules, including "block this program", "allow this port" and "block remote address" in one click. It can end programs, look up remote host names, auto-refresh, export/import rules as JSON, lists the ports of the Now apps on your PC with who can reach them and why, allows or blocks them safely, finds port conflicts and leftover rules (`fireguard apps`), shows who went out today and marks new programs, opens a port briefly and closes it again even when FireGuard is not running, closes more at once while you are away or playing, keeps a history of its own changes with reasons and undo, warns before cutting off remote access, DNS or DHCP (and undoes the change unless you confirm), has a first-run setup wizard (appearance, startup, port view, network check, Labs; skippable, keyboard friendly, reopen from Settings), and has an opt-in Labs page (connection rewind, practice mode, new open port alerts, connection log, temporary block, blocked connections, connection quality test, and system tweaks — Nagle off, no multimedia network throttling, no adapter power saving — with a warning, exact backup and 'Revert all'). CLI with `--json`. Themes: Auto, Simple light/dark, Light Plus / Dark Plus with palettes you can make and share, and Claude Edition light/dark with its own layout.

MIT License.
