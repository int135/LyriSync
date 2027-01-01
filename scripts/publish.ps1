param(
    [string]$Version,
    [ValidateSet("Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $root "src\LyriSync.App\LyriSync.App.csproj"
$testProject = Join-Path $root "tests\LyriSync.Tests\LyriSync.Tests.csproj"
$distRoot = Join-Path $root "dist"
if (-not $Version) {
    $project = [xml](Get-Content -LiteralPath $appProject -Raw)
    $Version = @($project.Project.PropertyGroup.Version | Where-Object { $_ }) | Select-Object -First 1
}
if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
    throw "Specify a stable release version, for example -Version 1.2.3."
}
$releaseName = "LyriSync-v$Version-win-x64"
$publishDir = Join-Path $distRoot $releaseName
$zipPath = Join-Path $distRoot "$releaseName.zip"
$assetNames = @("app.js", "index.html", "style.css", "starfield.js", "snowfield.js", "note-particles.js")

function Assert-NewReleaseDestination {
    if ((Test-Path -LiteralPath $publishDir) -or (Test-Path -LiteralPath $zipPath)) {
        throw "Release destination already exists. Nothing will be overwritten. Choose a new -Version or move the old release yourself."
    }
}

# Allow only assets in the published dependency manifest and known application files.
# WindowsDesktop satellite resources are not all listed in the dependency manifest;
# admit only localization DLLs whose corresponding root assembly is declared.
function Get-ReleaseRuntimeFiles([string]$runtimeDir) {
    $runtimeDir = (Get-Item -LiteralPath $runtimeDir).FullName
    $deps = Get-Content -LiteralPath (Join-Path $runtimeDir "LyriSync.deps.json") -Raw | ConvertFrom-Json
    $target = $deps.targets.PSObject.Properties[$deps.runtimeTarget.name].Value
    if (-not $target) { throw "Missing published runtime target." }
    $allow = @{}
    $mandatory = @("LyriSync.exe", "LyriSync.dll", "LyriSync.Core.dll", "LyriSync.deps.json",
        "LyriSync.runtimeconfig.json", "coreclr.dll", "hostfxr.dll", "hostpolicy.dll",
        "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll",
        "WebView2Loader.dll", "runtimes/win-x64/native/WebView2Loader.dll")
    $mandatory += $assetNames | ForEach-Object { "assets/$_" }
    foreach ($name in $mandatory) {
        if (-not (Test-Path -LiteralPath (Join-Path $runtimeDir $name) -PathType Leaf)) {
            throw "Missing release file: $name"
        }
        $allow[$name] = $true
    }
    foreach ($library in $target.PSObject.Properties) {
        foreach ($section in @("runtime", "native", "resources", "runtimeTargets")) {
            $entries = $library.Value.PSObject.Properties[$section]
            if (-not $entries) { continue }
            foreach ($entry in $entries.Value.PSObject.Properties) {
                $relative = $entry.Name.Replace('\', '/')
                if ($relative -eq "_._" -or $relative.EndsWith("/_._")) { continue }
                $baseName = Split-Path -Leaf $relative
                if ($relative -match '(^/|(^|/)\.\.(/|$)|:)') { throw "Invalid dependency path." }
                $allow[$relative] = $true
                if ($section -in @("runtime", "native", "runtimeTargets")) {
                    $allow[$baseName] = $true
                }
            }
        }
    }
    $xmlDocs = @("Microsoft.Web.WebView2.Core.xml", "Microsoft.Web.WebView2.WinForms.xml", "Microsoft.Web.WebView2.Wpf.xml")
    foreach ($item in Get-ChildItem -LiteralPath $runtimeDir -Force -Recurse) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected linked publish item: $($item.Name)" }
        if ($item.PSIsContainer) { continue }
        $relative = $item.FullName.Substring($runtimeDir.Length + 1).Replace('\', '/')
        if ($relative -in $xmlDocs) { continue } # SDK API reference docs, not runtime
        if ($relative -match '^[a-z]{2,3}(?:-[A-Za-z0-9]{2,8}){0,2}/((?:Microsoft\.VisualBasic\.Forms|System\.Windows\.Forms(?:\.Design|\.Primitives)?))\.resources\.dll$' -and $allow["$($Matches[1]).dll"]) {
            $relative
            continue
        }
        if (-not $allow[$relative]) { throw "Unexpected publish file: $relative" }
        if ($relative -match '(?i)(^|/)(testhost|xunit|coverlet|LyriSync\.Tests)(\.|$)') {
            throw "Test assembly is not allowed in a release: $relative"
        }
        $relative
    }
}

function Copy-ReleasePackageNotice([string]$package, [string]$fileName, [string]$destinationName) {
    $library = @($deps.libraries.PSObject.Properties.Name | Where-Object { $_ -like "$package/*" -or $_ -like "runtimepack.$package/*" })
    if ($library.Count -ne 1) { throw "Cannot resolve release dependency version: $package" }
    $packageVersion = ($library[0] -split '/', 2)[1]
    foreach ($folder in $packageFolders) {
        $packagePath = Join-Path (Join-Path $folder $package.ToLowerInvariant()) $packageVersion
        $source = Join-Path $packagePath $fileName
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $publishDir $destinationName)
            return
        }
    }
    throw "Required dependency notice not found: $package/$packageVersion/$fileName"
}

Assert-NewReleaseDestination
foreach ($asset in $assetNames) {
    if (-not (Test-Path -LiteralPath (Join-Path $root "src\LyriSync.App\assets\$asset") -PathType Leaf)) {
        throw "Missing source asset: $asset"
    }
}
Write-Host "== Running unit tests ==" -ForegroundColor Cyan
dotnet test $testProject -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "Unit tests failed." }

