<#
.SYNOPSIS
    Launches the Dracokith (Sunspire Reach) Godot 4.8 C# vertical slice directly from the repository.
.DESCRIPTION
    Locates a Godot 4.8+ (.NET / Mono) executable, automatically builds godot/Dracokith.csproj
    only when C# sources or project files are newer than the compiled assembly (or when -ForceBuild
    is passed), and launches the playable vertical slice against the live data/*.json tables.
.EXAMPLE
    .\scripts\playtest.ps1
.EXAMPLE
    .\scripts\playtest.ps1 -Editor
.EXAMPLE
    .\scripts\playtest.ps1 -SmokeTest
#>
[CmdletBinding()]
param(
    [switch]$NoBuild,
    [switch]$ForceBuild,
    [switch]$BuildOnly,
    [switch]$Editor,
    [switch]$SmokeTest,
    [switch]$Wait,
    [switch]$Gui,
    [switch]$PrintGodotPath,
    [string]$GodotPath = '',
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ExtraArgs = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$GodotProjectDir = Join-Path $RepoRoot 'godot'
$GodotCsproj = Join-Path $GodotProjectDir 'Dracokith.csproj'
$CoreDir = Join-Path $RepoRoot 'src\Dracokith.Core'
$AssemblyDir = Join-Path $GodotProjectDir '.godot\mono\temp\bin\Debug'
$AppDll = Join-Path $AssemblyDir 'Dracokith.dll'
$CoreDll = Join-Path $AssemblyDir 'Dracokith.Core.dll'

function Show-PlaytestError {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Message,
        [string]$Details = ''
    )

    Write-Error -Message $Message -ErrorAction Continue
    if (-not [string]::IsNullOrWhiteSpace($Details)) {
        Write-Host $Details -ForegroundColor Yellow
    }

    if ($Gui) {
        $logPath = Join-Path $env:TEMP 'dracokith-playtest-error.log'
        $logBody = @(
            "Timestamp: $(Get-Date -Format 'o')"
            "RepoRoot:  $RepoRoot"
            "Error:     $Message"
            ""
            $Details
        ) -join [Environment]::NewLine
        try {
            Set-Content -Path $logPath -Value $logBody -Encoding UTF8
        }
        catch {
            $logPath = ''
        }

        $popupText = $Message
        if (-not [string]::IsNullOrWhiteSpace($logPath)) {
            $popupText += "`n`nDetails saved to:`n$logPath"
        }
        $popupText += "`n`nTip: Run playtest.cmd in a terminal to see live build/launch output."

        try {
            $shell = New-Object -ComObject WScript.Shell
            [void]$shell.Popup($popupText, 0, 'Dracokith Playtest', 16)
        }
        catch {
            # Fallback when COM popup is unavailable.
        }
    }
}

function ConvertTo-QuotedArg {
    param([string]$Value)
    if ($null -eq $Value) {
        return '""'
    }
    if ($Value -eq '' -or $Value -match '[\s"]') {
        $escaped = $Value -replace '(\\*)"', '$1$1\"'
        $escaped = $escaped -replace '(\\+)$', '$1$1'
        return '"' + $escaped + '"'
    }
    return $Value
}

function Resolve-GodotExecutableVariant {
    param(
        [Parameter(Mandatory = $true)]
        [string]$CandidatePath,
        [switch]$PreferConsole
    )

    if (-not (Test-Path -LiteralPath $CandidatePath -PathType Leaf)) {
        return $null
    }

    $fullPath = [System.IO.Path]::GetFullPath($CandidatePath)
    $dir = Split-Path -Parent $fullPath
    $ext = [System.IO.Path]::GetExtension($fullPath).ToLowerInvariant()
    $name = [System.IO.Path]::GetFileName($fullPath)

    if ($ext -eq '.cmd' -or $ext -eq '.bat') {
        $pattern = if ($PreferConsole) { 'Godot_v4.*mono*_console.exe' } else { 'Godot_v4.*mono*.exe' }
        $sibling = Get-ChildItem -LiteralPath $dir -Filter $pattern -File -ErrorAction SilentlyContinue |
            Where-Object { $PreferConsole -or ($_.Name -notlike '*_console.exe') } |
            Sort-Object Name -Descending |
            Select-Object -First 1
        if ($null -ne $sibling) {
            return $sibling.FullName
        }
        return $fullPath
    }

    if ($PreferConsole -and $name -notlike '*_console.exe' -and $ext -eq '.exe') {
        $baseName = [System.IO.Path]::GetFileNameWithoutExtension($fullPath)
        $consoleSibling = Join-Path $dir ($baseName + '_console.exe')
        if (Test-Path -LiteralPath $consoleSibling -PathType Leaf) {
            return $consoleSibling
        }
    }
    elseif (-not $PreferConsole -and $name -like '*_console.exe') {
        $guiName = $name -replace '_console\.exe$', '.exe'
        $guiSibling = Join-Path $dir $guiName
        if (Test-Path -LiteralPath $guiSibling -PathType Leaf) {
            return $guiSibling
        }
    }

    return $fullPath
}

function Test-IsGodot48Mono {
    param([Parameter(Mandatory = $true)][string]$ExePath)

    if (-not (Test-Path -LiteralPath $ExePath -PathType Leaf)) {
        return $false
    }

    $fileName = [System.IO.Path]::GetFileName($ExePath)
    $dir = Split-Path -Parent $ExePath
    $hasGodotSharp = Test-Path -LiteralPath (Join-Path $dir 'GodotSharp') -PathType Container

    # Fast path for standard official Godot 4.8+ Mono binary names (avoids spawning GUI process).
    if ($hasGodotSharp -and $fileName -match '^Godot_v4\.(8|9|[1-9][0-9]).*mono.*\.exe$') {
        return $true
    }

    # Probe --version using console sibling when available to avoid flashing a GUI window.
    $probeExe = Resolve-GodotExecutableVariant -CandidatePath $ExePath -PreferConsole
    if ($null -eq $probeExe) {
        return $false
    }

    try {
        $prevPref = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $versionOut = (& $probeExe --version 2>$null | Select-Object -First 1)
        $ErrorActionPreference = $prevPref
        if ($null -ne $versionOut -and ($versionOut.ToString().Trim() -match '^4\.(8|9|[1-9][0-9])\..*\.mono\.')) {
            return $true
        }
    }
    catch {
        return $false
    }

    return $false
}

function Find-Godot48Mono {
    param(
        [string]$ExplicitPath,
        [switch]$PreferConsole
    )

    $candidates = New-Object System.Collections.Generic.List[string]

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        $resolvedExplicit = Resolve-GodotExecutableVariant -CandidatePath $ExplicitPath -PreferConsole:$PreferConsole
        if ($null -ne $resolvedExplicit) {
            return $resolvedExplicit
        }
        throw "Specified -GodotPath was not found: $ExplicitPath"
    }

    foreach ($envVar in @('DRACOKITH_GODOT', 'GODOT4_MONO', 'GODOT4')) {
        $envVal = [Environment]::GetEnvironmentVariable($envVar)
        if (-not [string]::IsNullOrWhiteSpace($envVal)) {
            $candidates.Add($envVal)
        }
    }

    foreach ($cmdName in @(
            'Godot_v4.8-stable_mono_win64.exe',
            'godot.cmd',
            'godot_console.cmd',
            'godot4.exe',
            'godot4.cmd',
            'godot-mono.exe',
            'godot.exe'
        )) {
        $cmds = Get-Command -Name $cmdName -All -ErrorAction SilentlyContinue
        foreach ($cmd in $cmds) {
            if (-not [string]::IsNullOrWhiteSpace($cmd.Source)) {
                $candidates.Add($cmd.Source)
            }
        }
    }

    $searchGlobs = @(
        'C:\tools\godot-mono-4.8\current\Godot_v4.*mono*.exe',
        'C:\tools\godot-mono-4.8\*\Godot_v4.*mono*.exe',
        'C:\tools\godot*\Godot_v4.*mono*.exe',
        (Join-Path $env:LOCALAPPDATA 'Programs\Godot*\Godot_v4.*mono*.exe'),
        (Join-Path $env:ProgramFiles 'Godot*\Godot_v4.*mono*.exe')
    )
    foreach ($glob in $searchGlobs) {
        if ([string]::IsNullOrWhiteSpace($glob)) { continue }
        $foundFiles = Get-ChildItem -Path $glob -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notlike '*_console.exe' } |
            Sort-Object Name -Descending
        foreach ($found in $foundFiles) {
            $candidates.Add($found.FullName)
        }
    }

    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($raw in $candidates) {
        $variant = Resolve-GodotExecutableVariant -CandidatePath $raw -PreferConsole:$PreferConsole
        if ([string]::IsNullOrWhiteSpace($variant)) { continue }
        if (-not $seen.Add($variant)) { continue }

        if (Test-IsGodot48Mono -ExePath $variant) {
            return $variant
        }
    }

    throw (
        'Could not locate Godot 4.8+ (.NET / Mono). ' +
        'Install Godot 4.8-stable (.NET) and ensure it is on PATH, or set DRACOKITH_GODOT / pass -GodotPath.'
    )
}

function Test-NeedsDotnetBuild {
    if ($ForceBuild) {
        return $true
    }
    if (-not (Test-Path -LiteralPath $AppDll -PathType Leaf) -or
        -not (Test-Path -LiteralPath $CoreDll -PathType Leaf)) {
        return $true
    }

    $dllTimeUtc = (Get-Item -LiteralPath $AppDll).LastWriteTimeUtc

    $directFiles = @(
        $GodotCsproj,
        (Join-Path $CoreDir 'Dracokith.Core.csproj'),
        (Join-Path $RepoRoot 'Dracokith.sln')
    )
    foreach ($file in $directFiles) {
        if ((Test-Path -LiteralPath $file -PathType Leaf) -and
            ((Get-Item -LiteralPath $file).LastWriteTimeUtc -gt $dllTimeUtc)) {
            return $true
        }
    }

    $scriptFiles = Get-ChildItem -LiteralPath (Join-Path $GodotProjectDir 'scripts') -Filter '*.cs' -Recurse -File -ErrorAction SilentlyContinue
    foreach ($f in $scriptFiles) {
        if ($f.LastWriteTimeUtc -gt $dllTimeUtc) {
            return $true
        }
    }

    $coreFiles = Get-ChildItem -LiteralPath $CoreDir -Filter '*.cs' -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
    foreach ($f in $coreFiles) {
        if ($f.LastWriteTimeUtc -gt $dllTimeUtc) {
            return $true
        }
    }

    return $false
}

function Invoke-DotnetBuild {
    $dotnetCmd = Get-Command -Name 'dotnet' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $dotnetCmd) {
        throw '.NET 10 SDK (dotnet) was not found on PATH.'
    }

    Write-Host '[Dracokith] Building C# project (godot/Dracokith.csproj)...' -ForegroundColor Cyan

    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $buildOutput = & $dotnetCmd.Source build $GodotCsproj --nologo -v minimal 2>&1
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = $prevPref

    $outputText = ($buildOutput | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    if (-not [string]::IsNullOrWhiteSpace($outputText)) {
        Write-Host $outputText
    }

    if ($exitCode -ne 0) {
        throw "dotnet build failed with exit code $exitCode.`n$outputText"
    }
}

try {
    if (-not (Test-Path -LiteralPath (Join-Path $GodotProjectDir 'project.godot') -PathType Leaf)) {
        throw "Godot project not found at: $GodotProjectDir"
    }

    $godotExe = Find-Godot48Mono -ExplicitPath $GodotPath -PreferConsole:$SmokeTest

    if ($PrintGodotPath) {
        Write-Output $godotExe
        exit 0
    }

    if (-not $NoBuild) {
        if (Test-NeedsDotnetBuild) {
            Invoke-DotnetBuild
        }
    }

    if ($BuildOnly) {
        Write-Host '[Dracokith] C# build is up to date.' -ForegroundColor Green
        exit 0
    }

    $godotArgs = New-Object System.Collections.Generic.List[string]
    if ($SmokeTest) {
        $godotArgs.Add('--headless')
    }
    elseif ($Editor) {
        $godotArgs.Add('--editor')
    }

    $godotArgs.Add('--path')
    $godotArgs.Add($GodotProjectDir)

    if ($SmokeTest) {
        $godotArgs.Add('--')
        $godotArgs.Add('--smoke-test')
    }

    if ($null -ne $ExtraArgs) {
        foreach ($arg in $ExtraArgs) {
            if (-not [string]::IsNullOrWhiteSpace($arg)) {
                $godotArgs.Add($arg)
            }
        }
    }

    if ($SmokeTest -or $Wait) {
        $prevPref = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        & $godotExe @($godotArgs.ToArray())
        $exitCode = $LASTEXITCODE
        $ErrorActionPreference = $prevPref
        exit $exitCode
    }

    $argLine = ($godotArgs | ForEach-Object { ConvertTo-QuotedArg $_ }) -join ' '
    Write-Host "[Dracokith] Launching Godot 4.8 (.NET) from $RepoRoot" -ForegroundColor Green
    Start-Process -FilePath $godotExe -ArgumentList $argLine -WorkingDirectory $RepoRoot -WindowStyle Normal
    exit 0
}
catch {
    $errMsg = $_.Exception.Message
    Show-PlaytestError -Message $errMsg
    exit 1
}
