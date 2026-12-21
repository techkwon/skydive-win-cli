# skydive-win-cli 0단계 조사 결과 (2026-12-20)

맥의 `skydive-mac-cli`(원작자 PallavAg)와 같은 것을 윈도우에서 만들 수 있는지 이 PC에서 확인한 기록.

> **뒤 이야기(같은 날):** 사용자가 "관리자 권한이어도 계속"으로 정해서 본체를 만들었다. 아래 0단계 결론 뒤에 "1~2단계에서 더 알게 된 것"을 덧붙였다. 쓰는 법은 위 폴더의 `README.md`.

## 한 줄 결론

Skydive는 이 PC에 있고 UI 구조도 자동화하기 좋게 되어 있지만, **Skydive.exe가 높은 무결성(High, uiAccess)으로 돌아서 보통 권한 프로그램은 UI 자동화·입력을 못 한다.** 관리자 권한으로 실행한 CLI라면 될 가능성이 있다(미확인).

## 확인한 것

| 항목 | 결과 |
|---|---|
| ChatGPT 앱 | 스토어 패키지 `OpenAI.Codex` 26.1215.5372.0 (실행 파일 `app\ChatGPT.exe`) |
| Skydive | 있음. `app\resources\skydive\Skydive.exe`(Swift + WinUI 3, OpenAI 서명 Valid), ChatGPT.exe의 자식 프로세스로 실행 중 |
| 화면 | 위쪽 가운데에 알약 모양 입력창("Control computer" + 마이크) |
| 시작 방법 | 시작 메뉴 "Skydive" = `ChatGPT.exe --open-skydive`, 실행 별칭 `openai-skydive-taskbar.exe`(인자 `--taskbar-action`) |
| 무결성 수준 | Skydive `0x3000`(High) `uiAccess=1` / ChatGPT 본체 `0x2000`(Medium) / 우리 셸 `0x2000`(Medium) |
| UI 자동화 (보통 권한) | 최상위 창 3개만 보이고 속은 비어 있음. `AutomationElement.FromPoint` → "액세스가 거부되었습니다" |
| XAML의 접근성 이름 | `Skydive.xaml`에 있음: 입력창 "Control computer", "Stop Skydive", "Stop and hide composer", "Reasoning", "Speak to Skydive, Share your screen", "Expand voice input" |
| 입력창 키 (XAML 도움말 원문) | Enter 보내기(화면 공유), Shift+Enter 줄 바꿈, Ctrl+Enter 보내고 끝나면 다시 열기, Esc 초안 지우기(빈 초안이면 나가기) |
| 여는 단축키 | `~\.codex\skydive-tested-shortcut.json` = `{"modifiers":6,"key":32}` → RegisterHotKey 값으로 읽으면 Ctrl+Shift+Space [추정, 눌러서 확인 안 함] |
| 작업 기록 저장소 | `~\.codex\skydive\tasks\com.openai.skydive.<해시>\<해시>\primary.sqlite3` (WAL, user_version 4). 표: `tasks(id, record BLOB)`, `history_items(id, kind, created, expires_at, revision, record BLOB)`, `history_blobs(sealed)`, `files(ciphertext)`, `pending`, `state`, `history_session` 등 |
| 저장소 내용 | 지금은 작업 0건이라 `record`가 평문인지 암호문인지 **모름**. 열 이름이 `sealed`·`ciphertext`·`encrypted`이고 `rtc_reservation.encrypted`는 DPAPI 머리글(`01000000d08c9ddf…`)이라 암호화돼 있을 가능성이 큼 |
| 그 밖의 입구 | 내부 이름 붙은 파이프 `\\.\pipe\codex-skydive-…`, 주소 `codex://skydive/usage`가 실행 파일 안에 보임. 문서 없는 내부 통로라 건드리지 않음 |

## 뜻

- 계획의 판단 기준 2)("UI 자동화 트리에서 안 잡히면 개발 중단")에 **보통 권한으로는 걸린다.** 원인은 앱 구조가 아니라 윈도우의 권한 벽(UIPI)이다. 낮은 무결성 프로세스는 높은 무결성 창을 UI 자동화로 읽거나 키 입력을 보낼 수 없다.
- 길은 하나 남아 있다: **CLI를 관리자 권한(High)으로 실행**하면 같은 수준이라 UI 자동화가 될 수 있다. 그러면 쓸 때마다 UAC 창이 뜨거나 관리자 터미널이 필요하다. Claude Code 같은 보통 권한 도구에서 바로 부르는 용도로는 불편하다.
- 3)(로컬 저장소)은 작업을 하나 해 본 뒤 `record`를 봐야 알 수 있다. 암호화돼 있으면 풀지 않고 답 창 읽기 방식만 쓴다.

