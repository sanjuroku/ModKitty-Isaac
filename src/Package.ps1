# Adds a mod from a zip or a folder, removes one, and replaces files of mods or of the tool.
#
# A package holds one folder with the id of the mod as its name, and mod.json in it. dev\release\pack-mod.ps1 makes it.

function New-TempFolder { Join-Path ([IO.Path]::GetTempPath()) "$AppName-$([Guid]::NewGuid())" }

# The mod in an unpacked package
function Get-PackageMod([string]$Folder) {
    $files = @(Get-ChildItem -LiteralPath $Folder -Recurse -Depth 3 -File -Filter 'mod.json' | Group-Object { $_.FullName.Split('\').Count } | Sort-Object { [int]$_.Name } | Select-Object -First 1 -ExpandProperty Group)
    if ($files.Count -ne 1) { throw "$($files.Count) mods found" }   # deeper ones belong to the mod itself
    $mod = Read-Mod $files[0].DirectoryName
    if (-not $mod.Valid) { throw 'mod.json is not valid' }
    if ($mod.Id -notmatch '^[a-z0-9][a-z0-9.-]{0,60}$') { throw "the folder name '$($mod.Id)' cannot be used" }
    if ($mod.Program -match '[\\/:]' -or -not (Test-Path -LiteralPath "$($mod.Folder)\$($mod.Program)" -PathType Leaf)) { throw "the program '$($mod.Program)' is missing" }
    $mod
}

# Each part of the mod is replaced as a whole. Other things in its folder stay.
function Get-ModParts($Mod) {
    Get-ChildItem -LiteralPath $Mod.Folder | ForEach-Object { @{ From = $_.FullName; To = "mods\$($Mod.Id)\$($_.Name)" } }
}

# If anything fails, the old files are put back.
function Install-Parts([object[]]$Parts) {
    $backup = "$RootDir\old-version"
    Remove-Files $backup
    $done = @()
    try {
        foreach ($part in $Parts) {
            $target, $old = "$RootDir\$($part.To)", "$backup\$($part.To)"
            $null = New-Item -ItemType Directory -Path (Split-Path -Parent $old), (Split-Path -Parent $target) -Force
            if (Test-Path -LiteralPath $target) { [IO.Directory]::Move($target, $old) }   # all or nothing, unlike Move-Item
            $done += $part.To
            Copy-Item -LiteralPath $part.From -Destination $target -Recurse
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

function Confirm-Import($Mod, $Old) {
    $title = Get-ModTitle $Mod
    $text = if ($Old) { $Strings.ImportReplace -f $title, $Old.Version, $Mod.Version } else { $Strings.ImportNew -f $title, $Mod.Version }
    [System.Windows.Forms.MessageBox]::Show((Get-Owner), "$text`n`n$($Strings.ImportTrust)", $AppName, 'YesNo', 'Question', 'Button2') -eq 'Yes'
}

function Import-Mod([string]$Path) {
    $temp = New-TempFolder
    try {
        try {
            $folder = $Path
            if (-not (Test-Path -LiteralPath $Path -PathType Container)) {
                Add-Type -AssemblyName System.IO.Compression.FileSystem
                [IO.Compression.ZipFile]::ExtractToDirectory($Path, $temp)
                $folder = $temp
            }
            $mod = Get-PackageMod $folder
            if ($mod.Folder -eq $temp) { throw 'the mod is not in a folder of its own' }
        } catch {
            Write-Log "$(Split-Path -Leaf $Path) could not be imported: $($_.Exception.Message)"
            Show-Message $Strings.ImportInvalid (Get-Owner)
            return
        }
        if ($mod.Folder -ne "$ModsDir\$($mod.Id)") {   # otherwise it is already there
            if (-not (Confirm-Import $mod $Mods[$mod.Id])) { return }
            try {
                Stop-Mod $mod.Id
                Install-Parts @(Get-ModParts $mod)
                Write-Log "$($mod.Id): imported version $($mod.Version)"
            } catch {
                Write-Log "$($mod.Id): could not be imported: $($_.Exception.Message)"
                Show-Message $Strings.ImportFailed (Get-Owner)
                return
            }
        }
        Update-ModList $mod.Id
    } finally { Invoke-Logged { Remove-Files $temp } 'Removing the unpacked files' }
}

function Select-ModPackage {
    $dialog = New-Object System.Windows.Forms.OpenFileDialog -Property @{ Title = $Strings.ImportTitle; Filter = "$($Strings.PackageFiles)|*.zip"; Multiselect = $true }
    try { if ($dialog.ShowDialog((Get-Owner)) -eq 'OK') { $dialog.FileNames | ForEach-Object { Import-Mod $_ } } }
    finally { $dialog.Dispose() }
}

# What a mod has saved: mod-data\<id>.* and the files named in "data" of its mod.json
function Get-ModData($Mod) {
    $names = @($Mod.Data | Where-Object { $_ -notmatch '[\\/:*?]' })
    Get-ChildItem -LiteralPath "$RootDir\mod-data" -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -in $names -or $_.BaseName -eq $Mod.Id } | ForEach-Object { $_.FullName }
}

function Send-ToRecycleBin([string]$Path) {
    Add-Type -AssemblyName Microsoft.VisualBasic
    if (Test-Path -LiteralPath $Path -PathType Container) { [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($Path, 'OnlyErrorDialogs', 'SendToRecycleBin') }
    else { [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($Path, 'OnlyErrorDialogs', 'SendToRecycleBin') }
}

function Remove-Mod($Mod, [bool]$WithData) {
    try {
        Stop-Mod $Mod.Id
        Send-ToRecycleBin $Mod.Folder
        if ($WithData) {
            Get-ModData $Mod | ForEach-Object { Send-ToRecycleBin $_ }
            $Settings.Remove($Mod.Id)
            Save-Settings
        }
        Write-Log "$($Mod.Id): removed$(if ($WithData) { ' with its data' })"
    } catch {
        Write-Log "$($Mod.Id): could not be removed: $($_.Exception.Message)"
        Show-Message $Strings.RemoveFailed (Get-Owner)
    }
    Update-ModList
}

function New-RemoveWindow($Mod) {
    $form = New-Object System.Windows.Forms.Form -Property @{
        Text = $Strings.RemoveTitle; Icon = Get-TrayIcon; Font = New-Font 9; StartPosition = 'CenterParent'; ShowInTaskbar = $false
        FormBorderStyle = 'FixedDialog'; MaximizeBox = $false; MinimizeBox = $false; AutoSize = $true; AutoSizeMode = 'GrowAndShrink'
    }
    $form.SuspendLayout()
    $stack = New-Stack $form 'TopDown'
    $stack.Padding = '12,10,12,10'
    $null = New-Label $stack ($Strings.RemoveAsk -f (Get-ModTitle $Mod)) @{ MaximumSize = '420,0'; Font = New-Font 9 'Bold' }
    $null = New-Label $stack ((@($Strings.RemoveNote, $Mod.Leftover) | Where-Object { $_ }) -join "`n") @{ MaximumSize = '420,0'; ForeColor = 'DimGray' }
    $data = New-CheckBox $stack $Strings.RemoveData $false
    $buttons = New-Stack $stack 'LeftToRight'
    $buttons.Anchor = 'Right'
    $remove = New-Button $buttons $Strings.Remove
    $remove.DialogResult = 'OK'
    $cancel = New-Button $buttons $Strings.Cancel
    $cancel.DialogResult = 'Cancel'
    $form.CancelButton = $cancel
    $form.ActiveControl = $cancel
    Complete-Form $form
    @{ Form = $form; Data = $data }
}

function Request-RemoveMod {
    $mod = Get-ManagedMod
    if (-not $mod) { return }
    $window = New-RemoveWindow $mod
    try { if ($window.Form.ShowDialog((Get-Owner)) -eq 'OK') { Remove-Mod $mod $window.Data.Checked } }
    finally { $window.Form.Dispose() }
}
