# Builds both processes (in parallel) and installs them to %LOCALAPPDATA%\Programs\xmbar.
param([string]$To = "$env:LOCALAPPDATA\Programs\xmbar", [switch]$BuildOnly)
$ErrorActionPreference = 'Stop'
$env:PATH = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:PATH" # vswhere, for the AOT linker

$staging = "$PSScriptRoot\artifacts"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
$builds = 'Tray', 'App' | ForEach-Object {
    $project = "$PSScriptRoot\src\Xmbar.$_"
    Start-Process dotnet "publish `"$project`" -c Release -v q -nologo -o `"$staging\$_`"" -NoNewWindow -PassThru
}
$builds | ForEach-Object { $null = $_.Handle; $_.WaitForExit(); if ($_.ExitCode) { throw 'Build failed' } }
Copy-Item "$staging\Tray\xmbar.exe" "$staging\App"
if ($BuildOnly) { return }

Get-Process xmbar, xmbar-flyout -ErrorAction SilentlyContinue | Stop-Process -Force -PassThru | Wait-Process
robocopy "$staging\App" $To /MIR /NJH /NJS /NDL /NFL /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copy failed ($LASTEXITCODE)" }
$global:LASTEXITCODE = 0
Start-Process "$To\xmbar.exe"
