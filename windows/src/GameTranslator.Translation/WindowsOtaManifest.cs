// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameTranslator.Translation;

/// <summary>Independent release authorization. The GitHub digest is NOT the signing trust root.</summary>
public static class WindowsOtaManifest
{
    public const int MaxBytes = 16 * 1024;
    public const string Domain = "DEX-WINDOWS-OTA-V1";
    public const string ManifestSuffix = ".dex-ota.json";
    private const string P256 = "1.2.840.10045.3.1.7";

    public sealed record Artifact(string Repository, string Channel, string Tag, Version Version,
                                  string Asset, long Size, string Sha256);

    // All values are deliberately constrained to ASCII without newlines or separators.
    // The JSON transport is not signed; the canonical payload below is.
    public static byte[] Canonical(Artifact item)
    {
        if (!Regex.IsMatch(item.Repository, @"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_.-]{1,100}\z")
            || item.Repository.Split('/')[1] is "." or "..") throw Bad();
        if (item.Channel is not ("stable" or "preview" or "recovery")
            || item.Version.Major < 0 || item.Version.Minor < 0 || item.Version.Build < 0 || item.Version.Revision != -1) throw Bad();
        var version = item.Version.ToString(3);
        var prefix = item.Channel switch { "stable" => "v", "preview" => "preview-", _ => "recovery-" };
        if (item.Tag != prefix + version) throw Bad();
        var baseName = $"ArabicGames-Windows-{version}";
        if (item.Asset != baseName + "-Full-Install.zip" && (item.Channel == "recovery" || item.Asset != baseName + "-Update.zip")) throw Bad();
        if (item.Size < 1 || item.Size > 1024L * 1024 * 1024 || !Regex.IsMatch(item.Sha256, @"\A[0-9a-f]{64}\z")) throw Bad();
        return Encoding.ASCII.GetBytes(
            $"{Domain}\nrepository={item.Repository}\nchannel={item.Channel}\ntag={item.Tag}\n" +
            $"version={version}\nasset={item.Asset}\nsize={item.Size.ToString(CultureInfo.InvariantCulture)}\nsha256={item.Sha256}\n");
    }

    public static Uri AssetUri(Artifact item)
    {
        _ = Canonical(item);
        return new Uri($"https://github.com/{item.Repository}/releases/download/{item.Tag}/{item.Asset}");
    }

    public static Uri ManifestUri(Artifact item) => new(AssetUri(item).AbsoluteUri + ManifestSuffix);

    public static void Verify(ReadOnlyMemory<byte> json, Artifact expected, byte[] trustedPublicSpki, Version current)
    {
        if (json.Length < 1 || json.Length > MaxBytes || expected.Version <= current) throw Bad();
        var canonical = Canonical(expected);
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw Bad();
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in doc.RootElement.EnumerateObject())
                if (!fields.TryAdd(property.Name, property.Value)) throw Bad();
            if (fields.Count != 9 || S("format") != Domain || S("repository") != expected.Repository
                || S("channel") != expected.Channel || S("tag") != expected.Tag
                || S("version") != expected.Version.ToString(3) || S("asset") != expected.Asset
                || S("sha256") != expected.Sha256
                || !fields.TryGetValue("size", out var size) || size.ValueKind != JsonValueKind.Number
                || !size.TryGetInt64(out var length) || length != expected.Size) throw Bad();

            var signatureText = S("signature");
            if (signatureText.Length < 1 || signatureText.Length > 120) throw Bad();
            byte[] signature = Convert.FromBase64String(signatureText);
            if (Convert.ToBase64String(signature) != signatureText || signature.Length is <8 or >80) throw Bad();
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(trustedPublicSpki, out var used);
            if (used != trustedPublicSpki.Length || key.KeySize != 256 || key.ExportParameters(false).Curve.Oid.Value != P256
                || !key.VerifyData(canonical, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
                throw Bad();
            string S(string name) => fields.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()! : throw Bad();
        }
        catch (Exception error) when (error is JsonException or FormatException or CryptographicException
                                     or ArgumentException or InvalidOperationException)
        {
            // Never relay server data or exception details to the application UI.
            throw Bad();
        }
    }

    private static InvalidDataException Bad() => new("Independent Windows update authorization failed.");
}
