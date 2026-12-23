# Reads the mods and runs the enabled ones while their game is open.
#
# mods\<id>\mod.json: name, game, version, description, keys, process (game, without .exe), program, options, files
# Also repository (where newer versions are, see Update.ps1), data (files in mod-data, besides <id>.*) and leftover (shown when it is removed).
# "files" lists things beside the game's exe, for process names that other games use too.
# The program gets "--<option> <value>" for each option and "--parent <process id>".
# It should close itself when the game or the parent ends.

$ExitStatus = @{ 2 = 'StatusUnsupported'; 3 = 'StatusDuplicate' }   # exit codes of the mods
$Mods = [ordered]@{}
$Runs = @{}    # mod id -> @{ GameId; Process; Status; Told }
$Games = @{}   # mod id -> process id of its open game
$Checked = @{} # process id -> whether it is the right game, for mods with "files"

function Read-Mod([string]$Folder) {
    $mod = @{ Id = Split-Path -Leaf $Folder; Folder = $Folder; Name = Split-Path -Leaf $Folder; Game = ''; Version = ''; Description = ''; Keys = ''; Repository = ''; Leftover = ''; Options = @(); Files = @(); Data = @(); Valid = $false }
    try {
        $info = Get-Content -LiteralPath "$Folder\mod.json" -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach ($name in 'name', 'game', 'process', 'program') { if (-not $info.$name) { throw "'$name' is missing" } }
        foreach ($name in 'Name', 'Game', 'Version', 'Description', 'Keys', 'Process', 'Program', 'Repository', 'Leftover') { $mod[$name] = [string]$info.$name }
        $mod.Process = $mod.Process -replace '\.exe$'
        $mod.Files = @($info.files | Where-Object { $_ })
        $mod.Data = @($info.data | Where-Object { $_ })
        $mod.Options = @($info.options | Where-Object { $_ })
        foreach ($option in $mod.Options) {
            if (-not $option.name -or $option.type -notin 'check', 'choice') { throw "option '$($option.name)' is not valid" }
        }
        $mod.Valid = $true
    } catch { Write-Log "$($mod.Id): mod.json could not be used: $($_.Exception.Message)" }
    $mod
}

function Update-Mods {
    $Mods.Clear()
    Get-ChildItem -LiteralPath $ModsDir -Directory | Where-Object { Test-Path -LiteralPath "$($_.FullName)\mod.json" } |
        ForEach-Object { $mod = Read-Mod $_.FullName; $Mods[$mod.Id] = $mod }
    foreach ($id in @($Runs.Keys)) { if (-not $Mods.Contains($id) -or -not $Mods[$id].Valid) { Stop-Mod $id } }
}

function Get-ModSettings($Mod) {
    if (-not $Settings.ContainsKey($Mod.Id)) { $Settings[$Mod.Id] = @{ Enabled = $true; Options = @{} } }
    $Settings[$Mod.Id]
}

# A saved choice that the mod no longer offers falls back to the default.
function Get-OptionValue($Mod, $Option) {
    $saved = (Get-ModSettings $Mod).Options
    $value = if ($saved.ContainsKey($Option.name)) { $saved[$Option.name] } else { $Option.default }
    if ($Option.type -eq 'check') { return [bool]$value }
    if (@($Option.choices.value) -contains $value) { $value } else { $Option.default }
}

function Set-ModEnabled($Mod, [bool]$Enabled) {
    (Get-ModSettings $Mod).Enabled = $Enabled
    Save-Settings
    Write-Log "$($Mod.Id): enabled = $Enabled"
    Stop-Mod $Mod.Id
    Update-Runs
}

# Restarts a running mod, so the new value is used at once.
function Set-ModOption($Mod, [string]$Name, $Value) {
    (Get-ModSettings $Mod).Options[$Name] = $Value
    Save-Settings
    Stop-Mod $Mod.Id
    Update-Runs
}

function Get-ModArguments($Mod) {
    $arguments = foreach ($option in $Mod.Options) {
        $value = Get-OptionValue $Mod $option
        if ($value -is [bool]) { $value = "$value".ToLower() }
        '--{0} "{1}"' -f $option.name, ("$value" -replace '"')
    }
    (@($arguments) + "--parent $PID") -join ' '
}

