using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using LedBeat.Ec;
using LedBeat.Update;

namespace LedBeat.SecurityTests;

public static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new Exception("ASSERT TRUE FAILED: " + message);
    }

    public static void False(bool condition, string message)
    {
        if (condition) throw new Exception("ASSERT FALSE FAILED: " + message);
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"ASSERT EQUAL FAILED: {message} (expected={expected}, actual={actual})");
    }

    public static void Contains(string needle, string haystack, string message)
    {
        if (haystack == null || !haystack.Contains(needle, StringComparison.Ordinal))
            throw new Exception($"ASSERT CONTAINS FAILED: {message} (needle={needle}, haystack={haystack})");
    }

    public static T Throws<T>(Action action, string message) where T : Exception
    {
        try
        {
            action();
        }
        catch (T ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new Exception($"ASSERT THROWS FAILED: {message} (expected {typeof(T).Name}, got {ex.GetType().Name}: {ex.Message})");
        }
        throw new Exception($"ASSERT THROWS FAILED: {message} (no exception)");
    }

    public static async Task<T> ThrowsAsync<T>(Func<Task> action, string message) where T : Exception
    {
        try
        {
            await action();
        }
        catch (T ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new Exception($"ASSERT THROWS FAILED: {message} (expected {typeof(T).Name}, got {ex.GetType().Name}: {ex.Message})");
        }
        throw new Exception($"ASSERT THROWS FAILED: {message} (no exception)");
    }
}

public static class TestPaths
{
    public static readonly string BaseTemp = @"D:\Codex\led-security-tests";

    public static string NewTempDir(string label)
    {
        Directory.CreateDirectory(BaseTemp);
        string dir = Path.Combine(BaseTemp, label + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void TryDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
                }
                Directory.Delete(dir, true);
            }
        }
        catch { }
    }

    public static string NewTestPipeName() => "LedBeat.Test." + Guid.NewGuid().ToString("N");
}

public sealed class MockBoardProvider : IBoardIdentityProvider
{
    public BoardIdentity Board { get; set; }
    public Exception Error { get; set; }
    public int Reads { get; private set; }

    public MockBoardProvider(BoardIdentity board = null)
    {
        Board = board ?? new BoardIdentity
        {
            BoardManufacturer = "IP3",
            BoardProduct = "ARN39-140H-YD",
            SystemManufacturer = "ADVAN",
            SystemProduct = "Work Plus 1701"
        };
    }

    public BoardIdentity ReadBoardIdentity()
    {
        Reads++;
        if (Error != null) throw Error;
        return Board;
    }
}

public sealed class MockEcTransport : IEcTransport
{
    public byte Slot0Id1 = 0x55;
    public byte Slot0Id2 = 0x70;
    public byte Slot0Ver = 0x02;
    public byte Slot1Id1 = 0xFF;
    public byte Slot1Id2 = 0xFF;
    public byte Slot1Ver = 0xFF;
    public readonly Dictionary<ushort, byte> Regs = new()
    {
        [LedController.RegKblt] = 0x05,
        [LedController.RegGpcra1] = 0x40,
        [LedController.RegDcr1] = 0x50,
        [LedController.RegCtr0] = 0xB8,
        [LedController.RegZtier] = 0x02
    };
    public int CurrentSlot = -1;
    public int SelectCalls;
    public readonly List<string> Calls = new();
    public readonly List<(ushort addr, byte value)> Writes = new();
    public readonly List<ushort> Reads = new();
    public int FailAtWriteNumber = -1;
    public ushort? FailWriteAddrOnce;
    private int _writeAttempts;
    public bool Disposed;

    public void SelectSlot(int slot)
    {
        SelectCalls++;
        CurrentSlot = slot;
        Calls.Add("Select:" + slot);
    }

    public byte ReadAbs(ushort addr)
    {
        Calls.Add($"Read:0x{addr:X4}");
        Reads.Add(addr);
        if (addr == LedController.RegChipId1)
            return CurrentSlot == 0 ? Slot0Id1 : Slot1Id1;
        if (addr == LedController.RegChipId2)
            return CurrentSlot == 0 ? Slot0Id2 : Slot1Id2;
        if (addr == LedController.RegChipVer)
            return CurrentSlot == 0 ? Slot0Ver : Slot1Ver;
        return Regs.TryGetValue(addr, out byte v) ? v : (byte)0;
    }

