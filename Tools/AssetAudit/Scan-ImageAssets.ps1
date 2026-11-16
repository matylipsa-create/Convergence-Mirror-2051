[CmdletBinding()]
param(
    [string]$CatalogOutputPath
)

$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$assetsRoot = Join-Path $projectRoot 'Assets'
$imageExtensions = @('.png', '.jpg', '.jpeg', '.webp')
$maxAssetSizeBytes = 64 * 1024

if (-not (Test-Path -LiteralPath $assetsRoot -PathType Container)) {
    throw "Assets directory was not found: $assetsRoot"
}

function Get-ImageFormat {
    param([string]$Path)

    $stream = [System.IO.File]::OpenRead($Path)
    try {
        [byte[]]$header = New-Object byte[] 12
        $bytesRead = $stream.Read($header, 0, $header.Length)
    }
    finally {
        $stream.Dispose()
    }

    if ($bytesRead -ge 12 -and
        [System.Text.Encoding]::ASCII.GetString($header, 0, 4) -eq 'RIFF' -and
        [System.Text.Encoding]::ASCII.GetString($header, 8, 4) -eq 'WEBP') {
        return 'WEBP'
    }

    if ($bytesRead -ge 8 -and
        $header[0] -eq 0x89 -and $header[1] -eq 0x50 -and
        $header[2] -eq 0x4E -and $header[3] -eq 0x47 -and
        $header[4] -eq 0x0D -and $header[5] -eq 0x0A -and
        $header[6] -eq 0x1A -and $header[7] -eq 0x0A) {
        return 'PNG'
    }

    if ($bytesRead -ge 3 -and
        $header[0] -eq 0xFF -and $header[1] -eq 0xD8 -and $header[2] -eq 0xFF) {
        return 'JPEG'
    }

    return 'Unknown'
}

function Get-ImageCategory {
    param([string]$RelativePath)

    $normalizedPath = $RelativePath.Replace('/', '\')
    if ($normalizedPath -match '^References\\Bosses\\') { return 'Bosses' }
    if ($normalizedPath -match '^References\\Mechas\\') { return 'AEGIS' }
    if ($normalizedPath -match '^References\\UI\\') { return 'UI' }
    if ($normalizedPath -match '^References\\Enemies\\') { return 'Enemies' }
    if ($normalizedPath -match '^References\\Environment\\') { return 'Environments' }
    if ($normalizedPath -match '^References\\Blueprints\\') { return 'Blueprints' }
    if ($normalizedPath -match '^References\\') { return 'OtherReferences' }

    return ($normalizedPath -split '\\')[0]
}

$images = @(
    Get-ChildItem -LiteralPath $assetsRoot -Recurse -File |
        Where-Object { $imageExtensions -contains $_.Extension.ToLowerInvariant() } |
        ForEach-Object {
            $relativePath = $_.FullName.Substring($assetsRoot.Length).TrimStart('\')
            [pscustomobject]@{
                Path = $relativePath.Replace('\', '/')
                Category = Get-ImageCategory $relativePath
                Extension = $_.Extension.ToLowerInvariant()
                Format = Get-ImageFormat $_.FullName
                SizeBytes = [long]$_.Length
            }
        } |
        Sort-Object -Property Path
)

$formatCounts = @(
    $images |
        Group-Object -Property Format |
        Sort-Object -Property Name |
        ForEach-Object { [pscustomobject]@{ Format = $_.Name; Count = $_.Count } }
)
$folderCounts = @(
    $images |
        Group-Object -Property { $_.Path.Split('/')[0] } |
        Sort-Object -Property Name |
        ForEach-Object { [pscustomobject]@{ Folder = $_.Name; Count = $_.Count } }
)
$collectionCounts = @(
    $images |
        Group-Object -Property {
            $segments = $_.Path.Split('/')
            if ($segments.Length -gt 1) { "$($segments[0])/$($segments[1])" }
            else { $segments[0] }
        } |
        Sort-Object -Property Name |
        ForEach-Object { [pscustomobject]@{ Collection = $_.Name; Count = $_.Count } }
)
$categoryCounts = @(
    $images |
        Where-Object { $_.Path.StartsWith('References/', [System.StringComparison]::OrdinalIgnoreCase) } |
        Group-Object -Property Category |
        Sort-Object -Property Name |
        ForEach-Object { [pscustomobject]@{ Category = $_.Name; Count = $_.Count } }
)
$overSizeLimit = @($images | Where-Object { $_.SizeBytes -gt $maxAssetSizeBytes })
$mismatches = @(
    $images | Where-Object {
        ($_.Extension -eq '.png' -and $_.Format -ne 'PNG') -or
        (($_.Extension -eq '.jpg' -or $_.Extension -eq '.jpeg') -and $_.Format -ne 'JPEG') -or
        ($_.Extension -eq '.webp' -and $_.Format -ne 'WEBP')
    }
)

if ($CatalogOutputPath) {
    if (-not [System.IO.Path]::IsPathRooted($CatalogOutputPath)) {
        $CatalogOutputPath = Join-Path $projectRoot $CatalogOutputPath
    }

    $outputDirectory = Split-Path -Parent $CatalogOutputPath
    if (-not (Test-Path -LiteralPath $outputDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    }

    $catalog = [ordered]@{
        Version = '1.0'
        AssetRoot = 'res://Assets/'
        TotalImages = $images.Count
        MaxAssetSizeBytes = $maxAssetSizeBytes
        Formats = $formatCounts
        Folders = $folderCounts
        Collections = $collectionCounts
        ReferenceCategories = $categoryCounts
        OverSizeLimit = $overSizeLimit
        ExtensionMismatches = $mismatches
        Images = $images
    }
    $json = ConvertTo-Json -InputObject $catalog -Depth 5
    [System.IO.File]::WriteAllText(
        $CatalogOutputPath,
        $json,
        (New-Object System.Text.UTF8Encoding($false)))
    Write-Output "Full image catalog written to: $CatalogOutputPath"
}

Write-Output "Image files: $($images.Count)"
Write-Output 'Detected formats:'
$formatCounts | Format-Table -AutoSize | Out-String | Write-Output
Write-Output 'Top-level folders:'
$folderCounts | Format-Table -AutoSize | Out-String | Write-Output
Write-Output 'Asset collections:'
$collectionCounts | Format-Table -AutoSize | Out-String | Write-Output
Write-Output 'Reference categories:'
$categoryCounts | Format-Table -AutoSize | Out-String | Write-Output
Write-Output "Images over 64 KiB: $($overSizeLimit.Count)"
$overSizeLimit | Select-Object -First 20 -Property Path, SizeBytes |
    Format-Table -AutoSize | Out-String | Write-Output
Write-Output "Extension/format mismatches: $($mismatches.Count)"
$mismatches | Select-Object -First 20 -Property Path, Extension, Format | Format-Table -AutoSize |
    Out-String | Write-Output
