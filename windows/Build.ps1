param([switch]$Test, [switch]$RecognitionOnly, [string]$RenderDir = "", [switch]$ReuseArt)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $compiler = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (!(Test-Path $compiler)) { throw 'Windows x64 .NET Framework 4.8 compiler required.' }
    $out = '.cache/windows-bin'
    $null = New-Item -ItemType Directory -Path $out -Force
    node windows/catalog.mjs
    if ($LASTEXITCODE) { throw 'Catalog build failed.' }
    $parts = @('Model','GameData','PlayerParser','PanelLocator','OwnedGrid','OwnedBadge','RegionReader','ShopPanel',
        'TextRecovery','ScaledText','ButtonTone','SeparateCards','TitleTables','Recognition','OfflinePanel')
    $source = @($parts | ForEach-Object { (Resolve-Path "windows/$_.cs").Path })
    $common = @('/nologo','/target:exe','/platform:x64','/optimize+','/codepage:65001','/langversion:5',
        '/resource:.cache/cd16/catalog.json,catalog.json','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Core.dll')
    $titles = "$out/titles.resources"
    & $compiler @common '/define:RECOGNITION_ONLY;BUILD_TITLES' "/out:$out/BuildTitles.exe" @source windows\recognition\BuildTitles.cs
    if ($LASTEXITCODE) { throw 'Title compiler build failed.' }
    & "$out/BuildTitles.exe" $titles
    if ($LASTEXITCODE) { throw 'Title generation failed.' }
    $tables = "/resource:$titles,titles.resources"
    if ($RecognitionOnly) {
        & $compiler @common /define:RECOGNITION_ONLY $tables "/out:$out/RecognitionOnly.exe" @source `
            windows\checks\RecognitionFixtures.cs windows\recognition\RecognitionOnly.cs
        if ($LASTEXITCODE) { throw 'Recognition build failed.' }
        & "$out/RecognitionOnly.exe"
        if ($LASTEXITCODE) { throw 'Recognition checks failed.' }
        return
    }
    if (!$ReuseArt) {
        node windows/art.mjs
        if ($LASTEXITCODE) { throw 'Art build failed.' }
    }
    $options = @($tables,'/resource:.cache/cd16/catalog.json,catalog.json','/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/langversion:5','/win32manifest:windows/app.manifest','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Core.dll')
    foreach ($icon in @('bridge','rell','soul','fire','cycle','heart','armor','shield','bolt','tear')) {
        $options += "/resource:.cache/windows-art/$icon.png,$icon.png"
    }
    $sources = @(Get-ChildItem -Path windows -File -Filter '*.cs' | ForEach-Object FullName)
    & $compiler @options "/out:$out/HexAssistant-Offline.exe" @sources
    if ($LASTEXITCODE) { throw 'Desktop build failed.' }
    Write-Output "Built $out/HexAssistant-Offline.exe"
    if ($Test) {
        $checks = @(Get-ChildItem -Path windows/checks -Filter '*.cs' -File | ForEach-Object FullName)
        & $compiler @options /target:exe /define:CHECKS "/out:$out/Verify.exe" @sources @checks
        if ($LASTEXITCODE) { throw 'Verification build failed.' }
        $checkArgs = @()
        if ($RenderDir) { $checkArgs += $RenderDir }
        & "$out/Verify.exe" @checkArgs
        if ($LASTEXITCODE) { throw 'Verification failed.' }
    }
} finally { Pop-Location }
