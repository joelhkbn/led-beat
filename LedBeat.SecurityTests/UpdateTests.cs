using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using LedBeat.Ec;
using LedBeat.Update;

namespace LedBeat.SecurityTests;

public static class UpdateTests
{
    private const string Repo = "joelhkbn/led-beat";
    private const string LatestApi = "https://api.github.com/repos/" + Repo + "/releases/latest";

    private static string PayloadUrl(string tag = "v1.4.2") => $"https://github.com/{Repo}/releases/download/{tag}/LedBeat.exe";
    private static string ManifestUrl(string tag = "v1.4.2") => $"https://github.com/{Repo}/releases/download/{tag}/LedBeat.manifest.json";
    private static string SigUrl(string tag = "v1.4.2") => $"https://github.com/{Repo}/releases/download/{tag}/LedBeat.manifest.sig";

    private static string ReleaseJson(byte[] manifest, byte[] sig, byte[] payload, string tag = "v1.4.2",
        bool draft = false, bool prerelease = false, string payloadUrlOverride = null,
        string manifestUrlOverride = null, string sigUrlOverride = null, bool includePayload = true,
        bool includeManifest = true, bool includeSig = true, bool duplicatePayload = false,
        long? payloadSizeOverride = null, long? manifestSizeOverride = null, long? sigSizeOverride = null)
    {
        var assets = new List<Dictionary<string, object>>();
        if (includePayload)
        {
            assets.Add(Asset("LedBeat.exe", payloadUrlOverride ?? PayloadUrl(tag), payloadSizeOverride ?? payload.Length));
            if (duplicatePayload) assets.Add(Asset("LedBeat.exe", PayloadUrl(tag), payload.Length));
        }
        if (includeManifest)
            assets.Add(Asset("LedBeat.manifest.json", manifestUrlOverride ?? ManifestUrl(tag), manifestSizeOverride ?? manifest.Length));
        if (includeSig)
            assets.Add(Asset("LedBeat.manifest.sig", sigUrlOverride ?? SigUrl(tag), sigSizeOverride ?? sig.Length));
        var root = new Dictionary<string, object>
        {
            ["tag_name"] = tag,
            ["name"] = "Release " + tag,
            ["body"] = "Fixture body",
            ["html_url"] = $"https://github.com/{Repo}/releases/tag/{tag}",
            ["draft"] = draft,
            ["prerelease"] = prerelease,
            ["assets"] = assets
        };
        return JsonSerializer.Serialize(root);
    }

    private static Dictionary<string, object> Asset(string name, string url, long size)
        => new() { ["name"] = name, ["browser_download_url"] = url, ["size"] = size };

    private static FakeHttpHandler HandlerFor(byte[] manifest, byte[] sig, byte[] payload, string tag = "v1.4.2",
        string releaseJson = null, Func<HttpResponseMessage> payloadResponse = null,
        Func<HttpResponseMessage> manifestResponse = null, Func<HttpResponseMessage> sigResponse = null)
    {
        var handler = new FakeHttpHandler();
        string json = releaseJson ?? ReleaseJson(manifest, sig, payload, tag);
        handler.Route(LatestApi, () => HttpResponseHelpers.Json(json));
        if (manifest != null) handler.Route(ManifestUrl(tag), manifestResponse ?? (() => HttpResponseHelpers.Bytes(manifest)));
        if (sig != null) handler.Route(SigUrl(tag), sigResponse ?? (() => HttpResponseHelpers.Bytes(sig)));
        if (payload != null) handler.Route(PayloadUrl(tag), payloadResponse ?? (() => HttpResponseHelpers.Bytes(payload)));
        return handler;
    }

    private static UpdateOptions Options(SigningFixture signer, string stagingRoot, FakeHttpHandler handler,
        ReleaseTrustStore trust = null)
        => UpdateFixtures.Options(signer, stagingRoot, handler, trust);

    public static IEnumerable<(string Name, Action Run)> All()
    {
        yield return ("production trust store is empty and fail-closed", () =>
        {
            Check.Equal(0, ReleaseTrustStore.Production.Keys.Count, "no embedded production key while SignPath pending");
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            byte[] manifest = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            byte[] sig = signer.Envelope(manifest);
            var ex = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifest, sig, ReleaseTrustStore.Production,
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "production trust unavailable");
            Check.Equal("trust-unavailable", ex.Code, "reason code");
            Check.Contains("SignPath", ex.Message, "concise reason");
        });

