# 관리자 권한에서: 쓰던 글 보존(draft), --remove-setup, 다시 --setup. run-elevated.ps1로 실행한다.
# 주의: 실제 Skydive 입력창에 시험 글을 넣었다가 지우고, 이 PC의 --setup 설치를 지웠다가 다시 한다.
#       입력창에 쓰던 글이 있으면 건드리지 않고 그 시험을 건너뛴다.
$out = Join-Path $PSScriptRoot 'out\e2e-setup.txt'
$exe = Join-Path $PSScriptRoot '..\dist\skydive-win-cli.exe'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
& {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    function FindById($id) {
        $p = Get-Process Skydive -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $p) { return $null }
        $c = New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)),
            (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)))
        [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
    }
    function Run($t, $a) { "##### $t"; $o = & $exe @a 2>&1; "exit=$LASTEXITCODE"; $o | ForEach-Object { "  $_" } }
    $vpT = [System.Windows.Automation.ValuePattern]::Pattern

    "##### 1 쓰던 글(draft)"
    $edit = FindById 'TaskText'
    if (-not $edit) { $rest = FindById 'Rest'; if ($rest) { $rest.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 1500; $edit = FindById 'TaskText' } }
    $sd0 = FindById 'SavedDraft'
    if ($edit -and ($edit.GetCurrentPattern($vpT).Current.Value.Length -gt 0 -or ($sd0 -and $sd0.Current.Name.Trim().Length -gt 0))) {
        "입력창에 쓰던 글이 있어 건드리지 않고 건너뜀"
    } elseif ($edit) {
        $edit.GetCurrentPattern($vpT).SetValue('my unsent draft')
        Start-Sleep -Milliseconds 500
        Run '1b 쓰던 글이 있을 때 (draft 5 기대)' @('--json', 'This must not be sent.')
        $e2 = FindById 'TaskText'
        if ($e2) { "남은 글: '$($e2.GetCurrentPattern($vpT).Current.Value)' (그대로여야 함)"; if ($e2.GetCurrentPattern($vpT).Current.Value -ceq 'my unsent draft') { $e2.GetCurrentPattern($vpT).SetValue('') } else { "글이 바뀌어 있어 지우지 않음" } }
        else { $sd = FindById 'SavedDraft'; "입력창 닫힘, SavedDraft='$(if ($sd) { $sd.Current.Name })'" }
    } else { "입력창을 못 열어 건너뜀" }

    $dir = 'C:\Program Files\skydive-win-cli'
    Run '2 --remove-setup' @('--remove-setup', '--json')
    "폴더 남음: $(Test-Path $dir)"; schtasks /query /tn 'skydive-win-cli broker' 2>&1 | Select-Object -First 1 | ForEach-Object { "예약 작업 조회: $_" }
    Run '2b 지운 뒤 한 번 더(오류 없이 끝나야 함)' @('--remove-setup', '--json')
    Run '3 다시 --setup' @('--setup', '--json')
    "폴더 있음: $(Test-Path "$dir\skydive-win-cli.exe")"
    "--- 끝 ---"
} *> $out
