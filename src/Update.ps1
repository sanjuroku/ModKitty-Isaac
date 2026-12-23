# Looks for newer releases on GitHub after the start and installs them if the user agrees.
#
# The tool: $Repository (Core.ps1). A release has the tag "v<version>" and the file ModKitty.zip, made by dev\release\pack.ps1.
# It can hold mods too. They are updated with it, but a mod that the user removed does not come back.
# A mod: "repository" in its mod.json. The latest release there has the file <id>-<version>.zip, made by dev\release\pack-mod.ps1.
# The settings and mod-data are left alone.

$ReleaseApi = 'https://api.github.com/repos/{0}/releases/latest'
$ReleasePage = 'https://github.com/{0}/releases/latest'
$ReleaseFiles = 'https://github.com/{0}/releases/download/'
$UpdateRetrySeconds = 60   # the network may not be ready right after Windows starts
$UpdateAttempts = 3
$Update = @{ Job = $null; Items = @(); Attempt = 0; NextCheck = [DateTime]::MaxValue; Window = $null; Asked = $false }   # Items: @{ Id (empty: the tool); Title; Repository; Old; Version; Url; Hash; Notes }

# Both scripts run in the background, so a slow connection never blocks the windows.
$ReadRelease = {
    param([string[]]$Repositories, $Address)
    $ErrorActionPreference = 'Stop'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor 'Tls12'
    foreach ($repository in $Repositories) {
        $answer = @{ Repository = $repository; Release = $null; Problem = '' }
        try { $answer.Release = Invoke-RestMethod ($Address -f $repository) -UseBasicParsing -UserAgent 'ModKitty' -TimeoutSec 20 } catch { $answer.Problem = $_.Exception.Message }
        $answer
    }
}
$GetPackages = {
    param([object[]]$Items, $Folder)
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor 'Tls12'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    for ($i = 0; $i -lt $Items.Count; $i++) {
        $null = New-Item -ItemType Directory -Path "$Folder\$i"
        Invoke-WebRequest $Items[$i].Url -UseBasicParsing -UserAgent 'ModKitty' -TimeoutSec 60 -OutFile "$Folder\$i\package.zip"
        if ((Get-FileHash -LiteralPath "$Folder\$i\package.zip" -Algorithm SHA256).Hash -ne $Items[$i].Hash) { throw 'The download is damaged.' }
        [IO.Compression.ZipFile]::ExtractToDirectory("$Folder\$i\package.zip", "$Folder\$i\files")
    }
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

# Each one once, the tool first.
function Get-Repositories {
    @($Repository) + @($Mods.Values | Where-Object Valid | ForEach-Object { $_.Repository }) | Where-Object { $_ -match '^[\w.-]+/[\w.-]+$' } | Select-Object -Unique
}

function Start-UpdateCheck {
    if ((Get-Repositories) -and (Test-UpdateCheck) -and -not (Test-Path -LiteralPath "$RootDir\.git")) { $Update.NextCheck = Get-Date }
}

# From the menu: always gives an answer.
function Request-UpdateCheck {
    if (-not (Get-Repositories)) { Show-Message $Strings.UpdateNoSource; return }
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
        try { $result = @($job.Shell.EndInvoke($job.Handle)) }
        catch { $problem = $_.Exception.GetBaseException().Message }
        finally { $job.Shell.Dispose() }
        if ($job.Name -eq 'Check') { Complete-UpdateCheck $result } else { Complete-UpdateDownload $problem }
    } elseif ((Get-Date) -ge $Update.NextCheck) {
        $Update.NextCheck = [DateTime]::MaxValue
        $Update.Attempt++
        Start-UpdateJob 'Check' $ReadRelease @(@(Get-Repositories), $ReleaseApi)
    } elseif ($Update.Items -and -not $Update.Window -and ($Update.Asked -or -not ($Games.Values | Where-Object { $_ }))) {   # never by itself during a game
        $Update.Asked = $false
        Show-UpdateWindow
    }
}

