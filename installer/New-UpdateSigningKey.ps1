[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()]
    [string]$Name = 'PowerClipboard Release Updates'
)

$ErrorActionPreference = 'Stop'
$provider = [Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider
if ([Security.Cryptography.CngKey]::Exists($Name, $provider)) {
    throw "The update signing key '$Name' already exists for this Windows user."
}

$parameters = [Security.Cryptography.CngKeyCreationParameters]::new()
$parameters.Provider = $provider
$parameters.KeyUsage = [Security.Cryptography.CngKeyUsages]::Signing
$parameters.ExportPolicy = [Security.Cryptography.CngExportPolicies]::None
$key = [Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256, $Name, $parameters)
$key.Dispose()
Write-Output "Created update signing key '$Name' for the current Windows user."
