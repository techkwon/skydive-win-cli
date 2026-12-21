# skydive-win-cli

**English** | [한국어](README.ko.md)

Send a task to **Skydive** — the computer-use feature of the ChatGPT desktop app on Windows — from the command line, and get the answer back as text, lines, or JSON.

This is an unofficial Windows counterpart of [skydive-mac-cli](https://github.com/PallavAg/skydive-mac-cli) by PallavAg (MIT). The reply protocol (a title reply carrying a random marker) and the option names come from that project. It is not made or endorsed by OpenAI.

```powershell
skydive-win-cli "Without clicking anything, tell me which window is in front."
```

```powershell
skydive-win-cli --format json "Read the visible departures board. Return an array of objects with time and destination."
```

## Read this first

- **It needs administrator rights.** Skydive runs at high integrity (with `uiAccess`), so a normal process cannot put text into its composer. Started from a normal prompt, the tool **asks for elevation (UAC) itself** and relays the result back to your console: one prompt per request. There is no prompt from an elevated terminal, or anywhere after a one-time `--setup` (see [Running without the UAC prompt](#running-without-the-uac-prompt---setup)). The macOS tool needs a one-time Accessibility grant instead; this is the main difference on Windows.
- **Skydive sends your screen to OpenAI while it works, and keeps the request and the answer in a local task store.** Close anything that must not be seen, and never put passwords or personal data in a task.
- **A short instruction is appended to your task.** It asks Skydive to finish silently by writing `OK <answer> <marker>` into the task title (see [How the answer comes back](#how-the-answer-comes-back)). The marker shows the answer belongs to this request. It does not show the answer is correct.
- Skydive is new and the app may change under this tool. Verified against the ChatGPT app (`OpenAI.Codex`) 26.1215.5372.0, task-store schema 4, on 2026-12-20.

## Requirements

- Windows 10/11 x64 with .NET Framework 4.8 (included in Windows)
- The ChatGPT desktop app, with an account that has Skydive and has finished Skydive's first-run setup
- **Skydive should already be running with its setup finished.** If it is not running, the tool starts it — but every time Skydive is started it first opens its "Set Up Skydive" window (welcome, screen-sharing notice, "press the shortcut", voice, a practice task, how to stop) instead of the composer. While that window is open the tool sends nothing, even if the composer is visible next to it: it stops with `unavailable` ("Skydive is showing its setup window…"). Either finish the setup yourself, or pass `--finish-setup`. `--check --json` shows this state as `"composer":"setup"` (only when elevated or after `--setup`; otherwise `composer` is `"unknown"`)
- An account that can approve administrator prompts

## Install

You only need the single file `skydive-win-cli.exe`: download it from the [Releases](../../releases) page, or build it as shown below. Put it anywhere and run it. The binary is unsigned, so use one you built yourself or got from a source you trust.

To build (needs the .NET SDK 8 or later, plus Rust `stable-x86_64-pc-windows-msvc` for the `--setup` launcher):

```powershell
pwsh -File build.ps1
```

The result is `dist\skydive-win-cli.exe`. Without Rust, `dotnet build src\SkydiveWinCli.csproj -c Release` still builds a working tool, but that build cannot do `--setup`.

## Usage

```text
skydive-win-cli [options] "task text"
skydive-win-cli [options] -            read the task from standard input
skydive-win-cli --check [--json]       report readiness; sends nothing, no UAC prompt
skydive-win-cli --stop [--json]        press Skydive's Stop button if a task is running
skydive-win-cli --setup                approve once; later runs need no UAC prompt
skydive-win-cli --remove-setup         undo --setup
```

**`--format` chooses the shape of the answer. `--json` wraps the result in a status envelope.** (Same as the macOS tool.)

| `--format` | Plain output | With `--json` |
|---|---|---|
| `text` (default) | the answer text | `answer` string |
| `lines` | one item per line | `answer` (joined with newlines) and `data` (array of strings) |
| `json` | one compact JSON object or array | `answer` (JSON text) and `data` (the parsed value) |

| Option | Meaning |
|---|---|
| `--timeout <sec>` | Total time allowed, including getting the composer ready (default 180). If it runs out before sending, nothing is sent; after sending, the tool stops waiting but the task keeps running. Confirming that Skydive received the request can take up to 15 more seconds, and reading the title after the task finishes up to about 3 more |
| `--keep-open` | Submit with Ctrl+Enter, which asks Skydive to reopen its composer afterwards |
| `--no-launch` | Fail if Skydive is not running or its composer is hidden, instead of launching it from the Start menu. A composer that is merely collapsed to the pill is still opened |
| `--finish-setup` | If Skydive shows its setup window, click through it and then send. It only acts on the pages it knows (recognised by their elements and by the English label of their next button), once each: it presses that page's own next button (Continue / Continue without voice / Skip / Done), and on the shortcut page it brings the setup window to the front and presses Ctrl+Shift+Space once. After each press it waits for the page to change and never presses again. It does not turn on voice, skips the practice task, and stops without sending on an unknown page, a page with a choice (checkbox, radio button, list) or a different shortcut. **This continues past Skydive's screen-sharing notice on your behalf**, so use it only if you have read that notice before. Adds about 10–20 seconds |
| `--panel` | Do not ask for a title reply; read the on-screen answer bubble with OCR. **Unreliable** (see [Limits](#limits)) |
| `--title`, `--no-activate` | Accepted for compatibility with the macOS tool. Title replies are the default, and focus always returns to the window you were using |
| `--version`, `--help` | |

Tabs and line breaks in the task become spaces. The task plus the appended instruction must fit in 8,192 UTF-8 bytes.

### Running without the UAC prompt (`--setup`)

```powershell
skydive-win-cli --setup
```

After **one** UAC approval:

1. The executable and a small launcher (`skydive-broker-launch.exe`) are placed in `C:\Program Files\skydive-win-cli\`, which only administrators can modify.
2. A scheduled task named `skydive-win-cli broker` is registered to run that launcher with highest privileges. The launcher discards the environment it inherits and starts the helper with a fresh one.
3. From then on, a normal-privilege run wakes that task, hands its request over a named pipe, and gets the result back. No UAC prompt appears.

Know what you are enabling:

- **Any program running under your account can then make Skydive do things without a prompt.** Skydive sees your screen and controls your mouse and keyboard. Do not use `--setup` on a PC where you run software you do not trust.
- The elevated helper only submits a task, presses Stop, or runs the readiness check. It has no way to run other commands or write files on request.
- What is enforced: only files in the protected folder run elevated; the pipe is open only to the installing user; the caller checks that the process on the other end is that installed file running at a higher integrity level; the helper does not inherit user environment variables (this closes the route where a normal process sets something like `COR_PROFILER` to load a DLL into an elevated .NET process); and at install time the file being copied is checked to be the same file as the program you approved.
- It is still **not as strong a boundary as the UAC prompt.** Another program under the same account can block the helper (for example by taking the pipe name first) or feed the caller a fake result. Because the binary is unsigned, a file replaced *before* you launch `--setup` cannot be detected. Run `--setup` from a copy you trust.
- One account per PC: the install folder and the task name are shared, so `--setup` and `--remove-setup` refuse to touch a setup that belongs to another account.
- The account that approves must be the account that uses it. It does not work for a standard account that types a separate administrator password.
- After replacing the executable with a newer build, run `--setup` again. If the installed copy differs, the tool says so and falls back to the UAC path.
- After `--setup`, the `CODEX_HOME` environment variable is ignored and the default task store under `~\.codex` is used.
- Undo with `skydive-win-cli --remove-setup` (one UAC prompt). It deletes the scheduled task and the installed copy.

### JSON status envelope

```json
{"ok":true,"submitted":true,"elapsed_ms":5476,"kind":"answer",
 "answer":"{\"country\":\"France\",\"capital\":\"Paris\"}","lines":["…"],"error":null,"retryable":false,
 "task_id":23,"submission_id":"85F8BF85-…","state":"done","answer_source":"title","answer_fresh":true,
 "mode":"title","data":{"country":"France","capital":"Paris"}}
```

| Field | Meaning |
|---|---|
| `ok` | `true` when the task finished and an answer with the right marker was received |
| `submitted` | whether Skydive is confirmed to have received the request |
| `kind` | `answer`; `blocked` (Skydive said it could not do it; the reason is in `error`); `title_unconfirmed` (finished without a marked title); `invalid_response` (not valid for `lines` or `json`); `busy`; `draft`; `timeout`; `unavailable`; `title_store`; `elevation`; `not_submitted`; `unconfirmed`; `task_<state>`; `usage`; `error`; `setup`, `setup_removed`, `setup_failed`. `--stop` gives `stopped` (Stop was pressed) or `idle` (nothing was running). `--panel` can also give `no_answer` and `answer_unreadable` |
| `answer` / `lines` / `data` | the answer. `data` is present only for `lines` and `json` |
| `error` | a human-readable message, or `null` |
| `retryable` | `true` only when the request **definitely was not sent**, so sending again cannot duplicate it. It is never `true` once Enter has been pressed |
| `task_id`, `submission_id`, `state` | values from Skydive's task record |
| `mode`, `answer_source` | `title` or `panel` / `title`, `ocr`, or `none` |

### Exit codes

| Code | Meaning |
|---|---|
| 0 | success |
| 1 | other error, including "finished but the answer could not be confirmed" |
| 2 | bad arguments |
| 3 | Skydive not found, composer could not be opened (for example Skydive is showing its setup window), or task store unreadable (`unavailable`, `title_store`); nothing was sent |
| 4 | another task is running (`busy`); nothing was sent |
| 5 | the composer holds an unsent draft (`draft`); it is left untouched |
| 6 | timed out; the task may still be running |
| 7 | administrator rights were not granted (for example, UAC was declined) |
| 8 | could not confirm that the task was submitted |
| 9 | the task ended in a state other than `done` |
| 10 | Skydive reported it was blocked (`blocked`) |

The numbers differ from the macOS tool. Agents should read `kind` and `retryable`.

## Rules the tool follows

- **It never resends on its own.** If `submitted` is `true` or there is no answer, check what actually happened before trying again.
- **It never deletes your draft.** If the composer already has text, it stops with `draft`. It only clears text that is character-for-character what it typed itself. The composer is checked again right before the text is put in, but the check and the write cannot be made one atomic step: if you start typing into Skydive in the few milliseconds between them, those keystrokes can be overwritten. Do not type into the Skydive composer while a request is being sent.
- **It never interrupts a running task.** It stops with `busy`.
- **One request at a time.** Preparing and sending is serialized across processes; a second request that arrives during that moment gets `busy` and sends nothing.
- The task store is opened read-only and only the `tasks` table is read. The encrypted conversation history (`history_items`) is neither read nor decrypted, and the app's internal pipe is not used.

## How the answer comes back

1. The elevated helper finds Skydive's composer (`TaskText`) through UI Automation. If Skydive is collapsed to its pill it presses the pill (`Rest`); if it is hidden it opens Skydive from its Start menu entry.
2. It appends this instruction to your task and presses Enter (same wording as the macOS tool; `A1B2C3D4` is random per request):
   `Finish silently by setting this task's title to “OK <answer> A1B2C3D4” or “NO <reason> A1B2C3D4” if blocked. Replace the placeholder with the complete result. … No on-screen or typed reply.`
3. In Skydive's local task store (the `tasks` table of `~\.codex\skydive\tasks\…\primary.sqlite3`), it looks for a task created after the last one that existed before submitting, whose request text matches exactly, and waits until it is `done`.
4. If that task's title is `OK … <marker>`, the middle is the answer. If the marker is missing or the title looks truncated, the tool reports `title_unconfirmed` and does not resend.

Simple questions took about 5 to 7 seconds.

## Limits

- **`--panel` is unreliable.** It is the older approach: capture the answer bubble and run OCR on it. It has worked (15 to 22 seconds), but it has also returned `no_answer` because no bubble was drawn, and on a PC with only the Korean OCR language it misread English (`minerals` as `mmerals`, `of` as `0f`). Use it only when title replies are not possible.
- An answer ending in `...` or `…` is treated as truncated and reported as `title_unconfirmed` (same rule as the macOS tool). A `lines` item containing a control character is `invalid_response`.
- A task the user stopped is also recorded as `done`. It has no title reply, so the result is `title_unconfirmed`.
- Skydive decides how much fits in a title. About 3.7 KB (a 150-line list) came back intact here; longer answers were not tested. The macOS project measured about 6 KB.
- `--finish-setup` presses a real key combination (Ctrl+Shift+Space). The tool checks the page and puts the setup window in front first, but a key press is system-wide: if the screen changes in the few milliseconds between that check and the press, it could reach another program.
- The setup pages were mapped on one Skydive build (ChatGPT app 26.1215). `--finish-setup` only recognises those pages with English button labels; on anything else it is meant to stop and tell you to finish by hand, but it cannot recognise a changed page that looks exactly like a known one.
- In testing, one `--finish-setup` run out of about fifteen finished the setup and pressed Enter, but no task ever appeared in Skydive's task store; it ended as `timeout` with `"submitted":true`. The cause was not found and it did not happen again. As with any `timeout`, check Skydive before sending again.
- With `--keep-open`, the composer still stayed collapsed after a title-reply task. The next request worked normally.
- `--format json` does not reject duplicate keys (the macOS tool does). Treat the value as untrusted data and validate its fields, types, and counts.
- If there are several Skydive profiles (task-store folders), the most recently written one is used.
- Not tested: `--no-launch` while Skydive is not running, `--setup` after a reboot or sign-out, multiple monitors, a PC where a different account approves elevation, and any PC other than the author's.
- `setup` in the macOS tool installs an agent skill. `--setup` here means something different: running without the UAC prompt.
- In the macOS tool but not here: skill installation, `--demo`, `--shortcut`, `--timing`, `--quiet`, and npm distribution.

## Repository layout

- `src\` — the tool (C#, .NET Framework 4.8)
- `launcher\` — the native launcher used by `--setup` (Rust, one file)
- `build.ps1` — full build; output goes to `dist\`
- `research\` — investigation notes and test tools (`README.md`, in Korean)
- `SKILL.md` — usage guide for coding agents such as Claude Code (in Korean)
- `LICENSE` — MIT, including the license notice of skydive-mac-cli

## Tests

- Checks that run without Skydive (15 cases of title parsing and answer shaping): `powershell -File research\unit-title.ps1`
- Records and scripts of tests against the real Skydive: `research\README.md` and `research\e2e-*.ps1`. These need administrator rights and really submit tasks.

## Credits

The idea, the title-reply protocol, the instruction wording, and the option names are from [skydive-mac-cli](https://github.com/PallavAg/skydive-mac-cli) by PallavAg. ChatGPT and Skydive are products of OpenAI; this project is not affiliated with OpenAI.
