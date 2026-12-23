# The window with all mods and the options of the selected one.

$ListWidth, $DetailHeight = 700, 172   # at a screen scale of 100 %

function Get-ModTitle($Mod) { if ($Mod.Game) { $Strings.ModTitle -f $Mod.Game, $Mod.Name } else { $Mod.Name } }

function Get-SelectedMod {
    $rows = $ListWindow.Grid.SelectedRows
    if ($rows.Count) { $Mods[[string]$rows[0].Tag] }
}

function Update-ListStatus {
    if (-not (Test-WindowOpen $script:ListWindow)) { return }
    foreach ($row in $ListWindow.Grid.Rows) {
        $mod = $Mods[[string]$row.Tag]
        if (-not $mod) { continue }
        $text = $Strings[(Get-ModStatus $mod)]
        if ($row.Cells['Status'].Value -ne $text) { $row.Cells['Status'].Value = $text; Set-RowFont $row }
    }
    # A game was opened or closed.
    if ($ListWindow.Order -ne (Get-ListOrder)) {
        $new = $Mods.Values | Where-Object { $Games[$_.Id] -and $_.Id -notin $ListWindow.Open } | Select-Object -First 1
        Update-ListRows $new.Id
    }
}

function Set-RowFont($Row) {
    $running = (Get-ModStatus $Mods[[string]$Row.Tag]) -eq 'StatusRunning'
    $Row.DefaultCellStyle.Font = if ($running) { $ListWindow.Bold } else { $null }
}

# Mods of open games come first.
function Get-SortedMods { $Mods.Values | Sort-Object { -not $Games[$_.Id] }, { $_.Game }, { $_.Name } }
function Get-ListOrder { @(Get-SortedMods | ForEach-Object { $_.Id }) -join '|' }

function Switch-ListRow($Row) {
    $mod = $Mods[[string]$Row.Tag]
    if (-not $mod.Valid) { return }
    Invoke-Logged { Set-ModEnabled $mod (-not $Row.Cells[0].Value); $Row.Cells[0].Value = (Get-ModSettings $mod).Enabled; Update-ListStatus } 'Switching a mod'
}

# Selects the given mod, or keeps the selection.
function Update-ListRows([string]$Select) {
    $grid = $ListWindow.Grid
    $selected = if ($Select) { $Select } elseif ($grid.SelectedRows.Count) { $grid.SelectedRows[0].Tag }
    $ListWindow.Order = Get-ListOrder
    $ListWindow.Open = @($Mods.Keys | Where-Object { $Games[$_] })
    $ListWindow.Loading = $true
    $grid.Rows.Clear()
    foreach ($mod in Get-SortedMods) {
        $enabled = $mod.Valid -and (Get-ModSettings $mod).Enabled
        $row = $grid.Rows[$grid.Rows.Add($enabled, $mod.Game, $mod.Name, $Strings[(Get-ModStatus $mod)])]
        $row.Tag = $mod.Id
        Set-RowFont $row
    }
    foreach ($row in $grid.Rows) { if ($row.Tag -eq $selected) { $grid.CurrentCell = $row.Cells[1] } }
    $ListWindow.Loading = $false
    Update-ModDetails
}

function Add-OptionControl($Parent, $Mod, $Option) {
    $value = Get-OptionValue $Mod $Option
    if ($Option.type -eq 'check') {
        $box = New-CheckBox $Parent $Option.text $value
        $box.Tag = @{ Mod = $Mod; Option = $Option }
        $box.add_CheckedChanged({ Invoke-Logged { Set-ModOption $this.Tag.Mod $this.Tag.Option.name $this.Checked; Update-ListStatus } 'Changing an option' })
        return
    }
    $row = New-Stack $Parent 'LeftToRight'
    $null = New-Label $row $Option.text @{ MinimumSize = '90,0' }
    $box = New-Control 'ComboBox' $row @{ Width = 200; DropDownStyle = 'DropDownList'; Margin = '3,4,3,3' }
    $box.Items.AddRange([object[]]@($Option.choices.text))
    $box.SelectedIndex = [Array]::IndexOf(@($Option.choices.value), $value)
    $box.Tag = @{ Mod = $Mod; Option = $Option }
    $box.add_SelectedIndexChanged({ Invoke-Logged { Set-ModOption $this.Tag.Mod $this.Tag.Option.name @($this.Tag.Option.choices.value)[$this.SelectedIndex]; Update-ListStatus } 'Changing an option' })
}

