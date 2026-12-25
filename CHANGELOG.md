# Changelog

## 1.9.1 (2026-12-25) — 창 크기와 업데이트 고침 · Window size and update fixes
- 창을 최대화하거나 최소화했다가 되돌릴 때마다 길어져 목록 아래쪽이 화면 밖으로 나가던 문제를 고쳤습니다
- 앱 안에서 업데이트하면 지금 쓰는 FireGuard 가 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다

---
- The window no longer gets taller each time it is restored from maximised or minimised, which pushed the end of the list off the screen
- Updating from inside the app now replaces the FireGuard you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old

## 1.9.0 (2026-12-25) — 오늘 누가 나갔나 · Who went out today
- **오늘 누가 나갔나**: 오늘 밖으로 연결한 프로그램과 언제 · 몇 번 · 어디로 갔는지. 이 PC 에만 적고 날이 바뀌면 지웁니다. FireGuard 가 켜져 있던 동안만 보이고, 5초 안에 끝난 연결과 UDP(QUIC) 상대는 빠질 수 있습니다
- **처음 보는 연결 알림**: 처음 인터넷에 나간 프로그램에 ★ 를 붙입니다. 알림은 기본으로 꺼져 있고, 켜도 모아서 30분에 한 번만, 전체 화면 게임 중에는 알리지 않습니다
- **이유 적기**: 규칙마다 왜 두었는지 한 줄. 규칙 자체는 바뀌지 않습니다
- **잠깐만 허용**: 10분 ~ 8시간만 열고 저절로 닫습니다. FireGuard 가 꺼져 있어도 Windows 가 시간에 맞춰 닫고, 그 전에 PC 를 다시 시작하면 그때 닫힙니다. 닫아 줄 장치를 걸지 못하면 열지 않습니다
- **상황 묶음**: '밖' · '게임' 이나 직접 만든 묶음을 켜면 고른 허용 규칙을 끄고 고른 프로그램을 막습니다. 끝내면 묶음이 바꾼 것만 돌아옵니다. FireGuard 가 꺼지거나 PC 를 다시 시작하면 닫힌 채로 남고, 다음에 관리자 권한으로 켤 때 이어집니다
- **바꾼 기록 · 되돌리기**: FireGuard 가 바꾼 것을 언제 · 무엇을 · 왜와 함께 남기고 하나씩 되돌립니다. 바꾸는 도중에 앱이나 PC 가 꺼지면 다음에 켤 때 처음대로 돌립니다
- **갇히지 않게**: 바꾸기 전에 원격 접속 · DNS · DHCP 가 끊기는지 살펴봅니다. 끊길 만한 일은 경고하고, 바꾼 뒤 30초 안에 확인하지 않으면 되돌립니다
- 🧪 **연결 되감기**: 어떤 프로그램이 언제 어디에 연결돼 있었는지 시각을 골라 봅니다. 프로그램 · 주소 · 포트 · 시각만 이 PC 에, 정한 날수와 크기까지만 둡니다
- 🧪 **연습 모드**: 막는 규칙을 넣었다면 무엇이 막혔을지만 적습니다. 실제로는 막지 않습니다
- 명령줄 `today` · `temp` · `situation` · `history` · `note` · `rewind` · `practice`, 바꾸는 명령에 `--dry-run` · `--why` · `--force`. 원격 접속이 끊길 만한 명령은 이제 `--force` 없이는 하지 않습니다
- 고침: 내보낸 스토어 앱 규칙을 가져올 때 모든 프로그램에 걸리는 규칙이 되던 문제 (1.9.0 에서 내보낸 파일부터)

