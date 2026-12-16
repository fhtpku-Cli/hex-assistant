#requires -Version 5.1
param([string]$SyntheticTitlePng)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Drawing,System.Runtime.WindowsRuntime
$null = [Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrResult,Windows.Foundation,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.SoftwareBitmap,Windows.Foundation,ContentType=WindowsRuntime]
$null = [Windows.Globalization.Language,Windows.Globalization,ContentType=WindowsRuntime]
$lang = [Windows.Globalization.Language]::new('zh-Hans-CN')
$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($lang)
if (!$engine) { throw '本机未提供简体中文 OCR，本次无法测试。' }
$asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and
    $_.GetGenericArguments().Count -eq 1
} | Select-Object -First 1
$awaitOcr = $asTask.MakeGenericMethod([Windows.Media.Ocr.OcrResult])
Write-Output "系统 $([Environment]::OSVersion.VersionString) | PowerShell $($PSVersionTable.PSVersion) | $($engine.RecognizerLanguage.LanguageTag)"

function New-TitleImage([string]$title, [int]$px, [bool]$occluded) {
    $w = $px * 14
    $h = $px * 3
    $bmp = [Drawing.Bitmap]::new($w,$h)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $font = [Drawing.Font]::new('Microsoft YaHei',$px,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
    $format = [Drawing.StringFormat]::new()
    try {
        $format.Alignment = $format.LineAlignment = [Drawing.StringAlignment]::Center
        $g.Clear([Drawing.Color]::MidnightBlue)
        $g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $g.DrawString($title,$font,[Drawing.Brushes]::Cornsilk,($w/2),($h/2),$format)
        if ($occluded) {
            $g.FillRectangle([Drawing.Brushes]::MidnightBlue,0,($h/2),$w,($px/5))
        }
        return $bmp
    } finally { $format.Dispose(); $font.Dispose(); $g.Dispose() }
}

# 只接收像素，预期标题留给调用方评分。
function Read-Title([Drawing.Bitmap]$bmp) {
    $rect = [Drawing.Rectangle]::new(0,0,$bmp.Width,$bmp.Height)
    $bits = $bmp.LockBits($rect,[Drawing.Imaging.ImageLockMode]::ReadOnly,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $bytes = [byte[]]::new($bits.Stride * $bits.Height)
        [Runtime.InteropServices.Marshal]::Copy($bits.Scan0,$bytes,0,$bytes.Length)
    } finally { $bmp.UnlockBits($bits) }
    $buffer = [System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions]::AsBuffer($bytes)
    $image = [Windows.Graphics.Imaging.SoftwareBitmap]::CreateCopyFromBuffer($buffer,
        [Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8,$bmp.Width,$bmp.Height,
        [Windows.Graphics.Imaging.BitmapAlphaMode]::Ignore)
    try {
        $task = $awaitOcr.Invoke($null,@($engine.RecognizeAsync($image)))
        return $task.GetAwaiter().GetResult().Text
    } finally { $image.Dispose() }
}

# 对原始小字位图重采样，不能用大字号重绘代替。
function Read-DoubleTitle([Drawing.Bitmap]$bmp) {
    $scaled = [Drawing.Bitmap]::new(($bmp.Width*2),($bmp.Height*2))
    $g = [Drawing.Graphics]::FromImage($scaled)
    try {
        $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawImage($bmp,0,0,$scaled.Width,$scaled.Height)
        return Read-Title $scaled
    } finally { $g.Dispose(); $scaled.Dispose() }
}

# 深底浅字标题统一为白底深字，按原比例缩放并增加留白。
function Read-NormalizedTitle([Drawing.Bitmap]$bmp) {
    $height = 72
    $width = [Math]::Max(1, [int]($bmp.Width * $height / $bmp.Height))
    if ($width + 32 -gt [Windows.Media.Ocr.OcrEngine]::MaxImageDimension) { return '' }
    $output = [Drawing.Bitmap]::new(($width+32),($height+32))
    $g = [Drawing.Graphics]::FromImage($output)
    $attr = [Drawing.Imaging.ImageAttributes]::new()
    try {
        $matrix = [Drawing.Imaging.ColorMatrix]::new()
        $matrix.Matrix00 = $matrix.Matrix11 = $matrix.Matrix22 = -1.4
        $matrix.Matrix40 = $matrix.Matrix41 = $matrix.Matrix42 = 1.2
        $attr.SetColorMatrix($matrix)
        $g.Clear([Drawing.Color]::White)
        $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $dest = [Drawing.Rectangle]::new(16,16,$width,$height)
        $g.DrawImage($bmp,$dest,0,0,$bmp.Width,$bmp.Height,[Drawing.GraphicsUnit]::Pixel,$attr)
        return Read-Title $output
    } finally { $attr.Dispose(); $g.Dispose(); $output.Dispose() }
}

$rounds = [ordered]@{
    '首轮' = @('吞噬灵魂','火上浇油','循环往复')
    '刷新' = @('吞噬灵魂','虚幻武器','循环往复')
    '第二轮' = @('屹立不倒','罪恶快感！','无限循环往复')
}
$known = [string[]]@($rounds.Values | ForEach-Object { $_ } | Select-Object -Unique)
function Get-Observation([Drawing.Bitmap]$bmp, [bool]$retry) {
    $raw = Read-Title $bmp
    $text = $raw -replace '\s',''
    if ($retry -and !$known.Contains($text)) {
        $second = Read-DoubleTitle $bmp
        $raw += ' → ' + $second
        $text = $second -replace '\s',''
        if (!$known.Contains($text)) {
            $third = Read-NormalizedTitle $bmp
            $raw += ' → ' + $third
            $text = $third -replace '\s',''
            if (!$known.Contains($text)) { $text = '' }
        }
    }
    return [pscustomobject]@{ Raw=$raw; Text=$text }
}

if ($PSBoundParameters.ContainsKey('SyntheticTitlePng')) {
    $file = Get-Item -LiteralPath $SyntheticTitlePng -ErrorAction Stop
    if ($file.Extension -ne '.png' -or $file.Length -gt 2MB) { throw '仅支持本地合成标题 PNG，最大 2 MB。' }
    $bmp = [Drawing.Bitmap]::new($file.FullName)
    try {
        if ($bmp.Width -gt 1024 -or $bmp.Height -gt 256) { throw '请只提供标题区域，最大 1024 × 256。' }
        $obs = Get-Observation $bmp $true
        Write-Output ('OCR [{0}]' -f $obs.Raw)
        if (!$obs.Text) { Write-Output '拒绝，未精确命中实验词表。' }
        else { Write-Output ('命中 [{0}]' -f $obs.Text) }
    } finally { $bmp.Dispose() }
    return
}

$profiles = @(@{px=16; mask=$false}, @{px=24; mask=$false}, @{px=32; mask=$false}, @{px=24; mask=$true})
foreach ($retry in $false,$true) {
    $totalHits = $totalMiss = $totalGroups = $totalChanges = 0
    $times = @()
    foreach ($p in $profiles) {
        $hits = $miss = $groups = 0
        $previous = @()
        Write-Output "字号 $($p.px) px，遮挡 $($p.mask)，词表及重试 $retry"
        foreach ($name in $rounds.Keys) {
            $titles = $rounds[$name]
            $images = @($titles | ForEach-Object { New-TitleImage $_ $p.px $p.mask })
            try {
                $watch = [Diagnostics.Stopwatch]::StartNew()
                $observations = @($images | ForEach-Object { Get-Observation $_ $retry })
                $watch.Stop()
            } finally { foreach ($image in $images) { $image.Dispose() } }
            $times += $watch.Elapsed.TotalMilliseconds
            $raw = $observations.Raw
            $seen = $observations.Text
            $correct = 0
            for ($i=0; $i -lt $titles.Count; $i++) {
                if ([string]::Equals($titles[$i], $seen[$i], [StringComparison]::Ordinal)) { $correct++ }
                elseif (!$seen[$i]) { $miss++ }
            }
            $hits += $correct
            if ($correct -eq $titles.Count) { $groups++ }
            Write-Output ('  {0} {1}/3 {2:F2} ms 原文 [{3}]' -f $name,$correct,$watch.Elapsed.TotalMilliseconds,($raw -join '] ['))
            if ($name -eq '刷新') {
                $changed = @('?')
                if ($previous -cnotcontains '' -and $seen -cnotcontains '') {
                    $changed = @(0..2 | Where-Object { $previous[$_] -cne $seen[$_] } | ForEach-Object { $_+1 })
                }
                if ($changed.Count -eq 1 -and $changed[0] -eq 2) { $totalChanges++ }
                Write-Output ('  识别文本变化位置 [{0}]，预期 [2]' -f ($changed -join ','))
            }
            $previous = $seen
        }
        $totalHits += $hits
        $totalMiss += $miss
        $totalGroups += $groups
        Write-Output ('  单卡 {0}/9 ({1:P1})，错字 {2}，空读或拒绝 {3}，整组 {4}/3' -f $hits,($hits/9),(9-$hits-$miss),$miss,$groups)
    }
    $n = $times.Count * 3
    Write-Output ('总计正确 {0}/{1} ({2:P1})，错字 {3}，空读或拒绝 {4}，整组 {5}/{6}，刷新位置 {7}/{8}' -f `
        $totalHits,$n,($totalHits/$n),($n-$totalHits-$totalMiss),$totalMiss,$totalGroups,$times.Count,$totalChanges,$profiles.Count)
    $p95 = ($times | Sort-Object)[[math]::Ceiling($times.Count*0.95)-1]
    Write-Output ('三张串行共 {0} 组，均值 {1:F2} ms，最近秩 P95 {2:F2} ms' -f `
        $times.Count,($times | Measure-Object -Average).Average,$p95)
}

# 独立负例，不纳入候选识别率。
foreach ($unknown in '吞噬昊魂','未来新卡','') {
    $image = New-TitleImage $unknown 32 $false
    try { $obs = Get-Observation $image $true } finally { $image.Dispose() }
    Write-Output ('负例 [{0}] 原文 [{1}] 误收 [{2}]' -f $unknown,$obs.Raw,$obs.Text)
}