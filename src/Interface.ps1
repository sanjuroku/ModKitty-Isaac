# Shared building blocks for the windows.

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace ModKitty -Name WindowApi -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
'@
$null = [ModKitty.WindowApi]::SetProcessDPIAware()
[System.Windows.Forms.Application]::EnableVisualStyles()
$LineColor = [System.Drawing.Color]::FromArgb(205, 205, 205)
$SelectionColor = [System.Drawing.Color]::FromArgb(217, 234, 249)

function Get-TrayIcon {
    New-Object System.Drawing.Icon($IconIco, [System.Windows.Forms.SystemInformation]::SmallIconSize)
}

function New-Control([string]$Type, $Parent, [hashtable]$Property = @{}) {
    $control = New-Object "System.Windows.Forms.$Type" -Property $Property
    if ($Parent) { $Parent.Controls.Add($control) }
    $control
}

function New-Label($Parent, [string]$Text, [hashtable]$Property = @{}) {
    New-Control 'Label' $Parent (@{ Text = $Text; AutoSize = $true; UseMnemonic = $false; Margin = '3,7,3,3' } + $Property)
}

function New-CheckBox($Parent, [string]$Text, [bool]$Checked) {
    New-Control 'CheckBox' $Parent @{ Text = $Text; Checked = $Checked; AutoSize = $true; UseMnemonic = $false; Margin = '6,6,3,3' }
}

function New-Button($Parent, [string]$Text) {
    New-Control 'Button' $Parent @{ Text = $Text; AutoSize = $true; AutoSizeMode = 'GrowAndShrink'; Padding = '8,2,8,2'; UseMnemonic = $false }
}

function New-Stack($Parent, [string]$Direction) {
    New-Control 'FlowLayoutPanel' $Parent @{ FlowDirection = $Direction; AutoSize = $true; AutoSizeMode = 'GrowAndShrink'; WrapContents = $false; Margin = '0,0,0,0' }
}

function New-Font([float]$Size, [string]$Style = 'Regular') {
    New-Object System.Drawing.Font('Microsoft YaHei UI', $Size, [System.Drawing.FontStyle]$Style)
}

# A bold title with a line, and a stack for the controls below it
function New-Group($Parent, [string]$Text, [int]$Width) {
    $header = New-Control 'TableLayoutPanel' $Parent @{ ColumnCount = 2; Size = "$Width,28"; Margin = '0,6,0,0' }
    $null = $header.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle('AutoSize')))
    $null = $header.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle('Percent', 100)))
    $title = New-Label $header $Text @{ Font = New-Font 9 'Bold'; Anchor = 'Left' }
    $title.Margin = '3,3,3,3'
    $null = New-Control 'Label' $header @{ AutoSize = $false; Height = 1; BackColor = $LineColor; Anchor = 'Left, Right' }
    New-Stack $Parent 'TopDown'
}

# Call after all controls are added: scales the layout to the screen DPI.
function Complete-Form($Form) {
    $Form.AutoScaleDimensions = New-Object System.Drawing.SizeF(96, 96)
    $Form.AutoScaleMode = 'Dpi'
    $Form.ResumeLayout($false)
    $Form.PerformLayout()
}

function Show-Message([string]$Text, $Owner, [string]$Icon = 'None') {
    $null = [System.Windows.Forms.MessageBox]::Show($Owner, $Text, $AppName, 'OK', $Icon)
}

# $Window is the state of a window: a hashtable with its Form.
function Test-WindowOpen($Window) { [bool]($Window -and -not $Window.Form.IsDisposed) }

# The tool starts hidden, and Windows hides its first window too.
# A dummy window takes that, so the first real one is visible.
function Reset-HiddenStart {
    $form = New-Object System.Windows.Forms.Form
    $null = [ModKitty.WindowApi]::ShowWindow($form.Handle, 0)
    $form.Dispose()
}