function Update-ModDetails {
    if ($ListWindow.Loading) { return }
    $mod = Get-SelectedMod
    $panel = $ListWindow.Details
    $panel.SuspendLayout()
    foreach ($old in @($panel.Controls)) { $panel.Controls.Remove($old); $old.Dispose() }
    $outer = New-Stack $null 'TopDown'
    $stack = New-Group $outer $(if ($mod) { Get-ModTitle $mod } else { $Strings.ModList }) $ListWidth
    $null = New-Label $stack $(if ($mod) { $mod.Description } else { $Strings.NoMods })
    if ($mod) {
        foreach ($option in $mod.Options) { Add-OptionControl $stack $mod $option }
        $facts = @($mod.Keys, $(if ($mod.Version) { $Strings.Version -f $mod.Version })) | Where-Object { $_ }
        $null = New-Label $stack ($facts -join ' · ') @{ ForeColor = 'DimGray' }
    }
    # Controls added to an open window are not scaled by the form.
    if ($ListWindow.Scale -ne 1) { $outer.Scale((New-Object System.Drawing.SizeF($ListWindow.Scale, $ListWindow.Scale))) }
    $panel.Controls.Add($outer)
    Update-DetailWidth
    $panel.ResumeLayout($true)
}

# The title line and the texts follow the width of the window.
function Update-DetailWidth {
    $panel = $ListWindow.Details
    if (-not $panel.Controls.Count) { return }
    $width = $panel.ClientSize.Width - [int](24 * $ListWindow.Scale)   # leaves room for a scroll bar
    if ($width -lt 100) { return }
    $header, $stack = $panel.Controls[0].Controls
    $header.Width = $width
    foreach ($control in $stack.Controls) { if ($control -is [System.Windows.Forms.Label]) { $control.MaximumSize = "$width,0" } }
    $panel.PerformLayout()   # otherwise the scroll bar of the wider contents stays
}

function Update-ModList([string]$Select) {
    Update-Mods
    Update-Runs
    if (Test-WindowOpen $script:ListWindow) { Update-ListRows $Select }
    Update-ManageRows $Select
}

# The size at the screen scale of 100 %: the one the user chose, otherwise large enough for all mods.
function Set-ListSize {
    $form, $scale = $ListWindow.Form, $ListWindow.Scale
    $area = [System.Windows.Forms.Screen]::FromControl($form).WorkingArea
    $saved = $Settings[$WindowKey]
    if ($saved) { $width, $height = ($saved.Width * $scale), ($saved.Height * $scale) }
    else {
        $grid = $ListWindow.Grid
        $rows = $grid.ColumnHeadersHeight + $grid.Rows.GetRowsHeight('Visible') + 4
        $width, $height = $form.Width, ($form.Height + $rows - $grid.Height)
    }
    $form.Size = New-Object System.Drawing.Size([int][Math]::Min($width, $area.Width), [int][Math]::Min($height, $area.Height))
    $form.Location = New-Object System.Drawing.Point([int]($area.X + ($area.Width - $form.Width) / 2), [int]($area.Y + ($area.Height - $form.Height) / 2))
}

function Save-ListSize {
    $form, $scale = $ListWindow.Form, $ListWindow.Scale
    if ($form.WindowState -ne 'Normal' -or $form.Size -eq $ListWindow.Size) { return }
    $ListWindow.Size = $form.Size
    $Settings[$WindowKey] = @{ Width = [int]($form.Width / $scale); Height = [int]($form.Height / $scale) }
    Save-Settings
}

# $Columns: name -> share of the width
function New-ModGrid($Parent, $Columns) {
    $grid = New-Control 'DataGridView' $Parent @{
        Dock = 'Fill'; AllowUserToAddRows = $false; AllowUserToDeleteRows = $false; AllowUserToResizeRows = $false; RowHeadersVisible = $false
        SelectionMode = 'FullRowSelect'; MultiSelect = $false; AutoSizeColumnsMode = 'Fill'; AutoSizeRowsMode = 'AllCells'
        ColumnHeadersHeightSizeMode = 'AutoSize'; BackgroundColor = 'Window'; BorderStyle = 'FixedSingle'; CellBorderStyle = 'SingleHorizontal'; ReadOnly = $true
    }
    $grid.DefaultCellStyle.Padding = '2,4,2,4'
    $grid.DefaultCellStyle.SelectionBackColor = $SelectionColor
    $grid.DefaultCellStyle.SelectionForeColor = 'ControlText'
    $grid.GridColor = $LineColor
    foreach ($name in $Columns.Keys) {
        $type = if ($name -eq 'Enabled') { 'DataGridViewCheckBoxColumn' } else { 'DataGridViewTextBoxColumn' }
        $null = $grid.Columns.Add((New-Object "System.Windows.Forms.$type" -Property @{ Name = $name; HeaderText = $Strings["Column$name"]; FillWeight = $Columns[$name]; SortMode = 'NotSortable' }))
    }
    $grid
}