## 다음에 확인할 것 (사용자 손이 필요)

1. 관리자 PowerShell에서 `pwsh -File research\uia-dump.ps1` 실행 → 입력창("Control computer")·버튼이 트리에 나오는지
2. Skydive로 간단한 작업 하나를 직접 해 본 뒤 `python -I research\db-schema.py` → `tasks`·`history_items`의 `record`가 읽히는 글인지
3. 여는 단축키가 실제로 무엇인지(Skydive 설정 화면)

## 이 폴더의 도구

- `uia-dump.ps1` — 프로세스 이름으로 최상위 창을 찾아 UI 자동화 트리를 찍음 (`-ProcessName`, `-MaxDepth`, `-MaxNodes`)
- `db-schema.py` — Skydive 작업 기록 DB를 읽기 전용으로 열어 표 구조와 최근 행을 보여 줌(글은 앞 60자, BLOB은 길이와 앞 16바이트만)

## 1~2단계에서 더 알게 된 것 (2026-12-20)

| 항목 | 결과 |
|---|---|
| 관리자 권한 UI 자동화 | **됨.** 접힌 알약 = Button `Rest`(Invoke), 펼친 입력창 = Edit `TaskText`(class `TextBox`, Value 패턴으로 글 넣기 됨), 마이크 = Button `Mic`, 작업 중에만 Button `Stop`, 보낸 글 = Text `SavedDraft` |
| 보내기 | `TaskText`에 SetValue → 포커스 → Enter(SendInput). 보내면 "Skydive task" 창(Text `Title` = "Working")이 잠깐 생김 |
| 입력창 닫힘 | 빈 입력창에서 Esc를 누르면 알약 창이 아예 숨는다. 다시 열려면 시작 메뉴 항목 `shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!Skydive` |
| 작업 기록 | `tasks.record`는 **평문 JSON**: `state`("done"), `request`, `submission_id`, `title`(늘 빈 값이었음), `deactivated`, `hidden`. 보통 권한으로도 읽힘. `history_items.record`는 `user_text`만 평문이고 나머지(`reasoning`, `command`, `command_result`)는 `ciphertext` — 풀지 않음 |
| 답이 나오는 곳 | 화면 전체를 덮는 `OpenAI.Skydive.Overlay` 창에 검은 말풍선으로 그려짐. **UI 자동화 트리에도, 알림 이벤트에도, 평문 기록에도 없음** |
| 답 읽는 법 | 관리자 권한에서 그 창만 `PrintWindow(hwnd, hdc, 2)`로 찍으면 검은 바탕에 흰 글씨만 나옴(보통 권한에서는 실패) → `Windows.Media.Ocr`로 읽음 |
| 글자 인식 | 이 PC 인식기는 `ko`뿐. 두 값으로 자른 그림은 가는 글자("all")가 빠져서 회색 농도를 살려 2배 확대해 넘김. 한글 낱말 틈: 진짜 띄어쓰기 ≥ 글자 높이 0.42배, 잘못 쪼개진 틈 ≤ 0.30배 → 0.36배 미만이면 붙임 |
| 예전 말풍선 | 덧씌움 창에는 **예전 답 말풍선이 다른 자리에 그대로 남아 있다**(글 덩어리 10~13개). 세로 틈으로만 나누면 옆에 있는 옛 답이 새 답에 섞인다 → 세로·가로로 번갈아 나누고, 보내기 전 그림에 97% 이상 있던 덩어리는 버린다 |
| 답이 뜨는 때 | `done` 뒤 1.5~5초. 캡처 한 번(2880×1800)에 약 1.8초라 두 번 같은 그림이 나올 때까지 3~5초 |
| 멈춘 작업 | `--stop`으로 멈춰도 기록은 `state: "done"` → 멈춤과 끝남을 구별 못 함 |
| 걸린 시간 | 간단한 질문 한 건 10~17초 |

### 조사 도구(추가)

