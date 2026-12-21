# skydive-win-cli

[English](README.md) | **한국어**

ChatGPT 윈도우 앱의 **Skydive**(화면을 보고 컴퓨터를 대신 다루는 기능)에 명령줄에서 일을 맡기고, 답을 글·줄 목록·JSON으로 돌려받는 도구입니다.
맥용 [skydive-mac-cli](https://github.com/PallavAg/skydive-mac-cli)(원작자 PallavAg, MIT)의 윈도우판입니다. 답을 받는 약속(제목 답과 무작위 표식)과 옵션 이름을 맥판에서 가져왔습니다. OpenAI가 만든 공식 도구가 아닙니다.

```powershell
skydive-win-cli "아무것도 누르지 말고, 지금 맨 앞에 있는 창이 무엇인지 알려 줘."
```

```powershell
skydive-win-cli --format json "Read the visible departures board. Return an array of objects with time and destination."
```

## ⚠️ 먼저 알아 둘 것

- **관리자 권한이 필요합니다.** Skydive는 높은 권한(High, uiAccess)으로 돌기 때문에 보통 권한 프로그램은 입력창에 글을 넣지 못합니다. 보통 권한 창에서 실행하면 이 도구가 **스스로 관리자 권한 창(UAC)을 띄우고**, 승인하면 결과를 원래 창으로 돌려줍니다. 요청 한 번에 UAC 한 번입니다. 관리자 터미널에서 실행하면 UAC가 뜨지 않고, `--setup`을 한 번 해 두면 그 뒤로는 어디서든 뜨지 않습니다(아래 "UAC 없이 쓰기"). (맥판은 손쉬운 사용 권한을 한 번 주면 되지만 윈도우는 이 점이 다릅니다.)
- **Skydive는 일할 때 화면을 OpenAI로 보내고, 요청과 답을 이 PC의 작업 기록에 남깁니다.** 화면에 보이면 안 되는 것(비밀번호, 학생 개인정보 등)은 미리 닫고, 지시문에도 넣지 마세요.
- **지시문 끝에 짧은 부탁이 덧붙습니다.** "작업 제목을 `OK 답 표식` 꼴로 적고 조용히 끝내라"는 영어 문장입니다(아래 "답을 받는 방식"). 표식은 그 답이 이 요청의 것임을 알려 줄 뿐, 답이 맞다는 보증은 아닙니다.
- Skydive가 갓 나온 기능이라 앱이 업데이트되면 이 도구가 안 맞게 될 수 있습니다. 확인한 판: ChatGPT 앱(`OpenAI.Codex`) 26.1215.5372.0, 작업 기록 스키마 4, 2026-12-20.

## 필요한 것

- Windows 10/11 (x64), .NET Framework 4.8(윈도우에 기본 포함)
- ChatGPT 윈도우 앱 + Skydive를 쓸 수 있는 계정(Skydive 첫 설정을 끝낸 상태)
- **Skydive가 켜져 있고 설정 창이 끝난 상태여야 합니다.** 꺼져 있으면 도구가 띄우기는 하지만, Skydive는 켜질 때마다 입력창 대신 "Set Up Skydive" 설정 창(환영, 화면 공유 안내, 단축키 누르기, 음성, 연습 과제, 멈추는 법)을 먼저 엽니다. 이 창이 떠 있는 동안에는 옆에 입력창이 보이더라도 아무것도 보내지 않고 `unavailable`("Skydive is showing its setup window…")로 멈춥니다. 직접 설정을 끝내거나 `--finish-setup`을 주세요. `--check --json`에서는 `"composer":"setup"`으로 보입니다(관리자 권한이거나 `--setup`을 한 경우에만. 그 밖에는 `"unknown"`)
- 관리자 권한을 승인할 수 있는 계정

## 설치

실행 파일 `skydive-win-cli.exe` 하나만 있으면 됩니다. [Releases](../../releases)에서 받거나 아래처럼 직접 빌드해서, 원하는 폴더에 두고 실행하세요. 서명되지 않은 프로그램이므로 믿을 수 있는 곳에서 받았거나 직접 빌드한 것만 쓰세요.

직접 빌드하려면(.NET SDK 8 이상, 그리고 `--setup`용 런처를 위해 Rust `stable-x86_64-pc-windows-msvc`):

```powershell
pwsh -File build.ps1
```

결과는 `dist\skydive-win-cli.exe`입니다. Rust 없이 `dotnet build src\SkydiveWinCli.csproj -c Release`만 해도 빌드되지만, 그 실행 파일은 `--setup`을 할 수 없습니다(나머지는 다 됩니다).

## 쓰는 법

```text
skydive-win-cli [옵션] "지시문"
skydive-win-cli [옵션] -            (지시문을 표준 입력으로 받음)
skydive-win-cli --check [--json]    (작업을 보내지 않고 준비 상태만 확인, UAC 안 뜸)
skydive-win-cli --stop [--json]     (진행 중인 작업의 멈춤 버튼 누르기)
skydive-win-cli --setup             (한 번 승인해 두고 그 뒤로는 UAC 없이 쓰기)
skydive-win-cli --remove-setup      (그것을 되돌리기)
```

**`--format`은 답의 꼴을, `--json`은 상태 봉투로 감쌀지를 정합니다**(맥판과 같음).

| `--format` | 그냥 출력 | `--json`과 함께 |
|---|---|---|
| `text` (기본) | 답 글 | `answer` 문자열 |
| `lines` | 한 줄에 하나씩 | `answer`(줄 바꿈으로 이은 것)와 `data`(문자열 배열) |
| `json` | JSON 객체나 배열 한 줄 | `answer`(JSON 글)와 `data`(그 객체·배열) |

| 옵션 | 뜻 |
|---|---|
| `--timeout <초>` | 준비 단계까지 포함한 전체 제한 시간(기본 180). 보내기 전에 다 쓰면 아무것도 보내지 않고, 보낸 뒤라면 기다리기만 그만두고 작업은 계속 돕니다. Skydive가 받았는지 확인하는 데 최대 15초, 끝난 뒤 제목을 읽는 데 최대 3초쯤 더 걸릴 수 있습니다 |
| `--keep-open` | Ctrl+Enter로 보냄(끝나면 Skydive가 입력창을 다시 엶) |
| `--no-launch` | Skydive가 꺼져 있거나 입력창이 숨겨져 있으면 시작 메뉴로 띄우지 않고 실패. 알약으로 접혀 있기만 한 입력창은 그대로 엽니다 |
| `--finish-setup` | Skydive가 설정 창을 띄우고 있으면 끝까지 넘긴 뒤 보냄. 아는 쪽(요소 구성과 다음 단추의 영어 글로 알아봄)에서만, 쪽마다 한 번씩 움직입니다: 그 쪽의 다음 단추(Continue / Continue without voice / Skip / Done)를 누르고, 단축키 쪽에서는 설정 창을 맨 앞에 둔 뒤 Ctrl+Shift+Space를 한 번 누릅니다. 누른 뒤에는 쪽이 바뀔 때까지 기다리고 다시 누르지 않습니다. 음성은 켜지 않고 연습 과제는 건너뛰며, 모르는 쪽·고르는 것(체크박스·선택 단추·목록)이 있는 쪽·다른 단축키가 나오면 보내지 않고 멈춥니다. **Skydive의 화면 공유 안내를 사용자 대신 넘기는 것**이니, 그 안내를 이미 읽어 본 경우에만 쓰세요. 10~20초쯤 더 걸립니다 |
| `--panel` | 제목 답을 부탁하지 않고, 화면에 뜨는 답 말풍선을 글자 인식(OCR)으로 읽음. **불안정**(아래 한계) |
| `--title`, `--no-activate` | 맥판과 맞추려고 받기만 함. 제목 답이 기본이고, 보낸 뒤에는 늘 쓰던 창으로 포커스를 돌려놓습니다 |
| `--version`, `--help` | |

탭과 줄 바꿈은 빈칸으로 바뀝니다. 덧붙는 부탁까지 합쳐 UTF-8 8,192바이트 안이어야 합니다.

### UAC 없이 쓰기 (`--setup`)

```powershell
skydive-win-cli --setup
```

UAC를 **한 번** 승인하면 이렇게 됩니다.

1. 실행 파일과 작은 런처(`skydive-broker-launch.exe`)를 `C:\Program Files\skydive-win-cli\`(관리자만 고칠 수 있는 곳)에 둡니다.
2. 그 런처를 "가장 높은 권한"으로 돌리는 예약 작업 `skydive-win-cli broker`를 등록합니다. 런처는 물려받은 환경 변수를 모두 버리고 새 환경으로 도우미를 띄웁니다.
3. 그 뒤로 보통 권한에서 실행하면, 이 예약 작업을 깨워 이름 붙은 파이프로 요청을 넘기고 결과를 받습니다. UAC 창이 뜨지 않습니다.

알고 쓰세요.

- **이 계정으로 도는 어떤 프로그램이든 승인 창 없이 Skydive에 일을 시킬 수 있게 됩니다.** Skydive는 화면을 보고 마우스·키보드를 다루므로, 믿지 못할 프로그램을 돌리는 PC라면 `--setup`을 쓰지 마세요.
- 높은 권한 도우미는 보내기·멈추기·점검만 해 줍니다. 다른 명령을 돌리거나 파일을 쓰는 기능은 없습니다.
- 지킨 것: 높은 권한으로 도는 것은 보호된 폴더의 파일뿐, 파이프는 설치한 사용자만 열 수 있음, 보내는 쪽은 상대가 그 파일로 도는 높은 권한 프로세스인지 확인, 도우미는 사용자 환경 변수를 물려받지 않음(보통 권한으로 바꿀 수 있는 `COR_PROFILER` 같은 변수로 높은 권한 프로세스에 DLL을 끼워 넣는 길을 막음), 설치할 때 승인된 프로그램과 복사하는 파일이 같은 파일인지 확인.
- 그래도 **UAC 창과 같은 수준의 보호는 아닙니다.** 같은 계정의 다른 프로그램이 도우미를 방해하거나(파이프 이름 선점) 결과를 속일 수 있습니다. 서명되지 않은 프로그램이라, `--setup`을 실행하기 전에 실행 파일이 바뀌었다면 알아채지 못합니다. 믿을 수 있는 사본으로 `--setup`을 하세요.
- PC 한 대에 한 계정만 쓸 수 있습니다. 설치 폴더와 작업 이름이 하나뿐이라, 다른 계정의 설치는 `--setup`·`--remove-setup`이 건드리지 않고 거절합니다.
- 승인한 계정과 쓰는 계정이 같아야 합니다(관리자 암호를 따로 넣는 표준 계정에서는 안 됩니다).
- 실행 파일을 새 판으로 바꾸면 `--setup`을 다시 하세요. 설치된 것과 다르면 알려 주고 UAC 방식으로 돌아갑니다.
- `--setup` 뒤에는 `CODEX_HOME` 환경 변수를 따르지 않고 기본 위치(`~\.codex`)의 작업 기록을 봅니다.
- 되돌리기: `skydive-win-cli --remove-setup`(UAC 한 번). 예약 작업과 복사본을 지웁니다.

### JSON 상태 봉투

```json
{"ok":true,"submitted":true,"elapsed_ms":5476,"kind":"answer",
 "answer":"{\"country\":\"France\",\"capital\":\"Paris\"}","lines":["…"],"error":null,"retryable":false,
 "task_id":23,"submission_id":"85F8BF85-…","state":"done","answer_source":"title","answer_fresh":true,
 "mode":"title","data":{"country":"France","capital":"Paris"}}
```

| 칸 | 뜻 |
|---|---|
| `ok` | 작업이 끝났고 표식이 맞는 답을 받았으면 `true` |
| `submitted` | Skydive가 요청을 받은 것이 확인됐는지 |
| `kind` | `answer`, `blocked`(Skydive가 못 한다고 답함, 이유는 `error`), `title_unconfirmed`(끝났는데 표식 붙은 제목이 없음), `invalid_response`(`lines`·`json` 꼴이 아님), `busy`, `draft`, `timeout`, `unavailable`, `title_store`, `elevation`, `not_submitted`, `unconfirmed`, `task_<상태>`, `usage`, `error`, `setup`·`setup_removed`·`setup_failed`. `--stop`은 `stopped`(멈춤 버튼을 누름) 또는 `idle`(진행 중인 작업이 없음). `--panel`에서는 `no_answer`, `answer_unreadable`도 |
| `answer` / `lines` / `data` | 답. `data`는 `lines`·`json`일 때만 |
| `error` | 사람이 읽는 오류 설명(영어), 없으면 `null` |
| `retryable` | `true`면 **보내지지 않은 것이 확실**해서 다시 보내도 중복 걱정이 없음. Enter를 누른 뒤에는 절대 `true`가 되지 않습니다 |
| `task_id`, `submission_id`, `state` | Skydive 작업 기록의 값 |
| `mode`, `answer_source` | `title` 또는 `panel` / `title`, `ocr`, `none` |

### 종료 코드

| 코드 | 뜻 |
|---|---|
| 0 | 성공 |
| 1 | 그 밖의 오류(끝났지만 답을 확인하지 못한 경우 포함) |
| 2 | 인자가 잘못됨 |
| 3 | Skydive를 못 찾음 / 입력창을 못 엶(예: Skydive가 설정 창을 띄우고 있음) / 작업 기록을 못 읽음 (`unavailable`, `title_store`). 아무것도 보내지 않음 |
| 4 | 다른 작업이 진행 중(`busy`) — 아무것도 보내지 않음 |
| 5 | 입력창에 쓰던 글이 있음(`draft`) — 그 글은 건드리지 않음 |
| 6 | 제한 시간 초과(작업은 계속 돌 수 있음) |
| 7 | 관리자 권한을 못 얻음(UAC 거절 등) |
| 8 | 보내졌는지 확인하지 못함 |
| 9 | 작업이 `done`이 아닌 상태로 끝남 |
| 10 | Skydive가 막혔다고 답함(`blocked`) |

종료 코드 번호는 맥판과 다릅니다. 에이전트는 `kind`와 `retryable`을 보세요.

## 지키는 원칙

- **자동으로 다시 보내지 않습니다.** `submitted`가 `true`이거나 답이 없으면 실제 결과를 먼저 확인하세요.
- **쓰던 글을 지우지 않습니다.** 입력창에 글이 있으면 `draft`로 멈춥니다. 이 도구가 넣은 글과 글자 그대로 같을 때만 치웁니다. 글을 넣기 바로 직전에도 입력창을 한 번 더 확인하지만, 확인과 넣기를 한 동작으로 묶을 수는 없습니다. 그 사이 몇 밀리초에 Skydive 입력창에 글자를 치면 덮일 수 있으니, 요청을 보내는 동안에는 Skydive 입력창에 직접 입력하지 마세요.
- **진행 중이면 끼어들지 않습니다.** `busy`로 멈춥니다.
- **한 번에 한 요청만 보냅니다.** 준비해서 보내는 동안에는 프로세스끼리 잠금을 겁니다. 그 순간에 들어온 다른 요청은 아무것도 보내지 않고 `busy`로 끝납니다.
- 작업 기록은 읽기 전용으로 `tasks` 표만 봅니다. 암호화된 대화 내용(`history_items`)은 읽지도 풀지도 않습니다. 앱 내부 통신(파이프)도 쓰지 않습니다.

## 답을 받는 방식

1. 관리자 권한 도우미가 UI 자동화로 Skydive 입력창(`TaskText`)을 찾습니다. 접혀 있으면 알약 버튼(`Rest`)을 누르고, 숨겨져 있으면 시작 메뉴의 Skydive 항목으로 엽니다.
2. 지시문 끝에 이 부탁을 붙여 넣고 Enter를 누릅니다(맥판과 같은 문구, `A1B2C3D4` 자리는 요청마다 무작위):
   `Finish silently by setting this task's title to “OK <answer> A1B2C3D4” or “NO <reason> A1B2C3D4” if blocked. Replace the placeholder with the complete result. … No on-screen or typed reply.`
3. Skydive의 로컬 작업 기록(`~\.codex\skydive\tasks\…\primary.sqlite3`의 `tasks` 표)에서, 보내기 전 마지막 번호보다 뒤에 생기고 요청 글이 글자 그대로 같은 작업을 찾아 `done`이 될 때까지 기다립니다.
4. 그 작업의 제목이 `OK … 표식`으로 끝나면 가운데가 답입니다. 표식이 없거나 잘렸으면 `title_unconfirmed`로 알리고 다시 보내지 않습니다.

간단한 질문은 5~7초쯤 걸렸습니다.

## 한계

- **`--panel`은 불안정합니다.** 답 말풍선을 화면에서 찍어 글자 인식하는 예전 방식입니다. 답을 읽어 낸 적도 있지만(15~22초), 말풍선이 아예 안 그려져 `no_answer`가 나온 적도 있고, 한국어 인식기만 있는 PC에서는 영어 오독이 있었습니다(`minerals` → `mmerals`, `of` → `0f`). 제목 답을 쓸 수 없을 때만 쓰세요.
- 답이 `...`이나 `…`로 끝나면 잘린 것으로 보고 `title_unconfirmed`로 처리합니다(맥판과 같은 규칙). `lines`의 줄에 제어 문자가 있으면 `invalid_response`입니다.
- 사용자가 멈춘 작업도 기록에는 `done`으로 남습니다. 이때 제목 답이 없으므로 `title_unconfirmed`가 됩니다.
- 제목에 담을 수 있는 길이는 Skydive가 정합니다. 이 PC에서는 약 3.7KB(150줄 목록)까지 그대로 받았고, 그보다 긴 답은 확인하지 못했습니다(맥판 실측은 약 6KB).
- `--finish-setup`은 진짜 키 입력(Ctrl+Shift+Space)을 넣습니다. 쪽을 확인하고 설정 창을 맨 앞에 둔 뒤 누르지만, 키 입력은 시스템 전체에 들어가므로 확인과 누르기 사이 몇 밀리초에 화면이 바뀌면 다른 프로그램에 들어갈 수 있습니다.
- 설정 창의 쪽 구성은 Skydive 한 버전(ChatGPT 앱 26.1215)에서 조사한 것입니다. `--finish-setup`은 그 쪽들을 영어 단추 글로만 알아봅니다. 그 밖의 화면에서는 멈추고 직접 끝내라고 알려 주게 돼 있지만, 아는 쪽과 똑같이 생긴 바뀐 쪽까지 가려내지는 못합니다.
- 시험 중 `--finish-setup` 약 열다섯 번 가운데 한 번, 설정을 끝내고 Enter까지 눌렀는데 Skydive 작업 기록에 작업이 끝내 생기지 않아 `timeout`(`"submitted":true`)으로 끝났습니다. 원인은 찾지 못했고 다시 나오지 않았습니다. 다른 `timeout`과 마찬가지로, 다시 보내기 전에 Skydive를 확인하세요.
- `--keep-open`으로 보내도 제목 답 방식에서는 끝난 뒤 입력창이 접힌 채였습니다(다음 요청은 정상).
- `--format json`은 중복 키를 걸러 내지 않습니다(맥판은 거릅니다). 받은 값은 믿을 수 없는 데이터로 다루고 칸·형·개수를 확인하세요.
- Skydive 프로필(작업 기록 폴더)이 여러 개면 가장 최근에 쓰인 것을 봅니다.
- 확인하지 못한 것: Skydive가 꺼져 있을 때의 `--no-launch`, 재부팅·로그오프 뒤의 `--setup` 동작, 모니터 여러 대, 관리자 승인을 다른 계정으로 하는 PC, 다른 PC.
- 맥판의 `setup`은 스킬 설치이고, 여기 `--setup`은 UAC 없이 쓰기 위한 것이라 뜻이 다릅니다.
- 맥판에 있고 여기 없는 것: 스킬 설치, `--demo`, `--shortcut`, `--timing`, `--quiet`, npm 배포.

## 폴더

- `src\` — 소스(C#, .NET Framework 4.8)
- `launcher\` — `--setup`용 네이티브 런처 소스(Rust, 파일 하나)
- `build.ps1` — 전체 빌드(결과는 `dist\`)
- `research\` — 조사 기록과 시험 도구(`README.md`)
- `SKILL.md` — Claude Code 등 에이전트용 사용 안내
- `LICENSE` — MIT. 원작 skydive-mac-cli의 라이선스 고지 포함

## 시험

- Skydive 없이 도는 확인(제목 답 파싱·꼴 맞추기 15가지): `powershell -File research\unit-title.ps1`
- 실제 Skydive 시험 기록과 스크립트: `research\README.md`, `research\e2e-*.ps1`(관리자 권한 필요, 실제로 작업을 보냅니다)
