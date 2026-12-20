# 관리자 권한에서: --panel(말풍선 글자 인식)을 새 질문으로 시험하고 시점 기록을 남긴다. 결과는 out\e2e-panel.txt
$exe = Join-Path $PSScriptRoot '..\src\bin\Release\skydive-win-cli.exe'
$out = Join-Path $PSScriptRoot 'out\e2e-panel.txt'
$dump = Join-Path $PSScriptRoot 'out\dump'
Remove-Item $dump -Recurse -Force -ErrorAction SilentlyContinue
$null = New-Item -ItemType Directory -Force $dump
& {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $o = & $exe --json --panel --timeout 90 --dump-dir $dump 'Without clicking or typing anything, tell me what 13 times 14 is.' 2>&1
    "exit=$LASTEXITCODE"; $o
    "--- trace"; Get-Content (Join-Path $dump 'trace.txt') -ErrorAction SilentlyContinue
    "--- 끝 ---"
} *> $out
