# 관리자 권한에서: --panel(화면 말풍선 글자 인식)로 답 읽기 시점을 기록하며 긴 영어 답을 두 번 받아 본다. 결과는 out\e2e-answer.txt
# 주의: 실제 Skydive에 작업을 두 번 보낸다. out\dump에는 화면 캡처가 남는다(올리지 말 것).
$exe = Join-Path $PSScriptRoot '..\src\bin\Release\skydive-win-cli.exe'
$out = Join-Path $PSScriptRoot 'out\e2e-answer.txt'
$dump = Join-Path $PSScriptRoot 'out\dump'
Remove-Item $dump -Recurse -Force -ErrorAction SilentlyContinue
$null = New-Item -ItemType Directory -Force $dump
& {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    foreach ($q in 'Without clicking or typing anything, explain in two sentences why the sky is blue.',
                   'Without clicking or typing anything, explain in two sentences why the sea is salty.') {
        "##### $q"
        $o = & $exe --json --panel --timeout 90 --dump-dir $dump $q 2>&1
        "exit=$LASTEXITCODE"
        $o
        "--- trace"
        Get-Content (Join-Path $dump 'trace.txt') -ErrorAction SilentlyContinue
        Remove-Item (Join-Path $dump 'trace.txt') -ErrorAction SilentlyContinue
        ""
    }
    "--- 끝 ---"
} *> $out