- `probe-admin.ps1`, `explore-open.ps1`, `explore-submit.ps1`, `probe-events.ps1`, `probe-pw.ps1`, `e2e-admin.ps1`, `e2e-answer.ps1` — 관리자 권한에서 돌리는 탐색·시험 스크립트. `run-elevated.ps1 -Script <이름> -OutFile out\<결과>`로 띄우면 UAC 뒤 결과 파일을 읽어 준다
- `EventProbe\` — UI 자동화 이벤트 기록기(알림 이벤트에 답이 안 실려 온다는 것을 확인한 도구)
- `printwindow.ps1`, `ocr-test.ps1`(PowerShell 5.1 전용), `db-records.py`
- `out\` — 시험 결과와 캡처(화면 캡처가 들어 있으니 밖에 올리지 말 것)

## 맥판과 견줘 보고 바꾼 것 (2026-12-20 밤)

사용자가 "맥용을 기반으로 잘 구현한 거냐, 다른 용도 같다"고 물어서 맥판 공개 저장소(https://github.com/PallavAg/skydive-mac-cli, MIT)의 README·`docs/title-replies.md`·`Sources/TitleReply.swift`를 읽었다.

- **맥판은 답을 화면에서 읽지 않는다.** 지시문 끝에 "작업 제목을 `OK <answer> <표식>` 또는 `NO <reason> <표식>`으로 적고 조용히 끝내라"는 부탁을 붙이고, 작업 기록의 `title`을 읽는다. 표식은 요청마다 무작위 8글자
- 윈도우에서도 그대로 됐다: 같은 문구를 붙여 보내니 `tasks.record`에 `title: 'OK 42 A1B2C3D4'`가 평문으로 남았고, 화면 말풍선은 안 떴다. 지시가 없을 때 `title`이 늘 비어 있던 것은 부탁을 안 했기 때문
- 그래서 본체의 기본을 제목 답으로 바꿨다(`src\Title.cs`). 걸린 시간 15~22초 → 5~7초, 답은 글자 그대로. `--format json`은 값을 다시 엄격한 JSON으로 써서 봉투의 `data`에 넣는다. 말풍선 글자 인식은 `--panel`로만 남김
- `--panel` 재시험: 제목 답 작업들을 돌린 뒤에는 덧씌움 창에 글 덩어리가 0개였고(전에는 10~13개) 새 질문에도 말풍선이 안 그려져 두 번 `no_answer`. 원인 미확인 → 불안정으로 문서에 적음
- Skydive 없이 도는 확인: `powershell -File research\unit-title.ps1`(제목 파싱·꼴 맞추기 15가지, UAC 없음, Windows PowerShell 5.1용이라 BOM 필요)
- 시험 스크립트: `e2e-title.ps1`(text·lines·json·봉투·줄 바꿈·panel), `e2e-panel.ps1`, `db-tasks.py`(마지막 작업들의 state·title 보기)

## UAC 없이 쓰기(`--setup`) — 2026-12-20

- 구조: `C:\Program Files\skydive-win-cli\skydive-win-cli.exe` + 예약 작업 `skydive-win-cli broker`(사용자 SID, InteractiveToken, HighestAvailable, 동시에 여러 개). 동작은 `cmd.exe /d /s /c "set COR_…=&…&"<exe>" --broker"`. 보통 권한 쪽이 `schtasks /run`으로 깨우고 파이프 `skydive-win-cli-broker-<SID>`로 인자 목록을 넘김. 도우미 하나가 요청 하나만 받고 끝남(소스 `src\Broker.cs`)
- 처음엔 동시 실행을 막아 두었더니(IgnoreNew, 파이프 인스턴스 1개) 긴 작업 중에 `--stop`·busy 확인이 16초 뒤 실패함 → 요청마다 도우미를 하나씩 띄우게 바꿈
- 실측(이 PC, 관리자 계정): 점검 2.6초, 질문 6.6~8초(UAC 방식과 비슷), 진행 중 재전송 `busy`(4), `--stop` 뒤 긴 작업은 `title_unconfirmed`, 끝난 뒤 남는 도우미 프로세스 0개
- 보통 권한 프로세스는 같은 사용자의 높은 권한 프로세스를 `PROCESS_VM_WRITE`로 못 연다 → 이것으로 "상대가 높은 권한 도우미인지" 확인(실제 도우미에서 거절 없이 통과함)
- 예약 작업은 `HKCU\Environment`의 사용자 환경 변수를 물려받는다. .NET Framework는 `COR_ENABLE_PROFILING`·`COR_PROFILER`·`COR_PROFILER_PATH`가 있으면 그 DLL을 싣기 때문에 cmd에서 지우고 띄움. 실제 공격 재현 시험은 하지 않음
- 확인 못 함: 표준 사용자 계정(관리자 암호를 따로 넣는 경우 — 코드에서 거절하게 했지만 시험 못 함), `--remove-setup` 실행, 로그오프·재부팅 뒤 동작, 도우미 8개 상한·응답 기한이 실제로 걸리는 상황

## 못 돌려 본 것들 한꺼번에 시험 — 2026-12-20 밤 (실제 Skydive, `--setup` 경유)

| 경우 | 결과 |
|---|---|
| `blocked` | 화면에 없는 일련번호를 물음 → 제목 `NO Serial number is not visible on screen <표식>`, `kind: blocked`, 종료 10 |
| 제한 시간 초과 | `--timeout 6` + 40초짜리 작업 → `kind: timeout`, 종료 6, `state: active`, `retryable: false`. 뒤에 `--stop` 정상 |
| `--no-launch` | Skydive가 켜져 있고 알약이 접힌 상태에서 정상 답. 꺼진 상태는 시험 안 함(사용자 앱을 끄지 않음) |
| 긴 답 | 1~300 숫자(1,091자) 그대로. `--format lines` 150줄(제목 약 3.7KB) 그대로, 12초 |
| `--keep-open` | 답 정상. 끝난 뒤 입력창은 접힌 채(`composer: collapsed`), 다음 질문 정상 |
| 표준 입력(`-`) | 정상 |
| `draft` | 입력창에 `my unsent draft`를 넣고 보냄 → 종료 5, 글 그대로 남음(관리자 권한 스크립트 `e2e-setup.ps1`) |
| `--remove-setup` | 예약 작업과 `Program Files` 폴더 사라짐, 한 번 더 해도 종료 0. 다시 `--setup` 뒤 UAC 없이 정상 |
| 동시 요청 | 긴 작업 중 `--check` 15개를 동시에 → 15개 모두 종료 0, 끝난 뒤 남은 도우미 0개, 다음 질문 정상 |

- 코덱스 5차 재검토(판정 "고칠 것 있음")에서 반영: 지우는 환경 변수 추가(`COMPLUS_CLRLoadLogDir`, `APPDOMAIN_MANAGER_*`, `COMPLUS_Dbg*` 등 20개)와 `/v:off`, 도우미 개수 제한을 이름 붙은 세마포어로(전체 12, 보내기 4), 요청 쓰기까지 한 기한 안에, schtasks 출력 수집 기한
- 반영 안 한 것: 승인 순간 원본 폴더를 통째로 바꿔치기하는 경우(실행 중인 이미지의 파일 핸들을 얻을 길이 없고, 서명이 없어 승인 전 바꿔치기와 같은 문제 → README 한계에 적음), 네이티브 런처로 환경을 새로 만드는 방식(C# 한 파일 배포를 유지)

## 0.3.0 — 공개 전 채점(코덱스 76/100)에서 나온 것 고침, 2026-12-20 밤

고친 것과 실제 Skydive로 확인한 것(`--setup` 경유, 이 PC).

| 고친 것 | 확인 |
|---|---|
| 예약 작업이 네이티브 런처(`launcher\main.rs`)를 돌리고, 런처가 환경 변수를 모두 버린 새 환경으로 도우미를 띄움(cmd로 골라 지우던 방식 대체) | 설치 뒤 작업 명령이 `…\skydive-broker-launch.exe`(인자 없음), 점검·질문·lines 정상, 끝난 뒤 남은 프로세스 0개. 환경 변수를 실제로 오염시켜 보는 시험은 하지 않음 |
| 설치할 때 원본을 잠근 채로 "실행 중인 이미지의 현재 이름"(`K32GetMappedFileName`)과 "연 핸들의 이름"(`GetFinalPathNameByHandle`)을 견줌 | 정상 설치에서 두 이름이 같아 통과함. 폴더를 바꿔치기하는 경합 재현은 하지 않음 |
| 보내는 동안 프로세스 사이 잠금(`Local\skydive-win-cli-submit`) | 두 요청을 동시에 시작 → 하나만 전송(작업 기록 1건, 답 `198`), 다른 하나는 `busy`·`submitted:false`·`retryable:true` |
| `--timeout`이 준비 단계까지 포함 | `--timeout 6` + 40초 작업 → 종료 6, `submitted:true`, `retryable:false` (보내기 전에 시간이 다 되는 경우는 재현 못 함) |
| 예외가 나도 "Enter를 눌렀는지·받은 것이 확인됐는지"를 봉투에 남김, UAC 경로에도 응답 기한, 다른 계정의 설치는 건드리지 않고 거절, `uac_free`는 설치본이 같은 빌드일 때만 `true` | 코드로만 확인(이 PC에서 재현할 수 없는 조건) |
| 시험 스크립트(`e2e-setup.ps1`, `e2e-admin.ps1`)가 쓰던 글이 있으면 건드리지 않고 건너뜀 | 문법 확인만 |

### 재채점(코덱스 88/100) 뒤에 더 고친 것과 확인

| 고친 것 | 확인(실제 Skydive) |
|---|---|
| UAC 경로: 도우미는 일을 시작하기 전에 파이프에 붙는데 답 읽기 기한이 20초로 고정돼 있던 버그 → 전체 기한(제한 시간+120초)으로 | 설치본과 빌드가 달라 UAC 경로로 간 상태에서 25초짜리 작업 → 30초 뒤 답 `12`, 종료 0 |
| 잠금을 확보하지 못하면 보내지 않음(전에는 잠금 없이 진행) | 동시에 세 요청 → 하나만 전송(작업 기록 1건, 답 `33`), 둘은 `busy`·`submitted:false`·`retryable:true` |
| 도우미 자리 세기를 세마포어에서 번호 붙은 뮤텍스로(프로세스가 죽어도 자리가 새지 않음) | 긴 작업 중 `busy`·`--stop`, 끝난 뒤 다음 질문 정상, 남은 프로세스 0개. 강제 종료 뒤 회복은 재현하지 않음 |
| 설치: 런처가 든 빌드인지 먼저 확인하고, 새 파일을 임시 이름으로 다 준비한 뒤 바꿈 | 기존 설치 위에 재설치 정상(파일 2개), 점검 `uac_free:true`. 설치본과 빌드가 다를 때는 `uac_free:false`와 안내가 나옴 |
| 제출 중 모든 예외에서 진행 상황(Enter 여부·작업 번호) 보존, 준비 단계 대기에 남은 제한 시간 적용 | 코드로만 확인 |
| 시험·조사 스크립트: 시험 글과 글자 그대로 같을 때만 지움, `explore-open.ps1`은 입력창이 비고 포커스가 있을 때만 Esc | 문법 확인만 |

### 세 번째 채점(코덱스 95/100) 뒤

- 고친 것: 설치를 갱신하다 실패하면 기존 실행 파일·런처를 되돌림(`.old`로 비켜 두었다가 복구, 예약 작업 등록 실패 포함), `--no-launch` 영어 설명을 실제 동작에 맞춤, 제목 읽기에 최대 3초쯤 더 걸릴 수 있음을 README에 적음, `e2e-answer.ps1`에 `--panel` 추가
- 확인(실제 Skydive): 기존 설치 위에 재설치 → 폴더에 파일 2개만 남음(`.old`·`.new` 없음), 점검 `uac_free:true`, 한국어 질문 `60`, json `[2,4,6,8]`. 설치 도중 실패해서 되돌리는 경로는 재현하지 않음

### 네 번째 채점(코덱스 98/100) 뒤

- 고친 것: 설치 실패 때 되돌리기 결과를 확인해 사실대로 알림(못 되돌리면 `*.old`를 남기고 다음 `--setup`이 먼저 복구), 처음 설치가 실패하면 들여놓은 새 파일을 치움, `e2e-admin.ps1` 6번 시험에 실제로 `--no-launch`를 넣음
- 확인: UAC 경로로 `--no-launch` 질문 → 답 `100`, 종료 0. `unit-title.ps1` 15가지 통과
- (그때는) 런처 파일을 잠가 둔 채 `--setup`을 돌려 되돌리기를 보려 했으나 관리자 승인 창이 거절되어 설치 코드가 돌지 않았음 → 아래에서 다시 해서 확인함

### 다섯~일곱 번째 채점(코덱스 99 → 96 → 95) 뒤 — 설치 되돌리기 정리

- 고친 것: "되돌릴 백업이 있다"를 표식 파일(`rollback.pending`)로 구분(표식이 없을 때의 `*.old`는 찌꺼기로 보고 치움), 되돌리지 못한 것을 파일별로 모아 알림, 예약 작업 상태를 있음·없음·모름으로 나눠 모를 때는 설치·제거를 하지 않음, 실패했는데 전에 없던 작업이 생겨 있으면 지움, 런처가 없는 빌드는 폴더를 만들기 전에 거절
- 확인(실제, 최종 빌드): 런처 파일을 다른 프로세스가 잡고 있는 상태에서 `--setup` → `setup_failed`(종료 1) "Everything was put back as it was", 설치 폴더의 파일 2개와 실행 파일 해시가 예전 그대로. 이어서 `--remove-setup`(폴더·작업 없어짐) → `--setup`(파일 2개, 새 빌드와 해시 같음) → 점검 `uac_free:true`, lines `A,B,C`, 한국어 질문 `7`
- 마지막 수정(작업 상태 구분 등)은 그 뒤에 다시 채점받지 않았음. 재현하지 않은 것: 되돌리기 자체가 실패하는 경우, schtasks 시간 초과

### 여덟 번째 채점(코덱스 90, 커밋 80e2eb7) 뒤

- 고친 것: 글을 넣기 바로 직전에 입력창을 한 번 더 확인(그래도 남는 몇 밀리초의 경합은 README에 한계로 적음), `schtasks … /hresult`로 "작업 없음"(0x80070002)과 그 밖의 조회 실패를 구분, 성공한 설치가 옛 파일을 못 치우면 경고, 처음 설치가 실패하면 새로 만든 폴더도 치움
- 확인(실제): 없는 작업 조회의 종료 코드 -2147024894, `--remove-setup`(폴더 없어짐, 점검 `uac_free:false`) → `--setup`(파일 2개, `uac_free:true`) → 질문 `144`, 동시 2개 중 하나만 전송(`71`)·하나는 `busy`
- 재현하지 않은 것: 확인과 넣기 사이에 사람이 글자를 치는 경합, 접근 거부로 조회가 실패하는 경우

## 0.3.1 — Skydive가 꺼져 있을 때 (2026-12-21)

사용자가 "꺼져 있으면 안 되더라"고 알려 줘서 재현함(`research\e2e-cold.ps1`, 관리자).

- 재현: Skydive 프로세스를 끈 뒤 보내기 → 프로세스는 다시 뜨지만 24초 뒤 `unavailable`(종료 3) "Could not open the Skydive composer", 한 번 더 보내도 같음. `--no-launch`는 기대대로 바로 종료 3
- 원인: 새로 뜬 Skydive가 입력창 대신 **"Set Up Skydive" 창**(제목 `Welcome to Skydive`, 요소 id `Heading`·`Message`·`PageScroll`·`Next`("Continue"))을 띄움. `TaskText`도 `Rest`도 없음. 다시 뜬 Skydive의 부모 프로세스는 ChatGPT.exe였음. 시작 메뉴 항목을 다시 실행해도 이 창이 떠 있는 동안에는 입력창이 안 나옴
- 끌 때마다 다시 뜸(프로세스를 세 번 껐고 세 번 다 설정 창이 뜸). 프로세스를 강제로 끄지 않고 평소처럼 종료했을 때도 그런지는 확인하지 못함
- 설정 창의 쪽(요소 id): ① `Heading` "Welcome to Skydive" / `Next` "Continue" ② "Skydive works with Windows" — `CaptureStatus` "Screen Recording allowed", `Sharing`(화면을 OpenAI로 보낸다는 안내), `Next` "Continue" ③ `ShortcutHeading` "Press Ctrl + Shift + Space to start Skydive" — **다음 단추가 없고 단축키를 눌러야 넘어감**(이때 입력창 `TaskText`가 열림) ④ `VoiceInstruction`(마이크를 켜면 소리를 OpenAI로 보냄) / `Next` "Continue without voice" ⑤ 연습 과제(가짜 영수증·경비 양식, `Suggestion`) / `Next` "Skip" ⑥ "Stopping Skydive" / `Next` "Continue" ⑦ "Skydive is ready" / `Next` "Done". 모든 쪽에 `PageScroll`
- 고친 것(0.3.1): 설정 창(한 최상위 창 안에 `PageScroll`이 있고 `TaskText`·`Rest`는 없음)이 떠 있으면 **입력창이 함께 보이더라도** 보내지 않고 `unavailable` "Skydive is showing its setup window …". `--check`의 `composer`도 설정 창을 먼저 봐서 `"setup"`. 새 옵션 `--finish-setup`(기본 꺼짐: 화면 공유 안내를 대신 넘기는 일이라): 요소 조합이 아는 쪽과 맞을 때만, 쪽마다 한 번씩 `Next`를 누르고 ③에서는 설정 창을 맨 앞에 둔 뒤 Ctrl+Shift+Space를 한 번 누름. 누른 뒤 쪽이 바뀔 때까지(최대 10초) 기다리고 안 바뀌면 다시 누르지 않고 멈춤. 모르는 쪽·체크박스·선택 단추·목록·다른 단축키면 멈춤. 창 핸들이 더는 안 보일 때만 끝난 것으로 봄. 끝낸 뒤에는 작업 중·초안 검사부터 다시 함
- 확인(실제, 한 단계 전 빌드): UAC 없는 경로(도우미 경유) — 끈 상태에서 옵션 없이 → 5.7초 뒤 `unavailable`, 점검 `"composer":"setup"` / `--no-launch --finish-setup` → 답 `44` / 이어서 보통 보내기 답 `42`. 관리자(`e2e-cold.ps1`) — 옵션 없이 안내 / `--finish-setup` 답 `42`·`33` / 손으로 ①②③까지만 넘겨 입력창과 설정 창이 함께 보이는 상태 → 옵션 없이는 0.3초 만에 `unavailable`·점검 `setup`, `--finish-setup`은 ④부터 이어서 끝내고 답 `9`
- 그다음 빌드(코덱스 재검토 반영)의 `e2e-cold.ps1`에서 실패 둘: ① 설정 창을 맨 앞으로 못 가져와 단축키 쪽에서 멈춤(안 누르고 멈춤) → `Native.BringToFront`(맨 앞 창의 입력 줄에 잠깐 붙어서 요청)로 고침 ② 바로 다음 회차에서 설정은 끝냈는데 Enter 뒤 멈춤 단추만 보이고 작업 기록에 작업이 안 생겨 120초 뒤 `timeout`(submitted:true, task_id 없음). **②는 원인을 찾지 못함**
- 확인(실제, 최종 빌드): 끄고 `--finish-setup` 세 번 → 답 `101`·`102`·`103`(26~28초). ②와 같은 조건(설정을 단축키 쪽까지만 넘긴 채 끄고 다시)으로 두 번 → 답 `201`·`202`. ②는 재현되지 않음
- 그 뒤 코덱스 지적 반영(누르기 직전 전부 재확인, 못 읽은 상태 누적, 사라진 요소 null 처리)마다 다시 확인: `e2e-cold.ps1` 전부 통과(안내 / 답 `42` 19.6초 / 답 `33` 26.4초 / 중간 상태 답 `9`), 끄고 `--finish-setup` 답 `55`. 맨 마지막 한 줄(Back 요소 null 확인) 뒤에는 보통 보내기(답 `42`)와 `unit-title.ps1`만 다시 돌림
- 확인 못 한 것: 프로세스를 강제로 끄지 않고 평소처럼 종료·재부팅한 뒤에도 설정 창이 뜨는지, 화면 녹화 권한이 없는 PC의 ② 쪽 모습, 영어가 아닌 표시 언어(단추 글이 달라 `--finish-setup`은 멈출 것), 단축키를 바꾼 경우, ②번 실패의 원인
- 코덱스 검토 7회(감지 1회, `--finish-setup` 6회). 마지막 판정 "공개 가능". 반영한 것: 단추·단축키를 쪽마다 한 번만 누르고 전환을 기다림, 누른 뒤 결과가 불확실해도 다시 안 누름, 설정 창이 있으면 입력창이 보여도 안 보냄, 아는 쪽(요소 구성+영어 단추 글)만 다룸, 창이 닫힌 것만 완료로 봄, 단축키는 실행당 한 번·글 정확히 일치·누르기 직전 전부 재확인, 창을 못 읽으면 "없음"으로 치지 않고 멈춤, `--no-launch`와 함께 쓰기, 기한 안에서만 기다림. 남긴 한계(README에 적음): 키 입력 직전 몇 ms 경합, 아는 쪽과 똑같이 생긴 바뀐 쪽은 못 가림
