<#
.SYNOPSIS
    Tray tool that manages personal game mods and runs them together with their game.
.DESCRIPTION
    Started by ModKitty.exe. Requires Windows 10/11 and Windows PowerShell 5.1.
#>
param([switch]$Watch)   # only marks the process of the tray tool

$ErrorActionPreference = 'Stop'
$RootDir = Split-Path -Parent $PSScriptRoot

foreach ($name in 'Core', 'Interface', 'Mods', 'ModList', 'Manage', 'Setup', 'Package', 'Update', 'Tray') { . "$PSScriptRoot\$name.ps1" }

Start-Tray