if (Test-Path -LiteralPath $distRoot) {
    $distItem = Get-Item -LiteralPath $distRoot -Force
    if (-not $distItem.PSIsContainer -or ($distItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "dist must be an ordinary directory."
    }
} else {
    New-Item -ItemType Directory -Path $distRoot | Out-Null
}
Assert-NewReleaseDestination
# Build in an exclusive temporary directory; never clean a prior preview or release.
$stageRoot = Join-Path ([IO.Path]::GetTempPath()) ("LyriSync-release-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $stageRoot | Out-Null
$stageRuntime = Join-Path $stageRoot "runtime"
$tempZip = Join-Path $stageRoot "$releaseName.zip"
try {
    Write-Host "== Publishing LyriSync $Version (win-x64, self-contained) ==" -ForegroundColor Cyan
    $publishArgs = @("publish", $appProject, "-c", $Configuration, "-r", "win-x64", "--self-contained", "true",
        "-p:Version=$Version", "-p:PublishSingleFile=false", "-p:DebugType=None", "-p:DebugSymbols=false",
        "-p:PublishDocumentationFile=false", "-p:PublishReferencesDocumentationFiles=false",
        "-o", $stageRuntime, "--nologo")
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
    $deps = Get-Content -LiteralPath (Join-Path $stageRuntime "LyriSync.deps.json") -Raw | ConvertFrom-Json
    $runtimeConfig = Get-Content -LiteralPath (Join-Path $stageRuntime "LyriSync.runtimeconfig.json") -Raw | ConvertFrom-Json
    if ($deps.runtimeTarget.name -notlike "*/win-x64" -or "LyriSync/$Version" -notin $deps.libraries.PSObject.Properties.Name -or
        "Microsoft.NETCore.App" -notin $runtimeConfig.runtimeOptions.includedFrameworks.name -or
        "Microsoft.WindowsDesktop.App" -notin $runtimeConfig.runtimeOptions.includedFrameworks.name) {
        throw "Published version or self-contained target does not match the release."
    }
    $actualVersion = (Get-Item -LiteralPath (Join-Path $stageRuntime "LyriSync.exe")).VersionInfo.ProductVersion
    if (($actualVersion -split '\+', 2)[0] -ne $Version) { throw "Executable version does not match release version." }
    $runtimeFiles = @(Get-ReleaseRuntimeFiles $stageRuntime)
    foreach ($asset in $assetNames) {
        $source = Join-Path $root "src\LyriSync.App\assets\$asset"
        $built = Join-Path $stageRuntime "assets\$asset"
        if ((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $built).Hash) {
            throw "Published asset differs from source: $asset"
        }
    }
    $packageFolders = (Get-Content -LiteralPath (Join-Path (Split-Path -Parent $appProject) "obj\project.assets.json") -Raw | ConvertFrom-Json).packageFolders.PSObject.Properties.Name

    Assert-NewReleaseDestination
    New-Item -ItemType Directory -Path $publishDir | Out-Null
    foreach ($relative in $runtimeFiles) {
        $destination = Join-Path $publishDir $relative
        $parent = Split-Path -Parent $destination
        if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent | Out-Null }
        Copy-Item -LiteralPath (Join-Path $stageRuntime $relative) -Destination $destination
    }

    # Ship user instructions and license notices only, not the repository's developer docs.
    @(
        "LyriSync $Version (Windows x64)"
        "Extract all files into one directory and run LyriSync.exe."
        "Requirements: Windows 10 build 19041 or later / Windows 11 x64; Microsoft Edge WebView2 Runtime."
        "The .NET desktop runtime is included. No additional .NET installation is required."
        "Open QQ Music and play a song, then start LyriSync. Availability of lyric layers depends on supplied data."
        "Repository: https://github.com/int135/LyriSync"
    ) | Set-Content -LiteralPath (Join-Path $publishDir "README.txt") -Encoding UTF8
    Copy-Item -LiteralPath (Join-Path $root "LICENSE") -Destination (Join-Path $publishDir "LICENSE")
    Copy-Item -LiteralPath (Join-Path $root "THIRD-PARTY-NOTICES.md") -Destination (Join-Path $publishDir "THIRD-PARTY-NOTICES.md")
    Copy-ReleasePackageNotice "Microsoft.NETCore.App.Runtime.win-x64" "LICENSE.TXT" "DOTNET-LICENSE.txt"
    Copy-ReleasePackageNotice "Microsoft.NETCore.App.Runtime.win-x64" "THIRD-PARTY-NOTICES.TXT" "DOTNET-THIRD-PARTY-NOTICES.txt"
    Copy-ReleasePackageNotice "Microsoft.WindowsDesktop.App.Runtime.win-x64" "LICENSE" "WINDOWSDESKTOP-LICENSE.txt"
    Copy-ReleasePackageNotice "Microsoft.Web.WebView2" "LICENSE.txt" "WEBVIEW2-LICENSE.txt"
    Copy-ReleasePackageNotice "Microsoft.Web.WebView2" "NOTICE.txt" "WEBVIEW2-NOTICE.txt"

    Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $tempZip -CompressionLevel Optimal
    if (Test-Path -LiteralPath $zipPath) { throw "Release ZIP already exists; refusing to overwrite it." }
    # File.Move without overwrite also rejects a file created after the existence check.
    [IO.File]::Move($tempZip, $zipPath)
} finally {
    # Clean ONLY the uniquely-created temporary directory, never an existing dist output.
    $resolvedStage = (Resolve-Path -LiteralPath $stageRoot).Path
    $stageItem = Get-Item -LiteralPath $resolvedStage -Force
    $linked = Get-ChildItem -LiteralPath $resolvedStage -Force -Recurse | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1
    if ($resolvedStage -eq $stageRoot -and -not ($stageItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -and -not $linked) {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    } else { Write-Warning "Temporary publish directory was not cleaned because its path or links changed." }
}

$size = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 1)
Write-Host "== Done ==" -ForegroundColor Green
Write-Host "Folder: $publishDir"
Write-Host "Zip:    $zipPath ($size MiB)"

