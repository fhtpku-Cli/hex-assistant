param([string]$First, [string]$Second, [string]$Root)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $First
if ((Split-Path -Leaf $lab) -notmatch '^lab-[0-9a-f]{32}$' -or (Split-Path -Parent $Second) -ne $lab -or
    $Root -ne (Join-Path $lab 'LocalAppData') -or @(Get-ChildItem -Force -LiteralPath $Root).Count) { throw 'Expected empty isolated profile' }
$target = Join-Path $Root 'HexAssistant'
$app = Join-Path $target 'HexAssistant.exe'
$receipt = Join-Path $target 'receipt.txt'
$inner = Join-Path $target 'keep.txt'
$outer = Join-Path $Root 'keep.txt'

function Confirm-Operation([string]$Installer, [string]$Action, [int]$Expected) {
    $detail = & $Installer $Action
    if ($LASTEXITCODE -ne $Expected) { throw "$Action returned $LASTEXITCODE instead of $Expected ($detail)" }
    if ([IO.File]::ReadAllText($outer) -ne 'outer') { throw 'Adjacent file modified' }
    if ($script:withUserFile -and [IO.File]::ReadAllText($inner) -ne 'inner') { throw 'User file modified' }
}

function Get-Pair {
    return (Get-FileHash -LiteralPath $app).Hash + (Get-FileHash -LiteralPath $receipt).Hash
}

[IO.File]::WriteAllText($outer,'outer')
$script:withUserFile = $false
$null = [IO.Directory]::CreateDirectory($target)
[IO.File]::WriteAllText($app,'decoy')
foreach ($installer in @($First,$Second)) {
    foreach ($action in @('--install','--uninstall')) {
        Confirm-Operation $installer $action 1
        if ([IO.File]::ReadAllText($app) -ne 'decoy' -or (Test-Path -LiteralPath $receipt)) { throw 'Unknown file touched' }
    }
}
[IO.File]::Delete($app)
[IO.Directory]::Delete($target)

Confirm-Operation $First '--install' 0
[IO.File]::WriteAllText($inner,'inner')
$script:withUserFile = $true
foreach ($installer in @($First,$Second)) {
    Confirm-Operation $installer '--install' 0
    $original = Get-Pair
    foreach ($file in @($app,$receipt)) {
        $bytes = [IO.File]::ReadAllBytes($file)
        $changed = $bytes.Clone()
        $changed[-1] = $changed[-1] -bxor 1
        [IO.File]::WriteAllBytes($file,$changed)
        $altered = Get-Pair
        Confirm-Operation $Second '--install' 1
        Confirm-Operation $installer '--uninstall' 1
        if ((Get-Pair) -ne $altered) { throw 'Altered file overwritten' }
        [IO.File]::WriteAllBytes($file,$bytes)
        $held = [IO.File]::Open($file,'Open','Read','None')
        try {
            Confirm-Operation $Second '--install' 1
            Confirm-Operation $installer '--uninstall' 1
        } finally { $held.Dispose() }
        if ((Get-Pair) -ne $original) { throw 'Locked pair changed' }
    }
}
Confirm-Operation $Second '--uninstall' 0
Confirm-Operation $Second '--uninstall' 0
if ((Test-Path -LiteralPath $app) -or (Test-Path -LiteralPath $receipt)) { throw 'Owned files left behind' }
Confirm-Operation $Second '--install' 0
if ((Get-Pair) -ne $original) { throw 'Reinstall did not reproduce the original pair' }
Confirm-Operation $Second '--uninstall' 0
[IO.File]::Delete($inner)
[IO.File]::Delete($outer)
[IO.Directory]::Delete($target)
Write-Output 'Guard checks passed: 4 unknown file, 8 changed file, 8 locked file rejections; user and adjacent files preserved'
