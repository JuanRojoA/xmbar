#requires -Version 7
<#
.SYNOPSIS
Everything that has to pass before a commit: layout, build with analyzers, and tests.
.PARAMETER Fix
Lays the code out instead of complaining about it.
.PARAMETER Coverage
Also writes tests/coverage.xml and prints how much of each project the tests run.
#>
param([switch]$Fix, [switch]$Coverage)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location $PSScriptRoot
try {
    git config core.hooksPath .githooks # checks the layout on every commit; a clone starts without it
    dotnet tool restore --verbosity quiet
    dotnet csharpier ($Fix ? 'format' : 'check') .
    dotnet build Xmbar.slnx --verbosity quiet -nologo

    $options = @()
    if ($Coverage) {
        $options = '--coverage', '--coverage-settings', "$PSScriptRoot/tests/coverage.config",
            '--coverage-output-format', 'cobertura', '--coverage-output', "$PSScriptRoot/tests/coverage.xml"
    }
    dotnet test --solution Xmbar.slnx --no-build @options
    if ($Coverage) {
        ([xml](Get-Content tests/coverage.xml)).coverage.packages.package |
            Where-Object name -Like 'x*' |
            ForEach-Object { '{0,-20}{1,4:p0}' -f $_.name, [double]$_.'line-rate' }
    }
}
finally {
    Pop-Location
}
