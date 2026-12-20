# 스크립트(또는 실행 파일)를 관리자 권한으로 띄우고(UAC 창이 뜸) 결과 파일이 끝날 때까지 기다렸다가 내용을 찍는다.
# 사용: pwsh -File run-elevated.ps1 -Script explore-open.ps1 -OutFile out\explore-open.txt [-TimeoutSec 90] [-ScriptArgs ...]
param(
    [Parameter(Mandatory)][string]$Script,
    [Parameter(Mandatory)][string]$OutFile,
    [int]$TimeoutSec = 90,
    [string[]]$ScriptArgs = @(),
    [string]$EndMark = '--- 끝 ---'
)
$scriptPath = if ([IO.Path]::IsPathRooted($Script)) { $Script } else { Join-Path $PSScriptRoot $Script }
$outPath = if ([IO.Path]::IsPathRooted($OutFile)) { $OutFile } else { Join-Path $PSScriptRoot $OutFile }
Remove-Item $outPath -ErrorAction SilentlyContinue
try {
    Start-Process pwsh -Verb RunAs -WindowStyle Hidden -ArgumentList (@('-NoProfile', '-File', "`"$scriptPath`"") + $ScriptArgs) -ErrorAction Stop
} catch { "관리자 실행 실패: $($_.Exception.Message)"; exit 1 }
$t = 0
while ($t -lt $TimeoutSec -and -not ((Test-Path $outPath) -and (Select-String -LiteralPath $outPath -SimpleMatch $EndMark -Quiet))) { Start-Sleep 2; $t += 2 }
if (Test-Path $outPath) { Get-Content -LiteralPath $outPath } else { "결과 파일 없음 ($t 초 기다림)"; exit 2 }