# Shows the given mod, or the one of an open game.
function Show-ModList([string]$Select) {
    if (-not $Select) { $Select = (Get-SortedMods | Where-Object { $Games[$_.Id] } | Select-Object -First 1).Id }
    if (Test-WindowOpen $script:ListWindow) {
        if ($ListWindow.Form.WindowState -eq 'Minimized') { $ListWindow.Form.WindowState = 'Normal' }
        if ($Select) { Update-ListRows $Select }
        $ListWindow.Form.Activate()
        return
    }
    $form = New-Object System.Windows.Forms.Form -Property @{
        Text = "$AppName $AppVersion - $($Strings.ModList)"; Icon = Get-TrayIcon; Font = New-Font 9
        StartPosition = 'Manual'; ClientSize = "$($ListWidth + 24),480"; MinimumSize = '520,420'
    }
    $form.SuspendLayout()
    $script:ListWindow = @{ Form = $form; Loading = $true; Scale = 1; Bold = New-Font 9 'Bold' }
    $layout = New-Control 'TableLayoutPanel' $form @{ Dock = 'Fill'; ColumnCount = 1; RowCount = 4; Padding = '12,10,12,8' }
    $null = $layout.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle('Percent', 100)))
    foreach ($row in @('Percent', 100), @('Absolute', $DetailHeight), @('Absolute', 13), @('AutoSize', 0)) { $null = $layout.RowStyles.Add((New-Object System.Windows.Forms.RowStyle($row[0], $row[1]))) }

    $grid = $ListWindow.Grid = New-ModGrid $layout ([ordered]@{ Enabled = 9; Game = 40; Name = 20; Status = 31 })
    $grid.add_CellClick({ if ($_.ColumnIndex -eq 0 -and $_.RowIndex -ge 0) { Switch-ListRow $this.Rows[$_.RowIndex] } })
    $grid.add_KeyDown({ if ($_.KeyCode -eq 'Space' -and $this.SelectedRows.Count) { $_.Handled = $true; Switch-ListRow $this.SelectedRows[0] } })
    $grid.add_SelectionChanged({ Invoke-Logged { Update-ModDetails } 'Showing a mod' })

    $ListWindow.Details = New-Control 'Panel' $layout @{ Dock = 'Fill'; AutoScroll = $true; Margin = '0,4,0,0' }
    $ListWindow.Details.add_SizeChanged({ Invoke-Logged { Update-DetailWidth } 'Resizing the window' })
    $null = New-Control 'Label' $layout @{ AutoSize = $false; Height = 1; BackColor = $LineColor; Anchor = 'Left, Right' }

    $bar = New-Stack $layout 'LeftToRight'
    $autoStart = New-CheckBox $bar $Strings.AutoStart (Test-AutoStart)
    $autoStart.Margin = '3,6,8,3'
    $autoStart.add_CheckedChanged({ Invoke-Logged { Set-AutoStart $this.Checked } 'Changing the automatic start' })
    $updates = New-CheckBox $bar $Strings.AutoUpdate (Test-UpdateCheck)
    $updates.Margin = '3,6,16,3'
    $updates.add_CheckedChanged({ Invoke-Logged { Set-UpdateCheck $this.Checked } 'Changing the update check' })
    $manageButton = New-Button $bar "$($Strings.ManageMods)..."
    $manageButton.add_Click({ Invoke-Logged { Show-ManageWindow } 'Opening the management' })
    $refreshButton = New-Button $bar $Strings.Refresh
    $refreshButton.add_Click({ Invoke-Logged { Update-ModList } 'Refreshing the mods' })
    $logButton = New-Button $bar $Strings.OpenLog
    $logButton.add_Click({ Invoke-Logged { Invoke-Item -LiteralPath $LogFile } 'Opening the log' })

    Enable-ModDrop $form
    Complete-Form $form
    $ListWindow.Scale = $layout.RowStyles[1].Height / $DetailHeight
    Update-ListRows $Select
    # The height of the rows is only known once the window is shown.
    $form.Opacity = 0
    $form.Show()
    Set-ListSize
    $form.Opacity = 1
    $ListWindow.Size = $form.Size
    $form.add_ResizeEnd({ Invoke-Logged { Save-ListSize } 'Saving the window size' })
    $form.Activate()
}