    public void WriteAbs(ushort addr, byte value)
    {
        _writeAttempts++;
        Calls.Add($"Write:0x{addr:X4}=0x{value:X2}");
        if (FailAtWriteNumber == _writeAttempts) throw new EcException("simulasi kegagalan tulis EC");
        if (FailWriteAddrOnce.HasValue && FailWriteAddrOnce.Value == addr)
        {
            FailWriteAddrOnce = null;
            throw new EcException("simulasi kegagalan tulis EC (sekali)");
        }
        Writes.Add((addr, value));
        Regs[addr] = value;
    }

    public void Dispose() => Disposed = true;
}

public sealed class MockController : ILedController
{
    public int Slot => 0;
    public byte ChipId1 => 0x55;
    public byte ChipId2 => 0x70;
    public byte ChipRevision => 0x02;
    public string Info => "ITE IT5570E rev 0x02 (port 0x4E)";
    public bool Controlling { get; private set; }
    public readonly List<string> Calls = new();
    public readonly List<byte> Duties = new();
    public int BeginCount;
    public int EndCount;
    public int RecoverCount;
    public int DisposeCount;
    public int TestCount;
    public Exception RecoverError;
    public Exception EndError;
    public Exception BeginError;
    public Exception TestError;
    public int DelayTestMs;

    public void BeginControl()
    {
        Calls.Add("Begin");
        if (BeginError != null) throw BeginError;
        BeginCount++;
        Controlling = true;
    }

    public void SetDutyPwm(byte duty)
    {
        Calls.Add("Duty:" + duty);
        Duties.Add(duty);
        if (!Controlling) throw new EcException("DUTY tanpa kontrol");
    }

    public void ForceDuty(byte duty)
    {
        Calls.Add("Force:" + duty);
        Duties.Add(duty);
        if (!Controlling) throw new EcException("FORCE tanpa kontrol");
    }

    public void SetOff()
    {
        Calls.Add("Off");
        if (!Controlling) throw new EcException("OFF tanpa kontrol");
    }

    public void EndControl()
    {
        Calls.Add("End");
        EndCount++;
        if (EndError != null) throw EndError;
        Controlling = false;
    }

    public void RunTestPattern(Action<string> log)
    {
        Calls.Add("Test");
        TestCount++;
        if (TestError != null) throw TestError;
        log?.Invoke("Off   : DCR1=0x00");
        log?.Invoke("Dipulihkan: GPCRA1=0x40 DCR1=0x50");
        if (DelayTestMs > 0) Thread.Sleep(DelayTestMs);
    }

    public void RecoverBaselineIfNeeded()
    {
        Calls.Add("Recover");
        RecoverCount++;
        if (RecoverError != null) throw RecoverError;
    }

    public LedSnapshot ReadSnapshot() => new()
    {
        Kblt = 0x05, Gpcra1 = 0x40, Dcr1 = 0x50, Ctr0 = 0xB8, Ztier = 0x02
    };

    public void Dispose()
    {
        Calls.Add("Dispose");
        DisposeCount++;
    }
}

public sealed class FakeAuthorizer : IPipeClientAuthorizer
{
    public bool Allow { get; set; } = true;
    public string Reason { get; set; } = "fake deny";
    public int Calls;

    public PipeAuthorizationResult Authorize(NamedPipeServerStream server)
    {
        Calls++;
        return new PipeAuthorizationResult { Allowed = Allow, Reason = Allow ? "" : Reason };
    }
}

public sealed class HostFixture : IDisposable
{
    public EcServiceHost Host { get; private set; }
    public string PipeName { get; private set; }
    public MockController Controller { get; }
    public List<string> Logs { get; } = new();
    public EcServiceHostOptions Options { get; }

