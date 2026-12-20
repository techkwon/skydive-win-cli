# 관리자 권한에서: skydive-win-cli 여러 경우를 한 번에 시험한다. 결과는 out\e2e-admin.txt
# 주의: 실제 Skydive에 작업을 보내고, 입력창에 시험 글을 넣었다가 지운다. 입력창에 쓰던 글이 있으면 그 시험은 건너뛴다.
$exe = Join-Path $PSScriptRoot '..\src\bin\Release\skydive-win-cli.exe'
$out = Join-Path $PSScriptRoot 'out\e2e-admin.txt'
$null = New-Item -ItemType Directory -Force (Split-Path $out)
& {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $AE = [System.Windows.Automation.AutomationElement]
    function FindById([string]$id) {
        foreach ($p in (Get-Process -Name Skydive -ErrorAction SilentlyContinue)) {
            $cond = New-Object System.Windows.Automation.AndCondition(
                (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $p.Id)),
                (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)))
            $e = $AE::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($e) { return $e }
        }
    }
    function Run([string]$title, [string[]]$a) {
        "##### $title"
        "args: $($a -join ' | ')"
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $o = & $exe @a 2>&1
        "exit=$LASTEXITCODE ($([int]$sw.Elapsed.TotalSeconds)s)"
        $o | ForEach-Object { "  $_" }
        ""
    }
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    "시각: $(Get-Date -Format s)"
    Run '1 관리자 점검' @('--check')
    Run '2 한국어 질문, text' @('--timeout', '90', '아무것도 클릭하거나 입력하지 말고, 대한민국의 수도가 어디인지 한 문장으로 알려 줘.')
    Run '3 긴 답, lines' @('--timeout', '90', '--format', 'lines', 'Without clicking or typing anything, explain in two sentences why the sky is blue.')

    "##### 4 진행 중(busy)"
    $job = Start-Process $exe -ArgumentList '--json', '--timeout', '25', '"Without clicking or typing anything, slowly count from 1 to 60, one number per second, then say done."' -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $PSScriptRoot 'out\e2e-long.json')
    Start-Sleep -Seconds 6
    Run '4b 진행 중에 또 보내기 → busy(4) 기대' @('--json', 'This must not be sent.')
    Run '4c 멈추기' @('--stop', '--json')
    $job.WaitForExit(40000) | Out-Null
    "4a 긴 작업 결과 exit=$($job.ExitCode): $(Get-Content (Join-Path $PSScriptRoot 'out\e2e-long.json') -Raw)"
    ""
    Start-Sleep -Seconds 3

    "##### 5 쓰던 글(draft)"
    $edit = FindById 'TaskText'
    if (-not $edit) { $rest = FindById 'Rest'; if ($rest) { $rest.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 1200; $edit = FindById 'TaskText' } }
    $sd0 = FindById 'SavedDraft'
    if ($edit -and ($edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value.Length -gt 0 -or ($sd0 -and $sd0.Current.Name.Trim().Length -gt 0))) {
        "입력창에 쓰던 글이 있어 건드리지 않고 건너뜀"
    } elseif ($edit) {
        $vp = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        $vp.SetValue('my unsent draft')
        Start-Sleep -Milliseconds 400
        Run '5b 쓰던 글이 있을 때 → draft(5) 기대' @('--json', 'This must not be sent either.')
        $edit2 = FindById 'TaskText'
        if ($edit2) { "남은 글: '$($edit2.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)' (그대로여야 함)"; if ($edit2.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ceq 'my unsent draft') { $edit2.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('') } else { "글이 바뀌어 있어 지우지 않음" } }
        else { $sd = FindById 'SavedDraft'; "입력창 닫힘, SavedDraft='$(if($sd){$sd.Current.Name})'" }
    } else { "입력창을 못 열어 5번 건너뜀" }
    ""
    Run '6 --no-launch + 줄 바꿈 든 지시 (기대: Skydive가 켜져 있으면 종료 0, 답 Paris)' @('--json', '--no-launch', '--timeout', '90', "Without clicking or typing anything, answer this:`nWhat is the capital of France?")
    "--- 끝 ---"
} *> $out
