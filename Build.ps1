param(
    [string] $DotnetPath = 'dotnet',
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'dist'),
    [string] $ToolCache = (Join-Path $PSScriptRoot 'obj\herramientas')
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'AllStarPdf.csproj'
$licenses = Join-Path $PSScriptRoot 'Licencias'
$readme = Join-Path $PSScriptRoot 'README.md'
$buildDirectory = Join-Path $PSScriptRoot 'bin\paquetes'
$unusedPdfSharpLibraries = @(
    'PdfSharp.BarCodes-gdi.dll', 'PdfSharp.Charting-gdi.dll', 'PdfSharp.Quality-gdi.dll',
    'PdfSharp.Snippets-gdi.dll', 'PdfSharp.WPFonts.dll'
)

Add-Type -AssemblyName System.IO.Compression.FileSystem
$qpdfVersion = '12.4.2'
$qpdfAssets = @{
    x86 = @{ Name = 'mingw32'; Sha256 = '6AF53218EEC293DEBB21E8036A95DFDA0D690EEF09F2F9023A22DB0E3AD061FA' }
    x64 = @{ Name = 'mingw64'; Sha256 = '773D2FA0C7D161E2271430734338E560A07B25D0EDF11CEEE8E53DE435012766' }
}

function Copy-Qpdf([string] $Architecture, [string] $Destination) {
    $asset = $qpdfAssets[$Architecture]
    $folderName = "qpdf-$qpdfVersion-$($asset.Name)"
    $archive = Join-Path $ToolCache "All-Star-$folderName.zip"
    if (!(Test-Path -LiteralPath $archive) -or (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $asset.Sha256) {
        New-Item -Path $ToolCache -ItemType Directory -Force | Out-Null
        $url = "https://github.com/qpdf/qpdf/releases/download/v$qpdfVersion/$folderName.zip"
        Invoke-WebRequest -Uri $url -UseBasicParsing -OutFile $archive
    }
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $asset.Sha256) {
        throw "No coincide la suma SHA-256 de QPDF para $Architecture."
    }

    New-Item -Path $Destination -ItemType Directory -Force | Out-Null
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($entry in $zip.Entries | Where-Object { $_.FullName -match '/bin/(qpdf\.exe|[^/]+\.dll)$' }) {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $Destination $entry.Name), $true)
        }
    }
    finally {
        $zip.Dispose()
    }
}

foreach ($architecture in 'x86', 'x64') {
    $compiled = Join-Path $buildDirectory $architecture
    & $DotnetPath build $project --configuration Release --output $compiled `
        "-p:Platform=$architecture" '-p:RestoreLockedMode=true'
    if ($LASTEXITCODE -ne 0) {
        throw "La compilación de $architecture falló."
    }

    $zipName = "All-Star-PDF-$architecture.zip"
    $zipPath = Join-Path $OutputDirectory $zipName
    $stage = Join-Path ([IO.Path]::GetTempPath()) ('AllStarPdf-' + [Guid]::NewGuid().ToString('N'))
    New-Item -Path $stage -ItemType Directory | Out-Null
    try {
        Get-ChildItem -LiteralPath $compiled -File |
            Where-Object { $_.Extension -in '.exe', '.dll', '.config' -and $_.Name -notin $unusedPdfSharpLibraries } |
            Copy-Item -Destination $stage
        Copy-Item -LiteralPath (Join-Path $compiled 'ocr') -Destination $stage -Recurse
        Copy-Qpdf $architecture (Join-Path $stage 'qpdf')
        Copy-Item -LiteralPath $licenses -Destination $stage -Recurse
        Copy-Item -LiteralPath $readme -Destination $stage
        New-Item -Path $OutputDirectory -ItemType Directory -Force | Out-Null

        $stageEntries = Get-ChildItem -LiteralPath $stage -Force
        Compress-Archive -LiteralPath $stageEntries.FullName -DestinationPath $zipPath -Force
        Write-Output ([IO.Path]::GetFullPath($zipPath))
    }
    finally {
        $resolvedStage = (Resolve-Path -LiteralPath $stage).Path
        $temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($resolvedStage.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase) -and
            (Split-Path -Leaf $resolvedStage) -match '^AllStarPdf-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $resolvedStage -Recurse -Force
        }
    }
}
