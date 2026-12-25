<#
.SYNOPSIS
    Creates a Windows Desktop shortcut (.lnk) that playtests Dracokith directly from this repository.
.DESCRIPTION
    Creates a shortcut pointing to scripts/playtest.ps1 (auto-building C# when needed and launching
    Godot 4.8 .NET against the live repo data/*.json tables), or directly to Godot 4.8 when -Direct
    is passed. Uses the installed Godot 4.8 (.NET / Mono) executable icon.
.EXAMPLE
    .\scripts\create-playtest-shortcut.ps1
.EXAMPLE
    .\scripts\create-playtest-shortcut.ps1 -Name "Dracokith Editor" -Editor
.EXAMPLE
    .\scripts\create-playtest-shortcut.ps1 -Direct
#>
[CmdletBinding()]
param(
    [string]$Destination = '',
    [string]$Name = '',
    [switch]$Direct,
    [switch]$Editor,
    [switch]$SkipBuild,
    [string]$GodotPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$GodotProjectDir = Join-Path $RepoRoot 'godot'
$PlaytestScript = Join-Path $PSScriptRoot 'playtest.ps1'

if ([string]::IsNullOrWhiteSpace($Destination)) {
    $Destination = [Environment]::GetFolderPath('Desktop')
    if ([string]::IsNullOrWhiteSpace($Destination)) {
        $Destination = Join-Path $env:USERPROFILE 'Desktop'
    }
}

if (-not (Test-Path -LiteralPath $Destination -PathType Container)) {
    throw "Destination folder does not exist: $Destination"
}

if ([string]::IsNullOrWhiteSpace($Name)) {
    $Name = if ($Editor) { 'Dracokith Editor' } else { 'Dracokith Playtest' }
}

$resolveParams = @{ PrintGodotPath = $true }
if (-not [string]::IsNullOrWhiteSpace($GodotPath)) {
    $resolveParams['GodotPath'] = $GodotPath
}

$resolvedGodot = (& $PlaytestScript @resolveParams | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($resolvedGodot) -or -not (Test-Path -LiteralPath $resolvedGodot -PathType Leaf)) {
    throw 'Failed to resolve Godot 4.8 (.NET / Mono) executable.'
}

if (-not $SkipBuild) {
    $buildParams = @{ BuildOnly = $true; GodotPath = $resolvedGodot }
    & $PlaytestScript @buildParams
    if ($LASTEXITCODE -ne 0) {
        throw "Initial C# build failed with exit code $LASTEXITCODE."
    }
}

$shortcutFileName = if ($Name.EndsWith('.lnk', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.lnk" }
$shortcutPath = Join-Path $Destination $shortcutFileName

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)

if ($Direct) {
    $shortcut.TargetPath = $resolvedGodot
    $argsList = @()
    if ($Editor) {
        $argsList += '--editor'
    }
    $argsList += '--path'
    $argsList += "`"$GodotProjectDir`""
    $shortcut.Arguments = $argsList -join ' '
    $shortcut.WindowStyle = 1
}
else {
    $powershellExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $argsList = @(
        '-NoProfile',
        '-ExecutionPolicy', 'Bypass',
        '-File', "`"$PlaytestScript`"",
        '-Gui'
    )
    if ($Editor) {
        $argsList += '-Editor'
    }
    if (-not [string]::IsNullOrWhiteSpace($GodotPath)) {
        $argsList += '-GodotPath'
        $argsList += "`"$resolvedGodot`""
    }
    $shortcut.TargetPath = $powershellExe
    $shortcut.Arguments = $argsList -join ' '
    $shortcut.WindowStyle = 7
}

$shortcut.WorkingDirectory = $RepoRoot
$shortcut.IconLocation = "$resolvedGodot,0"
$shortcut.Description = if ($Editor) {
    'Open Dracokith (Sunspire Reach) in Godot 4.8 (.NET) Editor'
}
else {
    'Playtest Dracokith (Sunspire Reach 2.5D Vertical Slice) from repo (auto-rebuilds C# when changed)'
}
$shortcut.Save()

Write-Host "[Dracokith] Created shortcut: $shortcutPath" -ForegroundColor Green
Write-Host "  Target:  $($shortcut.TargetPath)"
Write-Host "  Args:    $($shortcut.Arguments)"
Write-Host "  WorkDir: $($shortcut.WorkingDirectory)"
Write-Host "  Icon:    $($shortcut.IconLocation)"
