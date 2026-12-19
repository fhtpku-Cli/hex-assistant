param([switch]$Test, [switch]$RecognitionOnly, [string]$RenderDir = "", [switch]$ReuseArt)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $compiler = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (!(Test-Path $compiler)) { throw 'Windows x64 .NET Framework 4.8 compiler required.' }
    $out = '.cache/windows-bin'
    $null = New-Item -ItemType Directory -Path $out -Force
    if ($RecognitionOnly) {
        node windows/catalog.mjs
        if ($LASTEXITCODE) { throw 'Catalog build failed.' }
        $parts = @('Model','GameData','PlayerParser','PanelLocator','OwnedGrid','OwnedBadge','RegionReader','ShopPanel',
            'TextRecovery','ScaledText','ButtonTone','SeparateCards','Recognition','OfflinePanel','checks/RecognitionFixtures','recognition/RecognitionOnly')
        $source = @($parts | ForEach-Object { (Resolve-Path "windows/$_.cs").Path })
        & $compiler /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /langversion:5 /define:RECOGNITION_ONLY `
            /resource:.cache/cd16/catalog.json,catalog.json /r:System.Web.Extensions.dll /r:System.Drawing.dll `
            /r:System.Core.dll "/out:$out/RecognitionOnly.exe" @source
        if ($LASTEXITCODE) { throw 'Recognition build failed.' }
        & "$out/RecognitionOnly.exe"
        if ($LASTEXITCODE) { throw 'Recognition checks failed.' }
        return
    }
    if (!$ReuseArt) {
        node windows/art.mjs
        if ($LASTEXITCODE) { throw 'Art build failed.' }
    }
    node windows/catalog.mjs
    if ($LASTEXITCODE) { throw 'Catalog build failed.' }
    $options = @('/resource:.cache/cd16/catalog.json,catalog.json','/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/langversion:5','/win32manifest:windows/app.manifest','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Core.dll')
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
