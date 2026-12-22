# The tray icon and the main loop.

$TrayIconId = 7701

# Windows remembers the position of a tray icon by program and id. All PowerShell tools share
# powershell.exe and start with id 1, so without an own id they are moved together.
function New-TrayIcon {
    $icon = New-Object System.Windows.Forms.NotifyIcon -Property @{ Icon = Get-TrayIcon; Text = $AppName }
    $field = [System.Windows.Forms.NotifyIcon].GetField('id', [Reflection.BindingFlags]'NonPublic, Instance')
    if ($field) { $field.SetValue($icon, $TrayIconId) } else { Write-Log 'The tray icon id could not be set' }
    $icon
}

function Update-TrayStatus {
    $enabled = @($Mods.Values | Where-Object { $_.Valid -and (Get-ModSettings $_).Enabled }).Count
    $running = @($Runs.Values | Where-Object { $_.Status -eq 'StatusRunning' }).Count
    $text = $Strings.StatusCount -f $enabled, $running
    if ($StatusItem.Text -ne $text) { $StatusItem.Text = $text; $Tray.Text = "$AppName $AppVersion`n$text" }
}

# Only for problems; Windows shows it at the lower right.
function Send-Notice($Mod, [string]$Status) {
    if (-not $script:Tray) { return }
    $script:NoticeMod = $Mod.Id
    $Tray.ShowBalloonTip(10000, (Get-ModTitle $Mod), $Strings["Notice$Status"], 'Warning')
}

function Add-MenuItem($Menu, [string]$Text, [scriptblock]$Action) {
    $item = New-Object System.Windows.Forms.ToolStripMenuItem($Text)
    if ($Action) { $item.Tag = $Action; $item.add_Click({ Invoke-Logged $this.Tag "Menu item '$($this.Text)'" }) }
    $null = $Menu.Items.Add($item)
    $item
}

function Start-Tray {
    Reset-HiddenStart
    $mutex = New-Object Threading.Mutex($false, "Local\$AppName")
    $owned = try { $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $true }
    if (-not $owned) { Show-Message $Strings.AlreadyRunning; return }

    Limit-LogFile
    Write-Log "Started $AppVersion"
    $script:Tray = New-TrayIcon
    $Tray.Visible = $true
    try {
        $menu = New-Object System.Windows.Forms.ContextMenuStrip
        $script:StatusItem = Add-MenuItem $menu ''
        $StatusItem.Enabled = $false
        $null = $menu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator))
        $listItem = Add-MenuItem $menu "$($Strings.ModList)..." { Show-ModList }
        $listItem.Font = New-Object System.Drawing.Font($listItem.Font, [System.Drawing.FontStyle]::Bold)
        $null = Add-MenuItem $menu $Strings.CheckForUpdate { Request-UpdateCheck }
        $null = Add-MenuItem $menu $Strings.Exit { [System.Windows.Forms.Application]::Exit() }
        $Tray.ContextMenuStrip = $menu
        $Tray.add_MouseDoubleClick({ if ($_.Button -eq 'Left') { Invoke-Logged { Show-ModList } 'Opening the list' } })

        $Tray.add_BalloonTipClicked({ Invoke-Logged { Show-ModList $script:NoticeMod } 'Opening the list' })

        $tick = { Invoke-Logged { Update-Runs; Update-ListStatus; Update-TrayStatus } 'Checking the games'; Invoke-Logged { Invoke-UpdateTick } 'Updating' }
        Update-Mods
        & $tick
        Invoke-Logged { Repair-AutoStart } 'Checking the automatic start'
        Start-UpdateCheck
        $timer = New-Object System.Windows.Forms.Timer -Property @{ Interval = 2000 }
        $timer.add_Tick($tick)
        $timer.Start()
        [System.Windows.Forms.Application]::Run()
        Write-Log 'Stopped'
    } finally {
        foreach ($id in @($Runs.Keys)) { Stop-Mod $id }
        $Tray.Dispose()
        $mutex.ReleaseMutex()
    }
    if ($script:RestartNeeded) { Start-Process "$RootDir\$AppName.exe" }
}
