#requires -Version 7
<#
.SYNOPSIS
Builds both processes and installs them, replacing the version that's running.
.PARAMETER To
Where to. Everything else in that folder is removed.
.PARAMETER BuildOnly
Leaves the result in artifacts/App.
#>
param([string]$To = "$env:LOCALAPPDATA\Programs\xmbar", [switch]$BuildOnly)
$ErrorActionPreference = 'Stop'
$env:PATH = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:PATH" # vswhere, for the native linker

$artifacts = "$PSScriptRoot\artifacts"
if (Test-Path $artifacts) { Remove-Item $artifacts -Recurse -Force }

# Both at once, with what they share built first: two builds can't write the same files.
dotnet build "$PSScriptRoot\src\Xmbar.Common" -c Release -v quiet -nologo
if ($LASTEXITCODE) { throw "Couldn't build Xmbar.Common" }
'Tray', 'App' | ForEach-Object -Parallel {
    dotnet publish "$using:PSScriptRoot\src\Xmbar.$_" -c Release -o "$using:artifacts\$_" -v quiet -nologo
    if ($LASTEXITCODE) { throw "Couldn't build Xmbar.$_" }
}
Copy-Item "$artifacts\Tray\xmbar.exe" "$artifacts\App"
if ($BuildOnly) { return }

Get-Process xmbar, xmbar-flyout -ErrorAction Ignore | Stop-Process -Force -PassThru | Wait-Process
robocopy "$artifacts\App" $To /MIR /NJH /NJS /NDL /NFL /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Couldn't copy to $To (robocopy $LASTEXITCODE)" }
$global:LASTEXITCODE = 0 # robocopy's 1 to 7 are fine
Start-Process "$To\xmbar.exe"
