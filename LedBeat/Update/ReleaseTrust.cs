using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LedBeat.Update;

public sealed class UpdateRejectedException : Exception
{
    public string Code { get; }
    public UpdateRejectedException(string code, string message) : base(message) { Code = code; }
}

public sealed class ReleasePublicKey
{
    public string KeyId { get; init; } = "";
    public string PublicKeySpkiBase64 { get; init; } = "";
    public DateTimeOffset NotBefore { get; init; } = DateTimeOffset.MinValue;
    public DateTimeOffset NotAfter { get; init; } = DateTimeOffset.MaxValue;
}

public sealed class ReleaseTrustStore
{
    public IReadOnlyList<ReleasePublicKey> Keys { get; init; } = Array.Empty<ReleasePublicKey>();
    public IReadOnlyCollection<string> RevokedKeyIds { get; init; } = Array.Empty<string>();

    // Fail closed: no production signing key is embedded while SignPath signing is not configured.
    public static ReleaseTrustStore Production { get; } = new();
}

public sealed class ReleaseSignatureEnvelope
{
    public string KeyId { get; init; } = "";
    public string Algorithm { get; init; } = "";
    public string Signature { get; init; } = "";
}

public sealed class ReleaseManifest
{
    public int Schema { get; init; }
    public string Product { get; init; } = "";
    public string Version { get; init; } = "";
    public string Tag { get; init; } = "";
    public string Architecture { get; init; } = "";
    public string AssetName { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public long Size { get; init; }
    public string IssuedAt { get; init; } = "";
}

public static class ReleaseSignatureVerifier
{
    public const string RequiredAlgorithm = "ES256";
    public const string RequiredProduct = "led-beat";
    public const string RequiredArchitecture = "win-x64";
    public const string RequiredAssetName = "LedBeat.exe";
    public const int MaxManifestBytes = 16 * 1024;
    public const int MaxSignatureBytes = 4 * 1024;
    public const long MinAssetSize = 100_000;

    public static void VerifyManifestSignature(byte[] manifestBytes, byte[] signatureEnvelopeBytes,
        ReleaseTrustStore trustStore, DateTimeOffset now)
    {
        if (manifestBytes == null || manifestBytes.Length == 0)
            throw Reject("manifest-empty", "Manifest rilis kosong.");
        if (manifestBytes.Length > MaxManifestBytes)
            throw Reject("manifest-too-large", "Manifest rilis terlalu besar.");
        if (signatureEnvelopeBytes == null || signatureEnvelopeBytes.Length == 0)
            throw Reject("unsigned", "Rilis tidak memiliki tanda tangan manifest.");
        if (signatureEnvelopeBytes.Length > MaxSignatureBytes)
            throw Reject("signature-too-large", "Amplop tanda tangan rilis terlalu besar.");
        if (trustStore == null || trustStore.Keys == null || trustStore.Keys.Count == 0)
            throw Reject("trust-unavailable", "Trust signing rilis belum tersedia (SignPath belum dikonfigurasi); update diblokir.");

        ReleaseSignatureEnvelope env = ParseEnvelope(signatureEnvelopeBytes);
        if (string.IsNullOrWhiteSpace(env.KeyId) || env.Algorithm != RequiredAlgorithm || string.IsNullOrWhiteSpace(env.Signature))
            throw Reject("signature-malformed", "Amplop tanda tangan rilis tidak valid.");

        if (trustStore.RevokedKeyIds != null && trustStore.RevokedKeyIds.Contains(env.KeyId))
            throw Reject("key-revoked", "Kunci penandatangan rilis telah dicabut.");

        ReleasePublicKey key = null;
        foreach (var candidate in trustStore.Keys)
        {
            if (candidate != null && string.Equals(candidate.KeyId, env.KeyId, StringComparison.Ordinal))
            {
                key = candidate;
                break;
            }
        }
        if (key == null)
            throw Reject("signer-untrusted", "Penandatangan rilis tidak dikenali.");
        if (now < key.NotBefore || now > key.NotAfter)
            throw Reject("key-not-valid", "Kunci penandatangan rilis tidak berlaku pada waktu ini.");

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(env.Signature);
        }
        catch
        {
            throw Reject("signature-malformed", "Tanda tangan rilis bukan base64 yang valid.");
        }
        if (signature.Length != 64)
            throw Reject("signature-malformed", "Panjang tanda tangan ECDSA P-256 tidak valid.");