    public HostFixture(EcServiceHostOptions options = null, MockController controller = null)
    {
        Controller = controller ?? new MockController();
        PipeName = TestPaths.NewTestPipeName();
        Options = options ?? new EcServiceHostOptions();
        Options.PipeName = PipeName;
        Options.OperatorSid ??= OperatorIdentityStore.GetCurrentUserSid();
        Options.ControllerFactory = () => Controller;
        Options.Authorizer ??= new FakeAuthorizer { Allow = true };
        Options.Log = msg => { lock (Logs) Logs.Add(msg); };
        Host = new EcServiceHost(Options);
        Host.Start();
    }

    public void Dispose()
    {
        try { Host.Dispose(); } catch { }
    }
}

public sealed class PipeTestClient : IDisposable
{
    private readonly NamedPipeClientStream _pipe;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;

    private PipeTestClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
        _reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true);
        _writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true, NewLine = "\n" };
    }

    public static PipeTestClient Connect(string pipeName, int timeoutMs = 2500)
    {
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None,
            TokenImpersonationLevel.Identification);
        pipe.Connect(timeoutMs);
        return new PipeTestClient(pipe);
    }

    public void WriteRaw(string text)
    {
        _writer.Write(text);
        _writer.Flush();
    }

    public void WriteLine(string line)
    {
        _writer.WriteLine(line);
        _writer.Flush();
    }

    public async Task<string> ReadLineAsync(int timeoutMs = 2500)
    {
        return await _reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(timeoutMs));
    }

    public string SendLine(string line, int timeoutMs = 2500)
    {
        WriteLine(line);
        return ReadLineAsync(timeoutMs).GetAwaiter().GetResult();
    }

    public bool TryReadClosed(int timeoutMs = 1000)
    {
        try
        {
            string line = ReadLineAsync(timeoutMs).GetAwaiter().GetResult();
            return line == null;
        }
        catch (TimeoutException) { return false; }
        catch (IOException) { return true; }
        catch (ObjectDisposedException) { return true; }
    }

    public void Dispose()
    {
        try { _writer.Dispose(); } catch { }
        try { _reader.Dispose(); } catch { }
        try { _pipe.Dispose(); } catch { }
    }
}

internal sealed class AllowAllTestVerifier : IPipeServerTrustVerifier
{
    private readonly Func<long> _clockMs;
    public int VerifyCalls;
    public int RevalidateCalls;

    public AllowAllTestVerifier(Func<long> clockMs = null)
    {
        _clockMs = clockMs ?? (() => Environment.TickCount64);
    }

    public TrustedPipeServer VerifyConnected(SafePipeHandle pipeHandle)
    {
        VerifyCalls++;
        return NewTrust();
    }

    public TrustedPipeServer Revalidate(SafePipeHandle pipeHandle, TrustedPipeServer previous)
    {
        RevalidateCalls++;
        return NewTrust();
    }

    private TrustedPipeServer NewTrust()
    {
        long now = _clockMs();
        return new TrustedPipeServer
        {
            ProcessId = 4242,
            ProcessCreationTime = 111,
            ExecutablePath = TrustTestData.ExpectedExe,
            VerifiedAtMs = now,
            LeaseExpiresAtMs = now + 60_000
        };
    }
}

internal sealed class MutableEvidenceSource : IPipeServerEvidenceSource
{
    public Func<PipeServerEvidence> Factory { get; set; }
    public Exception Error { get; set; }
    public int Captures;

    public PipeServerEvidence Capture(SafePipeHandle pipeHandle, PipeServerTrustPolicy policy)
    {
        Captures++;
        if (Error != null) throw Error;
        return Factory != null ? Factory() : TrustTestData.ValidEvidence();
    }
}

internal static class TrustTestData
{
    public const string ExpectedExe = @"C:\ProgramData\LedBeat\LedBeatService.exe";
    public const string ExpectedServiceName = "LedBeatEcService";

    public static PipeServerTrustPolicy Policy(Func<long> clock = null, TimeSpan? lease = null)
        => new()
        {
            ServiceName = ExpectedServiceName,
            ExpectedExecutablePath = ExpectedExe,
            VerificationLease = lease ?? TimeSpan.FromSeconds(5),
            ClockMs = clock ?? (() => Environment.TickCount64)
        };

