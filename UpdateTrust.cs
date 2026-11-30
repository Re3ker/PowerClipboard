using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerClipboard;

internal static class UpdateTrust
{
    private static readonly Guid Authenticode = new("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
    private static readonly string? PublisherHash = Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "UpdateSignerSha256")?.Value;

    internal static bool HasPublisher => IsSha256(PublisherHash);
    internal static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    internal static async Task CheckPackage(string file, string hash, CancellationToken cancellationToken = default)
    {
        if (!HasPublisher)
            throw new InvalidOperationException("Für diesen Build ist keine Update-Signatur konfiguriert.");
        if (!IsSha256(hash))
            throw new InvalidDataException("Die Prüfsumme des Updates fehlt.");

        await using var stream = File.OpenRead(file);
        byte[] actual = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(hash)))
            throw new InvalidDataException("Die Prüfsumme des Updates stimmt nicht.");
        if (!IsTrustedPublisher(file))
            throw new InvalidDataException("Die Signatur des Updates konnte nicht bestätigt werden.");
    }

    private static bool IsTrustedPublisher(string file)
    {
        nint path = Marshal.StringToCoTaskMemUni(file);
        nint info = 0;
        var data = new TrustData();
        try
        {
            info = Marshal.AllocCoTaskMem(Marshal.SizeOf<TrustFile>());
            Marshal.StructureToPtr(new TrustFile { Size = (uint)Marshal.SizeOf<TrustFile>(), Path = path }, info, false);
            data = new TrustData
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                UiChoice = 2, // WTD_UI_NONE
                Revocation = 1, // WTD_REVOKE_WHOLECHAIN
                UnionChoice = 1, // WTD_CHOICE_FILE
                File = info,
                StateAction = 1, // WTD_STATEACTION_VERIFY
                ProviderFlags = 0x80 // WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT
            };
            if (WinVerifyTrust(new nint(-1), in Authenticode, ref data) != 0)
                return false;
            nint provider = WTHelperProvDataFromStateData(data.StateData);
            nint signer = provider == 0 ? 0 : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
            nint certificate = signer == 0 ? 0 : WTHelperGetProvCertFromChain(signer, 0);
            if (certificate == 0)
                return false;
            using var cert = new X509Certificate2(Marshal.PtrToStructure<ProviderCertificate>(certificate).Context);
            return string.Equals(cert.GetCertHashString(HashAlgorithmName.SHA256), PublisherHash, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (data.StateData != 0)
            {
                data.StateAction = 2; // WTD_STATEACTION_CLOSE
                WinVerifyTrust(new nint(-1), in Authenticode, ref data);
            }
            Marshal.FreeCoTaskMem(info);
            Marshal.FreeCoTaskMem(path);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustFile
    {
        internal uint Size;
        internal nint Path, Handle, Subject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        internal uint Size;
        internal nint PolicyCallbackData, SipClientData;
        internal uint UiChoice, Revocation, UnionChoice;
        internal nint File;
        internal uint StateAction;
        internal nint StateData, UrlReference;
        internal uint ProviderFlags, UiContext;
        internal nint SignatureSettings;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderCertificate
    {
        internal uint Size;
        internal nint Context;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint window, in Guid action, ref TrustData data);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperProvDataFromStateData(nint state);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvSignerFromChain(nint provider, uint index,
        [MarshalAs(UnmanagedType.Bool)] bool counterSigner, uint counterIndex);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvCertFromChain(nint signer, uint index);
}