        try
        {
            byte[] spki = Convert.FromBase64String(key.PublicKeySpkiBase64 ?? "");
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(spki, out _);
            if (ecdsa.KeySize != 256)
                throw Reject("signer-key-invalid", "Kunci publik penandatangan harus ECDSA P-256.");
            bool ok = ecdsa.VerifyData(manifestBytes, signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            if (!ok)
                throw Reject("signature-invalid", "Tanda tangan manifest rilis tidak valid.");
        }
        catch (UpdateRejectedException)
        {
            throw;
        }
        catch
        {
            throw Reject("signature-invalid", "Tanda tangan manifest rilis tidak valid.");
        }
    }

    public static ReleaseManifest ParseAndVerifyManifest(byte[] manifestBytes, byte[] signatureEnvelopeBytes,
        ReleaseTrustStore trustStore, DateTimeOffset now, string expectedTag, Version expectedVersion,
        Version currentVersion, long expectedAssetSize, string expectedAssetName = RequiredAssetName)
    {
        VerifyManifestSignature(manifestBytes, signatureEnvelopeBytes, trustStore, now);
        if (string.IsNullOrWhiteSpace(expectedTag) || expectedVersion == null || ParseStrictVersion(expectedTag) == null)
            throw Reject("release-context-missing", "Konteks rilis tidak lengkap atau tag tidak valid.");

        ReleaseManifest manifest;
        try
        {
            using var doc = JsonDocument.Parse(manifestBytes);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw Reject("manifest-malformed", "Manifest rilis bukan objek JSON.");
            var allowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "schema", "product", "version", "tag", "architecture", "assetName", "sha256", "size", "issuedAt"
            };
            foreach (var prop in root.EnumerateObject())
            {
                if (!allowed.Contains(prop.Name))
                    throw Reject("manifest-malformed", "Manifest rilis memiliki field tidak dikenal.");
            }
            if (!root.TryGetProperty("schema", out var schemaEl) || !schemaEl.TryGetInt32(out int schema) || schema != 1)
                throw Reject("manifest-malformed", "Skema manifest rilis tidak didukung.");
            string product = RequireString(root, "product");
            string versionText = RequireString(root, "version");
            string tag = RequireString(root, "tag");
            string architecture = RequireString(root, "architecture");
            string assetName = RequireString(root, "assetName");
            string sha256 = RequireString(root, "sha256");
            string issuedAtText = RequireString(root, "issuedAt");
            if (!root.TryGetProperty("size", out var sizeEl) || !sizeEl.TryGetInt64(out long size))
                throw Reject("manifest-malformed", "Ukuran aset manifest tidak valid.");
            manifest = new ReleaseManifest
            {
                Schema = schema,
                Product = product,
                Version = versionText,
                Tag = tag,
                Architecture = architecture,
                AssetName = assetName,
                Sha256 = NormalizeSha256(sha256),
                Size = size,
                IssuedAt = issuedAtText
            };
        }
        catch (UpdateRejectedException)
        {
            throw;
        }
        catch
        {
            throw Reject("manifest-malformed", "Manifest rilis tidak dapat dibaca.");
        }

        if (!string.Equals(manifest.Product, RequiredProduct, StringComparison.Ordinal))
            throw Reject("product-mismatch", "Produk manifest bukan LED Beat.");
        if (!string.Equals(manifest.Architecture, RequiredArchitecture, StringComparison.Ordinal))
            throw Reject("arch-mismatch", "Arsitektur manifest bukan win-x64.");
        if (!string.Equals(manifest.AssetName, expectedAssetName ?? RequiredAssetName, StringComparison.Ordinal))
            throw Reject("asset-name-mismatch", "Nama aset manifest tidak sesuai.");
        if (!string.Equals(manifest.Tag, expectedTag, StringComparison.Ordinal))
            throw Reject("tag-mismatch", "Tag manifest tidak cocok dengan rilis.");
        if (!string.Equals(manifest.Version, expectedTag.Substring(1), StringComparison.Ordinal))
            throw Reject("version-mismatch", "Versi manifest tidak cocok dengan tag rilis.");

