# Start with Windows. Nothing is installed: everything stays in the folder of the tool.

$Launcher = Join-Path $RootDir "$AppName.exe"
$StartupShortcut = Join-Path ([Environment]::GetFolderPath('Startup')) "$AppName.lnk"

function Get-Shortcut([string]$Path) { (New-Object -ComObject WScript.Shell).CreateShortcut($Path) }

# Another copy of the tool may be the one that starts with Windows.
function Test-AutoStart { (Test-Path -LiteralPath $StartupShortcut) -and (Get-Shortcut $StartupShortcut).TargetPath -eq $Launcher }

function Set-AutoStart([bool]$Enabled) {
    if ($Enabled) {
        $shortcut = Get-Shortcut $StartupShortcut
        $shortcut.TargetPath = $Launcher
        $shortcut.Arguments = ''
        $shortcut.WorkingDirectory = ''
        $shortcut.IconLocation = "$Launcher,0"
        $shortcut.Save()
    } elseif (Test-AutoStart) { Remove-Files $StartupShortcut }
}

# The folder of the tool may have been moved.
function Repair-AutoStart {
    if ((Test-Path -LiteralPath $StartupShortcut) -and -not (Test-Path -LiteralPath (Get-Shortcut $StartupShortcut).TargetPath)) { Set-AutoStart $true }
}

function Remove-Files([string[]]$Paths) {
    $Paths | Where-Object { Test-Path -LiteralPath $_ } | Remove-Item -Recurse -Force
}