        yield return ("valid fixture-signed manifest is accepted", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            string sha = UpdateFixtures.Sha256Hex(payload);
            byte[] manifest = UpdateFixtures.Manifest(sha, payload.Length);
            byte[] sig = signer.Envelope(manifest);
            var parsed = ReleaseSignatureVerifier.ParseAndVerifyManifest(manifest, sig, signer.Trust(),
                UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length);
            Check.Equal(sha, parsed.Sha256, "sha parsed");
            Check.Equal(payload.Length, (int)parsed.Size, "size parsed");
            Check.Equal("win-x64", parsed.Architecture, "arch parsed");
        });

        yield return ("unsigned manifest is rejected", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            byte[] manifest = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            var ex = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifest, null, signer.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "null signature");
            Check.Equal("unsigned", ex.Code, "null sig code");
            var ex2 = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifest, Array.Empty<byte>(), signer.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "empty signature");
            Check.Equal("unsigned", ex2.Code, "empty sig code");
        });

        yield return ("wrong signer or untrusted key is rejected", () =>
        {
            using var signer = new SigningFixture("fixture-a");
            using var other = new SigningFixture("fixture-b");
            byte[] payload = UpdateFixtures.Payload();
            byte[] manifest = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            byte[] sigB = other.Envelope(manifest);
            var untrusted = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifest, sigB, signer.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "untrusted key id");
            Check.Equal("signer-untrusted", untrusted.Code, "untrusted code");

            byte[] forgedEnvelope = other.Envelope(manifest, keyId: signer.KeyId);
            var invalid = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifest, forgedEnvelope, signer.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "wrong key with trusted id");
            Check.Equal("signature-invalid", invalid.Code, "invalid signature code");
        });

        yield return ("tampered manifest is rejected", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            byte[] manifest = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            byte[] sig = signer.Envelope(manifest);
            byte[] tampered = (byte[])manifest.Clone();
            int idx = Array.IndexOf(tampered, (byte)'1');
            tampered[idx] = (byte)'2';
            var ex = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(tampered, sig, signer.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "tampered bytes");
            Check.Equal("signature-invalid", ex.Code, "tampered code");
        });

        yield return ("revoked and out-of-validity keys are rejected", () =>
        {
            using var signer = new SigningFixture("fixture-revoked");
            byte[] payload = UpdateFixtures.Payload();
            byte[] manifest = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            byte[] sig = signer.Envelope(manifest);
            var revoked = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifest, sig, signer.Trust("fixture-revoked"),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "revoked key");
            Check.Equal("key-revoked", revoked.Code, "revoked code");

            using var expired = new SigningFixture("expired", notAfter: UpdateFixtures.Now.AddMinutes(-1));
            byte[] manifestExpired = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            byte[] sigExpired = expired.Envelope(manifestExpired);
            var expiredEx = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifestExpired, sigExpired, expired.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "expired key");
            Check.Equal("key-not-valid", expiredEx.Code, "expired code");

            using var future = new SigningFixture("future", notBefore: UpdateFixtures.Now.AddHours(1));
            byte[] manifestFuture = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            byte[] sigFuture = future.Envelope(manifestFuture);
            var futureEx = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(manifestFuture, sigFuture, future.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "future key");
            Check.Equal("key-not-valid", futureEx.Code, "future code");
        });

        yield return ("malformed signature envelope is rejected", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            byte[] manifest = UpdateFixtures.Manifest(UpdateFixtures.Sha256Hex(payload), payload.Length);
            byte[] goodSig = signer.Sign(manifest);
            var cases = new (string label, byte[] env)[]
            {
                ("not json", Encoding.UTF8.GetBytes("{")),
                ("empty", Array.Empty<byte>()),
                ("wrong alg", signer.Envelope(manifest, alg: "RS256")),
                ("bad base64", Encoding.UTF8.GetBytes("{\"keyId\":\"fixture-key-1\",\"alg\":\"ES256\",\"signature\":\"%%%\"}")),
                ("short sig", signer.Envelope(manifest, signature: new byte[32])),
                ("extra field", Encoding.UTF8.GetBytes("{\"keyId\":\"fixture-key-1\",\"alg\":\"ES256\",\"signature\":\"" + Convert.ToBase64String(goodSig) + "\",\"x\":1}")),
                ("missing keyId", Encoding.UTF8.GetBytes("{\"alg\":\"ES256\",\"signature\":\"" + Convert.ToBase64String(goodSig) + "\"}"))
            };
            foreach (var (label, env) in cases)
            {
                var ex = Check.Throws<UpdateRejectedException>(
                    () => ReleaseSignatureVerifier.VerifyManifestSignature(manifest, env, signer.Trust(), UpdateFixtures.Now),
                    "malformed envelope: " + label);
                Check.True(ex.Code == "signature-malformed" || ex.Code == "unsigned", "code for " + label + ": " + ex.Code);
            }
        });

        yield return ("manifest schema/fields/product/arch/tag/version/hash/size validation", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            string sha = UpdateFixtures.Sha256Hex(payload);
            var cases = new (string label, byte[] manifest, string expectedTag, Version expectedVersion, Version current, long expectedSize, string code)[]
            {
                ("wrong product", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, product: "other")), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "product-mismatch"),
                ("wrong arch", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, arch: "win-x86")), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "arch-mismatch"),
                ("wrong asset name", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, assetName: "Other.exe")), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "asset-name-mismatch"),
                ("tag mismatch", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, tag: "v1.4.3", version: "1.4.3")), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "tag-mismatch"),
                ("version mismatch", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, version: "1.4.3")), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "version-mismatch"),
                ("malformed hash", Signed(signer, UpdateFixtures.Manifest("zzzz", payload.Length)), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "hash-invalid"),
                ("size too small", Signed(signer, UpdateFixtures.Manifest(sha, 999)), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, 0, "size-invalid"),
                ("size mismatch", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length + 1)), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "size-mismatch"),
                ("future issuedAt", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, issuedAt: "2030-01-01T00:00:00Z")), "v1.4.2", new Version(1,4,2), UpdateFixtures.Current, payload.Length, "manifest-malformed"),
                ("rollback", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, version: "1.4.0", tag: "v1.4.0")), "v1.4.0", new Version(1,4,0), new Version(1,4,1), payload.Length, "rollback-replay"),
                ("replay equal version", Signed(signer, UpdateFixtures.Manifest(sha, payload.Length, version: "1.4.1", tag: "v1.4.1")), "v1.4.1", new Version(1,4,1), new Version(1,4,1), payload.Length, "rollback-replay")
            };
            foreach (var c in cases)
            {
                byte[] sig = signer.Envelope(c.manifest);
                var ex = Check.Throws<UpdateRejectedException>(
                    () => ReleaseSignatureVerifier.ParseAndVerifyManifest(c.manifest, sig, signer.Trust(),
                        UpdateFixtures.Now, c.expectedTag, c.expectedVersion, c.current, c.expectedSize),
                    c.label);
                Check.Equal(c.code, ex.Code, "code for " + c.label);
            }

            string rawMissing = "{\"schema\":1,\"product\":\"led-beat\",\"version\":\"1.4.2\",\"tag\":\"v1.4.2\",\"architecture\":\"win-x64\",\"assetName\":\"LedBeat.exe\",\"size\":100000,\"issuedAt\":\"2026-12-01T00:00:00Z\"}";
            byte[] missing = Encoding.UTF8.GetBytes(rawMissing);
            var missingEx = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(missing, signer.Envelope(missing), signer.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "missing sha field");
            Check.Equal("manifest-malformed", missingEx.Code, "missing field code");

            string rawUnknown = rawMissing.Replace("\"issuedAt\":\"2026-12-01T00:00:00Z\"", "\"issuedAt\":\"2026-12-01T00:00:00Z\",\"sha256\":\"" + sha + "\",\"extra\":\"x\"");
            byte[] unknown = Encoding.UTF8.GetBytes(rawUnknown);
            var unknownEx = Check.Throws<UpdateRejectedException>(
                () => ReleaseSignatureVerifier.ParseAndVerifyManifest(unknown, signer.Envelope(unknown), signer.Trust(),
                    UpdateFixtures.Now, "v1.4.2", new Version(1, 4, 2), UpdateFixtures.Current, payload.Length),
                "unknown field");
            Check.Equal("manifest-malformed", unknownEx.Code, "unknown field code");
        });

        yield return ("CheckLatestAsync accepts valid signed release and verifies manifest", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, expected) = UpdateFixtures.SignedInfo(signer, payload);
            var handler = HandlerFor(manifest, sig, payload);
            string staging = TestPaths.NewTempDir("check");
            try
            {
                var opts = Options(signer, staging, handler);
                var info = UpdateChecker.CheckLatestAsync(opts).GetAwaiter().GetResult();
                Check.True(info != null, "update found");
                Check.Equal("v1.4.2", info.VersionTag, "tag");
                Check.Equal(new Version(1, 4, 2), info.Version, "version");
                Check.Equal(expected.Sha256, info.Sha256, "sha");
                Check.Equal(payload.Length, (int)info.DownloadSize, "size");
                Check.Equal("win-x64", info.Architecture, "arch");
                Check.Equal("LedBeat.exe", info.AssetName, "asset");
                Check.Equal(PayloadUrl(), info.DownloadUrl, "download url");
                Check.Equal($"https://github.com/{Repo}/releases/tag/v1.4.2", info.ReleaseUrl, "release url");
                Check.True(info.ManifestBytes != null && info.SignatureBytes != null, "manifest/sig attached");
                Check.False(handler.Requests.Contains(PayloadUrl()), "payload not downloaded during check");
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("CheckLatestAsync returns null when already up to date", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, _) = UpdateFixtures.SignedInfo(signer, payload);
            var handler = HandlerFor(manifest, sig, payload);
            string staging = TestPaths.NewTempDir("no-update");
            try
            {
                var opts = Options(signer, staging, handler);
                opts.CurrentVersionOverride = new Version(1, 4, 2);
                var info = UpdateChecker.CheckLatestAsync(opts).GetAwaiter().GetResult();
                Check.True(info == null, "no update");
                Check.False(handler.Requests.Contains(ManifestUrl()), "manifest not fetched when no update");
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("CheckLatestAsync returns null for unsigned release when current version is same or newer", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, _) = UpdateFixtures.SignedInfo(signer, payload);
            string json = ReleaseJson(manifest, sig, payload, includeManifest: false, includeSig: false);
            string staging = TestPaths.NewTempDir("unsigned-current");
            try
            {
                foreach (var current in new[] { new Version(1, 4, 2), new Version(1, 4, 3) })
                {
                    var handler = HandlerFor(manifest, sig, payload, releaseJson: json);
                    var opts = Options(signer, staging, handler);
                    opts.CurrentVersionOverride = current;
                    var info = UpdateChecker.CheckLatestAsync(opts).GetAwaiter().GetResult();
                    Check.True(info == null, "no update for current " + current);
                    Check.False(handler.Requests.Contains(ManifestUrl()), "manifest not fetched for current " + current);
                }
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("CheckLatestAsync rejects production trust store empty (SignPath pending)", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, _) = UpdateFixtures.SignedInfo(signer, payload);
            var handler = HandlerFor(manifest, sig, payload);
            string staging = TestPaths.NewTempDir("prod-trust");
            try
            {
                var opts = new UpdateOptions
                {
                    TrustStore = ReleaseTrustStore.Production,
                    StagingRoot = staging,
                    HttpHandler = handler,
                    CurrentVersionOverride = UpdateFixtures.Current,
                    Clock = () => UpdateFixtures.Now
                };
                var ex = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.CheckLatestAsync(opts).GetAwaiter().GetResult(), "production trust empty");
                Check.Equal("trust-unavailable", ex.Code, "code");
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("CheckLatestAsync rejects unsigned releases", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, _) = UpdateFixtures.SignedInfo(signer, payload);
            string staging = TestPaths.NewTempDir("unsigned");
            try
            {
                foreach (var (label, json) in new[]
                {
                    ("no manifest/sig assets", ReleaseJson(manifest, sig, payload, includeManifest: false, includeSig: false)),
                    ("no sig asset", ReleaseJson(manifest, sig, payload, includeSig: false)),
                    ("no manifest asset", ReleaseJson(manifest, sig, payload, includeManifest: false))
                })
                {
                    var handler = HandlerFor(manifest, sig, payload, releaseJson: json);
                    var opts = Options(signer, staging, handler);
                    var ex = Check.Throws<UpdateRejectedException>(
                        () => UpdateChecker.CheckLatestAsync(opts).GetAwaiter().GetResult(), label);
                    Check.Equal("unsigned", ex.Code, "code for " + label);
                }
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("CheckLatestAsync rejects draft/prerelease/invalid tag/duplicate/missing assets", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, _) = UpdateFixtures.SignedInfo(signer, payload);
            string staging = TestPaths.NewTempDir("release-meta");
            try
            {
                var cases = new (string label, string json, string code)[]
                {
                    ("draft", ReleaseJson(manifest, sig, payload, draft: true), "release-draft"),
                    ("prerelease", ReleaseJson(manifest, sig, payload, prerelease: true), "release-prerelease"),
                    ("tag invalid", ReleaseJson(manifest, sig, payload, tag: "v1.4.2-beta"), "tag-invalid"),
                    ("tag no v", ReleaseJson(manifest, sig, payload, tag: "1.4.2"), "tag-invalid"),
                    ("duplicate payload", ReleaseJson(manifest, sig, payload, duplicatePayload: true), "release-assets-duplicate"),
                    ("missing payload", ReleaseJson(manifest, sig, payload, includePayload: false), "asset-missing"),
                    ("http payload url", ReleaseJson(manifest, sig, payload, payloadUrlOverride: "http://github.com/joelhkbn/led-beat/releases/download/v1.4.2/LedBeat.exe"), "url-not-allowed"),
                    ("evil host payload url", ReleaseJson(manifest, sig, payload, payloadUrlOverride: "https://evil.example/LedBeat.exe"), "url-not-allowed"),
                    ("query payload url", ReleaseJson(manifest, sig, payload, payloadUrlOverride: PayloadUrl() + "?x=1"), "url-not-allowed"),
                    ("manifest evil url", ReleaseJson(manifest, sig, payload, manifestUrlOverride: "https://evil.example/m.json"), "url-not-allowed"),
                    ("sig evil url", ReleaseJson(manifest, sig, payload, sigUrlOverride: "https://evil.example/m.sig"), "url-not-allowed"),
                    ("manifest too big api size", ReleaseJson(manifest, sig, payload, manifestSizeOverride: 100_000), "size-invalid"),
                    ("sig too big api size", ReleaseJson(manifest, sig, payload, sigSizeOverride: 100_000), "size-invalid")
                };
                foreach (var c in cases)
                {
                    var handler = HandlerFor(manifest, sig, payload, releaseJson: c.json);
                    var opts = Options(signer, staging, handler);
                    var ex = Check.Throws<UpdateRejectedException>(
                        () => UpdateChecker.CheckLatestAsync(opts).GetAwaiter().GetResult(), c.label);
                    Check.Equal(c.code, ex.Code, "code for " + c.label);
                }
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("CheckLatestAsync rejects tampered/wrong signer and redirect abuse", () =>
        {
            using var signer = new SigningFixture();
            using var other = new SigningFixture("other");
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, _) = UpdateFixtures.SignedInfo(signer, payload);
            string staging = TestPaths.NewTempDir("redirects");
            try
            {
                // manifest served tampered (signature no longer matches)
                byte[] tampered = (byte[])manifest.Clone();
                tampered[0] = (byte)' ';
                var handlerTampered = HandlerFor(manifest, sig, payload,
                    manifestResponse: () => HttpResponseHelpers.Bytes(tampered));
                var tamperedEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.CheckLatestAsync(Options(signer, staging, handlerTampered)).GetAwaiter().GetResult(),
                    "tampered manifest over HTTP");
                Check.Equal("signature-invalid", tamperedEx.Code, "tampered code");

                // wrong signer key id
                byte[] otherSig = other.Envelope(manifest);
                var handlerWrong = HandlerFor(manifest, sig, payload,
                    sigResponse: () => HttpResponseHelpers.Bytes(otherSig));
                var wrongEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.CheckLatestAsync(Options(signer, staging, handlerWrong)).GetAwaiter().GetResult(),
                    "wrong signer");
                Check.Equal("signer-untrusted", wrongEx.Code, "wrong signer code");

                // API redirect
                var apiRedirect = new FakeHttpHandler();
                apiRedirect.Route(LatestApi, () => HttpResponseHelpers.Redirect("https://evil.example/release"));
                var apiEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.CheckLatestAsync(Options(signer, staging, apiRedirect)).GetAwaiter().GetResult(),
                    "api redirect");
                Check.Equal("redirect-not-allowed", apiEx.Code, "api redirect code");

                // manifest redirect to evil host
                var manifestEvil = new FakeHttpHandler();
                manifestEvil.Route(LatestApi, () => HttpResponseHelpers.Json(ReleaseJson(manifest, sig, payload)));
                manifestEvil.Route(ManifestUrl(), () => HttpResponseHelpers.Redirect("https://evil.example/m.json"));
                var evilEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.CheckLatestAsync(Options(signer, staging, manifestEvil)).GetAwaiter().GetResult(),
                    "manifest redirect evil");
                Check.Equal("redirect-not-allowed", evilEx.Code, "evil redirect code");

                // manifest redirect to allowed GitHub asset host works
                var allowedRedirect = new FakeHttpHandler();
                allowedRedirect.Route(LatestApi, () => HttpResponseHelpers.Json(ReleaseJson(manifest, sig, payload)));
                allowedRedirect.Route(ManifestUrl(), () => HttpResponseHelpers.Redirect("https://release-assets.githubusercontent.com/manifest"));
                allowedRedirect.Route("https://release-assets.githubusercontent.com/manifest", () => HttpResponseHelpers.Bytes(manifest));
                allowedRedirect.Route(SigUrl(), () => HttpResponseHelpers.Bytes(sig));
                var info = UpdateChecker.CheckLatestAsync(Options(signer, staging, allowedRedirect)).GetAwaiter().GetResult();
                Check.True(info != null, "allowed redirect accepted");

                // HTTP 404 release API
                var notFound = new FakeHttpHandler();
                notFound.Route(LatestApi, () => new HttpResponseMessage(HttpStatusCode.NotFound));
                var httpEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.CheckLatestAsync(Options(signer, staging, notFound)).GetAwaiter().GetResult(),
                    "404 API");
                Check.Equal("http-release-api", httpEx.Code, "http code");

                // oversized release JSON
                var huge = new FakeHttpHandler();
                huge.Route(LatestApi, () => HttpResponseHelpers.Bytes(new byte[300 * 1024]));
                var hugeEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.CheckLatestAsync(Options(signer, staging, huge)).GetAwaiter().GetResult(),
                    "oversized release JSON");
                Check.Equal("response-too-large", hugeEx.Code, "oversized JSON code");
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("DownloadAssetAsync stages verified payload with restricted ACL", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, info) = UpdateFixtures.SignedInfo(signer, payload);
            var handler = HandlerFor(manifest, sig, payload);
            string staging = TestPaths.NewTempDir("staging-ok");
            try
            {
                string dest = Path.Combine(staging, "LedBeat.new.exe");
                var progress = new SyncProgress();
                var opts = Options(signer, staging, handler);
                UpdateChecker.DownloadAssetAsync(info, dest, progress, opts).GetAwaiter().GetResult();
                Check.True(File.Exists(dest), "staged file exists");
                Check.True(File.ReadAllBytes(dest).SequenceEqual(payload), "payload bytes match");
                Check.True(UpdateChecker.VerifyDownloadedHash(dest, info.Sha256, info.DownloadSize), "hash verify helper");
                Check.False(UpdateChecker.VerifyDownloadedHash(dest, info.Sha256, info.DownloadSize + 1), "size verify helper");
                Check.True(progress.Values.Count > 0 && progress.Values.Last() >= 0.999, "progress reported");
                Check.False(Directory.EnumerateFiles(staging, "*.part.*").Any(), "temp part cleaned");
                var rules = new DirectoryInfo(staging).GetAccessControl()
                    .GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();
                var sid = OperatorIdentityStore.GetCurrentUserSid();
                var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                Check.Equal(2, rules.Length, "staging has two rules");
                Check.True(rules.Any(r => r.IdentityReference.Equals(sid) && r.FileSystemRights == FileSystemRights.FullControl), "current user full");
                Check.True(rules.Any(r => r.IdentityReference.Equals(system) && r.FileSystemRights == FileSystemRights.FullControl), "SYSTEM full");
                Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null))), "no AuthUsers");
                Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.WorldSid, null))), "no Everyone");
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("DownloadAssetAsync rejects hash mismatch, size mismatch, and forged info", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, info) = UpdateFixtures.SignedInfo(signer, payload);
            string staging = TestPaths.NewTempDir("staging-bad");
            try
            {
                byte[] tampered = (byte[])payload.Clone();
                tampered[100] ^= 0xFF;
                var hashHandler = HandlerFor(manifest, sig, payload,
                    payloadResponse: () => HttpResponseHelpers.Bytes(tampered));
                string dest = Path.Combine(staging, "LedBeat.new.exe");
                var hashEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.DownloadAssetAsync(info, dest, null, Options(signer, staging, hashHandler)).GetAwaiter().GetResult(),
                    "hash mismatch");
                Check.Equal("hash-mismatch", hashEx.Code, "hash code");
                Check.False(File.Exists(dest), "no destination on hash mismatch");
                Check.False(Directory.EnumerateFiles(staging, "*.part.*").Any(), "part cleaned on hash mismatch");

                byte[] shortPayload = payload.Take(1000).ToArray();
                var shortHandler = HandlerFor(manifest, sig, payload,
                    payloadResponse: () => HttpResponseHelpers.Bytes(shortPayload));
                var sizeEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.DownloadAssetAsync(info, dest, null, Options(signer, staging, shortHandler)).GetAwaiter().GetResult(),
                    "short payload");
                Check.Equal("size-mismatch", sizeEx.Code, "short size code");
                Check.False(File.Exists(dest), "no destination on size mismatch");

                var noSigInfo = new UpdateInfo
                {
                    VersionTag = info.VersionTag, Version = info.Version, DownloadUrl = info.DownloadUrl,
                    DownloadSize = info.DownloadSize, Sha256 = info.Sha256, AssetName = info.AssetName,
                    Architecture = info.Architecture, ManifestBytes = info.ManifestBytes, SignatureBytes = null
                };
                var unsignedEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.DownloadAssetAsync(noSigInfo, dest, null, Options(signer, staging, HandlerFor(manifest, sig, payload))).GetAwaiter().GetResult(),
                    "unsigned info");
                Check.Equal("unsigned", unsignedEx.Code, "unsigned info code");

                var prodOpts = new UpdateOptions
                {
                    TrustStore = ReleaseTrustStore.Production, StagingRoot = staging, HttpHandler = HandlerFor(manifest, sig, payload),
                    CurrentVersionOverride = UpdateFixtures.Current, Clock = () => UpdateFixtures.Now
                };
                var trustEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.DownloadAssetAsync(info, dest, null, prodOpts).GetAwaiter().GetResult(),
                    "production trust download");
                Check.Equal("trust-unavailable", trustEx.Code, "download trust code");

                var outsideEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.DownloadAssetAsync(info, Path.Combine(@"D:\Codex", "outside-" + Guid.NewGuid().ToString("N") + ".exe"),
                        null, Options(signer, staging, HandlerFor(manifest, sig, payload))).GetAwaiter().GetResult(),
                    "destination outside staging");
                Check.Equal("staging-invalid", outsideEx.Code, "outside staging code");

                var forged = new UpdateInfo
                {
                    VersionTag = info.VersionTag, Version = info.Version,
                    DownloadUrl = "https://evil.example/LedBeat.exe", DownloadSize = info.DownloadSize,
                    Sha256 = info.Sha256, AssetName = info.AssetName, Architecture = info.Architecture,
                    ManifestBytes = info.ManifestBytes, SignatureBytes = info.SignatureBytes
                };
                var urlEx = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.DownloadAssetAsync(forged, dest, null, Options(signer, staging, HandlerFor(manifest, sig, payload))).GetAwaiter().GetResult(),
                    "forged download url");
                Check.Equal("url-not-allowed", urlEx.Code, "forged url code");
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("DownloadAssetAsync rejects redirect to non-allowlisted host", () =>
        {
            using var signer = new SigningFixture();
            byte[] payload = UpdateFixtures.Payload();
            var (manifest, sig, info) = UpdateFixtures.SignedInfo(signer, payload);
            var handler = HandlerFor(manifest, sig, payload,
                payloadResponse: () => HttpResponseHelpers.Redirect("https://evil.example/payload"));
            string staging = TestPaths.NewTempDir("staging-redirect");
            try
            {
                string dest = Path.Combine(staging, "LedBeat.new.exe");
                var ex = Check.Throws<UpdateRejectedException>(
                    () => UpdateChecker.DownloadAssetAsync(info, dest, null, Options(signer, staging, handler)).GetAwaiter().GetResult(),
                    "payload redirect evil");
                Check.Equal("redirect-not-allowed", ex.Code, "redirect code");
                Check.False(File.Exists(dest), "no destination on redirect rejection");
            }
            finally { TestPaths.TryDelete(staging); }
        });

        yield return ("staging ACL builder restricts to SYSTEM and current user only", () =>
        {
            var sid = OperatorIdentityStore.GetCurrentUserSid();
            var security = UpdateStaging.BuildDirectorySecurity(sid);
            var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();
            Check.Equal(2, rules.Length, "two rules");
            Check.True(rules.Any(r => r.IdentityReference.Equals(sid) && r.FileSystemRights == FileSystemRights.FullControl), "current user full");
            Check.True(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null))), "SYSTEM full");
            Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null))), "no AuthUsers");
            foreach (var type in new[]
            {
                WellKnownSidType.WorldSid, WellKnownSidType.AuthenticatedUserSid,
                WellKnownSidType.BuiltinUsersSid, WellKnownSidType.BuiltinAdministratorsSid,
                WellKnownSidType.LocalSystemSid
            })
            {
                Check.Throws<UpdateRejectedException>(
                    () => UpdateStaging.BuildDirectorySecurity(new SecurityIdentifier(type, null)), "reject " + type);
            }
        });

        yield return ("apply-update script verifies hash, atomic replace, rollback, no temp launch", () =>
        {
            string hash = new string('a', 64);
            string script = UpdateChecker.BuildApplyUpdateScript(@"D:\Temp\LedBeat.new.exe", @"D:\Apps\LedBeat.exe", hash, 4242);
            Check.Contains("$expectedHash = '" + hash + "'", script, "expected hash embedded");
            Check.Contains("Get-FileHash -LiteralPath $temp -Algorithm SHA256", script, "script re-hashes staged temp");
            Check.Contains("[System.IO.File]::Replace($temp, $target, $backup, $true)", script, "atomic replace with backup");
            Check.Contains("Copy-Item -LiteralPath $backup -Destination $target -Force", script, "rollback restore");
            Check.Contains("Start-Process -FilePath $target", script, "relaunch target");
            Check.False(script.Contains("Start-Process -FilePath $newFile"), "no launch from temp newFile fallback");
            Check.Contains("Wait-Process -Id $pidToWait -Timeout 30", script, "waits for exiting process");

            string quoted = UpdateChecker.BuildApplyUpdateScript(@"D:\Temp\O'Brien\LedBeat.new.exe", @"D:\Apps\LedBeat.exe", hash, 42);
            Check.Contains("O''Brien", quoted, "PowerShell single-quote escaping");

            Check.Throws<UpdateRejectedException>(
                () => UpdateChecker.BuildApplyUpdateScript("a.exe", "b.exe", "not-a-hash", 1), "bad hash");
            Check.Throws<UpdateRejectedException>(
                () => UpdateChecker.BuildApplyUpdateScript("a.exe", "b.exe", hash, 0), "bad pid");
            Check.Throws<UpdateRejectedException>(
                () => UpdateChecker.BuildApplyUpdateScript("bad\npath.exe", "b.exe", hash, 1), "newline path");
            Check.Throws<UpdateRejectedException>(
                () => UpdateChecker.BuildApplyUpdateScript("bad\"path.exe", "b.exe", hash, 1), "quote path");
        });

        yield return ("LaunchSelfUpdate fails closed without valid hash/staging and never spawns on rejection", () =>
        {
            string staging = TestPaths.NewTempDir("launch");
            try
            {
                string staged = Path.Combine(staging, "LedBeat.new.exe");
                string target = Path.Combine(staging, "target.exe");
                File.WriteAllText(staged, "staged-bytes");
                File.WriteAllText(target, "target-bytes");
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(staged))).ToLowerInvariant();

                Check.False(UpdateChecker.LaunchSelfUpdate(staged, target, out string oldErr), "old overload fail closed");
                Check.True(oldErr != null && oldErr.Contains("Hash"), "old overload reason");

                Check.False(UpdateChecker.LaunchSelfUpdate(staged, target, "bad-hash", out string badHashErr), "bad hash rejected");
                Check.True(badHashErr != null && badHashErr.Contains("Hash"), "bad hash reason");

                string wrongHash = new string('0', 64);
                Check.False(UpdateChecker.LaunchSelfUpdate(staged, target, wrongHash, out string mismatchErr,
                    new UpdateOptions { StagingRoot = staging }), "hash mismatch rejected");
                Check.True(mismatchErr != null, "mismatch reason");

                string outside = Path.Combine(TestPaths.NewTempDir("launch-outside"), "LedBeat.new.exe");
                try
                {
                    File.WriteAllText(outside, "staged-bytes");
                    Check.False(UpdateChecker.LaunchSelfUpdate(outside, target, hash, out string outsideErr,
                        new UpdateOptions { StagingRoot = staging }), "outside staging rejected");
                    Check.True(outsideErr != null && outsideErr.Contains("staging"), "outside staging reason");
                }
                finally { TestPaths.TryDelete(Path.GetDirectoryName(outside)); }

                Check.False(UpdateChecker.LaunchSelfUpdate(Path.Combine(staging, "missing.exe"), target, hash, out string missingErr,
                    new UpdateOptions { StagingRoot = staging }), "missing file rejected");
                Check.True(missingErr != null, "missing file reason");
                Check.False(File.Exists(Path.Combine(staging, "apply-update.ps1")), "no script written on rejected launch");
            }
            finally { TestPaths.TryDelete(staging); }
        });
    }

    private static byte[] Signed(SigningFixture signer, byte[] manifest)
    {
        // Signature is generated per test from the raw manifest bytes; return raw manifest only.
        return manifest;
    }

    private sealed class SyncProgress : IProgress<double>
    {
        public readonly List<double> Values = new();
        public void Report(double value) => Values.Add(value);
    }
}
