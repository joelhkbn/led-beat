using System.IO.Pipes;
using LedBeat.Ec;
using Microsoft.Win32.SafeHandles;

namespace LedBeat.SecurityTests;

public static class PipeTrustTests
{
    private static readonly Func<string, string> EchoResponder = line => line switch
    {
        "PING" => "PONG",
        "INFO" => "OK|85|112|2|0|ITE IT5570E rev 0x02 (port 0x4E)",
        "SNAP" => "OK|5|64|80|184|2",
        "BEGIN" => "OK",
        "END" => "OK",
        "DUTY|10" => "OK",
        "FORCE|10" => "OK",
        "OFF" => "OK",
        _ => "ERR|Perintah tidak dikenal."
    };

    private static void AssertRejectedBeforeBytes(PipeServerEvidence evidence, string expectedCode, string label,
        Exception evidenceError = null, string banner = null)
    {
        using var server = new RawPipeServer(banner: banner);
        var source = new MutableEvidenceSource
        {
            Factory = () => evidence,
            Error = evidenceError
        };
        var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(), source);
        var ex = Check.Throws<PipeServerTrustException>(
            () => PipeEcClient.ConnectToPipeForTests(server.PipeName, 1500, verifier), label);
        Check.Equal(expectedCode, ex.ReasonCode, label + " reason code");
        Check.True(!string.IsNullOrWhiteSpace(ex.Message), label + " has user-friendly message");
        Check.True(server.WaitForCompletion(2000), label + " raw server completed");
        Check.Equal(0, server.BytesReceived, label + " must not send any command bytes");
        Check.Equal(0, server.LineCount, label + " must not send any command line");
    }

    private sealed class SequenceVerifier : IPipeServerTrustVerifier
    {
        private readonly Func<long> _clockMs;
        public Func<int, TrustedPipeServer> OnRevalidate { get; set; }
        public int VerifyCalls;
        public int RevalidateCalls;

        public SequenceVerifier(Func<long> clockMs = null)
        {
            _clockMs = clockMs ?? (() => 1000);
        }

        public TrustedPipeServer VerifyConnected(SafePipeHandle pipeHandle)
        {
            VerifyCalls++;
            return MakeTrust(_clockMs());
        }

        public TrustedPipeServer Revalidate(SafePipeHandle pipeHandle, TrustedPipeServer previous)
        {
            RevalidateCalls++;
            if (OnRevalidate != null) return OnRevalidate(RevalidateCalls);
            return MakeTrust(_clockMs());
        }

        private static TrustedPipeServer MakeTrust(long now) => new()
        {
            ProcessId = 4242,
            ProcessCreationTime = 111,
            ExecutablePath = TrustTestData.ExpectedExe,
            VerifiedAtMs = now,
            LeaseExpiresAtMs = now + 60_000
        };
    }

    public static IEnumerable<(string Name, Action Run)> All()
    {
        yield return ("pipe trust accepts trusted expected server fixture", () =>
        {
            using var server = new RawPipeServer(EchoResponder);
            var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
            var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(), source);
            using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier);
            Check.True(client != null, "trusted fixture connected");
            Check.True(source.Captures >= 1, "evidence captured during connect");
            Check.True(client.Ping(), "PING after trust verification");
            var info = client.QueryInfo();
            Check.Equal((byte)0x55, info.ChipId1, "INFO after trust verification");
            Check.Equal(2, server.LineCount, "PING and INFO reached trusted server");
        });

        yield return ("pipe trust rejects correct pipe name with different service/process PID before bytes", () =>
        {
            var ev = TrustTestData.ValidEvidence(pid: 4242);
            var forged = new PipeServerEvidence
            {
                PipePidAvailable = ev.PipePidAvailable,
                PipeServerPid = ev.PipeServerPid,
                ServiceState = ev.ServiceState,
                ServiceType = ev.ServiceType,
                ServicePid = 9999,
                ServiceBinaryPath = ev.ServiceBinaryPath,
                ServiceStartName = ev.ServiceStartName,
                ProcessQueryAvailable = ev.ProcessQueryAvailable,
                ProcessIdMatches = ev.ProcessIdMatches,
                ProcessAlive = ev.ProcessAlive,
                ProcessCreationTime = ev.ProcessCreationTime,
                ProcessSessionId = ev.ProcessSessionId,
                ProcessImagePath = ev.ProcessImagePath
            };
            AssertRejectedBeforeBytes(forged, "service-pid-mismatch",
                "correct pipe name but different process PID", banner: "PONG\n");
        });

        yield return ("pipe trust rejects untrusted service principal before bytes", () =>
        {
            foreach (string principal in new[] { @"NT AUTHORITY\LocalService", @"NT AUTHORITY\NetworkService", @".\attacker", "SYSTEM" })
            {
                AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(startName: principal),
                    "service-principal-untrusted", "principal " + principal, banner: "PONG\n");
            }
        });

        yield return ("pipe trust rejects untrusted executable path/args before bytes", () =>
        {
            var cases = new (string label, string binary)[]
            {
                ("wrong path", "\"C:\\Temp\\LedBeatService.exe\" --service"),
                ("unquoted path", TrustTestData.ExpectedExe + " --service"),
                ("extra args", "\"" + TrustTestData.ExpectedExe + "\" --service --debug"),
                ("missing args", "\"" + TrustTestData.ExpectedExe + "\""),
                ("quote injection", "\"" + TrustTestData.ExpectedExe + "\" --service\"")
            };
            foreach (var (label, binary) in cases)
            {
                AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(binaryPath: binary),
                    "service-binary-untrusted", label, banner: "PONG\n");
            }
        });

        yield return ("pipe trust rejects mismatched process identity/state before bytes", () =>
        {
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(imagePath: @"C:\Temp\evil.exe"),
                "process-image-untrusted", "wrong process image", banner: "PONG\n");
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(sessionId: 1),
                "process-session-untrusted", "interactive session", banner: "PONG\n");
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(idMatches: false),
                "process-identity-mismatch", "process ID mismatch", banner: "PONG\n");
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(alive: false),
                "process-not-alive", "dead process", banner: "PONG\n");
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(state: 1),
                "service-not-running", "stopped service", banner: "PONG\n");
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(type: 0x110),
                "service-type-untrusted", "interactive service type", banner: "PONG\n");
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(creationTime: 0),
                "process-creation-missing", "missing creation time", banner: "PONG\n");
        });

        yield return ("pipe trust rejects unavailable evidence and permission denial before bytes", () =>
        {
            AssertRejectedBeforeBytes(TrustTestData.ValidEvidence(), "evidence-unavailable",
                "evidence source throws", evidenceError: new InvalidOperationException("probe unavailable"));
            AssertRejectedBeforeBytes(null, "evidence-unavailable", "null evidence");

            AssertRejectedBeforeBytes(new PipeServerEvidence { ErrorCode = "pipe-pid-unavailable" },
                "pipe-pid-unavailable", "pipe PID unavailable");
            AssertRejectedBeforeBytes(new PipeServerEvidence { PipePidAvailable = true, PipeServerPid = 4242, ServiceErrorCode = "scm-unavailable" },
                "scm-unavailable", "SCM unavailable");
            AssertRejectedBeforeBytes(new PipeServerEvidence { PipePidAvailable = true, PipeServerPid = 4242, ServiceErrorCode = "scm-access-denied" },
                "scm-access-denied", "SCM access denied");
            AssertRejectedBeforeBytes(new PipeServerEvidence { PipePidAvailable = true, PipeServerPid = 4242, ServiceErrorCode = "service-not-found" },
                "service-not-found", "service not found");
            AssertRejectedBeforeBytes(new PipeServerEvidence { PipePidAvailable = true, PipeServerPid = 4242, ServiceErrorCode = "service-status-failed" },
                "service-status-failed", "service status failed");
            AssertRejectedBeforeBytes(new PipeServerEvidence { PipePidAvailable = true, PipeServerPid = 4242, ServiceErrorCode = "service-config-failed" },
                "service-config-failed", "service config failed");
            AssertRejectedBeforeBytes(new PipeServerEvidence
            {
                PipePidAvailable = true, PipeServerPid = 4242,
                ServiceState = 4, ServiceType = 0x10, ServicePid = 4242,
                ServiceBinaryPath = "\"" + TrustTestData.ExpectedExe + "\" --service",
                ServiceStartName = "LocalSystem",
                ProcessErrorCode = "process-access-denied"
            }, "process-access-denied", "process access denied");
            AssertRejectedBeforeBytes(new PipeServerEvidence
            {
                PipePidAvailable = true, PipeServerPid = 4242,
                ServiceState = 4, ServiceType = 0x10, ServicePid = 4242,
                ServiceBinaryPath = "\"" + TrustTestData.ExpectedExe + "\" --service",
                ServiceStartName = "LocalSystem",
                ProcessErrorCode = "process-missing"
            }, "process-missing", "process missing");
        });

        yield return ("pipe trust changed after connect fails closed before next command bytes", () =>
        {
            using var server = new RawPipeServer(EchoResponder);
            var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
            var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(), source);
            using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier);
            Check.True(client.Ping(), "first command trusted");
            int bytesAfterFirst = server.BytesReceived;
            Check.Equal(5, bytesAfterFirst, "only PING bytes sent");

            source.Factory = () => TrustTestData.ValidEvidence(startName: @"NT AUTHORITY\LocalService");
            var ex = Check.Throws<PipeServerTrustException>(() => client.QueryInfo(), "trust changed before second command");
            Check.Equal("service-principal-untrusted", ex.ReasonCode, "trust change code");
            Check.True(server.WaitForCompletion(2000), "raw server sees close");
            Check.Equal(bytesAfterFirst, server.BytesReceived, "no bytes for rejected second command");
            Check.Equal(1, server.LineCount, "only first command reached server");

            var faulted = Check.Throws<PipeServerTrustException>(() => client.BeginControl(), "trust-faulted client stays closed");
            Check.Equal("trust-faulted", faulted.ReasonCode, "faulted code");
            Check.Equal(1, server.LineCount, "no commands after trust fault");
        });

        yield return ("pipe trust detects PID reuse and process death after connect before next command", () =>
        {
            foreach (var (label, mutate, expectedCode) in new (string, Func<PipeServerEvidence>, string)[]
            {
                ("PID reused creation time", () => TrustTestData.ValidEvidence(creationTime: 222), "server-identity-changed"),
                ("process dead", () => TrustTestData.ValidEvidence(alive: false), "process-not-alive"),
                ("process gone", () => new PipeServerEvidence
                {
                    PipePidAvailable = true, PipeServerPid = 4242,
                    ServiceState = 4, ServiceType = 0x10, ServicePid = 4242,
                    ServiceBinaryPath = "\"" + TrustTestData.ExpectedExe + "\" --service",
                    ServiceStartName = "LocalSystem",
                    ProcessErrorCode = "process-missing"
                }, "process-missing"),
                ("service PID changed", () =>
                {
                    var v = TrustTestData.ValidEvidence();
                    return new PipeServerEvidence
                    {
                        PipePidAvailable = v.PipePidAvailable, PipeServerPid = v.PipeServerPid,
                        ServiceState = v.ServiceState, ServiceType = v.ServiceType, ServicePid = 5555,
                        ServiceBinaryPath = v.ServiceBinaryPath, ServiceStartName = v.ServiceStartName,
                        ProcessQueryAvailable = v.ProcessQueryAvailable, ProcessIdMatches = v.ProcessIdMatches,
                        ProcessAlive = v.ProcessAlive, ProcessCreationTime = v.ProcessCreationTime,
                        ProcessSessionId = v.ProcessSessionId, ProcessImagePath = v.ProcessImagePath
                    };
                }, "service-pid-mismatch"),
                ("SCM becomes unavailable", () => new PipeServerEvidence
                {
                    PipePidAvailable = true, PipeServerPid = 4242, ServiceErrorCode = "scm-unavailable"
                }, "scm-unavailable")
            })
            {
                using var server = new RawPipeServer(EchoResponder);
                var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
                var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(), source);
                using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier);
                Check.True(client.Ping(), label + ": first command");
                int bytesAfterFirst = server.BytesReceived;
                source.Factory = mutate;
                var ex = Check.Throws<PipeServerTrustException>(() => client.QueryInfo(), label);
                Check.Equal(expectedCode, ex.ReasonCode, label + " code");
                Check.True(server.WaitForCompletion(2000), label + " server completed");
                Check.Equal(bytesAfterFirst, server.BytesReceived, label + " no bytes for rejected command");
                Check.Equal(1, server.LineCount, label + " only first command");
            }
        });

        yield return ("pipe trust lease expiry requires fresh proof and fails closed when unavailable", () =>
        {
            long now = 1000;
            using var server = new RawPipeServer(EchoResponder);
            var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
            var policy = TrustTestData.Policy(clock: () => now, lease: TimeSpan.FromMilliseconds(100));
            var verifier = new ServicePipeServerTrustVerifier(policy, source);
            using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier, () => now);
            Check.True(client.Ping(), "initial command within lease");
            int bytesAfterFirst = server.BytesReceived;
            now = 1200; // lease expired
            source.Factory = () => new PipeServerEvidence
            {
                PipePidAvailable = true, PipeServerPid = 4242, ServiceErrorCode = "scm-unavailable"
            };
            var ex = Check.Throws<PipeServerTrustException>(() => client.QueryInfo(), "expired lease + unavailable SCM");
            Check.Equal("scm-unavailable", ex.ReasonCode, "expired revalidation code");
            Check.True(server.WaitForCompletion(2000), "server completed");
            Check.Equal(bytesAfterFirst, server.BytesReceived, "no bytes after expired trust");
        });

        yield return ("pipe client rejects identity change returned by verifier before bytes", () =>
        {
            foreach (var (label, changed) in new (string, TrustedPipeServer)[]
            {
                ("PID changed", new TrustedPipeServer
                {
                    ProcessId = 5555, ProcessCreationTime = 111, ExecutablePath = TrustTestData.ExpectedExe,
                    VerifiedAtMs = 1000, LeaseExpiresAtMs = 61000
                }),
                ("creation time changed", new TrustedPipeServer
                {
                    ProcessId = 4242, ProcessCreationTime = 222, ExecutablePath = TrustTestData.ExpectedExe,
                    VerifiedAtMs = 1000, LeaseExpiresAtMs = 61000
                }),
                ("executable path changed", new TrustedPipeServer
                {
                    ProcessId = 4242, ProcessCreationTime = 111, ExecutablePath = @"C:\Temp\evil.exe",
                    VerifiedAtMs = 1000, LeaseExpiresAtMs = 61000
                })
            })
            {
                using var server = new RawPipeServer(EchoResponder);
                var verifier = new SequenceVerifier(() => 1000) { OnRevalidate = _ => changed };
                using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier, () => 1000);
                var ex = Check.Throws<PipeServerTrustException>(() => client.QueryInfo(), label);
                Check.Equal("trust-changed", ex.ReasonCode, label + " code");
                Check.True(server.WaitForCompletion(2000), label + " server completed");
                Check.Equal(0, server.BytesReceived, label + " no bytes sent");
            }
        });

        yield return ("pipe client rejects expired/inconsistent trust snapshot before bytes", () =>
        {
            using var server = new RawPipeServer(EchoResponder);
            var verifier = new SequenceVerifier(() => 1000)
            {
                OnRevalidate = _ => new TrustedPipeServer
                {
                    ProcessId = 4242, ProcessCreationTime = 111, ExecutablePath = TrustTestData.ExpectedExe,
                    VerifiedAtMs = 1000, LeaseExpiresAtMs = 1500
                }
            };
            using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier, () => 2000);
            var ex = Check.Throws<PipeServerTrustException>(() => client.QueryInfo(), "expired snapshot");
            Check.Equal("trust-expired", ex.ReasonCode, "expired snapshot code");
            Check.True(server.WaitForCompletion(2000), "server completed");
            Check.Equal(0, server.BytesReceived, "no bytes with expired trust snapshot");
        });

        yield return ("pipe client accepts fresh trust snapshot when clock ticks during revalidation", () =>
        {
            long now = 1000;
            using var server = new RawPipeServer(EchoResponder);
            var verifier = new SequenceVerifier(() => now)
            {
                OnRevalidate = _ =>
                {
                    now = 1001;
                    return new TrustedPipeServer
                    {
                        ProcessId = 4242, ProcessCreationTime = 111, ExecutablePath = TrustTestData.ExpectedExe,
                        VerifiedAtMs = now, LeaseExpiresAtMs = now + 5000
                    };
                }
            };
            using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier, () => now);
            Check.True(client.Ping(), "ping succeeds despite clock tick during revalidation");
            Check.True(server.BytesReceived > 0, "command bytes sent");
        });

        yield return ("pipe trust clock anomaly fails closed before bytes", () =>
        {
            long now = 1000;
            using var server = new RawPipeServer(EchoResponder);
            var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
            var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(clock: () => now), source);
            using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier, () => now);
            Check.True(client.Ping(), "first command");
            int bytesAfterFirst = server.BytesReceived;
            now = 900; // backwards clock
            var ex = Check.Throws<PipeServerTrustException>(() => client.QueryInfo(), "clock anomaly");
            Check.Equal("trust-clock-anomaly", ex.ReasonCode, "clock anomaly code");
            Check.True(server.WaitForCompletion(2000), "server completed");
            Check.Equal(bytesAfterFirst, server.BytesReceived, "no bytes after clock anomaly");
        });

        yield return ("pipe trust failure during response read discards response and blocks later commands", () =>
        {
            using var server = new RawPipeServer(EchoResponder);
            var verifier = new SequenceVerifier(() => 1000);
            verifier.OnRevalidate = call =>
            {
                if (call == 4)
                    throw new PipeServerTrustException("trust-changed", "Identitas layanan EC berubah saat respons diterima.");
                return new TrustedPipeServer
                {
                    ProcessId = 4242, ProcessCreationTime = 111, ExecutablePath = TrustTestData.ExpectedExe,
                    VerifiedAtMs = 1000, LeaseExpiresAtMs = 61000
                };
            };
            using var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier, () => 1000);
            Check.True(client.Ping(), "first command with two valid checks");
            // QueryInfo: check #3 before write OK, #4 after read throws -> response discarded, pipe faulted.
            var ex = Check.Throws<PipeServerTrustException>(() => client.QueryInfo(), "trust changed during response");
            Check.Equal("trust-changed", ex.ReasonCode, "response-time trust code");
            int linesAfterFailure = server.LineCount;
            Check.Equal(2, linesAfterFailure, "INFO was sent under valid trust before response-time failure");
            var faulted = Check.Throws<PipeServerTrustException>(() => client.BeginControl(), "faulted after response failure");
            Check.Equal("trust-faulted", faulted.ReasonCode, "faulted code");
            Check.True(server.WaitForCompletion(2000), "server completed");
            Check.Equal(linesAfterFailure, server.LineCount, "no commands after response-time trust failure");
        });

        yield return ("pipe trust reconnect does not carry trust to a new connection", () =>
        {
            using var fx = new HostFixture();
            var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
            var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(), source);
            using (var client = PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, verifier))
            {
                Check.True(client.Ping(), "first trusted connection");
            }
            int callsAfterFirst = fx.Controller.Calls.Count;
            source.Factory = () => TrustTestData.ValidEvidence(startName: @"NT AUTHORITY\LocalService");
            var ex = Check.Throws<PipeServerTrustException>(
                () => PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, verifier), "reconnect with untrusted identity");
            Check.Equal("service-principal-untrusted", ex.ReasonCode, "reconnect rejection code");
            Check.Equal(callsAfterFirst, fx.Controller.Calls.Count, "rejected reconnect sends no controller command");

            source.Factory = () => TrustTestData.ValidEvidence();
            using (var client = PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, verifier))
            {
                Check.True(client.Ping(), "fresh trusted reconnect after evidence restored");
            }
        });

        yield return ("pipe client keepalive keeps idle service connection and control alive", () =>
        {
            using var fx = new HostFixture(new EcServiceHostOptions { IdleTimeout = TimeSpan.FromMilliseconds(250) });
            var verifier = new AllowAllTestVerifier();
            using var client = PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, verifier);
            client.BeginControl();
            for (int i = 0; i < 4; i++)
            {
                Thread.Sleep(120);
                client.KeepAlive();
            }
            Check.True(fx.Controller.Controlling, "control remains owned with keepalive");
            Check.Equal(1, fx.Controller.BeginCount, "no reconnect needed with keepalive");
            Check.Equal(1, verifier.VerifyCalls, "no reconnect verification with keepalive");
        });

        yield return ("pipe client reconnects after service idle timeout and restores control", () =>
        {
            using var fx = new HostFixture(new EcServiceHostOptions { IdleTimeout = TimeSpan.FromMilliseconds(180) });
            var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
            var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(), source);
            using var client = PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, verifier);
            client.BeginControl();
            Check.True(fx.Controller.Controlling, "controller owned before idle timeout");
            Thread.Sleep(500);
            Check.False(fx.Controller.Controlling, "service released ownership after idle timeout");
            client.SetDutyPwm(42);
            Check.True(fx.Controller.Controlling, "controller owned again after reconnect");
            Check.True(fx.Controller.BeginCount >= 2, "BEGIN re-sent on reconnect");
            Check.True(fx.Controller.Duties.Contains((byte)42), "duty applied after reconnect");
            Check.True(client.Ping(), "connection healthy after reconnect");
        });

        yield return ("pipe client reconnects on broken-pipe evidence loss instead of trust fault", () =>
        {
            using var fx = new HostFixture();
            var verifier = new SequenceVerifier(() => 1000);
            int revalidateCalls = 0;
            verifier.OnRevalidate = _ =>
            {
                revalidateCalls++;
                if (revalidateCalls == 2)
                    throw new PipeServerTrustException("pipe-pid-unavailable", "PID server tidak dapat diverifikasi dari pipa yang terhubung.");
                return new TrustedPipeServer
                {
                    ProcessId = 4242, ProcessCreationTime = 111, ExecutablePath = TrustTestData.ExpectedExe,
                    VerifiedAtMs = 1000, LeaseExpiresAtMs = 61000
                };
            };
            using var client = PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, verifier, () => 1000);
            client.BeginControl();
            Check.True(fx.Controller.Controlling, "controller owned after reconnect");
            Check.Equal(2, fx.Controller.BeginCount, "BEGIN executed on old and fresh connection");
            Check.True(verifier.VerifyCalls >= 2, "fresh verification performed on reconnect");
            Check.True(client.Ping(), "client not trust-faulted after broken-pipe evidence loss");
        });

        yield return ("pipe client does not send END on dispose after trust fault", () =>
        {
            using var server = new RawPipeServer(EchoResponder);
            var source = new MutableEvidenceSource { Factory = () => TrustTestData.ValidEvidence() };
            var verifier = new ServicePipeServerTrustVerifier(TrustTestData.Policy(), source);
            var client = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier);
            client.BeginControl();
            Check.Equal(1, server.LineCount, "BEGIN sent under trusted connection");
            source.Factory = () => TrustTestData.ValidEvidence(alive: false);
            Check.Throws<PipeServerTrustException>(() => client.SetDutyPwm(10), "trust fault during duty");
            client.Dispose();
            Check.True(server.WaitForCompletion(2000), "server completed");
            var lines = server.SnapshotLines();
            Check.False(lines.Any(l => l == "END"), "no END sent after trust fault");
            Check.False(lines.Any(l => l.StartsWith("DUTY")), "no DUTY sent after trust fault");
        });

        yield return ("EcClient.Open fails closed without standalone/direct fallback on trust or SCM failure", () =>
        {
            int directCalls = 0;
            Func<LedController> direct = () =>
            {
                directCalls++;
                throw new InvalidOperationException("direct-opener-called");
            };

            var trustEx = Check.Throws<PipeServerTrustException>(
                () => EcClient.OpenWithDependenciesForTests(
                    () => throw new PipeServerTrustException("trust-rejected", "Server pipa bukan layanan resmi."),
                    () => (ServicePresence.NotInstalled, ""),
                    direct),
                "trust failure no fallback");
            Check.Equal("trust-rejected", trustEx.ReasonCode, "trust failure code preserved");
            Check.Equal(0, directCalls, "direct opener must not be called on trust failure");

            var installedEx = Check.Throws<PipeServerTrustException>(
                () => EcClient.OpenWithDependenciesForTests(
                    () => null,
                    () => (ServicePresence.Installed, ""),
                    direct),
                "installed but pipe unavailable no fallback");
            Check.Equal("service-pipe-unavailable", installedEx.ReasonCode, "installed code");
            Check.Equal(0, directCalls, "direct opener must not be called when service installed");

            var scmEx = Check.Throws<PipeServerTrustException>(
                () => EcClient.OpenWithDependenciesForTests(
                    () => null,
                    () => (ServicePresence.Unavailable, "SCM error 5"),
                    direct),
                "SCM unavailable no fallback");
            Check.Equal("scm-unavailable", scmEx.ReasonCode, "SCM code");
            Check.Equal(0, directCalls, "direct opener must not be called when SCM unavailable");

            var noProbeEx = Check.Throws<PipeServerTrustException>(
                () => EcClient.OpenWithDependenciesForTests(
                    () => null,
                    null,
                    direct),
                "missing SCM probe no fallback");
            Check.Equal("scm-unavailable", noProbeEx.ReasonCode, "missing probe code");
            Check.Equal(0, directCalls, "direct opener must not be called without SCM proof");

            var probeErrorEx = Check.Throws<PipeServerTrustException>(
                () => EcClient.OpenWithDependenciesForTests(
                    () => null,
                    () => throw new InvalidOperationException("SCM probe crashed"),
                    direct),
                "SCM probe exception no fallback");
            Check.Equal("scm-probe-failed", probeErrorEx.ReasonCode, "probe exception code");
            Check.Equal(0, directCalls, "direct opener must not be called when SCM probe throws");

            var directMarker = Check.Throws<InvalidOperationException>(
                () => EcClient.OpenWithDependenciesForTests(
                    () => null,
                    () => (ServicePresence.NotInstalled, ""),
                    direct),
                "explicit standalone direct mode only when SCM confirms not installed");
            Check.Equal("direct-opener-called", directMarker.Message, "direct opener invoked only for NotInstalled");
            Check.Equal(1, directCalls, "direct opener called once for NotInstalled");
        });

        yield return ("EcClient.Open does not fall back when INFO/trust revalidation fails after connect", () =>
        {
            using var server = new RawPipeServer(EchoResponder);
            var verifier = new SequenceVerifier(() => 1000)
            {
                OnRevalidate = _ => throw new PipeServerTrustException("trust-changed", "Identitas berubah sebelum INFO.")
            };
            var pipe = PipeEcClient.ConnectToPipeForTests(server.PipeName, 2000, verifier, () => 1000);
            int directCalls = 0;
            var ex = Check.Throws<PipeServerTrustException>(
                () => EcClient.OpenWithDependenciesForTests(
                    () => pipe,
                    () => (ServicePresence.NotInstalled, ""),
                    () =>
                    {
                        directCalls++;
                        throw new InvalidOperationException("direct-opener-called");
                    }),
                "INFO trust failure no fallback");
            Check.Equal("trust-changed", ex.ReasonCode, "INFO trust code");
            Check.Equal(0, directCalls, "direct opener not called after INFO trust failure");
            Check.True(server.WaitForCompletion(2000), "server completed");
            Check.Equal(0, server.BytesReceived, "INFO bytes not sent when revalidation fails");
        });

        yield return ("trust policy helpers validate principal, binary path, and paths", () =>
        {
            Check.True(ServicePipeServerTrustVerifier.IsLocalSystemStartName(null), "null start name = LocalSystem");
            Check.True(ServicePipeServerTrustVerifier.IsLocalSystemStartName(""), "empty start name = LocalSystem");
            Check.True(ServicePipeServerTrustVerifier.IsLocalSystemStartName("LocalSystem"), "LocalSystem");
            Check.True(ServicePipeServerTrustVerifier.IsLocalSystemStartName("NT AUTHORITY\\LocalSystem"), "NT AUTHORITY\\LocalSystem");
            Check.False(ServicePipeServerTrustVerifier.IsLocalSystemStartName("LocalService"), "LocalService rejected");
            Check.False(ServicePipeServerTrustVerifier.IsLocalSystemStartName(@"NT AUTHORITY\NetworkService"), "NetworkService rejected");
            Check.False(ServicePipeServerTrustVerifier.IsLocalSystemStartName(@".\user"), "local user rejected");

            Check.True(ServicePipeServerTrustVerifier.TryParseServiceBinaryPath(
                "\"" + TrustTestData.ExpectedExe + "\" --service", out string exe, out string args), "quoted binPath parsed");
            Check.True(ServicePipeServerTrustVerifier.PathsEqual(exe, TrustTestData.ExpectedExe), "parsed exe");
            Check.Equal("--service", args, "parsed args");
            Check.False(ServicePipeServerTrustVerifier.TryParseServiceBinaryPath(
                TrustTestData.ExpectedExe + " --service", out _, out _), "unquoted rejected");
            Check.False(ServicePipeServerTrustVerifier.TryParseServiceBinaryPath("\"\" --service", out _, out _), "empty quoted rejected");
            Check.False(ServicePipeServerTrustVerifier.IsRootedFullPath("relative.exe"), "relative expected path rejected");
            Check.False(ServicePipeServerTrustVerifier.IsRootedFullPath("C:\\bad\npath.exe"), "newline path rejected");
            Check.True(ServicePipeServerTrustVerifier.IsRootedFullPath(TrustTestData.ExpectedExe), "rooted path accepted");

            Check.Throws<ArgumentException>(() => new ServicePipeServerTrustVerifier(new PipeServerTrustPolicy
            {
                ExpectedExecutablePath = "relative.exe"
            }), "invalid policy path rejected");
            Check.Throws<ArgumentOutOfRangeException>(() => new ServicePipeServerTrustVerifier(new PipeServerTrustPolicy
            {
                ExpectedExecutablePath = TrustTestData.ExpectedExe,
                VerificationLease = TimeSpan.Zero
            }), "invalid policy lease rejected");
            Check.Throws<ArgumentNullException>(() => PipeEcClient.ConnectToPipeForTests(
                TestPaths.NewTestPipeName(), 50, null), "test seam requires explicit verifier");
        });
    }
}
