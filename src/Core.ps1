# Paths, settings and logging.

$AppName = 'ModKitty'
$AppVersion = '1.5.0'
$Repository = 'sanjuroku/ModKitty-Isaac'   # the GitHub repository with the releases, "owner/name"; empty: no updates of the tool
$DataDir = Join-Path $RootDir 'data'
$ModsDir = Join-Path $RootDir 'mods'
$LogFile = Join-Path $DataDir 'log.txt'
$SettingsFile = Join-Path $DataDir 'settings.json'
$IconIco = Join-Path $RootDir 'assets\icon.ico'
$Strings = Import-PowerShellDataFile -LiteralPath "$RootDir\src\Strings.psd1"

# Keeps error messages in the log English.
[Threading.Thread]::CurrentThread.CurrentUICulture = 'en-US'

function Write-Log([string]$Message) {
    Add-Content -LiteralPath $LogFile -Encoding UTF8 -Value ('{0:yyyy-MM-dd HH:mm:ss}  {1}' -f (Get-Date), $Message)
}

# Event handlers must not throw, so their errors go to the log.
function Invoke-Logged([scriptblock]$Action, [string]$Context) {
    try { & $Action } catch { Write-Log "$Context failed: $($_.Exception.Message)" }
}

# Settings: mod id -> @{ Enabled; Options = @{ name = value } }, the size of the list window and whether to look for updates
$WindowKey = '_window'
$UpdatesKey = '_updates'

function Read-SettingsFile([string]$Path) {
    $values = @{}
    $saved = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $saved) { throw 'the file is empty' }
    foreach ($mod in $saved.PSObject.Properties) {
        if ($mod.Name -eq $WindowKey) { $values[$WindowKey] = @{ Width = [int]$mod.Value.Width; Height = [int]$mod.Value.Height }; continue }
        if ($mod.Name -eq $UpdatesKey) { $values[$UpdatesKey] = @{ Check = [bool]$mod.Value.Check }; continue }
        $options = @{}
        foreach ($option in $mod.Value.Options.PSObject.Properties) { $options[$option.Name] = $option.Value }
        $values[$mod.Name] = @{ Enabled = [bool]$mod.Value.Enabled; Options = $options }
    }
    $values
}

# A damaged file is replaced by the one saved before it.
function Read-Settings {
    foreach ($path in $SettingsFile, "$SettingsFile.bak") {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        try { return Read-SettingsFile $path } catch { Write-Log "$(Split-Path -Leaf $path) could not be read: $($_.Exception.Message)" }
    }
    @{}
}

# Written beside the old file first, so that there is always a complete one.
function Save-Settings {
    $Settings | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$SettingsFile.new" -Encoding UTF8
    if (Test-Path -LiteralPath $SettingsFile) { [IO.File]::Replace("$SettingsFile.new", $SettingsFile, "$SettingsFile.bak") }
    else { Move-Item -LiteralPath "$SettingsFile.new" -Destination $SettingsFile }
}

function Limit-LogFile {
    if (-not (Test-Path -LiteralPath $LogFile)) { return }
    $lines = @(Get-Content -LiteralPath $LogFile -Encoding UTF8)
    if ($lines.Count -gt 1000) { Set-Content -LiteralPath $LogFile -Encoding UTF8 -Value $lines[-500..-1] }
}

$null = New-Item -ItemType Directory -Path $DataDir, $ModsDir -Force
$Settings = Read-Settings
