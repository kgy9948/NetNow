# Changelog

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
