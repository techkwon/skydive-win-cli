# 관리자 권한에서: 창 단위 캡처 시험 + 비교용 전체 화면 캡처
$out = Join-Path $PSScriptRoot 'out'
& {
    & (Join-Path $PSScriptRoot 'printwindow.ps1') -OutDir (Join-Path $out 'pw-admin')
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size)
    $bmp.Save((Join-Path $out 'pw-admin\screen.png')); $g.Dispose(); $bmp.Dispose()
    "--- 끝 ---"
} *> (Join-Path $out 'probe-pw.txt')
