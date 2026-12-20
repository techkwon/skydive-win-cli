# 관리자 권한 점검: 권한 수준 + Skydive UI 자동화 트리 + 좌표 찍기
# 결과는 research\out\probe-admin.txt 에 쓴다.
param([string]$OutFile = (Join-Path $PSScriptRoot 'out\probe-admin.txt'))
$null = New-Item -ItemType Directory -Force (Split-Path $OutFile)
& {
    "시각: $(Get-Date -Format s)"
    "무결성: " + ((whoami /groups | Select-String 'S-1-16-') -join ' ').Trim()
    "관리자 여부: " + ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    ""
    & (Join-Path $PSScriptRoot 'uia-dump.ps1') -ProcessName Skydive -MaxDepth 20 -MaxNodes 800 -TextLimit 120
    ""
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase
    $AE = [System.Windows.Automation.AutomationElement]
    $w = [System.Windows.Automation.TreeWalker]::RawViewWalker
    function Show($e, $tag) {
        try {
            $c = $e.Current
            $p = ($e.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName -replace 'PatternIdentifiers\.Pattern', '' }) -join ','
            $r = $c.BoundingRectangle
            "{0} [{1}] name='{2}' id='{3}' class='{4}' pid={5} fw='{6}' rect=({7},{8} {9}x{10}) pat=[{11}]" -f $tag,
                ($c.ControlType.ProgrammaticName -replace 'ControlType\.', ''), $c.Name, $c.AutomationId, $c.ClassName, $c.ProcessId, $c.FrameworkId,
                [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height, $p
        } catch { "$tag (실패 $($_.Exception.Message))" }
    }
    # 알약 창 자리: Overlay 창의 가운데를 찍는다
    $pids = @(Get-Process -Name Skydive -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
    $top = $w.GetFirstChild($AE::RootElement)
    while ($null -ne $top) {
        try {
            if ($pids -contains $top.Current.ProcessId -and -not $top.Current.BoundingRectangle.IsEmpty) {
                $r = $top.Current.BoundingRectangle
                $x = [int]($r.X + $r.Width / 2); $y = [int]($r.Y + $r.Height / 2)
                "--- FromPoint $x,$y (창 class=$($top.Current.ClassName)) ---"
                try {
                    $e = $AE::FromPoint((New-Object System.Windows.Point $x, $y))
                    $cur = $e; $i = 0
                    while ($null -ne $cur -and $i -lt 10) { Show $cur "  up$i"; $cur = $w.GetParent($cur); $i++ }
                } catch { "  실패: $($_.Exception.Message)" }
            }
        } catch {}
        $top = $w.GetNextSibling($top)
    }
    "--- 끝 ---"
} *> $OutFile
