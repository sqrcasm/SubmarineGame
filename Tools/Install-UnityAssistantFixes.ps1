param([string]$ProjectPath = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath $ProjectPath).Path
$fixRoot = Join-Path $PSScriptRoot 'UnityAssistantFixes'
$patch = Get-Content -LiteralPath (Join-Path $fixRoot 'patch-manifest.json') -Raw | ConvertFrom-Json
$destination = Join-Path $projectRoot ('Packages/' + $patch.package)

if (Test-Path -LiteralPath $destination) {
    foreach ($file in $patch.files) {
        $installed = Join-Path $destination $file.path
        if (!(Test-Path -LiteralPath $installed) -or
            (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash -ne $file.patchedSha256) {
            throw "An existing embedded package differs from these fixes. Review it before replacing: $installed"
        }
    }
    Write-Output 'Assistant compatibility fixes are already installed.'
    return
}

$candidates = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'Library/PackageCache') -Directory -Filter ($patch.package + '@*')
$source = $candidates | Where-Object {
    (Get-Content -LiteralPath (Join-Path $_.FullName 'package.json') -Raw | ConvertFrom-Json).version -eq $patch.version
} | Select-Object -First 1
if (!$source) { throw "Open the project in Unity once to resolve $($patch.package)@$($patch.version), then rerun this script with Unity closed." }

foreach ($file in $patch.files) {
    if ($file.originalSha256 -and
        (Get-FileHash -LiteralPath (Join-Path $source.FullName $file.path) -Algorithm SHA256).Hash -ne $file.originalSha256) {
        throw "Upstream source has changed; review this patch before applying: $($file.path)"
    }
    if ((Get-FileHash -LiteralPath (Join-Path $fixRoot ('Overrides/' + $file.path)) -Algorithm SHA256).Hash -ne $file.patchedSha256) {
        throw "Patch payload hash mismatch: $($file.path)"
    }
}

$stage = Join-Path $projectRoot ('Temp/AssistantFixInstall-' + [guid]::NewGuid().ToString('N'))
Copy-Item -LiteralPath $source.FullName -Destination $stage -Recurse
foreach ($file in $patch.files) {
    $target = Join-Path $stage $file.path
    if (Test-Path -LiteralPath $target) { (Get-Item -LiteralPath $target).IsReadOnly = $false }
    Copy-Item -LiteralPath (Join-Path $fixRoot ('Overrides/' + $file.path)) -Destination $target
}

# Both absolute move targets must stay within this project; never move the registry cache.
$projectPrefix = $projectRoot.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
foreach ($path in @($stage, $destination)) {
    if (![IO.Path]::GetFullPath($path).StartsWith($projectPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path escapes project: $path"
    }
}
Move-Item -LiteralPath $stage -Destination $destination
Write-Output 'Installed the embedded Assistant compatibility fixes. Open or refresh Unity to compile them.'
