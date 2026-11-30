using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace PowerClipboard;

internal static class UpdateTrust
{
    internal const int SignatureSize = 64;

    private static readonly string? PublicKey = Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "UpdatePublicKey")?.Value;

    internal static bool HasPublisher => !string.IsNullOrEmpty(PublicKey);

    internal static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    internal static async Task CheckPackage(string file, Version version, string expectedHash, byte[] signature,
        CancellationToken token = default)
    {
        if (!HasPublisher || !IsSha256(expectedHash) || signature.Length != SignatureSize ||
            version.Build < 0 || version.Revision >= 0)
            throw new InvalidDataException("Für dieses Update fehlt ein gültiger Signaturnachweis.");

        using var publisher = ECDsa.Create();
        var key = Convert.FromBase64String(PublicKey!);
        publisher.ImportSubjectPublicKeyInfo(key, out int bytesRead);
        var statement = Encoding.ASCII.GetBytes(
            $"PowerClipboard-Update/v1\nPowerClipboard-{version}-Setup-x64.msi\n{expectedHash.ToLowerInvariant()}\n");
        if (bytesRead != key.Length || !publisher.VerifyData(statement, signature, HashAlgorithmName.SHA256))
            throw new InvalidDataException("Die Signatur des Updates konnte nicht bestätigt werden.");

        await using var stream = File.OpenRead(file);
        var actualHash = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(actualHash, Convert.FromHexString(expectedHash)))
            throw new InvalidDataException("Die Prüfsumme des Updates stimmt nicht.");
    }
}
