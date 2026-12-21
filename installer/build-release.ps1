param(
    [string]$Version = "2.2.0",
    [string]$DownloadBaseUrl = "",
    [string]$ReleaseNotes = "Hỗ trợ trọn bộ AutoCAD 2020 - 2026 (tự chọn DLL theo phiên bản .NET Framework 4.8 / .NET 8.0), cập nhật thương hiệu PolaMEP Tool."
)

if ([string]::IsNullOrWhiteSpace($DownloadBaseUrl)) {
    $DownloadBaseUrl = "https://github.com/BQK0109/autocad-mep-ai/releases/download/v$Version"
}

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$Root = Split-Path -Parent $PSScriptRoot
$CoreProj = Join-Path $Root "src\AutoCADMepAi\AutoCADMepAi.csproj"
$LoaderProj = Join-Path $Root "src\PolaMepLoader\PolaMepLoader.csproj"
$DistBundle = Join-Path $Root "dist\v$Version\AutoCADMepAi.bundle"
$ReleaseDir = Join-Path $Root "releases\v$Version"
$ZipName = "AutoCADMepAi-v$Version.zip"
$ZipPath = Join-Path $ReleaseDir $ZipName

$Targets = @(
    @{ Series = "R23"; Folder = "2020"; Label = "AutoCAD 2020 (net48)" },
    @{ Series = "R24"; Folder = "2021-2024"; Label = "AutoCAD 2021-2024 (net48)" },
    @{ Series = "R25"; Folder = "2025-2026"; Label = "AutoCAD 2025-2026 (net8.0)" }
)

if (Test-Path $DistBundle) { Remove-Item $DistBundle -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$DistBundle\Contents", $ReleaseDir | Out-Null

$DotnetHome = Join-Path $Root ".dotnet_home"
New-Item -ItemType Directory -Force -Path "$DotnetHome\NuGet", "$DotnetHome\pkgs" | Out-Null
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:DOTNET_NOLOGO = "1"
if (-not $env:NUGET_PACKAGES) {
    $env:NUGET_PACKAGES = "$DotnetHome\pkgs"
}

foreach ($t in $Targets) {
    Write-Host "=== Build $($t.Label) [$($t.Series)] (Core + Hot-Reload Loader) ===" -ForegroundColor Cyan
    $outDir = Join-Path $DistBundle "Contents\$($t.Folder)"
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null

    dotnet build $CoreProj -c Release -p:AcadSeries=$($t.Series) -o $outDir -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) {
        throw "Build PolaMep.Core that bai cho $($t.Label)!"
    }

    dotnet build $LoaderProj -c Release -p:AcadSeries=$($t.Series) -o $outDir -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) {
        throw "Build PolaMepLoader that bai cho $($t.Label)!"
    }
}

Write-Host "=== Cap nhat PackageContents.xml ===" -ForegroundColor Cyan
$PkgXml = Get-Content (Join-Path $PSScriptRoot "PackageContents.xml") -Raw -Encoding UTF8
$PkgXml = $PkgXml -creplace 'AppVersion="[^"]+"', "AppVersion=`"$Version`""
$PkgXml = $PkgXml -creplace '(?<=\s)Version="[^"]+"', "Version=`"$Version`""
[void][xml]$PkgXml
Set-Content -Path (Join-Path $DistBundle "PackageContents.xml") -Value $PkgXml -Encoding UTF8

Write-Host "=== Nen goi cap nhat ($ZipName) & tinh SHA-256 ===" -ForegroundColor Cyan
if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
Compress-Archive -Path $DistBundle -DestinationPath $ZipPath -CompressionLevel Optimal
$Sha256 = (Get-FileHash -Path $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()

Write-Host "=== Tao file version.json ===" -ForegroundColor Cyan
$Manifest = [ordered]@{
    version      = $Version
    downloadUrl  = "$($DownloadBaseUrl.TrimEnd('/'))/$ZipName"
    sha256       = $Sha256
    releaseNotes = $ReleaseNotes
}
$ManifestPath = Join-Path $ReleaseDir "version.json"
$Manifest | ConvertTo-Json -Depth 4 | Set-Content -Path $ManifestPath -Encoding UTF8

Write-Host "=== Build PolaMEP Tool.exe (standalone installer) ===" -ForegroundColor Cyan
$InstallerProj = Join-Path $Root "src\PolaMepInstaller\PolaMepInstaller.csproj"
dotnet build $InstallerProj -c Release -p:ReleaseVersion=$Version -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { throw "Build PolaMEP Tool.exe that bai!" }

$BuiltExe = Join-Path $Root "src\PolaMepInstaller\bin\Release\net48\PolaMEP Tool.exe"
Copy-Item $BuiltExe (Join-Path $Root "PolaMEP Tool.exe") -Force
Copy-Item $BuiltExe (Join-Path $ReleaseDir "PolaMEP Tool.exe") -Force

Remove-Item -Recurse -Force $DotnetHome -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "[HOAN TAT] Da dong goi xong PolaMEP Tool v$Version (AutoCAD 2020-2026)!" -ForegroundColor Green
Write-Host "  - Bundle:    $DistBundle"
Write-Host "  - File ZIP:  $ZipPath"
Write-Host "  - Installer: $(Join-Path $Root 'PolaMEP Tool.exe')"
Write-Host "  - SHA-256:   $Sha256"
Write-Host "  - Manifest:  $ManifestPath"