---
- **Who went out today**: programs that connected out today, when, how often and where. Kept on this PC only and cleared when the day changes. Only covers the time FireGuard was running; connections shorter than 5 seconds and the other side of UDP (QUIC) may be missed
- **New programs**: a program that goes to the internet for the first time gets a ★. Notices are off by default; when on, they come together at most every 30 minutes and never during a full-screen game
- **Reasons**: one line on any rule about why you keep it. The rule itself does not change
- **Allow briefly**: opens for 10 minutes to 8 hours and closes by itself. Windows closes it on time even if FireGuard is not running, or earlier if the PC restarts. If that safeguard cannot be set, nothing is opened
- **Situations**: 'Away', 'Game' or your own set switches chosen allow rules off and blocks chosen programs. Ending it brings back only what it changed. If FireGuard stops or the PC restarts, things stay closed until FireGuard next starts as administrator
- **Change history and undo**: what FireGuard changed, when and why, each with undo. If the app or PC stops in the middle of a change, it is rolled back at the next start
- **No locking yourself out**: before a change, FireGuard checks whether remote access, DNS or DHCP would be cut off. Risky changes come with a warning and are undone unless you confirm within 30 seconds
- 🧪 **Connection rewind**: pick a moment and see which program was connected where. Only program, address, port and time, on this PC, up to the days and size you set
- 🧪 **Practice mode**: notes what a block rule would have blocked. Nothing is really blocked
- Command line: `today`, `temp`, `situation`, `history`, `note`, `rewind`, `practice`, and `--dry-run`, `--why`, `--force` for commands that change something. Commands that could cut off remote access now need `--force`
- Fixed: importing an exported Store app rule turned it into a rule for every program (for files exported from 1.9.0 on)

## 1.8.0 (2026-12-25) — 새 이름 FireGuard · New name: FireGuard
- **NetNow 의 이름이 FireGuard 로 바뀌었습니다.** 설정과 기록은 그대로 이어집니다. 옛 명령 `netnow` 도 계속 쓸 수 있습니다
- 아이콘 · 시작 애니메이션 · 강조 색을 새로 만들었습니다
- **업데이트한 뒤 다시 켜기** (설정 › 업데이트): 업데이트가 끝나면 쓰던 상태로 다시 켤지 고릅니다
- 관리자 권한으로 저절로 켜는 방식은 아직 여러 PC 에서 확인하지 못해 고르는 창에 (시험 중)이라고 적었습니다
- NetNow 로 만든 방화벽 규칙과 일시 차단은 FireGuard 에서 그대로 관리됩니다

---
- **NetNow is now FireGuard.** Your settings and history carry over, and the old `netnow` command keeps working
- New icon, start animation and accent colour
- **Reopen after an update** (Settings › Updates): choose whether the app comes back the way it was
- Starting as administrator has not been tried on many PCs yet, so those choices are marked (testing)
- Firewall rules and temporary blocks made with NetNow stay under FireGuard's control

## 1.7.1 (2026-12-24) — Windows 와 함께 켜기 · Start with Windows
**베타** · 1.7.0 의 'Now 앱' 화면이 그대로 들어 있습니다. / **Beta**: includes the "Now apps" page of 1.7.0 as it is.

- **로그인할 때 저절로 켜기** (설정 맨 위 › Windows 와 함께 시작): 보기 전용 · 관리자 권한으로 조용히 · 관리자 권한 + 알림 · 켤 때마다 확인 창. 관리자 권한으로 켜 두면 시간이 지난 일시 차단이 제때 풀립니다
- 저절로 켜졌을 때는 알림 영역에 머물고, 창을 닫아도 끝나지 않습니다. 직접 연 NetNow 는 예전처럼 닫으면 끝납니다
- **안전장치**: 관리자 권한으로 저절로 켜지는 파일은 다른 프로그램이 바꿀 수 없는 곳에 있어야만 등록됩니다. 앱이 그런 폴더에 없으면 Program Files 아래 관리자만 쓸 수 있는 폴더에 복사본을 두고, 실행하기 전 환경 변수도 깨끗이 비웁니다
- **업데이트 확인 강화**: 받은 파일이 릴리스에 적힌 SHA-256 과 다르면 지우고 설치하지 않습니다. 관리자 권한일 때는 관리자만 쓸 수 있는 폴더에 받습니다
- 또 켜면 알림 영역에 숨어 있던 창이 나옵니다. 관리자 권한일 때 연 웹 주소는 보통 권한의 브라우저로 열립니다
- **실험실 되돌리기**: 되돌리기 파일에 적힌 자리가 이 튜닝이 바꾸는 값이 아니면 건드리지 않습니다
- 명령줄 `netnow autostart status | off | normal | admin-quiet | admin-notify | admin-uac` (`--delay`, `--window`, `--protected-copy`, `--json`)

