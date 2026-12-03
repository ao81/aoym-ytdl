param(
    [Parameter(Mandatory)]
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')]
    [string] $Tag
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'src/AoymYtdl.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
if ($Tag -cne "v$version") {
    throw "Tag $Tag does not match the project version v$version."
}

$baseName = "aoym-ytdl-$Tag-win-x64"
$artifacts = Join-Path $repo 'artifacts'
$staging = Join-Path $artifacts "publish-$baseName"
New-Item -ItemType Directory -Path $staging -Force | Out-Null
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o $staging
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed (exit code $LASTEXITCODE)."
}

$dotnetRoot = Split-Path (Get-Command dotnet).Source
Copy-Item -LiteralPath (Join-Path $dotnetRoot 'LICENSE.txt') -Destination (Join-Path $staging 'LICENSE-dotnet.txt')
Copy-Item -LiteralPath (Join-Path $dotnetRoot 'ThirdPartyNotices.txt') -Destination (Join-Path $staging 'ThirdPartyNotices-dotnet.txt')
Copy-Item -LiteralPath (Join-Path $repo 'setup-tools.cmd'), (Join-Path $repo 'README.md') -Destination $staging

$archive = Join-Path $artifacts "$baseName.zip"
$packageFiles = 'aoym-ytdl.exe', 'setup-tools.cmd', 'README.md', 'LICENSE-dotnet.txt', 'ThirdPartyNotices-dotnet.txt'
Compress-Archive -LiteralPath ($packageFiles | ForEach-Object { Join-Path $staging $_ }) -DestinationPath $archive -Force
$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$archive.sha256" -Value "$hash  $baseName.zip" -Encoding ascii -NoNewline
