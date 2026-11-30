[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [ValidateNotNullOrEmpty()]
    [string]$UpdateSigningKeyName = 'PowerClipboard Release Updates',
    [ValidatePattern('^[a-fA-F0-9]{40}$')]
    [string]$SigningCertificateThumbprint,
    [Parameter(Mandatory)]
    [string]$NotesPath,
    [string]$WixPath,
    [string]$SignToolPath,
    [string]$RuntimeVersion = '10.0.15'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = 'Re3ker/PowerClipboard'
$tag = "v$Version"
$notes = (Resolve-Path -LiteralPath $NotesPath).Path
$commit = git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve the current commit.' }
$taggedCommit = git -C $root rev-parse "refs/tags/$tag^{commit}"
if ($LASTEXITCODE -ne 0 -or $commit -ne $taggedCommit) { throw 'Check out the release tag before building.' }
$workingChanges = git -C $root status --porcelain
if ($LASTEXITCODE -ne 0 -or $workingChanges) { throw 'The release checkout must match the tag.' }
$remote = git -C $root ls-remote origin "refs/tags/$tag" "refs/tags/$tag^{}"
if ($LASTEXITCODE -ne 0 -or !($remote | Where-Object { ($_ -split '\s+')[0] -eq $commit })) {
    throw 'Push the verified release tag before publishing.'
}

$buildOptions = @{
    Version = $Version
    UpdateSigningKeyName = $UpdateSigningKeyName
    WixPath = $WixPath
    SignToolPath = $SignToolPath
    RuntimeVersion = $RuntimeVersion
}
if ($SigningCertificateThumbprint) {
    $buildOptions.SigningCertificateThumbprint = $SigningCertificateThumbprint
}
& (Join-Path $PSScriptRoot 'Build-Installer.ps1') @buildOptions

$folder = Join-Path $root 'artifacts/release'
$msi = "PowerClipboard-$Version-Setup-x64.msi"
$zip = "PowerClipboard-$Version-win-x64.zip"
$assets = @($msi, "$msi.sha256", $zip, "$zip.sha256", "$msi.sig") | ForEach-Object { Join-Path $folder $_ }
if ((Get-Item -LiteralPath $assets[4]).Length -ne 64) {
    throw 'The MSI update signature is missing or malformed.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($assets[2])
try {
    if ($archive.Entries | Where-Object { $_.Name -in 'ACCEPTANCE.md', 'ABNAHME.md' }) {
        throw 'Internal QA notes found in the portable package.'
    }
} finally { $archive.Dispose() }

gh release create $tag @assets --repo $repo --verify-tag --draft --title "PowerClipboard $Version" --notes-file $notes
if ($LASTEXITCODE -ne 0) { throw 'Cannot create the release draft.' }
$json = gh release view $tag --repo $repo --json assets,isDraft,tagName
if ($LASTEXITCODE -ne 0) { throw 'Cannot read the release draft.' }
$draft = $json | ConvertFrom-Json
if (!$draft.isDraft -or $draft.tagName -ne $tag -or $draft.assets.Count -ne $assets.Count) {
    throw 'The draft has unexpected release metadata.'
}
foreach ($path in $assets) {
    $file = Get-Item -LiteralPath $path
    $item = $draft.assets | Where-Object name -eq $file.Name
    $hash = (Get-FileHash -LiteralPath $path).Hash
    if (!$item -or $item.state -ne 'uploaded' -or $item.size -ne $file.Length -or $item.digest -ne "sha256:$hash") {
        throw "GitHub asset verification failed for $($file.Name)."
    }
}
gh release edit $tag --repo $repo --draft=false --latest
if ($LASTEXITCODE -ne 0) { throw 'Cannot publish the verified release.' }