---
- **Start when you sign in** (top of Settings › Start with Windows): view only, silently as administrator, as administrator with a notification, or with the prompt every time. As administrator, expired temporary blocks are lifted on time
- When started automatically, NetNow stays in the notification area even after you close its window. Opened by you, closing it still quits
- **Safety**: a file is only registered to start with administrator rights if other programs cannot change it. If the app is not in such a folder, a copy is kept in an administrator-only folder under Program Files, and it starts with a clean set of environment variables
- **Stricter updates**: a download that does not match the SHA-256 of the release is deleted, not installed. With administrator rights, downloads go to an administrator-only folder
- Starting the app again brings back the window hidden in the notification area. Web links opened with administrator rights use a normal browser
- **Undoing lab changes** only touches values those tweaks really change, whatever the backup file says
- Command line: `netnow autostart status | off | normal | admin-quiet | admin-notify | admin-uac` (`--delay`, `--window`, `--protected-copy`, `--json`)

## 1.7.0 (2026-12-24) — Now 앱 포트 · Ports of your Now apps
- **Now 앱 화면**: 이 PC 에 설치했거나 그냥 실행한 Now 앱을 스스로 찾아, 앱마다 어떤 포트를 열었는지 보여 줍니다. 앱이 알려 주면 용도와 웹 주소도 나옵니다
- **어디까지 닿는지**: 포트마다 이 PC · 집 네트워크 · 인터넷에서 접속할 수 있는지와 그 까닭(받는 주소, 방화벽 규칙, 공유기의 자동 포트 전달), 지금 접속한 기기와 오간 양
- **허용 · 차단**: 처음 고른 값은 '같은 네트워크만'입니다. 바뀔 규칙을 먼저 보여 주고, 도중에 실패하면 처음대로 되돌립니다. 인터넷까지 여는 것은 한 번 더 묻습니다
- **충돌 찾기**: 두 앱이 같은 포트를 쓰려 하거나, 다른 프로그램이 차지했거나, Windows(Hyper-V · WSL)가 미리 잡아 둔 포트를 찾아 비어 있는 번호를 알려 줍니다
- **포트 바꾸기 · 앱에서 닫기**: 지원하는 앱은 NetNow 에서 바로. 앱에는 관리자 권한을 넘기지 않습니다
- **접속 확인 · 남은 규칙 지우기**: 이 PC 안에서 접속해 보고, 지운 앱이 남긴 방화벽 규칙을 골라 지웁니다
- 명령줄 `netnow apps` (`--json`)

---
- **Now apps page**: finds the Now apps on this PC, installed or portable, and lists the ports each one has open, with purpose and web address when the app provides them
- **Who can reach it**: for every port, whether this PC, your home network and the internet can connect, and why (listening address, firewall rule, automatic forwarding on the router), plus connected devices and traffic
- **Allow and block**: "same network only" is preselected. You see the rules that will change first, and a failure puts everything back. Opening to the internet asks once more
- **Find conflicts**: two apps wanting one port, a port taken by another program, or one reserved by Windows (Hyper-V, WSL), with a free port to use instead
- **Change port · Close in app**: right from NetNow for apps that support it. Apps are never given administrator rights
- **Check access · Leftover rules**: try the connection from this PC, and pick which rules of removed apps to delete
- Command line: `netnow apps` (`--json`)

## 1.6.0 (2026-12-24) — 새 테마 네 가지 · Four new themes
- **라이트 플러스 · 다크 플러스**: 미리 만든 색 묶음을 고르거나 색 · 모서리 · 간격을 바꿔 나만의 팔레트로 저장하고, 코드로 주고받을 수 있습니다 (설정 › 화면)
- **클로드 에디션 라이트 · 다크**: 방화벽 상태와 포트 표를 제목은 왼쪽, 내용은 오른쪽으로 나눠 보여 줍니다
- 비어 있던 왼쪽 메뉴 아이콘을 채웠습니다
- 키보드로 버튼 · 목록 상자 · 슬라이더를 모두 다룰 수 있습니다
- 기본 테마는 그대로 자동(심플 라이트 · 심플 다크)입니다

---
- **Light Plus and Dark Plus**: pick a ready-made palette, or change colours, corners and spacing, save your own and share it as a code (Settings › Display)
- **Claude Edition light and dark**: firewall state and settings are split into headings on the left and controls on the right
- The side menu now has its icons, which were missing
- Buttons, drop-down lists and sliders all work from the keyboard
- The default stays Auto (Simple light / Simple dark)

## 1.5.0 (2026-12-22) — 부팅 애니메이션 · Startup animation
- **앱을 켤 때 짧은 부팅 애니메이션**: 방패가 그려지고 연결선이 이어집니다. 이어서 로고 자리에서 원이 열리며 바로 앱 화면이 나옵니다 (약 1.5초)
- **끄기**: 설정 › 화면 의 부팅 애니메이션 항목. 클릭하거나 키를 누르면 그때만 건너뜁니다. Windows 의 애니메이션 효과를 꺼 두었으면 나오지 않습니다

