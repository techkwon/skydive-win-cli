# 관리자 권한에서: 제목 답 방식(기본)과 --panel을 시험한다. 결과는 out\e2e-title.txt
$exe = Join-Path $PSScriptRoot '..\src\bin\Release\skydive-win-cli.exe'
$out = Join-Path $PSScriptRoot 'out\e2e-title.txt'
& {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    function Run([string]$title, [string[]]$a) {
        "##### $title"
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $o = & $exe @a 2>&1
        "exit=$LASTEXITCODE ($([int]$sw.Elapsed.TotalSeconds)s)"
        $o | ForEach-Object { "  $_" }
        ""
    }
    Run '1 한국어, text' @('--timeout', '90', '아무것도 클릭하거나 입력하지 말고, 대한민국의 수도가 어디인지 한 문장으로 알려 줘.')
    Run '2 영어 두 문장, text' @('--timeout', '90', 'Without clicking or typing anything, explain in two sentences why the sea is salty.')
    Run '3 lines' @('--timeout', '90', '--format', 'lines', 'Without clicking or typing anything, list the three primary colors of light.')
    Run '4 json + 봉투' @('--timeout', '90', '--json', '--format', 'json', 'Without clicking or typing anything, return an object with keys country and capital for France.')
    Run '5 json, 봉투 없음' @('--timeout', '90', '--format', 'json', 'Without clicking or typing anything, return an array of the first three prime numbers as numbers.')
    Run '6 text + 봉투, 줄 바꿈 든 지시' @('--timeout', '90', '--json', "Without clicking or typing anything, answer this:`nWhat is 17 times 23?")
    Run '7 --panel(말풍선 글자 인식) + 봉투' @('--timeout', '90', '--json', '--panel', 'Without clicking or typing anything, tell me what 9 times 8 is.')
    "--- 끝 ---"
} *> $out