# The newest file of the release that the pattern finds, if it is newer than $Old.
function Get-NewerFile($Release, [string]$Repository, [string]$Pattern, [string]$Old) {
    $best = $null
    foreach ($asset in $Release.assets) {
        if ($asset.name -notmatch $Pattern) { continue }
        $version = if ($Matches[1]) { $Matches[1] } else { $Release.tag_name -replace '^v' }
        if (-not ($version -as [version]) -or [version]$version -le ($Old -as [version]) -or ($best -and [version]$version -le [version]$best.Version)) { continue }
        if (-not $asset.browser_download_url.StartsWith(($ReleaseFiles -f $Repository), 'OrdinalIgnoreCase') -or $asset.digest -notmatch '^sha256:[0-9a-f]{64}$') { Write-Log "$($asset.name) $version cannot be used"; continue }
        $best = @{ Repository = $Repository; Old = $Old; Version = $version; Url = $asset.browser_download_url; Hash = $asset.digest.Substring(7); Notes = ([string]$Release.body).Trim() -replace '\r?\n', "`r`n" }
    }
    $best
}

function Find-Updates($Answers) {
    foreach ($answer in $Answers) {
        if (-not $answer.Release) { continue }
        if ($answer.Repository -eq $Repository) {
            $item = Get-NewerFile $answer.Release $Repository "^$AppName\.zip$" $AppVersion
            if ($item) { $item.Id = ''; $item.Title = $AppName; $item; continue }   # it brings its mods along
        }
        foreach ($mod in $Mods.Values) {
            if (-not $mod.Valid -or $mod.Repository -ne $answer.Repository) { continue }
            $item = Get-NewerFile $answer.Release $mod.Repository "^$([regex]::Escape($mod.Id))-(\d+(?:\.\d+){1,3})\.zip$" $mod.Version
            if ($item) { $item.Id = $mod.Id; $item.Title = Get-ModTitle $mod; $item }
        }
    }
}

function Complete-UpdateCheck($Answers) {
    $asked = $Update.Asked
    $failed = @($Answers | Where-Object Problem)
    foreach ($answer in $failed) { Write-Log "Looking for a new version failed ($($answer.Repository)): $($answer.Problem)" }
    $Update.Items = @(Find-Updates $Answers)
    if ($Update.Items) { Write-Log "Available: $(($Update.Items | ForEach-Object { "$(if ($_.Id) { $_.Id } else { $AppName }) $($_.Version)" }) -join ', ')"; return }
    $Update.Asked = $false
    # A mod may have no release yet. The first one asked is the tool, so without its answer there is no connection.
    if (-not $Answers -or $Answers[0].Problem) {
        if ($asked) { Show-Message $Strings.UpdateNoAnswer }
        elseif ($Update.Attempt -lt $UpdateAttempts) { $Update.NextCheck = (Get-Date).AddSeconds($UpdateRetrySeconds) }
    } elseif ($asked) { Show-Message ($Strings.UpdateNone -f $AppVersion) }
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
    $items = $Update.Items
    $tool = $items | Where-Object { -not $_.Id }
    $onlyTool = $tool -and $items.Count -eq 1
    $window.Text = New-Label $stack $(if ($onlyTool) { $Strings.UpdateAvailable -f $tool.Version, $AppVersion } else { $Strings.UpdateSeveral }) @{ MaximumSize = '420,0'; Font = New-Font 9 'Bold' }
    if (-not $onlyTool) { $null = New-Label $stack (($items | ForEach-Object { $Strings.UpdateLine -f $_.Title, $_.Old, $_.Version }) -join "`n") @{ MaximumSize = '420,0' } }
    $null = New-Label $stack $(if ($tool) { $Strings.UpdateNote } else { $Strings.UpdateModNote }) @{ MaximumSize = '420,0'; ForeColor = 'DimGray' }
    $notes = @($items | Group-Object { $_.Repository } | Where-Object { $_.Group[0].Notes } | ForEach-Object { $(if ($items.Count -gt 1) { "$(($_.Group | ForEach-Object { $_.Title }) -join '、')`r`n" }) + $_.Group[0].Notes }) -join "`r`n`r`n"
    if ($notes) {
        $window.Notes = New-Control 'TextBox' $stack @{ Text = $notes; Multiline = $true; ReadOnly = $true; ScrollBars = 'Vertical'; BackColor = 'White'; Size = '420,130'; Margin = '6,8,3,6'; TabStop = $false }
    }
    $buttons = New-Stack $stack 'LeftToRight'
    $buttons.Anchor = 'Right'
    $page = New-Button $buttons $Strings.UpdatePage
    $page.add_Click({ Invoke-Logged { $Update.Items | ForEach-Object { $ReleasePage -f $_.Repository } | Select-Object -Unique | ForEach-Object { Start-Process $_ } } 'Opening the page' })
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
    $Update.Folder = New-TempFolder
    Start-UpdateJob 'Download' $GetPackages @($Update.Items, $Update.Folder)
}

