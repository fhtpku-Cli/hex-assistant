Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
try {
    $compiler = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $catalog = (Resolve-Path '.cache/cd16/catalog.json').Path
    $cache = (Resolve-Path '.cache/windows-bin').Path
    $titles = (Resolve-Path '.cache/windows-bin/titles.resources').Path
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
            /r:System.Core.dll /r:System.Windows.Forms.dll "/resource:$catalog,catalog.json" "/resource:$titles,titles.resources" "/out:$payload" `
            windows\setup\InstalledChecks.cs @sources
        if ($LASTEXITCODE) { throw 'Payload build failed' }
        & $compiler @options /r:System.Core.dll "/resource:$payload,payload" "/out:$installer" windows\setup\Setup.cs
        if ($LASTEXITCODE) { throw 'Setup build failed' }
        [IO.File]::Delete($payload)
    }
    $desktop = (Resolve-Path ".cache/windows-bin/HexAssistant-Offline.exe").Path
    if ([Reflection.AssemblyName]::GetAssemblyName($desktop).Version -lt [version]"0.2.4.0") {
        throw "Rebuild the desktop application 0.2.4.0 or newer with --self-check before testing installation"
    }
    $standard = Join-Path $lab "Desktop.exe"
    & $compiler @options /r:System.Core.dll "/resource:$desktop,payload" "/out:$standard" windows\setup\Setup.cs
    if ($LASTEXITCODE) { throw "Desktop setup build failed" }
    $desktopHash = (Get-FileHash -LiteralPath $desktop).Hash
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
    function Confirm-RunningApp {
        $info = [Diagnostics.ProcessStartInfo]::new($app)
        $info.UseShellExecute = $false
        $info.CreateNoWindow = $true
        $info.RedirectStandardOutput = $true
        $info.StandardOutputEncoding = [Text.Encoding]::UTF8
        $child = [Diagnostics.Process]::Start($info)
        try {
            $line = $child.StandardOutput.ReadLineAsync()
            if (!$line.Wait(15000) -or !$line.Result -or $child.HasExited) { throw "Input loop did not start" }
            $output = $child.StandardOutput.ReadToEndAsync()
            foreach ($action in @("--install","--uninstall")) {
                Confirm-SetupResult $second $action 1
                if ($child.HasExited -or (Get-FileHash -LiteralPath $app).Hash -ne $original -or
                    (Get-FileHash -LiteralPath $receipt).Hash -ne $oldNote -or
                    @(Get-ChildItem -Force -LiteralPath $root).Count -ne 1) { throw "Changed while running: $action" }
            }
            if (!$child.WaitForExit(45000) -or $child.ExitCode -ne 0) { throw "Running input loop failed" }
            Write-Output $line.Result
            Write-Output $output.Result
            Write-Output "Running app passed: rejected upgrade and uninstall without changing either file"
        } finally {
            if (!$child.HasExited) { $child.Kill(); $child.WaitForExit() }
            $child.Dispose()
        }
    }
    function Confirm-DesktopApp {
        if ((Get-FileHash -LiteralPath $app).Hash -ne $desktopHash) { throw "Wrong desktop payload" }
        $priorNote = (Get-FileHash -LiteralPath $receipt).Hash
        foreach ($action in @("--install","--uninstall")) {
            $probe = Start-Process -FilePath $app -ArgumentList $action -WorkingDirectory $root -PassThru
            try {
                if (!$probe.WaitForExit(10000) -or $probe.ExitCode -ne 2) { throw "Normal app accepted $action" }
            } finally {
                if (!$probe.HasExited) { $probe.Kill(); $probe.WaitForExit() }
                $probe.Dispose()
            }
            if ((Get-FileHash -LiteralPath $app).Hash -ne $desktopHash -or
                (Get-FileHash -LiteralPath $receipt).Hash -ne $priorNote -or
                @(Get-ChildItem -Force -LiteralPath $root -Recurse).Count -ne 3) { throw "Normal app changed files: $action" }
        }
        $child = Start-Process -FilePath $app -ArgumentList "--self-check" -WorkingDirectory $root -PassThru
        try {
            Confirm-SetupResult $standard "--uninstall" 1
            if ($child.HasExited -or (Get-FileHash -LiteralPath $app).Hash -ne $desktopHash -or
                (Get-FileHash -LiteralPath $receipt).Hash -ne $priorNote -or
                @(Get-ChildItem -Force -LiteralPath $root).Count -ne 1) { throw "Running desktop changed" }
            if (!$child.WaitForExit(30000)) { throw "Installed desktop check timed out" }
            if ($child.ExitCode -ne 0) { throw "Installed desktop check failed: $($child.ExitCode)" }
            Write-Output "Installed desktop passed: $($child.ExitTime.Subtract($child.StartTime).TotalMilliseconds) ms, setup flags rejected with 2 without changes, uninstall refused, desktop OCR playback, timed sampling, interrupted read, recovery, purchase, card swap, second round, close, missing history"
        } finally {
            if (!$child.HasExited) { $child.Kill(); $child.WaitForExit() }
            $child.Dispose()
        }
    }
    Push-Location $root
    try {
        Confirm-SetupResult $first '--invalid' 2
        $mutex = [Threading.Mutex]::new($true, 'Local\HexSetup-' + (Split-Path -Leaf $lab).Substring(4))
        try { Confirm-SetupResult $first '--install' 1 } finally { $mutex.ReleaseMutex(); $mutex.Dispose() }
        if (Test-Path -LiteralPath $target) { throw 'Concurrent write' }
        Confirm-SetupResult $first '--install'
        Confirm-SetupResult $first '--install'
        $original = (Get-FileHash -LiteralPath $app).Hash
        $oldNote = (Get-FileHash -LiteralPath $receipt).Hash
        Confirm-RunningApp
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
        Confirm-SetupResult $standard "--install"
        Confirm-DesktopApp
        Confirm-SetupResult $standard "--install"
        Confirm-SetupResult $second "--install" 1
        Confirm-DesktopApp
        Confirm-SetupResult $standard "--uninstall"
        Confirm-SetupResult $standard "--uninstall"
        if (Test-Path -LiteralPath $target) { throw "Desktop uninstall left files" }
        Confirm-SetupResult $standard "--install"
        Confirm-DesktopApp
        Confirm-SetupResult $standard "--uninstall"
        if (Test-Path -LiteralPath $target) { throw 'Uninstall left files' }
        & (Join-Path $PSScriptRoot 'GuardChecks.ps1') -First $first -Second $second -Root $root
        if (@(Get-ChildItem -Force -LiteralPath $root).Count) { throw 'Unexpected files left in simulated profile' }
    } finally { Pop-Location }
    [IO.Directory]::Delete($root)
    [IO.File]::Delete($first)
    [IO.File]::Delete($second)
    [IO.File]::Delete($different)
    [IO.File]::Delete($standard)
    [IO.Directory]::Delete($lab)
    Write-Output 'Setup passed: isolated install, rollback, retry, upgrade, downgrade rejection, normal app flag rejection, uninstall, card swap and second round checks'
} finally { Pop-Location }
