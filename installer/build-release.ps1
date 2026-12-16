param(
    [string]$Version = "2.1.0",
    [string]$DownloadBaseUrl = "",
    [string]$ReleaseNotes = "Tích hợp Auto-Update qua Internet, Mapping Block chuẩn công ty, Excel .xlsx 3 Sheet, Auto-Tagging và Auto-Legend."
)

if ([string]::IsNullOrWhiteSpace($DownloadBaseUrl)) {
    $DownloadBaseUrl = "https://github.com/BQK0109/autocad-mep-ai/releases/download/v$Version"
}

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$Root = Split-Path -Parent $PSScriptRoot
$Proj = Join-Path $Root "src\AutoCADMepAi\AutoCADMepAi.csproj"
$DistBundle = Join-Path $Root "dist\v$Version\AutoCADMepAi.bundle"
$ReleaseDir = Join-Path $Root "releases\v$Version"
$ZipName = "AutoCADMepAi-v$Version.zip"
$ZipPath = Join-Path $ReleaseDir $ZipName

Write-Host "=== 1. Build AutoCADMepAi v$Version ===" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path "$DistBundle\Contents", $ReleaseDir | Out-Null

$DotnetHome = Join-Path $Root ".dotnet_home"
New-Item -ItemType Directory -Force -Path "$DotnetHome\NuGet", "$DotnetHome\pkgs" | Out-Null
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_CLI_HOME = $DotnetHome
$env:APPDATA = $DotnetHome
$env:LOCALAPPDATA = $DotnetHome
$env:NUGET_PACKAGES = "$DotnetHome\pkgs"

dotnet build $Proj -c Release -o "$DistBundle\Contents" -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { throw "Build that bai!" }
Remove-Item -Recurse -Force $DotnetHome -ErrorAction SilentlyContinue

Write-Host "=== 2. Cap nhat PackageContents.xml ===" -ForegroundColor Cyan
$PkgXml = Get-Content (Join-Path $PSScriptRoot "PackageContents.xml") -Raw -Encoding UTF8
$PkgXml = $PkgXml -replace 'AppVersion="[^"]+"', "AppVersion=`"$Version`""
$PkgXml = $PkgXml -replace 'Version="[^"]+"', "Version=`"$Version`""
Set-Content -Path (Join-Path $DistBundle "PackageContents.xml") -Value $PkgXml -Encoding UTF8

Write-Host "=== 3. Nen goi cap nhat ($ZipName) & tinh SHA-256 ===" -ForegroundColor Cyan
if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
Compress-Archive -Path $DistBundle -DestinationPath $ZipPath -CompressionLevel Optimal
$Sha256 = (Get-FileHash -Path $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()

Write-Host "=== 4. Tao file version.json ===" -ForegroundColor Cyan
$Manifest = [ordered]@{
    version      = $Version
    downloadUrl  = "$($DownloadBaseUrl.TrimEnd('/'))/$ZipName"
    sha256       = $Sha256
    releaseNotes = $ReleaseNotes
}
$ManifestPath = Join-Path $ReleaseDir "version.json"
$Manifest | ConvertTo-Json -Depth 4 | Set-Content -Path $ManifestPath -Encoding UTF8

Write-Host ""
Write-Host "[HOAN TAT] Da dong goi xong phien ban v$Version!" -ForegroundColor Green
Write-Host "  - Bundle:       $DistBundle"
Write-Host "  - File ZIP:     $ZipPath"
Write-Host "  - SHA-256:      $Sha256"
Write-Host "  - Manifest:     $ManifestPath"
Write-Host ""
Write-Host "Buoc tiep theo: Upload 2 file ($ZipName va version.json) len GitHub Releases / Web Server cua ban." -ForegroundColor Yellow
