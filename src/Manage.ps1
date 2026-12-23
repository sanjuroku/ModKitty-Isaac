# The window for adding and removing mods, opened from the list.

function Get-ManagedMod {
    $rows = $ManageWindow.Grid.SelectedRows
    if ($rows.Count) { $Mods[[string]$rows[0].Tag] }
}

# The window that messages belong to
function Get-Owner { if (Test-WindowOpen $script:ManageWindow) { $ManageWindow.Form } else { $ListWindow.Form } }

# Selects the given mod, or keeps the selection.
function Update-ManageRows([string]$Select) {
    if (-not (Test-WindowOpen $script:ManageWindow)) { return }
    $grid = $ManageWindow.Grid
    $selected = if ($Select) { $Select } elseif ($grid.SelectedRows.Count) { $grid.SelectedRows[0].Tag }
    $grid.Rows.Clear()
    foreach ($mod in $Mods.Values | Sort-Object { $_.Game }, { $_.Name }) {
        $row = $grid.Rows[$grid.Rows.Add($mod.Game, $mod.Name, $mod.Version)]
        $row.Tag = $mod.Id
        if ($mod.Id -eq $selected) { $grid.CurrentCell = $row.Cells[0] }
    }
    $ManageWindow.Remove.Enabled = [bool]$grid.Rows.Count
}

# The question comes after the drop, so that the Explorer does not wait for it.
function Enable-ModDrop($Form) {
    $Form.AllowDrop = $true
    $Form.add_DragEnter({ if ($_.Data.GetDataPresent('FileDrop')) { $_.Effect = 'Copy' } })
    $Form.add_DragDrop({
        $script:Dropped = $_.Data.GetData('FileDrop')
        $null = $this.BeginInvoke([Action]{ Invoke-Logged { (Get-Owner).Activate(); $script:Dropped | ForEach-Object { Import-Mod $_ } } 'Importing a mod' })
    })
}

function Show-ManageWindow {
    if (Test-WindowOpen $script:ManageWindow) { $ManageWindow.Form.Activate(); return }
    $form = New-Object System.Windows.Forms.Form -Property @{
        Text = $Strings.ManageMods; Icon = Get-TrayIcon; Font = New-Font 9; StartPosition = 'CenterParent'; ShowInTaskbar = $false
        ClientSize = '480,420'; MinimumSize = '400,300'; MaximizeBox = $false; MinimizeBox = $false; KeyPreview = $true
    }
    $form.SuspendLayout()
    $script:ManageWindow = @{ Form = $form }
    $layout = New-Control 'TableLayoutPanel' $form @{ Dock = 'Fill'; ColumnCount = 1; RowCount = 3; Padding = '12,10,12,8' }
    $null = $layout.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle('Percent', 100)))
    foreach ($row in @('Percent', 100), @('AutoSize', 0), @('AutoSize', 0)) { $null = $layout.RowStyles.Add((New-Object System.Windows.Forms.RowStyle($row[0], $row[1]))) }
    $ManageWindow.Grid = New-ModGrid $layout ([ordered]@{ Game = 52; Name = 28; Version = 20 })
    $ManageWindow.Grid.add_KeyDown({ if ($_.KeyCode -eq 'Delete') { $_.Handled = $true; Invoke-Logged { Request-RemoveMod } 'Removing a mod' } })
    $null = New-Label $layout $Strings.DropHint @{ ForeColor = 'DimGray' }

    $bar = New-Stack $layout 'LeftToRight'
    $import = New-Button $bar "$($Strings.Import)..."
    $import.add_Click({ Invoke-Logged { Select-ModPackage } 'Importing a mod' })
    $ManageWindow.Remove = New-Button $bar "$($Strings.Remove)..."
    $ManageWindow.Remove.add_Click({ Invoke-Logged { Request-RemoveMod } 'Removing a mod' })
    $folder = New-Button $bar $Strings.OpenFolder
    $folder.add_Click({ Invoke-Logged { Invoke-Item -LiteralPath $ModsDir } 'Opening the folder' })

    $form.add_KeyDown({ if ($_.KeyCode -eq 'Escape') { $this.Close() } })
    Enable-ModDrop $form
    Complete-Form $form
    Update-ManageRows (Get-SelectedMod).Id
    $form.Show($ListWindow.Form)
}