---
- **A short startup animation**: the shield is drawn and the links connect, then a circle opens from the logo onto the app (about 1.5 s)
- **Turn it off** with the startup animation switch in Settings › Display. Click or press a key to skip it once. It does not play when animation effects are off in Windows

## 1.4.0 (2026-12-22) — 앱 안에서 업데이트 · In-app updates
- **NetNow 업데이트 창**: 새 버전 확인 → 달라진 점 → 받기 → 설치 → 다시 열기까지 브라우저를 열지 않고 앱 안에서 끝납니다. NetNow 에 맞는 안내가 나오고, '끝낼 때 설치' 와 '이 버전 건너뛰기' 를 고를 수 있습니다
- 설치 권한 요청을 취소하면 앱을 끄지 않고 지금 버전을 그대로 씁니다

---
- **NetNow update window**: check, read what changed, download, install and reopen without leaving the app or opening a browser. It shows guidance written for NetNow, plus "Install on exit" and "Skip this version"
- Cancelling the administrator prompt now leaves the app running on the current version

## 1.3.1 (2026-12-22) — 깜빡임 · 끊김 고침 · Flicker fixes
- **페이지를 바꿀 때 깜빡이던 것 고침**: 예전에는 덜 그려진 화면이 최대 0.1초 동안 조각조각 보였습니다. 이제 다 그린 뒤 한 번에 바뀝니다
- **창이 사라졌다 나타나지 않음**: 테마 · 언어 · 모니터 배율이 바뀔 때 새 창을 다 그린 뒤 바꿔 끼웁니다. 알림 영역에 있거나 최소화한 창은 저절로 튀어나오지 않고, 다른 프로그램(게임)을 쓰는 중이면 포커스를 가져오지 않으며, 최대화한 창은 그대로 최대화됩니다
- 게임 전체 화면 전환처럼 배율이 잠깐 바뀔 때 여러 번 다시 그리지 않음 · 같은 페이지를 다시 그려도 보던 자리 유지

---
- **No more flicker when switching pages**: half-drawn pages used to show for up to 0.1 s; the new page now appears all at once
- **The window no longer vanishes and comes back** when the theme, language or monitor scale changes. Hidden or minimized windows stay put, focus is not taken from the app or game you are using, and maximized windows stay maximized
- Brief scale changes (a game going full screen) no longer redraw the window several times; refreshing a page keeps your scroll position

## 1.3.0 (2026-12-18) — 처음 설정 · First-run setup
- 새 기능: **처음 설정 마법사** — 처음 켤 때 한 번 6단계로 안내합니다. 업데이트한 경우(이미 설정이 있음)에는 뜨지 않고, 중간에 닫아도 다시 뜨지 않습니다
  1. 모양: 테마(자동 · 심플 라이트 · 심플 다크) · 언어(자동 · 한국어 · English) — 바꾸면 창이 새 모양으로 다시 열리고 다음 단계로 이어짐
  2. 시작: 처음 열 화면(상태 · 포트 · 프로그램 · 방화벽 규칙), 업데이트 자동 확인 · 창을 닫을 때 자동 설치, 관리자 권한(UAC) 안내
  3. 포트 보기: 목록에 보일 줄(받는 중 · 연결까지 · 다른 기기에서 접속 가능한 것만), 자동 새로 고침(끔 · 2 · 5 · 10초), 주소 이름 찾기
  4. 네트워크 점검: 프로필마다 방화벽이 켜져 있는지 · 다른 기기에서 접속할 수 있는 포트 (보기만, '꺼진 프로필 모두 켜기'는 누르고 확인할 때만), 규칙 백업(내보내기)
  5. 실험실: 실험 기능 켜기 (모두 기본 꺼짐). Windows 설정을 바꾸는 시스템 튜닝은 실험실 페이지와 똑같은 경고 · 백업을 거침
  6. 끝: 이번에 바꾼 것 요약
- 모든 단계 '건너뛰기'(그 단계는 그대로) · '모두 건너뛰기', 아무것도 고르지 않으면 설정이 바뀌지 않음. 키보드: Tab 이동 · Space 고르기 · ←/→ 바꾸기 · Enter 다음 · Backspace 이전 · Esc 닫기
- 설정에 **시작 · 처음 설정** 카드: 처음 열 화면 고르기, **처음 설정 다시**

