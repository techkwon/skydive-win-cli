# 관리자 권한에서: 시험 지시를 하나 보내고, 화면 구조가 바뀔 때마다 기록한다.
param(
    [string]$Prompt = 'Reply with exactly the word pong. Do not click or type anything on my computer.',
    [int]$WatchSec = 80,
    [int]$PollMs = 300,
    [string]$ShotDir = '',
    [string]$OutFile = (Join-Path $PSScriptRoot 'out\explore-submit.txt')
)
$null = New-Item -ItemType Directory -Force (Split-Path $OutFile)
& {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase, System.Windows.Forms
    $AE = [System.Windows.Automation.AutomationElement]
    $walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
    function SkyPids { @(Get-Process -Name Skydive -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id) }
    function FindById([string]$id) {
        foreach ($procId in (SkyPids)) {
            $cond = New-Object System.Windows.Automation.AndCondition(
                (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $procId)),
                (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)))
            $e = $AE::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($e) { return $e }
        }
        return $null
    }
    function Walk($el, [int]$depth, $acc) {
        if ($depth -gt 22 -or $acc.Count -gt 900) { return }
        try {
            $c = $el.Current
            $pat = ($el.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName -replace 'PatternIdentifiers\.Pattern', '' }) -join ','
            $val = ''
            if ($pat -match 'Value') { try { $val = ' value="' + $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value + '"' } catch {} }
            $r = $c.BoundingRectangle
            $size = if ($r.IsEmpty) { 'empty' } else { '{0}x{1}@{2},{3}' -f [int]$r.Width, [int]$r.Height, [int]$r.X, [int]$r.Y }
            $flags = ''
            if ($c.IsOffscreen) { $flags += ' offscreen' }
            if (-not $c.IsEnabled) { $flags += ' disabled' }
            $name = ($c.Name -replace '\s+', ' ')
            $acc.Add(('{0}[{1}] name="{2}" id="{3}" class="{4}" pat=[{5}]{6}{7} |{8}' -f ('  ' * $depth),
                ($c.ControlType.ProgrammaticName -replace 'ControlType\.', ''), $name, $c.AutomationId, $c.ClassName, $pat, $val, $flags, $size)) | Out-Null
        } catch { return }
        $ch = $null; try { $ch = $walker.GetFirstChild($el) } catch {}
        while ($null -ne $ch) { Walk $ch ($depth + 1) $acc; try { $ch = $walker.GetNextSibling($ch) } catch { $ch = $null } }
    }
    function Snapshot {
        $acc = New-Object System.Collections.Generic.List[string]
        $p = SkyPids
        $top = $walker.GetFirstChild($AE::RootElement)
        while ($null -ne $top) {
            $tp = -1; try { $tp = $top.Current.ProcessId } catch {}
            if ($p -contains $tp) { Walk $top 0 $acc }
            try { $top = $walker.GetNextSibling($top) } catch { $top = $null }
        }
        return $acc
    }
    function Sig($lines) { (($lines | ForEach-Object { ($_ -split ' \|')[0] }) -join "`n") }

    "시각: $(Get-Date -Format s)"
    $edit = FindById 'TaskText'
    if (-not $edit) {
        $rest = FindById 'Rest'
        if (-not $rest) {
            "알약 창 없음 → 시작 메뉴 항목(Skydive)으로 열기"
            Start-Process 'shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!Skydive'
            $t = 0; while ($t -lt 20 -and -not ($rest = FindById 'Rest') -and -not ($edit = FindById 'TaskText')) { Start-Sleep -Milliseconds 500; $t++ }
            "연 뒤 상태:"; Snapshot
        }
        if (-not $edit -and $rest) {
            "Rest → Invoke"
            $rest.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $t = 0; while ($t -lt 20 -and -not ($edit = FindById 'TaskText')) { Start-Sleep -Milliseconds 250; $t++ }
        }
    }
    if (-not $edit) { "입력창을 못 찾음"; Snapshot; "--- 끝 ---"; return }
    $vp = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    "입력창 기존 값: '$($vp.Current.Value)' readonly=$($vp.Current.IsReadOnly)"
    if ($vp.Current.Value) { "쓰던 글이 있어서 멈춤(draft)"; "--- 끝 ---"; return }
    $vp.SetValue($Prompt)
    Start-Sleep -Milliseconds 400
    "넣은 뒤 값: '$($vp.Current.Value)'"
    "넣은 뒤 구조:"; Snapshot
    try { $edit.SetFocus() } catch { "SetFocus 실패: $($_.Exception.Message)" }
    Start-Sleep -Milliseconds 200
    $f = $AE::FocusedElement
    "포커스: id='$($f.Current.AutomationId)' pid=$($f.Current.ProcessId)"
    if ((SkyPids) -notcontains $f.Current.ProcessId) { "포커스가 Skydive가 아니라 Enter를 안 보냄"; "--- 끝 ---"; return }
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    $start = Get-Date
    "Enter 보냄 $(Get-Date -Format HH:mm:ss.fff)"
    $prev = ''
    $lastShot = [datetime]::MinValue; $shotN = 0
    if ($ShotDir) {
        $null = New-Item -ItemType Directory -Force $ShotDir
        Add-Type -AssemblyName System.Drawing
        Add-Type 'using System.Runtime.InteropServices; public static class DpiX { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
        [void][DpiX]::SetProcessDPIAware()
    }
    while (((Get-Date) - $start).TotalSeconds -lt $WatchSec) {
        if ($ShotDir -and ((Get-Date) - $lastShot).TotalMilliseconds -ge 900) {
            # 화면 위쪽 가운데(알약·작업 창 자리)만 찍는다
            $bmp = New-Object System.Drawing.Bitmap 1500, 620
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.CopyFromScreen(690, 60, 0, 0, (New-Object System.Drawing.Size 1500, 620))
            $bmp.Save((Join-Path $ShotDir ('shot-{0:D2}-{1:N1}s.png' -f $shotN, ((Get-Date) - $start).TotalSeconds)))
            $g.Dispose(); $bmp.Dispose(); $shotN++; $lastShot = Get-Date
        }
        $snap = Snapshot
        $sig = Sig $snap
        if ($sig -ne $prev) {
            "===== +{0:N1}초 구조 바뀜 ({1}줄) =====" -f ((Get-Date) - $start).TotalSeconds, $snap.Count
            $snap
            $prev = $sig
        }
        Start-Sleep -Milliseconds $PollMs
    }
    "--- 끝 ---"
} *> $OutFile