    public static PipeServerEvidence ValidEvidence(int pid = 4242, long creationTime = 111,
        string startName = "LocalSystem", string imagePath = ExpectedExe,
        string binaryPath = null, uint state = 0x4, uint type = 0x10, bool alive = true,
        uint sessionId = 0, bool idMatches = true)
        => new()
        {
            PipePidAvailable = true,
            PipeServerPid = pid,
            ServiceState = state,
            ServiceType = type,
            ServicePid = pid,
            ServiceBinaryPath = binaryPath ?? ("\"" + ExpectedExe + "\" --service"),
            ServiceStartName = startName,
            ProcessQueryAvailable = true,
            ProcessIdMatches = idMatches,
            ProcessAlive = alive,
            ProcessCreationTime = creationTime,
            ProcessSessionId = sessionId,
            ProcessImagePath = imagePath
        };
}

public sealed class RawPipeServer : IDisposable
{
    private readonly NamedPipeServerStream _server;
    public string PipeName { get; }
    public readonly List<string> Lines = new();
    public int BytesReceived;
    public Task Completion { get; }
    public Exception ServerError { get; private set; }

    public RawPipeServer(Func<string, string> responder = null, string banner = null)
    {
        PipeName = TestPaths.NewTestPipeName();
        _server = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        Completion = Task.Run(async () =>
        {
            try
            {
                await _server.WaitForConnectionAsync().ConfigureAwait(false);
                if (banner != null)
                {
                    byte[] b = Encoding.UTF8.GetBytes(banner);
                    await _server.WriteAsync(b, 0, b.Length).ConfigureAwait(false);
                    await _server.FlushAsync().ConfigureAwait(false);
                }
                var buffer = new byte[1024];
                var sb = new StringBuilder();
                while (true)
                {
                    int read;
                    try { read = await _server.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false); }
                    catch (IOException) { break; }
                    catch (ObjectDisposedException) { break; }
                    if (read == 0) break;
                    Interlocked.Add(ref BytesReceived, read);
                    for (int i = 0; i < read; i++)
                    {
                        char c = (char)buffer[i];
                        if (c == '\n')
                        {
                            string line = sb.ToString().TrimEnd('\r');
                            sb.Clear();
                            lock (Lines) Lines.Add(line);
                            if (responder != null)
                            {
                                string resp = responder(line);
                                if (resp != null)
                                {
                                    byte[] outBytes = Encoding.UTF8.GetBytes(resp + "\n");
                                    try
                                    {
                                        await _server.WriteAsync(outBytes, 0, outBytes.Length).ConfigureAwait(false);
                                        await _server.FlushAsync().ConfigureAwait(false);
                                    }
                                    catch { }
                                }
                            }
                        }
                        else
                        {
                            sb.Append(c);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ServerError = ex;
            }
        });
    }

    public bool WaitForCompletion(int timeoutMs = 2500)
    {
        try { return Completion.Wait(timeoutMs); }
        catch { return false; }
    }

    public int LineCount
    {
        get { lock (Lines) return Lines.Count; }
    }

    public string[] SnapshotLines()
    {
        lock (Lines) return Lines.ToArray();
    }

    public void Dispose()
    {
        try { _server.Dispose(); } catch { }
        try { Completion.Wait(1000); } catch { }
    }
}

public sealed class SigningFixture : IDisposable
{
    public ECDsa Key { get; }
    public string KeyId { get; }
    public ReleasePublicKey PublicKey { get; }

    public SigningFixture(string keyId = "fixture-key-1", DateTimeOffset? notBefore = null, DateTimeOffset? notAfter = null)
    {
        KeyId = keyId;
        Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        PublicKey = new ReleasePublicKey
        {
            KeyId = keyId,
            PublicKeySpkiBase64 = Convert.ToBase64String(Key.ExportSubjectPublicKeyInfo()),
            NotBefore = notBefore ?? DateTimeOffset.MinValue,
            NotAfter = notAfter ?? DateTimeOffset.MaxValue
        };
    }

    public byte[] Sign(byte[] data)
        => Key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

    public byte[] Envelope(byte[] data, string keyId = null, string alg = "ES256", byte[] signature = null)
    {
        byte[] sig = signature ?? Sign(data);
        string json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["keyId"] = keyId ?? KeyId,
            ["alg"] = alg,
            ["signature"] = Convert.ToBase64String(sig)
        });
        return Encoding.UTF8.GetBytes(json);
    }