function Complete-UpdateDownload([string]$Problem) {
    try {
        if (-not (Test-WindowOpen $Update.Window)) { return }   # closed meanwhile: not now
        if ($Problem) { throw $Problem }
        Install-Updates
    } catch {
        Write-Log "The update failed: $($_.Exception.Message)"
        Set-UpdateText $Strings.UpdateFailed $true
        return
    } finally {
        Invoke-Logged { Remove-Files $Update.Folder } 'Removing the download'
    }
    foreach ($item in $Update.Items) { Write-Log "$(if ($item.Id) { $item.Id } else { $AppName }): updated from $($item.Old) to $($item.Version)" }
    if ($Update.Items | Where-Object { -not $_.Id }) {
        $script:RestartNeeded = $true
        [System.Windows.Forms.Application]::Exit()
        return
    }
    $Update.Items = @()
    $Update.Window.Form.Close()
    Update-ModList
    Show-Message $Strings.UpdateDone
}

# All packages together: either everything is replaced or nothing.
function Install-Updates {
    $parts = @()
    for ($i = 0; $i -lt $Update.Items.Count; $i++) {
        $item, $files = $Update.Items[$i], "$($Update.Folder)\$i\files"
        if (-not $item.Id) { $parts += @(Get-ToolParts "$files\$AppName" $item.Version); continue }
        $mod = Get-PackageMod $files
        if ($mod.Id -ne $item.Id -or $mod.Version -ne $item.Version) { throw 'The download is not the expected mod.' }
        if ($Mods.Contains($mod.Id)) { $parts += @(Get-ModParts $mod) }   # not when it was removed meanwhile
    }
    foreach ($id in @($Runs.Keys)) { if ($parts.To -like 'src*' -or $id -in $Update.Items.Id) { Stop-Mod $id } }   # their programs could not be replaced; they start again by themselves
    Install-Parts $parts
}

function Get-ToolParts([string]$Source, [string]$Version) {
    $missing = "$AppName.exe", 'src\Core.ps1', 'assets' | Where-Object { -not (Test-Path -LiteralPath "$Source\$_") }
    if ($missing) { throw "The download is incomplete: $($missing -join ', ')" }
    $core = Get-Content -LiteralPath "$Source\src\Core.ps1" -Raw -Encoding UTF8
    if (-not $core.Contains("`$AppVersion = '$Version'")) { throw 'The download is not the expected version.' }

    foreach ($item in Get-ChildItem -LiteralPath $Source) {
        if ($item.Name -eq 'mods') {
            foreach ($folder in Get-ChildItem -LiteralPath $item.FullName -Directory) {
                $mod, $here = (Read-Mod $folder.FullName), $Mods[$folder.Name]
                if ($here -and -not (($here.Version -as [version]) -gt ($mod.Version -as [version]))) { Get-ModParts $mod }   # not a removed one, and not an older version
            }
        } elseif ($item.Name -ne 'README.md' -or -not (Test-Path -LiteralPath "$RootDir\dev")) { @{ From = $item.FullName; To = $item.Name } }   # a development copy has its own readme
    }
}
