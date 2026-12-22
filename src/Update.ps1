# Looks for a newer release on GitHub after the start and installs it if the user agrees.
# Without a value in $Repository (Core.ps1) nothing is ever asked or downloaded.
#
# A release has the tag "v<version>" and the file ModKitty.zip, made by dev\release\pack.ps1. The mods in it are updated
# together with the tool; other mods, the settings and mod-data are left alone.

$ReleaseApi = "https://api.github.com/repos/$Repository/releases/latest"
$ReleasePage = "https://github.com/$Repository/releases/latest"
$ReleaseFiles = "https://github.com/$Repository/releases/download/"
$UpdateRetrySeconds = 60   # the network may not be ready right after Windows starts
$UpdateAttempts = 3
$Update = @{ Job = $null; Release = $null; Attempt = 0; NextCheck = [DateTime]::MaxValue; Window = $null; Asked = $false }

# Both scripts run in the background, so a slow connection never blocks the windows.
$ReadRelease = {
    param($Url)
    $ErrorActionPreference = 'Stop'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor 'Tls12'
    Invoke-RestMethod $Url -UseBasicParsing -UserAgent 'ModKitty' -TimeoutSec 20
}
$GetPackage = {
    param($Url, $Hash, $Folder)
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor 'Tls12'
    $null = New-Item -ItemType Directory -Path $Folder
    Invoke-WebRequest $Url -UseBasicParsing -UserAgent 'ModKitty' -TimeoutSec 60 -OutFile "$Folder\package.zip"
    if ((Get-FileHash -LiteralPath "$Folder\package.zip" -Algorithm SHA256).Hash -ne $Hash) { throw 'The download is damaged.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory("$Folder\package.zip", "$Folder\files")
}

function Start-UpdateJob([string]$Name, [scriptblock]$Script, [object[]]$Arguments) {
    $shell = [PowerShell]::Create().AddScript($Script.ToString())
    $Arguments | ForEach-Object { $null = $shell.AddArgument($_) }
    $Update.Job = @{ Name = $Name; Shell = $shell; Handle = $shell.BeginInvoke() }
}

function Test-UpdateCheck { -not $Settings.ContainsKey($UpdatesKey) -or $Settings[$UpdatesKey].Check }

function Set-UpdateCheck([bool]$Enabled) {
    $Settings[$UpdatesKey] = @{ Check = $Enabled }
    Save-Settings
}

function Start-UpdateCheck {
    if ($Repository -and (Test-UpdateCheck) -and -not (Test-Path -LiteralPath "$RootDir\.git")) { $Update.NextCheck = Get-Date }
}

# From the menu: always gives an answer.
function Request-UpdateCheck {
    if (-not $Repository) { Show-Message $Strings.UpdateNoSource; return }
    if (Test-WindowOpen $Update.Window) { $Update.Window.Form.Activate(); return }
    $Update.Asked = $true
    $Update.Window = $null
    if (-not $Update.Job) { $Update.Attempt = 0; $Update.NextCheck = Get-Date }
}

# Called with every round of the main loop
function Invoke-UpdateTick {
    $job = $Update.Job
    if ($job) {
        if (-not $job.Handle.IsCompleted) { return }
        $Update.Job = $null
        $problem = $null
        try { $result = $job.Shell.EndInvoke($job.Handle) | Select-Object -First 1 }
        catch { $problem = $_.Exception.GetBaseException().Message }
        finally { $job.Shell.Dispose() }
        if ($job.Name -eq 'Check') { Complete-UpdateCheck $result $problem } else { Complete-UpdateDownload $problem }
    } elseif ((Get-Date) -ge $Update.NextCheck) {
        $Update.NextCheck = [DateTime]::MaxValue
        $Update.Attempt++
        Start-UpdateJob 'Check' $ReadRelease $ReleaseApi
    } elseif ($Update.Release -and -not $Update.Window -and ($Update.Asked -or -not ($Games.Values | Where-Object { $_ }))) {   # never by itself during a game
        $Update.Asked = $false
        Show-UpdateWindow
    }
}

function Complete-UpdateCheck($Response, [string]$Problem) {
    $asked = $Update.Asked
    if ($Problem) {
        Write-Log "Looking for a new version failed: $Problem"
        $Update.Asked = $false
        if ($asked) { Show-Message $Strings.UpdateNoAnswer }
        elseif ($Update.Attempt -lt $UpdateAttempts) { $Update.NextCheck = (Get-Date).AddSeconds($UpdateRetrySeconds) }
        return
    }
    $Update.Release = $null
    $version = $Response.tag_name -replace '^v'
    if ($version -match '^\d+(\.\d+){1,3}$' -and [version]$version -gt [version]$AppVersion) {
        $asset = $Response.assets | Where-Object { $_.name -eq "$AppName.zip" } | Select-Object -First 1
        if ($asset -and $asset.browser_download_url.StartsWith($ReleaseFiles) -and $asset.digest -match '^sha256:[0-9a-f]{64}$') {
            Write-Log "Version $version is available"
            $Update.Release = @{ Version = $version; Url = $asset.browser_download_url; Hash = $asset.digest.Substring(7); Notes = ([string]$Response.body).Trim() -replace '\r?\n', "`r`n" }
            return
        }
        Write-Log "Version $version has no usable download"
    }
    $Update.Asked = $false
    if ($asked) { Show-Message ($Strings.UpdateNone -f $AppVersion) }
}

function Show-UpdateWindow {
    $form = New-Object System.Windows.Forms.Form -Property @{
        Text = "$($Strings.UpdateTitle) - $AppName"; Icon = Get-TrayIcon; Font = New-Font 9; StartPosition = 'CenterScreen'
        FormBorderStyle = 'FixedDialog'; MaximizeBox = $false; MinimizeBox = $false; AutoSize = $true; AutoSizeMode = 'GrowAndShrink'
    }
    $form.SuspendLayout()
    $window = $Update.Window = @{ Form = $form }
    $stack = New-Stack $form 'TopDown'
    $stack.Padding = '12,10,12,10'
    $window.Text = New-Label $stack ($Strings.UpdateAvailable -f $Update.Release.Version, $AppVersion) @{ MaximumSize = '420,0'; Font = New-Font 9 'Bold' }
    $null = New-Label $stack $Strings.UpdateNote @{ MaximumSize = '420,0'; ForeColor = 'DimGray' }
    if ($Update.Release.Notes) {
        $window.Notes = New-Control 'TextBox' $stack @{ Text = $Update.Release.Notes; Multiline = $true; ReadOnly = $true; ScrollBars = 'Vertical'; BackColor = 'White'; Size = '420,130'; Margin = '6,8,3,6'; TabStop = $false }
    }
    $buttons = New-Stack $stack 'LeftToRight'
    $buttons.Anchor = 'Right'
    $page = New-Button $buttons $Strings.UpdatePage
    $page.add_Click({ Invoke-Logged { Start-Process $ReleasePage } 'Opening the page' })
    $window.Install = New-Button $buttons $Strings.UpdateNow
    $window.Install.add_Click({ Invoke-Logged { Start-UpdateDownload } 'Starting the update' })
    $later = New-Button $buttons $Strings.UpdateLater
    $later.add_Click({ $Update.Window.Form.Close() })
    $form.CancelButton = $later
    $form.ActiveControl = $later   # a key pressed by chance must not start the update
    Complete-Form $form
    $form.Show()
    $form.Activate()
}

function Set-UpdateText([string]$Text, [bool]$CanInstall) {
    $Update.Window.Text.Text = $Text
    $Update.Window.Install.Enabled = $CanInstall
}

function Start-UpdateDownload {
    Set-UpdateText $Strings.UpdateDownloading $false
    $Update.Folder = Join-Path ([IO.Path]::GetTempPath()) "$AppName-$([Guid]::NewGuid())"
    Start-UpdateJob 'Download' $GetPackage $Update.Release.Url, $Update.Release.Hash, $Update.Folder
}

function Complete-UpdateDownload([string]$Problem) {
    try {
        if (-not (Test-WindowOpen $Update.Window)) { return }   # closed meanwhile: not now
        if ($Problem) { throw $Problem }
        Install-Update "$($Update.Folder)\files\$AppName" $Update.Release.Version
    } catch {
        Write-Log "The update failed: $($_.Exception.Message)"
        Set-UpdateText $Strings.UpdateFailed $true
        return
    } finally {
        Invoke-Logged { Remove-Files $Update.Folder } 'Removing the download'
    }
    Write-Log "Updated from $AppVersion to $($Update.Release.Version)"
    $script:RestartNeeded = $true
    [System.Windows.Forms.Application]::Exit()
}

# What is replaced as a whole: the parts of the tool, and each part of a mod in the package. So nothing else in "mods" is touched.
function Get-UpdateParts([string]$Source) {
    foreach ($item in Get-ChildItem -LiteralPath $Source) {
        if ($item.Name -ne 'mods') { if ($item.Name -ne 'README.md' -or -not (Test-Path -LiteralPath "$RootDir\dev")) { $item.Name }; continue }   # a development copy has its own readme
        foreach ($mod in Get-ChildItem -LiteralPath $item.FullName -Directory) {
            foreach ($part in Get-ChildItem -LiteralPath $mod.FullName) { "mods\$($mod.Name)\$($part.Name)" }
        }
    }
}

# If anything fails, the old files are put back.
function Install-Update([string]$Source, [string]$Version) {
    $missing = "$AppName.exe", 'src\Core.ps1', 'assets', 'mods' | Where-Object { -not (Test-Path -LiteralPath "$Source\$_") }
    if ($missing) { throw "The download is incomplete: $($missing -join ', ')" }
    $core = Get-Content -LiteralPath "$Source\src\Core.ps1" -Raw -Encoding UTF8
    if (-not $core.Contains("`$AppVersion = '$Version'")) { throw 'The download is not the expected version.' }

    foreach ($id in @($Runs.Keys)) { Stop-Mod $id }   # their programs could not be replaced; after a failure they start again
    $backup = "$RootDir\old-version"
    Remove-Files $backup
    $done = @()
    try {
        foreach ($part in @(Get-UpdateParts $Source)) {
            $null = New-Item -ItemType Directory -Path (Split-Path -Parent "$backup\$part"), (Split-Path -Parent "$RootDir\$part") -Force
            if (Test-Path -LiteralPath "$RootDir\$part") { [IO.Directory]::Move("$RootDir\$part", "$backup\$part") }   # all or nothing, unlike Move-Item
            $done += $part
            Copy-Item -LiteralPath "$Source\$part" -Destination "$RootDir\$part" -Recurse
        }
    } catch {
        foreach ($part in $done) {
            Remove-Files "$RootDir\$part"
            if (Test-Path -LiteralPath "$backup\$part") { [IO.Directory]::Move("$backup\$part", "$RootDir\$part") }
        }
        Remove-Files $backup
        throw
    }
    Invoke-Logged { Remove-Files $backup } 'Removing the old version'
}
