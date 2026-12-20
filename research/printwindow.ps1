# Skydive 프로세스의 최상위 창을 하나씩 PrintWindow로 찍어 본다(조사용).
param([string]$OutDir = (Join-Path $PSScriptRoot 'out\pw'))
$null = New-Item -ItemType Directory -Force $OutDir
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class W {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public static List<IntPtr> For(uint pid) { var l = new List<IntPtr>(); EnumWindows((h, p) => { uint w; GetWindowThreadProcessId(h, out w); if (w == pid) l.Add(h); return true; }, IntPtr.Zero); return l; }
}
'@
[void][W]::SetProcessDPIAware()
$i = 0
foreach ($p in (Get-Process -Name Skydive -ErrorAction SilentlyContinue)) {
    foreach ($h in [W]::For([uint32]$p.Id)) {
        $sb = New-Object System.Text.StringBuilder 256; [void][W]::GetClassName($h, $sb, 256)
        $r = New-Object W+RECT; [void][W]::GetWindowRect($h, [ref]$r)
        $w = $r.R - $r.L; $ht = $r.B - $r.T
        $vis = [W]::IsWindowVisible($h); $ex = [W]::GetWindowLong($h, -20)
        "hwnd=0x{0:X} class={1} rect={2},{3} {4}x{5} visible={6} exstyle=0x{7:X}" -f [int64]$h, $sb, $r.L, $r.T, $w, $ht, $vis, $ex
        if (-not $vis -or $w -le 0 -or $ht -le 0) { continue }
        foreach ($flag in 0, 2) {
            $bmp = New-Object System.Drawing.Bitmap $w, $ht, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [System.Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc()
            $ok = [W]::PrintWindow($h, $hdc, [uint32]$flag)
            $g.ReleaseHdc($hdc); $g.Dispose()
            $f = Join-Path $OutDir ("w{0}-flag{1}.png" -f $i, $flag)
            $bmp.Save($f); $bmp.Dispose()
            "   PrintWindow flag=$flag ok=$ok → $f ($((Get-Item $f).Length) bytes)"
        }
        $i++
    }
}
