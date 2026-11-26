[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,

    [string]$WixPath,

    [ValidatePattern('^10\.0\.\d+$')]
    [string]$RuntimeVersion = '10.0.15'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$output = Join-Path $artifacts 'release'

if (-not $WixPath) {
    $command = Get-Command wix.exe -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($command) {
        $WixPath = $command.Source
    } else {
        $WixPath = Join-Path $artifacts 'tools/wix/wix.exe'
    }
}
if (-not (Test-Path -LiteralPath $WixPath -PathType Leaf)) {
    throw 'WiX not found. Install it locally or pass the path to wix.exe with -WixPath.'
}
$WixPath = (Resolve-Path -LiteralPath $WixPath).Path

$publish = Join-Path $artifacts ("staging/{0}-{1}" -f $Version, [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $publish, $output -Force | Out-Null
$publishArgs = @(
    'publish', (Join-Path $root 'PowerClipboard.csproj'), '-c', 'Release',
    '-r', 'win-x64', '--self-contained', 'true', '--output', $publish,
    "-p:OutputPath=$publish-build", "-p:Version=$Version", '-p:DebugType=None', '-p:DebugSymbols=false'
)
if ($RuntimeVersion) { $publishArgs += "-p:RuntimeFrameworkVersion=$RuntimeVersion" }
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

$projectAssets = Get-Content -LiteralPath (Join-Path $root 'obj/project.assets.json') -Raw | ConvertFrom-Json
$runtimeConfig = Get-Content -LiteralPath (Join-Path $publish 'PowerClipboard.runtimeconfig.json') -Raw | ConvertFrom-Json
$licenses = Join-Path $publish 'Licenses'
New-Item -ItemType Directory -Path $licenses | Out-Null

foreach ($framework in $runtimeConfig.runtimeOptions.includedFrameworks) {
    $package = switch ($framework.name) {
        'Microsoft.NETCore.App' { 'microsoft.netcore.app.runtime.win-x64' }
        'Microsoft.WindowsDesktop.App' { 'microsoft.windowsdesktop.app.runtime.win-x64' }
        default { throw "Add license handling for $($framework.name)." }
    }
    $packageDirectory = $projectAssets.packageFolders.PSObject.Properties.Name | ForEach-Object {
        Join-Path $_ "$package/$($framework.version)"
    } | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
    if (-not $packageDirectory) { throw "Runtime package not found for $package $($framework.version)." }
    $notices = @(Get-ChildItem -LiteralPath $packageDirectory -File | Where-Object {
        $_.Name -match '^(LICENSE|THIRD[-.]PARTY[-.]NOTICES)(\.|$)'
    })
    if (-not $notices.Count) { throw "License notice not found for $package." }
    foreach ($notice in $notices) {
        Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $licenses "$($framework.name)-$($notice.Name)")
    }
}
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $publish

$source = Join-Path (Split-Path -Parent $publish) ((Split-Path -Leaf $publish) + '.wxs')
$xml = [Xml.XmlWriter]::Create($source)
try {
    $xml.WriteStartElement('Wix', 'http://wixtoolset.org/schemas/v4/wxs')
    $xml.WriteStartElement('Fragment')
    $xml.WriteStartElement('ComponentGroup')
    $xml.WriteAttributeString('Id', 'ApplicationFiles')

    function Write-FolderFiles([IO.DirectoryInfo]$Folder, [string]$RelativePath) {
        $entries = @(Get-ChildItem -LiteralPath $Folder.FullName -File | Sort-Object Name)
        if ($entries.Count) {
            $folderKey = if ($RelativePath) { $RelativePath } else { 'Application' }
            $hashBytes = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("PowerClipboard.win-x64/$folderKey"))
            $guid = [guid]::new([byte[]]($hashBytes[0..15]))
            $id = $guid.ToString('N')
            $xml.WriteStartElement('Component')
            $xml.WriteAttributeString('Id', "Folder_$id")
            $xml.WriteAttributeString('Guid', $guid.ToString())
            $xml.WriteAttributeString('Directory', 'INSTALLFOLDER')
            if ($RelativePath) { $xml.WriteAttributeString('Subdirectory', $RelativePath) }

            foreach ($entry in $entries) {
                $identifier = if (-not $RelativePath -and $entry.Name -eq 'PowerClipboard.exe') {
                    'PowerClipboardExe'
                } else {
                    $fileHash = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("$folderKey/$($entry.Name)"))
                    'File_' + [Convert]::ToHexString($fileHash).Substring(0, 24)
                }
                $xml.WriteStartElement('File')
                $xml.WriteAttributeString('Id', $identifier)
                $xml.WriteAttributeString('Source', $entry.FullName)
                $xml.WriteEndElement()
            }

            $xml.WriteStartElement('RegistryValue')
            $xml.WriteAttributeString('Root', 'HKCU')
            $xml.WriteAttributeString('Key', 'Software\PowerClipboard\Installer\Files')
            $xml.WriteAttributeString('Name', $folderKey.Replace('\', '/'))
            $xml.WriteAttributeString('Type', 'integer')
            $xml.WriteAttributeString('Value', '1')
            $xml.WriteAttributeString('KeyPath', 'yes')
            $xml.WriteEndElement()
            $xml.WriteStartElement('RemoveFolder')
            $xml.WriteAttributeString('Id', "RemoveFolder_$id")
            $xml.WriteAttributeString('On', 'uninstall')
            $xml.WriteEndElement()
            $xml.WriteEndElement()
        }
        foreach ($child in (Get-ChildItem -LiteralPath $Folder.FullName -Directory | Sort-Object Name)) {
            Write-FolderFiles $child ([IO.Path]::GetRelativePath($publish, $child.FullName))
        }
    }

    Write-FolderFiles (Get-Item -LiteralPath $publish) ''
    $xml.WriteEndDocument()
} finally {
    $xml.Dispose()
}

$installer = Join-Path $output "PowerClipboard-$Version-Setup-x64.msi"
& $WixPath build -arch x64 -d "AppVersion=$Version" -d "ProjectRoot=$root" -o $installer (Join-Path $PSScriptRoot 'PowerClipboard.wxs') $source
if ($LASTEXITCODE -ne 0) { throw "WiX build failed ($LASTEXITCODE)." }
if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'Installer was not created.' }
$hash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$installer.sha256" -Encoding ascii -Value "$hash  $(Split-Path -Leaf $installer)"
Write-Output $installer
