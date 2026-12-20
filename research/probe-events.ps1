# 관리자 권한에서: 이벤트 기록기를 켜고 시험 지시를 보낸다.
param([string]$Prompt = 'Without clicking or typing anything, tell me what 12 times 12 is.')
$out = Join-Path $PSScriptRoot 'out'
$null = New-Item -ItemType Directory -Force $out
$ev = Join-Path $out 'events.txt'
Remove-Item $ev -ErrorAction SilentlyContinue
$p = Start-Process (Join-Path $PSScriptRoot 'EventProbe\bin\Release\net48\EventProbe.exe') -ArgumentList "`"$ev`"", '45' -WindowStyle Hidden -PassThru
Start-Sleep -Seconds 3
& (Join-Path $PSScriptRoot 'explore-submit.ps1') -Prompt $Prompt -WatchSec 30 -PollMs 500 -OutFile (Join-Path $out 'probe-events-ui.txt')
$p.WaitForExit(60000) | Out-Null
Add-Content -LiteralPath (Join-Path $out 'probe-events-ui.txt') -Value '--- 모두 끝 ---'
