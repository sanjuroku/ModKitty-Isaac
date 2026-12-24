# Compiles a guide mod: its own sources and the shared window. Called by the build.ps1 of each mod.
# -Memory: also the code that reads the memory of the game.
param([Parameter(Mandatory)][string]$Mod, [Parameter(Mandatory)][string]$Program, [string[]]$Reference = @(), [string]$Platform = 'x64', [switch]$Memory)
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs = @('System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Web.Extensions.dll') + $Reference | ForEach-Object { "-r:$_" }
& $csc -nologo -codepage:65001 -target:winexe "-platform:$Platform" -optimize+ -warn:4 "-out:$Mod\$Program" $refs "$Mod\source\*.cs" "$PSScriptRoot\*.cs" $(if ($Memory) { "$PSScriptRoot\memory\*.cs" })
exit $LASTEXITCODE
