# 관리자 권한에서: Skydive가 꺼진 상태에서 보내 본다. run-elevated.ps1로 실행한다. 결과는 out\e2e-cold.txt
# 주의: 실행 중인 Skydive를 끈다(작업 중이면 하지 않는다). 실제 Skydive에 작업을 보내고, --finish-setup으로 Skydive 설정 창을 넘긴다.
$exe = Join-Path $PSScriptRoot '..\dist\skydive-win-cli.exe'
$out = Join-Path $PSScriptRoot 'out\e2e-cold.txt'
$null = New-Item -ItemType Directory -Force (Split-Path $out)
& {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $c = (& $exe --check --json) | ConvertFrom-Json
    "처음: running=$($c.skydive_running) composer=$($c.composer) busy=$($c.busy)"
    if ($c.busy) { "작업 중이라 끄지 않고 멈춤"; "--- 끝 ---"; return }
    Get-Process Skydive -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep 3
    "끈 뒤 Skydive 프로세스: $(@(Get-Process Skydive -ErrorAction SilentlyContinue).Count)"
    $c = (& $exe --check --json) | ConvertFrom-Json
    "끈 뒤 점검: running=$($c.skydive_running) composer=$($c.composer)"
    "##### 1 --no-launch (기대: unavailable, 종료 3)"
    $o = & $exe --json --no-launch --timeout 60 'This must not be sent.' 2>&1; "exit=$LASTEXITCODE"; $o
    "##### 2 꺼진 상태에서 보내기 (기대: unavailable, 설정 창 안내, 아무것도 안 보냄)"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $o = & $exe --json --timeout 120 'This must not be sent.' 2>&1; "exit=$LASTEXITCODE ($([math]::Round($sw.Elapsed.TotalSeconds,1))s)"; $o
    & $exe --check --json
    "##### 3 --finish-setup (기대: 설정 창을 끝내고 답 42)"
    $sw.Restart()
    $o = & $exe --json --finish-setup --timeout 120 'Without clicking or typing anything, tell me what 20 plus 22 is.' 2>&1; "exit=$LASTEXITCODE ($([math]::Round($sw.Elapsed.TotalSeconds,1))s)"; $o
    & $exe --check --json
    "##### 4 다시 끄고, 꺼진 상태에서 바로 --finish-setup (기대: 답 33)"
    Get-Process Skydive -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 3
    $sw.Restart()
    $o = & $exe --json --finish-setup --timeout 120 'Without clicking or typing anything, tell me what 30 plus 3 is.' 2>&1; "exit=$LASTEXITCODE ($([math]::Round($sw.Elapsed.TotalSeconds,1))s)"; $o
    "##### 5 설정을 중간까지만 한 상태(입력창이 설정 창과 함께 보임). 기대: 옵션 없이는 안 보냄, 점검 setup, --finish-setup은 이어서 끝내고 답 9"
    Get-Process Skydive -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 3
    $null = & $exe --json --timeout 60 'This must not be sent.' 2>&1    # Skydive를 띄운다(설정 창에서 멈춤)
    Add-Type -AssemblyName System.Windows.Forms; Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes
    $AE = [System.Windows.Automation.AutomationElement]; $TS = [System.Windows.Automation.TreeScope]
    function ById($id) {
        $p = @(Get-Process Skydive -ErrorAction SilentlyContinue | ForEach-Object Id)
        foreach ($w in $AE::RootElement.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
            try { if ($p -contains $w.Current.ProcessId) { $e = $w.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id))); if ($e) { return $e } } } catch {}
        }
        $null
    }
    foreach ($n in 1, 2) { $b = ById 'Next'; if ($b) { $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }; Start-Sleep -Milliseconds 2500 }
    if (ById 'ShortcutHeading') { [System.Windows.Forms.SendKeys]::SendWait('^+ '); Start-Sleep 3 }
    "손으로 넘긴 뒤: 입력창=$([bool](ById 'TaskText')) 음성 쪽=$([bool](ById 'VoiceInstruction'))"
    $o = & $exe --json --timeout 60 'This must not be sent.' 2>&1; "옵션 없이 exit=$LASTEXITCODE"; $o
    & $exe --check --json
    $sw.Restart()
    $o = & $exe --json --finish-setup --timeout 120 'Without clicking or typing anything, tell me what 4 plus 5 is.' 2>&1; "exit=$LASTEXITCODE ($([math]::Round($sw.Elapsed.TotalSeconds,1))s)"; $o
    & $exe --check --json
    "--- 끝 ---"
} *> $out
