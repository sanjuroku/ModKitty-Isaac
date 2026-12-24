# Checks for every window test: dragging the border, and F10. Uses the "Check" and the "$Quiet" of the test that loads it.
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Border {
  [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, int[] r);
  [DllImport("user32")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32")] public static extern void keybd_event(byte k, byte s, int f, IntPtr e);
  static void Post(IntPtr h, int m, int x, int y) { PostMessage(h, m, (IntPtr)(m == 0x202 ? 0 : 1), (IntPtr)(y << 16 | x)); }
  public static int[] Size(IntPtr h) { int[] r = new int[4]; GetWindowRect(h, r); return new[] { r[2] - r[0], r[3] - r[1] }; }
  public static string Place(IntPtr h) { int[] r = new int[4]; GetWindowRect(h, r); return string.Join(",", Array.ConvertAll(r, delegate(int v) { return v.ToString(); })); }
  public static void Drag(IntPtr h, int x, int y, int x2, int y2) { Post(h, 0x201, x, y); Post(h, 0x200, x2, y2); Post(h, 0x202, x2, y2); }
  public static void DoubleClick(IntPtr h, int x, int y) { Post(h, 0x203, x, y); Post(h, 0x202, x, y); }
  public static void Wheel(IntPtr h, int delta) { PostMessage(h, 0x20A, (IntPtr)(delta << 16), IntPtr.Zero); }
  public static int Front() { int i; GetWindowThreadProcessId(GetForegroundWindow(), out i); return i; }
}
'@
function Send-F10($From) {
    if ([Border]::Front() -ne $From) { throw 'The test window lost the focus.' }
    [Border]::keybd_event(0x79, 0, 0, 0); Start-Sleep -Milliseconds 130; [Border]::keybd_event(0x79, 0, 2, 0); Start-Sleep -Milliseconds 450
}
# The title bar folds the window (some guides keep a few rows); each page keeps its place.
function Test-Pages($Window, $U, [int]$Other, [string]$Folder) {
    $at = [Border]::Size($Window); [Border]::DoubleClick($Window, [int](60 * $U), [int](50 * $U)); Wait-Size $Window "$at" $false
    $small = [Border]::Size($Window); [Border]::DoubleClick($Window, [int](60 * $U), [int](50 * $U)); Wait-Size $Window "$at" $true
    Check 'double click on the title folds and unfolds' ($small[1] -lt $at[1] -and "$([Border]::Size($Window))" -eq "$at") "$at -> $small -> $([Border]::Size($Window))"
    Save-Window $Window "$Folder\top.png"; [Border]::Wheel($Window, -240); Start-Sleep -Milliseconds 300; Save-Window $Window "$Folder\scrolled.png"
    foreach ($x in $Other, 20) { [Border]::Drag($Window, [int]($x * $U), [int](78 * $U), [int]($x * $U), [int](78 * $U)); Start-Sleep -Milliseconds 350 }
    Save-Window $Window "$Folder\back.png"
    $a, $b, $c = 'top', 'scrolled', 'back' | ForEach-Object { (Get-FileHash "$Folder\$_.png").Hash }
    Check 'a page keeps its place' ($b -eq $c) 'scrolled and back differ'; if ($a -eq $b) { '     (this page is too short to scroll)' }
    [Border]::Wheel($Window, 1200); Start-Sleep -Milliseconds 200
}
# A busy computer can be slower: up to four seconds until the size is no longer (or again) the given one, then a moment for the end of the move.
function Wait-Size($Window, [string]$Size, [bool]$Same) {
    $end = (Get-Date).AddSeconds(4); while (("$([Border]::Size($Window))" -eq $Size) -ne $Same -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 100 }; Start-Sleep -Milliseconds 300
}
function Test-Border($Window, $Overlay, $Stand, [string]$Shot) {
    $old = [Border]::Size($Window); [Border]::Drag($Window, $old[0] - 2, $old[1] - 2, $old[0] + 98, $old[1] + 58); Wait-Size $Window "$old" $false
    $new = [Border]::Size($Window); Check 'border changes the size' ([Math]::Abs($new[0] - $old[0] - 100) -le 2 -and $new[1] -gt $old[1]) "$old -> $new, now at $([Border]::Place($Window)), screen $([Windows.Forms.Screen]::PrimaryScreen.Bounds)"
    if ($Shot) { Save-Window $Window $Shot }
    [Border]::DoubleClick($Window, $new[0] - 2, [int]($new[1] / 2)); Wait-Size $Window "$old" $true
    Check 'double click restores the size' ("$([Border]::Size($Window))" -eq "$old") "$([Border]::Size($Window))"
    if ($Quiet) { return }
    Send-F10 $Stand.Id; $ours = [Border]::Front() -eq $Overlay.Id
    if ($ours) { Send-F10 $Overlay.Id }
    Check 'F10 takes the focus and gives it back' ($ours -and [Border]::Front() -eq $Stand.Id) "taken: $ours"
}
