# Builds ModKitty.exe with the compiler of Windows (C# 5); nothing has to be installed. The texts and the icon are inside the program.
# -Version: builds it with another version number, for the tests of the updates.
param([string]$Root = $PSScriptRoot, [string]$Out = "$Root\ModKitty.exe", [string]$Version)
$ErrorActionPreference = 'Stop'
$framework = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$sources = @((Get-ChildItem -LiteralPath "$Root\src" -Filter '*.cs').FullName)
$temp = $null
if ($Version) {
    $temp = [IO.Path]::GetTempFileName(); $app = "$Root\src\App.cs"
    [IO.File]::WriteAllText($temp, ([IO.File]::ReadAllText($app) -replace 'const string Version = "[^"]*"', "const string Version = `"$Version`""), [Text.Encoding]::UTF8)
    $sources = @($sources | Where-Object { $_ -ne $app }) + $temp
}
$references = 'System', 'System.Core', 'System.Drawing', 'System.IO.Compression', 'System.IO.Compression.FileSystem', 'System.Web.Extensions', 'System.Windows.Forms', 'Microsoft.VisualBasic' | ForEach-Object { "/reference:$framework\$_.dll" }
try {
    & "$framework\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /warn:4 "/out:$Out" "/win32icon:$Root\assets\icon.ico" "/resource:$Root\assets\icon.ico,icon.ico" "/resource:$Root\src\Strings.txt,Strings.txt" $references $sources
    if ($LASTEXITCODE) { throw 'The build failed.' }
} finally { if ($temp) { Remove-Item -LiteralPath $temp } }
"ModKitty.exe: $([Math]::Round((Get-Item -LiteralPath $Out).Length / 1KB)) KB"
