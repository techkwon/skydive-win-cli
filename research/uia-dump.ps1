# UI 자동화 트리 덤프 (0단계 조사용)
# 사용: pwsh -File uia-dump.ps1 -ProcessName Skydive [-MaxDepth 12] [-MaxNodes 600]
param(
    [string]$ProcessName = 'Skydive',
    [int]$MaxDepth = 12,
    [int]$MaxNodes = 600,
    [int]$TextLimit = 80
)
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$AE = [System.Windows.Automation.AutomationElement]
$walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
$script:count = 0

function Short([string]$s) {
    if ($null -eq $s) { return '' }
    $s = $s -replace '\s+', ' '
    if ($s.Length -gt $TextLimit) { return $s.Substring(0, $TextLimit) + '...' }
    return $s
}

function Dump($el, [int]$depth) {
    if ($script:count -ge $MaxNodes -or $depth -gt $MaxDepth) { return }
    $script:count++
    try {
        $c = $el.Current
        $patterns = ($el.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName -replace 'PatternIdentifiers\.Pattern', '' }) -join ','
        $r = $c.BoundingRectangle
        $rect = if ($r.IsEmpty) { 'empty' } else { '{0},{1} {2}x{3}' -f [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height }
        $flags = @()
        if ($c.IsOffscreen) { $flags += 'offscreen' }
        if (-not $c.IsEnabled) { $flags += 'disabled' }
        if ($c.HasKeyboardFocus) { $flags += 'FOCUS' }
        $line = '{0}[{1}] name="{2}" id="{3}" class="{4}" rect=({5}) pat=[{6}] {7}' -f ('  ' * $depth),
            ($c.ControlType.ProgrammaticName -replace 'ControlType\.', ''), (Short $c.Name), $c.AutomationId, $c.ClassName, $rect, $patterns, ($flags -join ' ')
        if ($c.AcceleratorKey) { $line += ' accel="' + $c.AcceleratorKey + '"' }
        if ($c.AccessKey) { $line += ' access="' + $c.AccessKey + '"' }
        $line
    } catch { ('  ' * $depth) + '(읽기 실패: ' + $_.Exception.Message + ')'; return }
    $child = $null
    try { $child = $walker.GetFirstChild($el) } catch {}
    while ($null -ne $child) {
        Dump $child ($depth + 1)
        try { $child = $walker.GetNextSibling($child) } catch { $child = $null }
    }
}

$pids = @(Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
if ($pids.Count -eq 0) { "프로세스 없음: $ProcessName"; exit 2 }
"프로세스 $ProcessName pid: $($pids -join ', ')"
$root = $AE::RootElement
$top = $walker.GetFirstChild($root)
$found = 0
while ($null -ne $top) {
    $tp = -1
    try { $tp = $top.Current.ProcessId } catch {}
    if ($pids -contains $tp) {
        $found++
        "===== 최상위 창 (pid $tp, hwnd 0x{0:X}) =====" -f $top.Current.NativeWindowHandle
        Dump $top 0
    }
    try { $top = $walker.GetNextSibling($top) } catch { $top = $null }
}
"최상위 창 $found 개, 노드 $script:count 개"
