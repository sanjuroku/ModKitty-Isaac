# Tests the window of a guide mod with a stand-in game. A window opens for about 12 seconds and must stay in front.
# Example: test.ps1 -Mod isaac-guide -Game 'G:\...\The Binding of Isaac Rebirth' -More '--data C:\temp\data' -SearchTab 3 -Tabs 4
param([Parameter(Mandatory)][string]$Mod, [Parameter(Mandatory)][string]$Game, [string]$More = '', [int]$SearchTab = -1, [int]$Tabs = 1, [string]$Press = '', [string]$Hover = '', [switch]$Stick, [string]$Work = (Join-Path $env:TEMP "ModKitty-$Mod"), [switch]$Quiet)
$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) "mods\$Mod"
$info = Get-Content "$root\mod.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$script:Fails = 0
function Check($Name, $Ok, $Info) { if ($Ok) { "PASS $Name" } else { $script:Fails++; "FAIL $Name | $Info" } }
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class V {
  public delegate bool Each(IntPtr h, IntPtr p);
  [DllImport("user32")] public static extern bool EnumWindows(Each e, IntPtr p);
  [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, int[] r);
  [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32")] public static extern void keybd_event(byte k, byte s, int f, IntPtr e);
  [DllImport("user32")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, int f);
  [DllImport("user32")] public static extern bool SetProcessDPIAware();
  [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i);
  // The text over a transparent background is a window of its own; clicks go through it.
  public static IntPtr[] Of(int pid) { return Array.FindAll(All(pid), delegate(IntPtr h) { return (GetWindowLong(h, -20) & 0x20) == 0; }); }
  public static IntPtr[] All(int pid) { var l = new System.Collections.Generic.List<IntPtr>(); EnumWindows(delegate(IntPtr h, IntPtr p) { int i; GetWindowThreadProcessId(h, out i); if (i == pid && IsWindowVisible(h)) l.Add(h); return true; }, IntPtr.Zero); return l.ToArray(); }
  [DllImport("user32")] public static extern bool GetClipCursor(int[] r);
  public static bool Locked() { int[] r = new int[4]; GetClipCursor(r); return r[2] - r[0] < 1500 && r[3] - r[1] < 1000; }
  [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] public static extern bool GetCursorPos(int[] p);
  public static int Front() { int i; GetWindowThreadProcessId(GetForegroundWindow(), out i); return i; }
  public static void Click(IntPtr h, int x, int y) { IntPtr l = (IntPtr)(y << 16 | x); PostMessage(h, 0x201, (IntPtr)1, l); PostMessage(h, 0x202, IntPtr.Zero, l); }
  public static void Shot(IntPtr h, string f) { int[] r = new int[4]; GetWindowRect(h, r); using (Bitmap b = new Bitmap(r[2]-r[0], r[3]-r[1])) { using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(f); } }
}
'@
$null = [V]::SetProcessDPIAware()
$standIn = if ($Quiet) { "ModKittyTest-$Mod" } else { 'ModKittyTestGame' }   # a name of its own, so that a running ModKitty does not start the installed mod for it
if (-not $Quiet -and (Get-Process $info.process -ErrorAction SilentlyContinue)) { 'The game is running. Close it first.'; exit 1 }
if (Test-Path -LiteralPath $Work) { Remove-Item -LiteralPath $Work -Recurse -Force }
$null = New-Item -ItemType Directory "$Work\empty"
Copy-Item "$PSScriptRoot\FakeGame.cs.txt" "$Work\FakeGame.cs"
& "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -target:winexe "-out:$Work\$standIn.exe" -r:System.Windows.Forms.dll -r:System.Drawing.dll "$Work\FakeGame.cs"
function Test-Front { $Quiet -or [V]::Front() -eq $g.Id }   # nothing is in front on the unseen desktop
function Wait-For([scriptblock]$Test, $Seconds = 8) { $end = (Get-Date).AddSeconds($Seconds); while (-not (& $Test) -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 100 }; [bool](& $Test) }
function Start-Guide($Folder, $Extra) { $p = Start-Process "$root\$($info.program)" "--font `"Noto Serif SC`" --process $standIn --unseen $([int][bool]$Quiet) --parent $PID --game `"$Folder`" --notes `"$Work\notes.txt`" --stick `"$Work\stick.txt`" $Extra" -PassThru; $null = $p.Handle; $p }
function Send-Key($Key) { if ([V]::Front() -ne $g.Id) { throw 'The test window lost the focus.' }; [V]::keybd_event($Key, 0, 0, 0); Start-Sleep -Milliseconds 130; [V]::keybd_event($Key, 0, 2, 0); Start-Sleep -Milliseconds 250 }
. "$PSScriptRoot\border.ps1"
function Save-Window($Window, $File) { [V]::Shot($Window, $File) }
$g = $o = $null
try {
    $g = Start-Process "$Work\$standIn.exe" -WorkingDirectory $Work -PassThru; $null = $g.Handle
    # Windows only lets a program take the front right after a key press (Alt).
    $front = if ($Quiet) { Wait-For { [V]::Of($g.Id).Count } } else { Wait-For { $w = [V]::Of($g.Id); if ($w.Count -and [V]::Front() -ne $g.Id) { [V]::keybd_event(0x12, 0, 0, 0); $null = [V]::SetForegroundWindow($w[0]); [V]::keybd_event(0x12, 0, 2, 0); Start-Sleep -Milliseconds 300 }; [V]::Front() -eq $g.Id } }
    if (-not $front) { throw 'The test window could not be brought to the front. Run the test again.' }
    $bad = Start-Guide "$Work\empty" ''; $null = $bad.WaitForExit(5000); Check 'unknown version' ($bad.HasExited -and $bad.ExitCode -eq 2) $bad.ExitCode
    if (-not $bad.HasExited) { $bad.Kill() }
    $o = Start-Guide $Game $More
    # Long, because it is slow while many tests run.
    if (-not (Wait-For { [V]::Of($o.Id).Count -eq 1 } 25)) { throw "no window, exit code $($o.ExitCode), test window in front: $([V]::Front() -eq $g.Id)" }
    'PASS window appears'
    $h = [V]::Of($o.Id)[0]; Start-Sleep -Milliseconds 1500
    Check 'game keeps the focus' (Test-Front)
    $r = New-Object int[] 4; $null = [V]::GetWindowRect($h, $r); $u = ($r[2] - $r[0]) / 390
    for ($i = $Tabs - 1; $i -ge 0; $i--) {
        if ($Tabs -gt 1) { [V]::Click($h, [int](390 * $u * ($i + 0.5) / $Tabs), [int](78 * $u)); Start-Sleep -Milliseconds 350 }
        # A busy computer can be slower: up to three seconds until the page has changed.
        $end = (Get-Date).AddSeconds(3); do { [V]::Shot($h, "$Work\tab$i.png"); $hash = (Get-FileHash "$Work\tab$i.png").Hash; $same = $hash -eq $last; if ($same) { Start-Sleep -Milliseconds 150 } } while ($same -and (Get-Date) -lt $end); $last = $hash
    }
    if ($Hover -and -not $Quiet) {   # a question mark on the first page, in points of the unscaled window
        $x, $y = $Hover.Split(','); $old = New-Object int[] 2; $null = [V]::GetCursorPos($old); $null = [V]::GetWindowRect($h, $r)
        $null = [V]::SetCursorPos([int]($r[0] + [int]$x * $u), [int]($r[1] + [int]$y * $u)); Start-Sleep -Milliseconds 500; [V]::Shot($h, "$Work\hover.png"); $null = [V]::SetCursorPos($old[0], $old[1]); Start-Sleep -Milliseconds 500; [V]::Shot($h, "$Work\left.png")
        function Same($A, $B) { (Get-FileHash $A).Hash -eq (Get-FileHash $B).Hash }
        Check 'question mark shows its text' (-not (Same "$Work\hover.png" "$Work\left.png"))
    }
    Check 'clicks leave the focus alone' (Test-Front)
    if ($Tabs -gt 1) { Check 'pages differ' (@(0..($Tabs - 1) | ForEach-Object { (Get-FileHash "$Work\tab$_.png").Hash } | Sort-Object -Unique).Count -eq $Tabs) }
    if ($Tabs -gt 1) { Test-Pages $h $u 370 $Work }
    if ($Stick) {   # -Stick: the page turns once each time the right stick is pushed, and scrolls
        function Get-Page { @((Get-Content "$Work\notes.txt" -Encoding UTF8) -match '^set\ttab\t')[0] }
        function Push($To, $Ms) { [IO.File]::WriteAllText("$Work\stick.txt", $To); Start-Sleep -Milliseconds $Ms }
        Push '0 0' 300; $was = Get-Page; Push '1 0' 900; $right = Get-Page; Push '0 0' 300; Push '-1 0' 900; $back = Get-Page; Push '0 0' 300
        Check 'stick turns the page once' ($was -eq "set`ttab`t0" -and $right -eq "set`ttab`t1" -and $back -eq $was) "$was, $right, $back"
        [V]::Shot($h, "$Work\stick0.png"); Push '0 -1' 600; Push '0 0' 300; [V]::Shot($h, "$Work\stick1.png"); Push '0 1' 2500; Push '0 0' 300; [V]::Shot($h, "$Work\stick2.png")
        $a, $b, $c = 0..2 | ForEach-Object { (Get-FileHash "$Work\stick$_.png").Hash }; Check 'stick scrolls down and up' ($a -ne $b -and $a -eq $c) 'pictures'
    }
    # -Press 'x,y,name,value;...': buttons on the first page that must set these values in the notes
    foreach ($one in $Press -split ';' | Where-Object { $_ }) {
        $x, $y, $name, $value = $one -split ','; [V]::Click($h, [int]([int]$x * $u), [int]([int]$y * $u)); Start-Sleep -Milliseconds 500
        Check "button sets $name to $value" ((Get-Content "$Work\notes.txt" -Encoding UTF8) -contains "set`t$name`t$value") 'not in the notes'
    }
    if ($SearchTab -ge 0 -and -not $Quiet) {
        [V]::Click($h, [int](390 * $u * ($SearchTab + 0.5) / $Tabs), [int](78 * $u)); Start-Sleep -Milliseconds 350; [V]::Shot($h, "$Work\search0.png")
        # A posted click may not take the front, unlike a real one, so F10 does.
        Send-F10 $g.Id; [V]::Click($h, [int](80 * $u), [int](116 * $u)); Start-Sleep -Milliseconds 500
        $ours = [V]::Front() -eq $o.Id; if (-not $ours) { throw 'The search field did not take the focus.' }
        [V]::keybd_event(0x31, 0, 0, 0); [V]::keybd_event(0x31, 0, 2, 0); Start-Sleep -Milliseconds 500; [V]::Shot($h, "$Work\search1.png")
        [V]::keybd_event(0x1B, 0, 0, 0); [V]::keybd_event(0x1B, 0, 2, 0); Start-Sleep -Milliseconds 500; [V]::Shot($h, "$Work\search2.png")
        $a, $b, $c = 0..2 | ForEach-Object { (Get-FileHash "$Work\search$_.png").Hash }
        Check 'search takes text, Esc clears it and gives the focus back' ($a -ne $b -and $a -eq $c -and [V]::Front() -eq $g.Id) "typed: $($a -ne $b), cleared: $($a -eq $c)"
    }
    # The style page: the third theme, then the second opacity. Positions fit the standard font and size.
    $down = if ($Tabs -gt 1) { 0 } else { -30 }
    foreach ($at in (332, 19), (134, (148 + $down)), (88, (399 + $down))) { [V]::Click($h, [int]($at[0] * $u), [int]($at[1] * $u)); Start-Sleep -Milliseconds 400 }
    [V]::Shot($h, "$Work\style.png")
    $style = if (Test-Path "$Work\overlay-style.txt") { (Get-Content "$Work\overlay-style.txt" -Encoding UTF8) -join ';' }
    Check 'style changes' ($style -match 'colours=23252B' -and $style -match 'opacity=80') $style
    Check 'text has its own window' ([V]::All($o.Id).Count -eq 2) ([V]::All($o.Id).Count)
    [V]::Click($h, [int](332 * $u), [int](19 * $u)); Start-Sleep -Milliseconds 300
    Check 'style leaves the focus alone' ((Test-Front) -and [V]::Of($o.Id).Count -eq 1)
    Test-Border $h $o $g "$Work\wide.png"
    Check 'size is kept' ((Get-Content "$Work\notes.txt") -match '^size\t390\t560') 'no size in notes'
    if (-not $Quiet) {
    $null = New-Item "$Work\lock"; Start-Sleep -Milliseconds 200; $locked = [V]::Locked()
    Send-F10 $g.Id; Check 'F10 frees the mouse' ($locked -and -not [V]::Locked()) "locked before: $locked, after: $([V]::Locked())"
    Send-F10 $o.Id; Check 'and the game takes it again' ([V]::Locked())
    Remove-Item "$Work\lock"
    Send-Key 0x78; Check 'F9 hides' ([V]::All($o.Id).Count -eq 0)
    Send-Key 0x78; Check 'F9 shows' ([V]::Of($o.Id).Count -eq 1 -and [V]::All($o.Id).Count -eq 2)
    }
    $second = Start-Guide $Game $More; $null = $second.WaitForExit(6000); Check 'second copy' ($second.HasExited -and $second.ExitCode -eq 3) $second.ExitCode
    foreach ($w in [V]::All($g.Id)) { $null = [V]::PostMessage($w, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) }; Check 'ends with the game' ($o.WaitForExit(5000) -and $o.ExitCode -eq 0) $o.ExitCode
} catch { $script:Fails++; "FAIL $($_.Exception.Message) at line $($_.InvocationInfo.ScriptLineNumber)" }
finally { foreach ($p in $o, $g) { if ($p -and -not $p.HasExited) { $p.Kill() } } }
"$script:Fails failed. Pictures: $Work"
exit $script:Fails