        Version manifestVersion = ParseStrictVersionNumber(manifest.Version);
        if (manifestVersion == null || !SameVersion(manifestVersion, expectedVersion))
            throw Reject("version-mismatch", "Versi manifest tidak cocok dengan rilis terbaru.");
        if (currentVersion != null && manifestVersion.CompareTo(currentVersion) <= 0)
            throw Reject("rollback-replay", "Manifest rilis tidak lebih baru dari versi terpasang (rollback/replay ditolak).");

        if (manifest.Size < MinAssetSize)
            throw Reject("size-invalid", "Ukuran aset manifest terlalu kecil.");
        if (expectedAssetSize > 0 && manifest.Size != expectedAssetSize)
            throw Reject("size-mismatch", "Ukuran aset manifest tidak cocok dengan rilis.");
        if (!DateTimeOffset.TryParse(manifest.IssuedAt, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var parsedIssuedAt) ||
            parsedIssuedAt > now.AddMinutes(10))
            throw Reject("manifest-malformed", "Waktu terbit manifest tidak valid.");
        return manifest;
    }

    public static Version ParseStrictVersion(string tag)
    {
        if (string.IsNullOrEmpty(tag) || tag.Length > 32 || tag[0] != 'v') return null;
        return ParseStrictVersionNumber(tag.Substring(1));
    }

    public static Version ParseStrictVersionNumber(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 31) return null;
        var parts = s.Split('.');
        if (parts.Length != 3) return null;
        int[] nums = new int[3];
        for (int i = 0; i < 3; i++)
        {
            string p = parts[i];
            if (p.Length == 0 || p.Length > 9) return null;
            if (p.Length > 1 && p[0] == '0') return null;
            for (int j = 0; j < p.Length; j++)
            {
                if (p[j] < '0' || p[j] > '9') return null;
            }
            if (!int.TryParse(p, out nums[i]) || nums[i] < 0) return null;
        }
        return new Version(nums[0], nums[1], nums[2]);
    }

    public static string NormalizeSha256(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 64)
            throw Reject("hash-invalid", "Hash SHA-256 manifest tidak valid.");
        var sb = new StringBuilder(64);
        foreach (char c in value)
        {
            if (c >= '0' && c <= '9') sb.Append(c);
            else if (c >= 'a' && c <= 'f') sb.Append(c);
            else if (c >= 'A' && c <= 'F') sb.Append(char.ToLowerInvariant(c));
            else throw Reject("hash-invalid", "Hash SHA-256 manifest tidak valid.");
        }
        return sb.ToString();
    }

    public static byte[] ComputeSha256(byte[] data)
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(data);
    }

    private static ReleaseSignatureEnvelope ParseEnvelope(byte[] bytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw Reject("signature-malformed", "Amplop tanda tangan rilis tidak valid.");
            var allowed = new HashSet<string>(StringComparer.Ordinal) { "keyId", "alg", "signature" };
            foreach (var prop in root.EnumerateObject())
            {
                if (!allowed.Contains(prop.Name))
                    throw Reject("signature-malformed", "Amplop tanda tangan memiliki field tidak dikenal.");
            }
            return new ReleaseSignatureEnvelope
            {
                KeyId = RequireEnvelopeString(root, "keyId"),
                Algorithm = RequireEnvelopeString(root, "alg"),
                Signature = RequireEnvelopeString(root, "signature")
            };
        }
        catch (UpdateRejectedException)
        {
            throw;
        }
        catch
        {
            throw Reject("signature-malformed", "Amplop tanda tangan rilis tidak dapat dibaca.");
        }
    }

    private static string RequireString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String)
            throw Reject("manifest-malformed", "Field manifest tidak lengkap: " + name);
        string value = el.GetString();
        if (string.IsNullOrWhiteSpace(value))
            throw Reject("manifest-malformed", "Field manifest kosong: " + name);
        return value;
    }

    private static string RequireEnvelopeString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String)
            throw Reject("signature-malformed", "Field amplop tanda tangan tidak lengkap: " + name);
        string value = el.GetString();
        if (string.IsNullOrWhiteSpace(value))
            throw Reject("signature-malformed", "Field amplop tanda tangan kosong: " + name);
        return value;
    }

    private static bool SameVersion(Version a, Version b)
    {
        return a.Major == b.Major && a.Minor == b.Minor && a.Build == b.Build;
    }

    private static UpdateRejectedException Reject(string code, string message) => new(code, message);
}
