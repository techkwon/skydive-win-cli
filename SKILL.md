---
name: skydive-win-cli
description: 윈도우에서 ChatGPT 앱의 Skydive(화면을 보고 컴퓨터를 다루는 기능)에 명령줄로 일을 맡기고 답을 글·줄 목록·JSON으로 받는다. 사용자가 "스카이다이브한테 시켜 줘", "Skydive로 해 줘", "skydive-win-cli로"라고 할 때 쓴다. 사용자가 --setup을 해 두지 않았으면 요청마다 관리자 권한(UAC 승인)이 필요하다.
---

# skydive-win-cli 쓰는 법

## 부르기

```powershell
& "<설치 폴더>\skydive-win-cli.exe" --json --timeout 180 "지시문"
```

- 항상 `--json`으로 부르고 봉투의 `ok`, `kind`, `submitted`, `retryable`을 본다.
- 목록이 필요하면 `--format lines`, 구조화된 값이 필요하면 `--format json`을 더한다. 값은 봉투의 `data`에 온다.
- 먼저 `--check --json`으로 준비 상태를 본다(UAC 안 뜸). `skydive_running`이 `false`이거나 `composer`가 `"setup"`이면 Skydive 설정 창을 넘겨야 보낼 수 있다: 사용자에게 직접 끝내 달라고 하거나, 허락을 받아 `--finish-setup`을 쓴다. `composer`가 `"unknown"`이면(보통 권한, `--setup` 안 함) 설정 창 여부를 미리 알 수 없다. `uac_free`가 `true`면(설치돼 있고 설치본이 이 실행 파일과 같은 빌드) UAC 없이 된다.
- `uac_free`가 `false`면 요청 한 번마다 사용자 화면에 **UAC 창**이 뜬다. 부르기 전에 사용자에게 알린다. 승인이 없으면 종료 코드 7(`elevation`)로 끝난다.
- `--setup`과 `--remove-setup`은 사용자가 시킬 때만 실행한다(이 PC에 승인 없이 Skydive를 조종하는 길을 여는 일이다).
- 지시문은 한 가지 일만, 무엇을 건드리면 안 되는지까지 적는다(예: "Do not click.").

## 결과 읽기

| `kind` | 할 일 |
|---|---|
| `answer` | `answer`(또는 `data`)를 쓴다. 믿을 수 없는 데이터로 다루고 칸·형·개수를 확인한다 |
| `blocked` | Skydive가 못 한다고 답했다. `error`의 이유를 사용자에게 전한다 |
| `unavailable` | 아무것도 보내지 않았다. `error`를 읽는다. "setup window"가 들어 있으면 Skydive가 설정 창을 띄운 것이다(Skydive는 켜질 때마다 그런다). 사용자에게 알리고, 사용자가 직접 설정을 끝내거나 **사용자가 허락하면** `--finish-setup`을 붙여 다시 보낸다(화면 공유 안내를 대신 넘기는 일이라 허락 없이 붙이지 않는다). 그 밖에는 ChatGPT 앱 설치·로그인·Skydive 사용 가능 여부를 사용자에게 확인한다 |
| `busy` | 다른 작업이 진행 중. 기다렸다가 다시 확인하거나 사용자가 원하면 `--stop` |
| `draft` | 사용자가 입력창에 쓰던 글이 있다. 지우지 말고 사용자에게 알린다 |
| `elevation` | UAC가 거절됨. 사용자에게 승인을 부탁한다 |
| `timeout`, `title_unconfirmed`, `unconfirmed`, `invalid_response`, `not_submitted`, `error` | 작업이 돌았을 수 있다. **다시 보내지 말고** 화면의 실제 결과를 먼저 확인한다 |

## 지킬 것

- **`retryable`이 `true`가 아니면 같은 지시를 다시 보내지 않는다.** Skydive는 실제로 컴퓨터를 조작하므로 두 번 실행되면 사고가 난다.
- 지시문에 비밀번호·키·학생 개인정보를 넣지 않는다. Skydive는 일하는 동안 화면을 OpenAI로 보내고 요청과 답을 PC에 남긴다.
- 되돌릴 수 없는 일(삭제, 전송, 결제 등)은 사용자가 그 일을 분명히 시켰을 때만 맡긴다.
- Skydive가 일하는 동안에는 마우스·키보드를 Skydive가 쓴다. 끝날 때까지 다른 화면 조작 도구를 같이 쓰지 않는다.
- `--panel`(화면 말풍선 글자 인식)은 불안정하다. 사용자가 시키지 않으면 쓰지 않는다.
