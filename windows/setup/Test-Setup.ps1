Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
try {
    $compiler = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $catalog = (Resolve-Path '.cache/cd16/catalog.json').Path
    $cache = (Resolve-Path '.cache/windows-bin').Path
    $parent = Join-Path $cache ([string][char]0x5b89 + [char]0x88c5 + ' QA')
    $lab = Join-Path $parent ('lab-' + [guid]::NewGuid().ToString('N'))
    $root = Join-Path $lab 'LocalAppData'
    $target = Join-Path $root 'HexAssistant'
    $app = Join-Path $target 'HexAssistant.exe'
    $receipt = Join-Path $target 'receipt.txt'
    $first = Join-Path $lab 'First.exe'
    $second = Join-Path $lab 'Second.exe'
    $different = Join-Path $lab 'Different.exe'
    $payload = Join-Path $lab 'HexAssistant.exe'
    $null = New-Item -ItemType Directory -Path $root
    $options = @('/nologo','/target:exe','/platform:x64','/codepage:65001','/langversion:5','/optimize+')
    $sources = @(Get-ChildItem -Path 'windows','windows/checks' -File -Filter '*.cs' |
        Where-Object { $_.Name -ne 'Program.cs' } | ForEach-Object FullName)
    foreach ($installer in @($first,$second,$different)) {
        $flags = if ($installer -eq $first) { '/define:CHECKS;OLD_BUILD' } else { '/define:CHECKS' }
        if ($installer -eq $different) { $flags = '/define:CHECKS;DIFFERENT' }
        & $compiler @options $flags /win32manifest:windows/app.manifest /r:System.Drawing.dll /r:System.Web.Extensions.dll `
            /r:System.Core.dll /r:System.Windows.Forms.dll "/resource:$catalog,catalog.json" "/out:$payload" `
            windows\setup\InstalledChecks.cs @sources
        if ($LASTEXITCODE) { throw 'Payload build failed' }
        & $compiler @options /r:System.Core.dll "/resource:$payload,payload" "/out:$installer" windows\setup\Setup.cs
        if ($LASTEXITCODE) { throw 'Setup build failed' }
        [IO.File]::Delete($payload)
    }
    function Confirm-SetupResult([string]$Installer, [string]$Action, [int]$Expected = 0) {
        & $Installer $Action
        if ($LASTEXITCODE -ne $Expected) { throw "$Action returned $LASTEXITCODE instead of $Expected" }
    }
    function Confirm-InstalledApp([string]$Version) {
        if ([Reflection.AssemblyName]::GetAssemblyName($app).Version.ToString() -ne $Version) { throw 'Unexpected version' }
        & $app
        if ($LASTEXITCODE) { throw 'Installed input loop failed' }
        Write-Output "Installed $Version passed"
    }
    Push-Location $root
    try {
        Confirm-SetupResult $first '--invalid' 2
        $mutex = [Threading.Mutex]::new($true, 'Local\HexSetup-' + (Split-Path -Leaf $lab).Substring(4))
        try { Confirm-SetupResult $first '--install' 1 } finally { $mutex.ReleaseMutex(); $mutex.Dispose() }
        if (Test-Path -LiteralPath $target) { throw 'Concurrent write' }
        Confirm-SetupResult $first '--install'
        Confirm-SetupResult $first '--install'
        Confirm-InstalledApp '0.0.1.0'
        $original = (Get-FileHash -LiteralPath $app).Hash
        $oldNote = (Get-FileHash -LiteralPath $receipt).Hash
        $lock = [IO.File]::Open($receipt,'Open','Read','Read')
        try {
            Confirm-SetupResult $second '--install' 3
            Confirm-SetupResult $first '--uninstall' 3
        } finally { $lock.Dispose() }
        if ((Get-FileHash -LiteralPath $app).Hash -ne $original -or (Get-FileHash -LiteralPath $receipt).Hash -ne $oldNote) {
            throw 'Failed commit did not restore old pair'
        }
        Confirm-InstalledApp '0.0.1.0'
        Confirm-SetupResult $second '--install'
        Confirm-SetupResult $first '--install' 1
        Confirm-SetupResult $different '--install' 1
        Confirm-InstalledApp '0.0.2.0'
        Confirm-SetupResult $second '--uninstall'
        Confirm-SetupResult $second '--uninstall'
        if (Test-Path -LiteralPath $target) { throw 'Uninstall left files' }
        & (Join-Path $PSScriptRoot 'GuardChecks.ps1') -First $first -Second $second -Root $root
        if (@(Get-ChildItem -Force -LiteralPath $root).Count) { throw 'Unexpected files left in simulated profile' }
    } finally { Pop-Location }
    [IO.Directory]::Delete($root)
    [IO.File]::Delete($first)
    [IO.File]::Delete($second)
    [IO.File]::Delete($different)
    [IO.Directory]::Delete($lab)
    Write-Output 'Setup passed: isolated install, rollback, retry, upgrade, downgrade rejection, uninstall'
} finally { Pop-Location }