function Start-Mod($Mod, [int]$GameId) {
    $run = @{ GameId = $GameId; Process = $null; Status = 'StatusRunning'; Told = $false }
    $Runs[$Mod.Id] = $run
    try {
        $start = New-Object System.Diagnostics.ProcessStartInfo -Property @{
            FileName = Join-Path $Mod.Folder $Mod.Program; Arguments = Get-ModArguments $Mod; WorkingDirectory = $Mod.Folder; UseShellExecute = $false
        }
        $run.Process = [System.Diagnostics.Process]::Start($start)
        Write-Log "$($Mod.Id): started with $($Mod.Process) ($GameId)"
    } catch {
        $run.Status = 'StatusFailed'
        Write-Log "$($Mod.Id): could not be started: $($_.Exception.Message)"
    }
}

function Stop-Mod([string]$Id) {
    $run = $Runs[$Id]
    if (-not $run) { return }
    $Runs.Remove($Id)
    if (-not $run.Process) { return }
    try { if (-not $run.Process.HasExited) { $run.Process.Kill(); $null = $run.Process.WaitForExit(3000) } }
    catch { Write-Log "${Id}: could not be stopped: $($_.Exception.Message)" }
    $run.Process.Dispose()
}

# Not remembered when the folder cannot be read, because the game may be just starting.
function Test-GameFiles($Process, [string[]]$Files) {
    if ($Checked.ContainsKey($Process.Id)) { return $Checked[$Process.Id] }
    try { $folder = Split-Path -Parent $Process.MainModule.FileName } catch { return $false }
    $Checked[$Process.Id] = -not ($Files | Where-Object { -not (Test-Path -LiteralPath (Join-Path $folder $_)) })
    $Checked[$Process.Id]
}

# $Known stays the game while it is open, also when there is a second process with this name.
function Get-GameId([string]$Name, [string[]]$Files, $Known) {
    $processes = [System.Diagnostics.Process]::GetProcessesByName($Name)
    $ids = @($processes | Where-Object { -not $Files -or (Test-GameFiles $_ $Files) } | ForEach-Object { $_.Id })
    foreach ($process in $processes) { $process.Dispose() }
    if ($Known -and $ids -contains $Known) { $Known } elseif ($ids.Count) { $ids[0] }
}

# A mod that ended by itself is not started again until the game restarts or the user changes something.
function Update-Runs {
    foreach ($id in @($Checked.Keys)) { if (-not (Get-Process -Id $id -ErrorAction SilentlyContinue)) { $Checked.Remove($id) } }
    foreach ($mod in @($Mods.Values)) {
        if (-not $mod.Valid) { continue }
        $gameId = $Games[$mod.Id] = Get-GameId $mod.Process $mod.Files $Games[$mod.Id]
        if (-not (Get-ModSettings $mod).Enabled) { $gameId = $null }
        $run = $Runs[$mod.Id]
        if ($run -and $run.GameId -ne $gameId) { Stop-Mod $mod.Id; $run = $null }
        if (-not $gameId) { continue }
        if (-not $run) { Start-Mod $mod $gameId }
        elseif ($run.Status -eq 'StatusRunning' -and $run.Process.HasExited) {
            $code = $run.Process.ExitCode
            $run.Status = if ($ExitStatus.ContainsKey($code)) { $ExitStatus[$code] } else { 'StatusStopped' }
            Write-Log "$($mod.Id): ended with exit code $code while the game is running"
            if ($code -eq 0 -or $run.Status -eq 'StatusDuplicate') { $run.Told = $true }
        }
        # One round later, because a mod may also end a moment before its game does.
        elseif ($run.Status -ne 'StatusRunning' -and -not $run.Told) { $run.Told = $true; Send-Notice $mod $run.Status }
    }
}

function Get-ModStatus($Mod) {
    if (-not $Mod.Valid) { return 'StatusInvalid' }
    if (-not (Get-ModSettings $Mod).Enabled) { return 'StatusOff' }
    if ($Runs[$Mod.Id]) { $Runs[$Mod.Id].Status } else { 'StatusWaiting' }
}