---
- New: **First-run setup wizard** — a 6-step guide shown once on first launch. It does not appear after an update (existing settings), and closing it midway counts as seen
  1. Appearance: theme (Auto, Simple Light, Simple Dark) and language (Auto, 한국어, English) — changing them reopens the window in the new look and continues
  2. Startup: start page (Status, Ports and programs, Firewall rules), automatic update check and install on close, a note about administrator rights (UAC)
  3. Port view: rows shown (listening, all connections, reachable from other devices only), auto refresh (off, 2, 5, 10 s), host name lookup
  4. Network check: whether the firewall is on for each profile and which ports other devices can reach (view only; 'Turn on all profiles that are off' only when pressed and confirmed), rule backup (export)
  5. Labs: turn experiments on (all off by default); system tweaks go through the same warning and backup as on the Labs page
  6. Done: a summary of what changed
- Every step can be skipped (left as is), or the whole setup; choosing nothing changes nothing. Keyboard: Tab move, Space select, ←/→ change, Enter next, Backspace back, Esc close
- Settings has a new **Startup and first-run setup** card: pick the start page, **Run first-run setup again**

## 1.2.1 (2026-12-18) — 업데이트 확인 · Update check
- 업데이트 확인이 사이트의 releases.json 을 먼저 읽어 GitHub 요청 한도(403)에 덜 걸립니다 (3시간 이내 정보는 그대로 쓰고, 아니면 GitHub 에 물어봄).
---
- Update checks read the site's releases.json first, so they hit GitHub's rate limit (403) less often (data under 3 hours old is used as is, otherwise GitHub is asked).

## 1.2.0 — 2026-12-18
- 실험실 2차 (모두 기본 꺼짐):
  - 🧪 **연결 품질 측정**: ping 30번으로 평균 · 최소 · 최대 지연, 흔들림(지터), 손실 — 최근 5번 기록 (튜닝 전후 비교용)
  - 🧪 ⚙ **게임 · 원격 지연 줄이기 (Nagle 끄기)** — Windows 설정 변경: 켜져 있는 유선 · 무선 어댑터마다 `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{어댑터}` 의 `TcpAckFrequency=1` · `TCPNoDelay=1`
  - 🧪 ⚙ **멀티미디어 재생 중 네트워크 제한 풀기** — Windows 설정 변경: `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile` 의 `NetworkThrottlingIndex=0xFFFFFFFF`
  - 🧪 ⚙ **네트워크 어댑터 절전 끄기** — Windows 설정 변경: 어댑터 장치 키의 `PnPCapabilities` 에 0x18 ('전원 절약을 위해 장치 끄기' 해제)
- 시스템 튜닝은 켤 때 바꿀 키 · 지금 값 → 새 값 · 생길 수 있는 문제 · 되돌리는 법을 보여 주고 '이해했고 켭니다'를 눌러야 켜집니다. 바꾸기 전에 원래 값을 `lab-backup.json` 에 적어 두고, 끄면 정확히 원래대로 (없던 값은 지움). 다시 시작해야 적용
- **실험실 › 모두 되돌리기**: 실험 기능을 모두 끄고, 실험실이 바꾼 Windows 설정(네트워크 튜닝 · 감사 정책)을 원래대로, 일시 차단 규칙을 풂. CLI `netnow labs` · `netnow labs revert`. 앱을 지운 뒤에는 데이터 폴더의 `lab-restore.reg` 로 되돌릴 수 있음
- '차단된 연결 보기'에서 켠 Windows 감사 기록도 원래 꺼져 있었다면 '모두 되돌리기'에서 끔

---
- Labs, round 2 (all off by default):
  - 🧪 **Connection quality test**: 30 pings for average/min/max latency, jitter and loss; keeps the last 5 results (compare before/after tweaks)
  - 🧪 ⚙ **Lower game and remote latency (Nagle off)** — changes Windows settings: `TcpAckFrequency=1` and `TCPNoDelay=1` under `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{adapter}` for each active wired/wireless adapter
  - 🧪 ⚙ **Lift network throttling during media playback** — changes Windows settings: `NetworkThrottlingIndex=0xFFFFFFFF` under `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile`
  - 🧪 ⚙ **Turn off network adapter power saving** — changes Windows settings: adds 0x18 to the adapter's `PnPCapabilities` (no 'turn off this device to save power')
