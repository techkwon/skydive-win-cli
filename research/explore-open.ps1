# 관리자 권한에서: 입력창을 펼쳐 구조를 찍고 다시 닫는다. 글을 넣거나 보내지 않는다.
param([string]$OutFile = (Join-Path $PSScriptRoot 'out\explore-open.txt'))
$null = New-Item -ItemType Directory -Force (Split-Path $OutFile)
& {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase, System.Windows.Forms
    $AE = [System.Windows.Automation.AutomationElement]
    $dump = Join-Path $PSScriptRoot 'uia-dump.ps1'
    function FindById([string]$id) {
        $p = @(Get-Process -Name Skydive -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
        foreach ($procId in $p) {
            $cond = New-Object System.Windows.Automation.AndCondition(
                (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $procId)),
                (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)))
            $e = $AE::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($e) { return $e }
        }
        return $null
    }
    function ShowFocus($tag) {
        try {
            $f = $AE::FocusedElement; $c = $f.Current
            $p = ($f.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName -replace 'PatternIdentifiers\.Pattern', '' }) -join ','
            "$tag 포커스: [$($c.ControlType.ProgrammaticName)] name='$($c.Name)' id='$($c.AutomationId)' class='$($c.ClassName)' pid=$($c.ProcessId) pat=[$p] help='$($c.HelpText)'"
        } catch { "$tag 포커스 읽기 실패: $($_.Exception.Message)" }
    }
    "시각: $(Get-Date -Format s)"
    ShowFocus '처음'
    $rest = FindById 'Rest'
    if (-not $rest) { "Rest 버튼 없음"; & $dump -MaxDepth 20 -MaxNodes 800 -TextLimit 160; "--- 끝 ---"; return }
    "Rest 버튼 찾음 → Invoke"
    $rest.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 1500
    "===== 펼친 뒤 ====="
    ShowFocus '펼친 뒤'
    & $dump -MaxDepth 20 -MaxNodes 800 -TextLimit 160
    # 닫기: Esc (빈 초안이면 편집기를 나감). Esc는 쓰던 글을 지우므로, 입력창이 비어 있고 포커스가 거기 있을 때만 보낸다.
    $ed = FindById 'TaskText'
    $focused = [System.Windows.Automation.AutomationElement]::FocusedElement
    if (-not $ed -or $ed.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value.Length -gt 0 -or -not $focused -or $focused.Current.AutomationId -ne 'TaskText') {
        "입력창에 글이 있거나 포커스가 다른 곳에 있어 Esc를 보내지 않음"; "--- 끝 ---"; return
    }
    "Esc 보냄"
    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    Start-Sleep -Milliseconds 1200
    "===== 닫은 뒤 ====="
    ShowFocus '닫은 뒤'
    & $dump -MaxDepth 20 -MaxNodes 800 -TextLimit 160
    "--- 끝 ---"
} *> $OutFile
