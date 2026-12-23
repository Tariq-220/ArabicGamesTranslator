// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Security.Cryptography;

namespace GameTranslator.Translation;

/// <summary>The only update client the Dex application may invoke after signed bootstrap.
/// A missing embedded owner-provisioned public key disables network updates, not signature checks.
/// The previous legacy GitHub client is used only as a constrained metadata/transport helper.</summary>
public sealed class SignedGitHubUpdateClient
{
    private const string PublicResource = "Dex.Windows.Ota.PublicKey.spki";
    private const string Repository = "Tariq-220/ArabicGamesTranslator";
    private static readonly HttpClient Shared = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromMinutes(20) };
    private readonly HttpClient http;
    private readonly GitHubUpdateClient transport;
    private readonly byte[] publicSpki;
    private readonly string repository;
    private readonly Version installed;
    private readonly bool allowPreview;
    private readonly bool recoveryOnly;

    private SignedGitHubUpdateClient(string repository, Version installed, bool allowPreview, byte[] trustedPublicSpki, HttpClient http, bool recoveryOnly)
    {
        this.repository = repository;
        this.installed = installed;
        this.allowPreview = allowPreview;
        this.recoveryOnly = recoveryOnly;
        publicSpki = (byte[])trustedPublicSpki.Clone();
        this.http = http;
        transport = new GitHubUpdateClient(repository, http);
    }

    public static SignedGitHubUpdateClient ForInstalled(string repository, Version installed, bool allowPreview, bool recoveryOnly = false)
    {
        if (repository != Repository) throw Untrusted();
        using var stream = typeof(SignedGitHubUpdateClient).Assembly.GetManifestResourceStream(PublicResource);
        if (stream is null || stream.Length is <1 or >512) throw Untrusted();
        var buffer = new byte[(int)stream.Length];
        stream.ReadExactly(buffer);
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(buffer, out var used);
        if (used != buffer.Length || key.KeySize != 256 || key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7")
            throw Untrusted();
        return new(repository, installed, allowPreview, buffer, Shared, recoveryOnly);
    }

    // Only tests may inject synthetic fixture trust roots or mock HTTP transports.
    internal static SignedGitHubUpdateClient ForTest(string repository, Version installed, bool allowPreview, byte[] trustedPublicSpki, HttpClient http, bool recoveryOnly = false)
        => new(repository, installed, allowPreview, trustedPublicSpki, http, recoveryOnly);

    public sealed class VerifiedUpdate
    {
        internal VerifiedUpdate(WindowsOtaManifest.Artifact artifact, byte[] manifest)
        { Artifact = artifact; Manifest = (byte[])manifest.Clone(); }
        public WindowsOtaManifest.Artifact Artifact { get; }
        internal byte[] Manifest { get; }
        public Version Version => Artifact.Version;
    }

    public async Task<VerifiedUpdate?> CheckAsync(CancellationToken cancellation = default)
    {
        var release = await transport.CheckAsync(installed, cancellation, allowPreview && !recoveryOnly, recoveryOnly).ConfigureAwait(false);
        if (release is null) return null;
        var version = release.Version.ToString(3);
        var asset = Path.GetFileName(release.Url.AbsolutePath);
        var isPreview = release.Url.AbsolutePath.StartsWith($"/{repository}/releases/download/preview-{version}/", StringComparison.Ordinal);
        if (isPreview && !allowPreview) throw Untrusted();
        var tag = (recoveryOnly ? "recovery-" : isPreview ? "preview-" : "v") + version;
        var expected = new WindowsOtaManifest.Artifact(repository, recoveryOnly ? "recovery" : isPreview ? "preview" : "stable", tag,
            release.Version, asset, release.Size, release.Sha256);
        if (release.Url.AbsoluteUri != WindowsOtaManifest.AssetUri(expected).AbsoluteUri) throw Untrusted();

        // Fetch the signature before allowing the large ZIP to download. An absent or bad
        // signature is an error. Never silently fall back to an unsigned release or asset.
        var bytes = await ManifestAsync(WindowsOtaManifest.ManifestUri(expected), cancellation).ConfigureAwait(false);
        WindowsOtaManifest.Verify(bytes, expected, publicSpki, installed);
        return new(expected, bytes);
    }

    public async Task DownloadAsync(VerifiedUpdate release, string target, IProgress<double>? progress = null,
                                   CancellationToken cancellation = default)
    {
        VerifyTicket(release);
        var item = release.Artifact;
        await transport.DownloadAsync(new ReleaseDownload(item.Version, WindowsOtaManifest.AssetUri(item),
            item.Size, item.Sha256), target, progress, cancellation).ConfigureAwait(false);
    }

    // Call immediately before extracting and starting the installer, because staging can stay
    // on disk while the user plays. This rechecks the pinned signature + the actual archive bytes.
    public async Task VerifyArchiveAsync(VerifiedUpdate release, string archive, CancellationToken cancellation = default)
    {
        VerifyTicket(release);
        await using var input = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length != release.Artifact.Size) throw Untrusted();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536]; long count = 0; int n;
        while ((n = await input.ReadAsync(buffer, cancellation).ConfigureAwait(false)) != 0)
        {
            count += n;
            if (count > release.Artifact.Size) throw Untrusted();
            hash.AppendData(buffer, 0, n);
        }
        if (count != release.Artifact.Size ||
            !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(release.Artifact.Sha256)))
            throw Untrusted();
    }

    private void VerifyTicket(VerifiedUpdate release)
    {
        var item = release.Artifact;
        if (item.Repository != repository || (recoveryOnly ? item.Channel != "recovery" : item.Channel != "stable" && (!allowPreview || item.Channel != "preview"))) throw Untrusted();
        WindowsOtaManifest.Verify(release.Manifest, item, publicSpki, installed);
    }

    private async Task<byte[]> ManifestAsync(Uri uri, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        for (int hop = 0; hop < 5; hop++)
        {
            if (!Allowed(uri)) throw Untrusted();
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("Dex-Windows-Updater/1.0");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                timeout.Token).ConfigureAwait(false);
            if ((int)response.StatusCode is >=300 and <=399)
            {
                var next = response.Headers.Location ?? throw Untrusted();
                uri = next.IsAbsoluteUri ? next : new Uri(uri, next);
                continue;
            }
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > WindowsOtaManifest.MaxBytes)
                throw Untrusted();
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var memory = new MemoryStream();
            var buffer = new byte[4096]; int n;
            while ((n = await stream.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) != 0)
            {
                if (memory.Length + n > WindowsOtaManifest.MaxBytes) throw Untrusted();
                memory.Write(buffer, 0, n);
            }
            return memory.ToArray();
        }
        throw Untrusted();
    }

    private static bool Allowed(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == "https" && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo) && uri.Host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
    private static InvalidDataException Untrusted() => new("Independent Windows update authorization failed.");
}