- System tweaks show the keys, current → new values, possible problems and how to undo, and only turn on after 'I understand, turn on'. Original values are saved to `lab-backup.json` first and restored exactly when turned off (values that didn't exist are removed). Restart to apply
- **Labs › Revert all**: turns every lab off, restores Windows settings changed by Labs (network tweaks, audit policy) and lifts temporary blocks. CLI `netnow labs` and `netnow labs revert`. After uninstalling, `lab-restore.reg` in the data folder restores the original values
- Windows auditing turned on from 'Blocked connections' is turned back off by 'Revert all' if it was off before

## 1.1.0 — 2026-12-18
- 새 기능: 포트 · 프로그램에서 **프로그램 끝내기** (Windows 핵심 프로그램 · svchost 는 거부, 서비스면 한 번 더 알림), CLI `netnow kill <PID>`
- 새 기능: **상대 주소 이름**(역방향 DNS) 열과 **상대 주소 차단** (그 주소와의 들어오고 나가는 연결을 막는 규칙)
- 새 기능: **자동 새로 고침** (2 · 5 · 10초) — 새로 생긴 연결은 강조색, 고른 줄은 새로 고쳐도 그대로. 목록을 **CSV 로 저장**, 오른쪽 클릭 메뉴
- 새 기능: 방화벽 규칙 **내보내기 · 가져오기** (JSON, 같은 규칙은 건너뜀) — CLI `netnow export` · `netnow import [--dry-run]`
- 실험실 (설정 아래 '실험실', 모두 기본 꺼짐): 🧪 새로 열린 포트 알림 · 🧪 연결 기록 (CSV 저장) · 🧪 일시 차단 (15분 ~ 8시간 뒤 자동으로 풀림) · 🧪 차단된 연결 보기 (보안 로그 이벤트 5157, Windows 감사 기록 켜기 · 끄기는 한 번 더 확인)
- 영어 화면: 빠져 있던 문구 번역, 'Ports & programs' 가 'Ports _programs' 로 보이던 문제

---
- New: **End program** from Ports and programs (refuses core Windows processes and svchost, warns for services); CLI `netnow kill <PID>`
- New: **Remote name** column (reverse DNS) and **Block remote address** (rules blocking all traffic with that address)
- New: **Auto refresh** (2, 5, 10 s) with new connections highlighted and the selection kept; **Save list as CSV**; right-click menu
- New: **Export / import** firewall rules (JSON, identical rules skipped); CLI `netnow export` and `netnow import [--dry-run]`
- Labs (new page under Settings, all off by default): 🧪 New open port alerts, 🧪 Connection log (CSV), 🧪 Temporary block (lifted automatically after 15 min to 8 h), 🧪 Blocked connections (Security log event 5157; turning Windows auditing on/off asks again)
- English UI: missing strings translated; 'Ports & programs' no longer shows as 'Ports _programs'

## 1.0.2 — 2026-12-18
- 고침: 다른 프로세스(명령 줄 · 관리자로 다시 실행 등)가 바꾼 설정을 켜져 있는 앱이 몰랐고, 나중에 저장하면서 그 값을 덮어쓰던 문제 (설정 파일이 바뀌면 다시 읽고, 저장 직전에도 다시 읽음)

## 1.0.1 — 2026-12-16
- 고침: 창을 열거나 페이지를 바꿀 때 잠깐 검은 화면 · 반쯤 그린 회색 칸으로 깨져 보이던 문제 (다 그린 뒤 한 번에 보이도록)

## 1.0.0 — 2026-12-11
- 첫 출시: 방화벽 상태(도메인 · 개인 · 공용 프로필 켜기 · 끄기, 들어오는/나가는 기본 동작), 꺼진 프로필 경고
- 포트 · 프로그램: 받는 중인 포트와 연결을 프로그램 · 서비스 이름과 함께, 다른 기기에서 접속할 수 있는 포트, 그 프로그램에 걸린 방화벽 규칙
- 방화벽 규칙: 보기 · 찾기 · 만들기 · 고치기 · 켜기/끄기 · 지우기 (같은 이름 규칙도 고른 것만 정확히), 이 프로그램 차단 · 이 포트 허용 바로 만들기
- CLI: status · ports · rules · block · allow · enable · disable · delete (`--json`)
- 심플 다크 / 라이트(자동), 한국어 / English, 자체 자동 업데이트, 버그 리포트 · 문의 · 후원