    public ReleaseTrustStore Trust(params string[] revoked)
        => new() { Keys = new[] { PublicKey }, RevokedKeyIds = revoked };

    public void Dispose() => Key.Dispose();
}

public static class UpdateFixtures
{
    public static readonly DateTimeOffset Now = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    public static readonly Version Current = new(1, 4, 1);

    public static byte[] Payload(int size = 100_000, byte seed = 7)
    {
        var data = new byte[size];
        new Random(seed).NextBytes(data);
        return data;
    }

    public static string Sha256Hex(byte[] data)
        => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static byte[] Manifest(string sha256, long size, string version = "1.4.2", string tag = "v1.4.2",
        string product = "led-beat", string arch = "win-x64", string assetName = "LedBeat.exe",
        string issuedAt = "2026-12-01T00:00:00Z")
    {
        string json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["schema"] = 1,
            ["product"] = product,
            ["version"] = version,
            ["tag"] = tag,
            ["architecture"] = arch,
            ["assetName"] = assetName,
            ["sha256"] = sha256,
            ["size"] = size,
            ["issuedAt"] = issuedAt
        });
        return Encoding.UTF8.GetBytes(json);
    }

    public static (byte[] manifest, byte[] sig, UpdateInfo info) SignedInfo(SigningFixture signer, byte[] payload = null,
        string version = "1.4.2", string tag = "v1.4.2", string shaOverride = null, long? sizeOverride = null)
    {
        payload ??= Payload();
        string sha = shaOverride ?? Sha256Hex(payload);
        long size = sizeOverride ?? payload.Length;
        byte[] manifest = Manifest(sha, size, version, tag);
        byte[] sig = signer.Envelope(manifest);
        var info = new UpdateInfo
        {
            VersionTag = tag,
            Version = ReleaseSignatureVerifier.ParseStrictVersion(tag),
            ReleaseName = "Fixture " + tag,
            ReleaseUrl = $"https://github.com/joelhkbn/led-beat/releases/tag/{tag}",
            DownloadUrl = $"https://github.com/joelhkbn/led-beat/releases/download/{tag}/LedBeat.exe",
            DownloadSize = size,
            Body = "fixture",
            Architecture = "win-x64",
            AssetName = "LedBeat.exe",
            Sha256 = sha,
            ManifestBytes = manifest,
            SignatureBytes = sig
        };
        return (manifest, sig, info);
    }

    public static UpdateOptions Options(SigningFixture signer, string stagingRoot, HttpMessageHandler handler = null,
        ReleaseTrustStore trust = null, Version current = null)
        => new()
        {
            TrustStore = trust ?? signer.Trust(),
            StagingRoot = stagingRoot,
            HttpHandler = handler,
            CurrentVersionOverride = current ?? Current,
            Clock = () => Now
        };
}

public sealed class FakeHttpHandler : HttpMessageHandler
{
    public readonly Dictionary<string, Func<HttpResponseMessage>> Routes = new(StringComparer.Ordinal);
    public readonly List<string> Requests = new();
    public Func<HttpRequestMessage, HttpResponseMessage> Fallback;

    public void Route(string url, Func<HttpResponseMessage> response)
    {
        Routes[url] = response;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string url = request.RequestUri?.ToString() ?? "";
        Requests.Add(url);
        if (Routes.TryGetValue(url, out var factory)) return Task.FromResult(factory());
        if (Fallback != null) return Task.FromResult(Fallback(request));
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

public static class HttpResponseHelpers
{
    public static HttpResponseMessage Bytes(byte[] data, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new ByteArrayContent(data) };

    public static HttpResponseMessage Json(string json)
        => Bytes(Encoding.UTF8.GetBytes(json));

    public static HttpResponseMessage Redirect(string location, HttpStatusCode status = HttpStatusCode.Found)
    {
        var resp = new HttpResponseMessage(status);
        resp.Headers.Location = new Uri(location, UriKind.Absolute);
        return resp;
    }
}
