# Compiles the mod with the C# compiler that is part of Windows.
& "$PSScriptRoot\..\..\..\dev\overlay\build.ps1" -Mod (Split-Path -Parent $PSScriptRoot) -Program 'IsaacGuide.exe'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
# A 32-bit program, like the steam_api.dll of the game.
& "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -target:exe -platform:x86 -optimize+ "-out:$PSScriptRoot\..\Subscribe.exe" "$PSScriptRoot\subscribe\Subscribe.cs"
exit $LASTEXITCODE
