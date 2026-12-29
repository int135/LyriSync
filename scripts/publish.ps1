param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $root "src\LyriSync.App\LyriSync.App.csproj"
$testProject = Join-Path $root "tests\LyriSync.Tests\LyriSync.Tests.csproj"
$distRoot = Join-Path $root "dist"
$publishDir = Join-Path $distRoot "LyriSync-win-x64"
$zipPath = Join-Path $distRoot "LyriSync-v1.0.4-win-x64.zip"

Write-Host "== Running unit tests ==" -ForegroundColor Cyan
dotnet test $testProject -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "Unit tests failed." }

Write-Host "== Publishing LyriSync (win-x64, self-contained) ==" -ForegroundColor Cyan
if (Test-Path -LiteralPath $publishDir) {
    $resolved = (Resolve-Path -LiteralPath $publishDir).Path
    if (-not $resolved.StartsWith((Join-Path $root "dist"), [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean an unexpected publish path: $resolved"
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $distRoot | Out-Null

dotnet publish $appProject -c $Configuration -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false `
    -o $publishDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

# A separate copy (not included in the application folder) keeps the bundle tidy
# while the zip still explains how to run the tool.
$docsDir = Join-Path $publishDir "docs"
New-Item -ItemType Directory -Force -Path $docsDir | Out-Null
Copy-Item -LiteralPath (Join-Path $root "README.md") -Destination (Join-Path $publishDir "README.md") -Force
Copy-Item -LiteralPath (Join-Path $root "LICENSE") -Destination (Join-Path $publishDir "LICENSE") -Force
Copy-Item -LiteralPath (Join-Path $root "THIRD-PARTY-NOTICES.md") -Destination (Join-Path $publishDir "THIRD-PARTY-NOTICES.md") -Force
if (Test-Path -LiteralPath (Join-Path $root "docs\reverse-engineering.md")) {
    Copy-Item -LiteralPath (Join-Path $root "docs\reverse-engineering.md") -Destination (Join-Path $docsDir "reverse-engineering.md") -Force
}
foreach ($name in @("images", "qa")) {
    $source = Join-Path $root "docs\$name"
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $docsDir $name) -Recurse -Force
    }
}

if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -CompressionLevel Optimal

$size = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 1)
Write-Host "== Done ==" -ForegroundColor Green
Write-Host "Folder: $publishDir"
Write-Host "Zip:    $zipPath ($size MB)"
