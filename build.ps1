param([switch]$FinishUpdate)
$ErrorActionPreference = 'Stop'
$output = Join-Path $PSScriptRoot 'dist'
$release = Join-Path $output 'BloxDock.exe'
$pending = Join-Path $output 'BloxDock.pending.exe'
$legacy = Join-Path $output 'updated\BloxDock.exe'

function Get-RunningBuilds {
    Get-Process -Name BloxDock -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $release -or $_.Path -eq $legacy }
}

function Remove-LegacyBuild {
    if (Test-Path -LiteralPath $legacy) {
        Remove-Item -LiteralPath $legacy
        $folder = Split-Path $legacy
        if (!(Get-ChildItem -LiteralPath $folder -Force)) {
            [IO.Directory]::Delete($folder)
        }
    }
}

if (!$FinishUpdate) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path "$framework\csc.exe")) {
        $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
    }
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    $references = @('WindowsBase', 'PresentationCore', 'PresentationFramework') | ForEach-Object {
        "/reference:$framework\WPF\$_.dll"
    }
    $sources = Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object { $_.FullName }
    $winmd = @('Windows.Graphics', 'Windows.Foundation', 'Windows.Storage') | ForEach-Object {
        "/reference:$env:WINDIR\System32\WinMetadata\$_.winmd"
    }
    $compiled = Join-Path $output ("compile-{0}.tmp" -f [Guid]::NewGuid())
    try {
        & "$framework\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /reference:System.Xaml.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
            "/win32icon:$PSScriptRoot\src\BloxDock.ico" "/resource:$PSScriptRoot\src\Logo.png,BloxDock.Logo.png" `
            "/resource:$PSScriptRoot\src\Theme.xml,BloxDock.Theme.xml" `
            "/resource:$PSScriptRoot\CHANGELOG.md,BloxDock.Notes" `
            "/resource:$PSScriptRoot\src\Characters.xml,BloxDock.Characters.xml" `
            /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll /reference:System.Runtime.InteropServices.WindowsRuntime.dll `
            "/win32manifest:$PSScriptRoot\src\app.manifest" "/out:$compiled" $references $winmd $sources
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        Move-Item -LiteralPath $compiled -Destination $pending -Force
    } finally {
        if (Test-Path $compiled) { Remove-Item -LiteralPath $compiled }
    }
    $running = @(Get-RunningBuilds)
    if (!($running | Where-Object { $_.Path -eq $legacy })) { Remove-LegacyBuild }
    if ($running.Count -gt 0) {
        Start-Process powershell.exe -WindowStyle Hidden -ArgumentList `
            "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -FinishUpdate"
        Write-Host "Built successfully. Close BloxDock normally to finish replacing $release."
        return
    }
}

# Serialize installers if another build was staged before the player exited.
foreach ($process in @(Get-RunningBuilds)) { $process.WaitForExit() }
$lock = [Threading.Mutex]::new($false, 'Local\BloxDock.BuildInstall')
try {
    try { $null = $lock.WaitOne() } catch [Threading.AbandonedMutexException] { }
    if (Test-Path $pending) {
        if (Test-Path $release) { [IO.File]::Replace($pending, $release, "$release.bak")
            Remove-Item -LiteralPath "$release.bak"
        } else { [IO.File]::Move($pending, $release) }
    }
    Remove-LegacyBuild
    Write-Host "Built $release"
} finally { $lock.ReleaseMutex(); $lock.Dispose() }
