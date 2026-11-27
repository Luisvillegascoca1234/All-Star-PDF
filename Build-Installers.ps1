param(
    [string] $PackageDirectory = (Join-Path $PSScriptRoot 'dist'),
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'dist'),
    [string] $MakensisPath,
    [string] $ToolCache = (Join-Path $PSScriptRoot 'obj\herramientas')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$scriptFile = Join-Path $PSScriptRoot 'Installer.nsi'
$versionNsis = '3.13'
$nsisHash = 'BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8'

if (!$MakensisPath) {
    $command = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($command) {
        $MakensisPath = $command.Source
    }
    else {
        $toolName = "nsis-$versionNsis"
        $MakensisPath = Join-Path $ToolCache "$toolName\makensis.exe"
        if (!(Test-Path -LiteralPath $MakensisPath)) {
            New-Item -Path $ToolCache -ItemType Directory -Force | Out-Null
            $archivePath = Join-Path $ToolCache "$toolName.zip"
            if (!(Test-Path -LiteralPath $archivePath) -or (Get-FileHash -LiteralPath $archivePath).Hash -ne $nsisHash) {
                $url = "https://downloads.sourceforge.net/project/nsis/NSIS%203/$versionNsis/$toolName.zip"
                Invoke-WebRequest -Uri $url -UseBasicParsing -OutFile $archivePath
            }
            if ((Get-FileHash -LiteralPath $archivePath).Hash -ne $nsisHash) {
                throw 'No coincide la suma SHA-256 del ZIP oficial de NSIS.'
            }
            Expand-Archive -LiteralPath $archivePath -DestinationPath $ToolCache -Force
        }
    }
}

$MakensisPath = (Resolve-Path -LiteralPath $MakensisPath).Path
$PackageDirectory = (Resolve-Path -LiteralPath $PackageDirectory).Path
$outputRoot = (New-Item -Path $OutputDirectory -ItemType Directory -Force).FullName

foreach ($arch in 'x86', 'x64') {
    $archivePath = Join-Path $PackageDirectory "All-Star-PDF-$arch.zip"
    if (!(Test-Path -LiteralPath $archivePath)) {
        throw "Falta $archivePath. Ejecuta Build.ps1 para generar los ZIP antes de crear los instaladores."
    }

    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    $stage = Join-Path $tempRoot ('AllStarPdfSetup-' + [Guid]::NewGuid().ToString('N'))
    New-Item -Path $stage -ItemType Directory | Out-Null
    try {
        $payload = Join-Path $stage 'paquete'
        [IO.Compression.ZipFile]::ExtractToDirectory($archivePath, $payload)
        $exe = Join-Path $payload 'All-Star PDF.exe'
        $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
        $versionText = '{0}.{1}.{2}' -f $version.FileMajorPart, $version.FileMinorPart, $version.FileBuildPart
        $versionFile = "$versionText.$($version.FilePrivatePart)"

        $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($exe))
        try {
            $reader.BaseStream.Position = 60
            $reader.BaseStream.Position = $reader.ReadUInt32() + 4
            $machine = $reader.ReadUInt16()
            if ($machine -ne @{ x86 = 0x014c; x64 = 0x8664 }[$arch]) {
                throw "El ejecutable de $archivePath no coincide con la arquitectura $arch."
            }
        }
        finally { $reader.Dispose() }

        $paths = Get-ChildItem -LiteralPath $payload -Force -Recurse
        $removeFiles = Join-Path $stage 'archivos.nsh'
        $removeDirs = Join-Path $stage 'carpetas.nsh'
        $files = @($paths | Where-Object { !$_.PSIsContainer } | Sort-Object FullName | ForEach-Object {
            'Delete "$INSTDIR\{0}"' -f $_.FullName.Substring($payload.Length + 1).Replace('$', '$$')
        })
        $directories = @($paths | Where-Object PSIsContainer | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object {
            'RMDir "$INSTDIR\{0}"' -f $_.FullName.Substring($payload.Length + 1).Replace('$', '$$')
        })
        [IO.File]::WriteAllLines($removeFiles, [string[]] $files, [Text.UTF8Encoding]::new($true))
        [IO.File]::WriteAllLines($removeDirs, [string[]] $directories, [Text.UTF8Encoding]::new($true))

        $installer = Join-Path $outputRoot "All-Star-PDF-Setup-$arch.exe"
        $stagedExe = Join-Path $stage (Split-Path -Leaf $installer)
        & $MakensisPath /WX /V2 /INPUTCHARSET UTF8 "/DARCH=$arch" "/DSETUP_EXE=$stagedExe" "/DPAYLOAD=$payload" `
            "/DREMOVE_FILES=$removeFiles" "/DREMOVE_DIRS=$removeDirs" "/DVERSION_TEXT=$versionText" "/DVERSION_FILE=$versionFile" $scriptFile
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $stagedExe)) {
            throw "No se pudo generar el instalador $arch."
        }
        Copy-Item -LiteralPath $stagedExe -Destination $installer -Force
        Write-Output $installer
    }
    finally {
        $resolvedStage = (Resolve-Path -LiteralPath $stage).Path
        if ($resolvedStage.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
            (Split-Path -Leaf $resolvedStage) -match '^AllStarPdfSetup-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $resolvedStage -Recurse -Force
        }
    }
}
