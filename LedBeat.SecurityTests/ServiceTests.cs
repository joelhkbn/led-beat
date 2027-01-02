using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using LedBeat.Ec;

namespace LedBeat.SecurityTests;

public static class ServiceTests
{
    private static void WaitUntil(Func<bool> condition, int timeoutMs, string message)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return;
            Thread.Sleep(20);
        }
        if (!condition()) throw new Exception("WAIT FAILED: " + message);
    }

    private static void ExpectClosed(PipeTestClient client, string line, string message)
    {
        bool closed = false;
        try
        {
            client.WriteLine(line);
            string resp = client.ReadLineAsync(1200).GetAwaiter().GetResult();
            closed = resp == null;
        }
        catch (IOException) { closed = true; }
        catch (ObjectDisposedException) { closed = true; }
        catch (TimeoutException) { closed = false; }
        Check.True(closed, message);
    }

    public static IEnumerable<(string Name, Action Run)> All()
    {
        yield return ("pipe ACL grants only SYSTEM and operator SID", () =>
        {
            var sid = OperatorIdentityStore.GetCurrentUserSid();
            var security = ServicePipeSecurity.Build(sid);
            var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToArray();
            Check.Equal(2, rules.Length, "only two explicit rules");
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            Check.True(rules.Any(r => r.IdentityReference.Equals(system) && r.PipeAccessRights == PipeAccessRights.FullControl), "SYSTEM full control");
            Check.True(rules.Any(r => r.IdentityReference.Equals(sid) &&
                (r.PipeAccessRights & PipeAccessRights.ReadWrite) == PipeAccessRights.ReadWrite &&
                (r.PipeAccessRights & PipeAccessRights.FullControl) != PipeAccessRights.FullControl), "operator read/write only");
            Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null))), "no AuthenticatedUsers");
            Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.WorldSid, null))), "no Everyone");
            Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null))), "no blanket Administrators");
        });

        yield return ("service process ACL grants operator limited query only and preserves existing ACEs", () =>
        {
            IntPtr handle = System.Diagnostics.Process.GetCurrentProcess().Handle;
            var fakeOperator = new SecurityIdentifier("S-1-5-21-1111111111-2222222222-3333333333-2001");
            var before = ServiceProcessSecurity.ReadAllowAcesForTests(handle);
            ServiceProcessSecurity.GrantQueryLimitedInformation(handle, fakeOperator);
            var after = ServiceProcessSecurity.ReadAllowAcesForTests(handle);
            Check.Equal(before.Count + 1, after.Count, "one explicit ACE added");
            Check.True(after.Any(a => a.Sid.Equals(fakeOperator) && a.AccessMask == ServiceProcessSecurity.ProcessQueryLimitedInformation),
                "operator gets PROCESS_QUERY_LIMITED_INFORMATION only");
            Check.False(after.Any(a => a.Sid.Equals(fakeOperator) && (a.AccessMask & ~ServiceProcessSecurity.ProcessQueryLimitedInformation) != 0),
                "operator gets no other process rights");
            foreach (var oldAce in before)
                Check.True(after.Any(a => a.Sid.Equals(oldAce.Sid) && a.AccessMask == oldAce.AccessMask),
                    "existing ACE preserved: " + oldAce.Sid.Value);
            Check.False(after.Any(a => a.Sid.Equals(new SecurityIdentifier(WellKnownSidType.WorldSid, null))),
                "no Everyone ACE added");
            Check.False(after.Any(a => a.Sid.Equals(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null))),
                "no AuthenticatedUsers ACE added");
            ServiceProcessSecurity.GrantQueryLimitedInformation(handle, fakeOperator);
            var again = ServiceProcessSecurity.ReadAllowAcesForTests(handle);
            Check.Equal(after.Count, again.Count, "grant is idempotent");
        });

        yield return ("service process ACL rejects invalid SID and handle fail-closed", () =>
        {
            IntPtr handle = System.Diagnostics.Process.GetCurrentProcess().Handle;
            Check.Throws<EcException>(() => ServiceProcessSecurity.GrantQueryLimitedInformation(handle, null), "null SID rejected");
            Check.Throws<EcException>(() => ServiceProcessSecurity.GrantQueryLimitedInformation(handle,
                new SecurityIdentifier(WellKnownSidType.WorldSid, null)), "Everyone SID rejected");
            Check.Throws<EcException>(() => ServiceProcessSecurity.GrantQueryLimitedInformation(handle,
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null)), "AuthenticatedUsers SID rejected");
            var fakeOperator = new SecurityIdentifier("S-1-5-21-1111111111-2222222222-3333333333-2002");
            Check.Throws<EcException>(() => ServiceProcessSecurity.GrantQueryLimitedInformation(IntPtr.Zero, fakeOperator), "zero handle rejected");
        });

        yield return ("pipe ACL and operator SID reject blanket well-known SIDs", () =>
        {
            foreach (var type in new[]
            {
                WellKnownSidType.WorldSid, WellKnownSidType.AuthenticatedUserSid,
                WellKnownSidType.BuiltinUsersSid, WellKnownSidType.BuiltinAdministratorsSid,
                WellKnownSidType.LocalSystemSid, WellKnownSidType.AnonymousSid
            })
            {
                var sid = new SecurityIdentifier(type, null);
                Check.Throws<EcException>(() => OperatorIdentityStore.ValidateOperatorSid(sid), "reject " + type);
                Check.Throws<EcException>(() => ServicePipeSecurity.Build(sid), "pipe ACL reject " + type);
            }
        });

        yield return ("operator SID store saves/loads under D:\\Codex and fails on invalid", () =>
        {
            string dir = TestPaths.NewTempDir("opsid");
            try
            {
                Check.True(OperatorIdentityStore.Load(dir) == null, "missing returns null");
                var sid = OperatorIdentityStore.GetCurrentUserSid();
                OperatorIdentityStore.Save(dir, sid);
                string path = OperatorIdentityStore.GetPath(dir);
                Check.True(File.Exists(path), "operator.sid written");
                Check.False(Directory.EnumerateFiles(dir, "*.tmp.*").Any(), "no temp leftover");
                var loaded = OperatorIdentityStore.Load(dir);
                Check.True(loaded != null && loaded.Equals(sid), "loaded SID equals saved");
                File.WriteAllText(path, "not-a-sid");
                Check.Throws<EcException>(() => OperatorIdentityStore.Load(dir), "corrupt SID rejected");
                File.WriteAllText(path, new SecurityIdentifier(WellKnownSidType.WorldSid, null).Value);
                Check.Throws<EcException>(() => OperatorIdentityStore.Load(dir), "Everyone SID file rejected");
            }
            finally { TestPaths.TryDelete(dir); }
        });

        yield return ("production authorizer accepts local operator connection on test pipe", () =>
        {
            var sid = OperatorIdentityStore.GetCurrentUserSid();
            using var fx = new HostFixture(new EcServiceHostOptions { Authorizer = new LocalOperatorPipeAuthorizer(sid) });
            using var c = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("PONG", c.SendLine("PING"), "authorized local operator accepted");
        });

        yield return ("authorizer principal check allows only operator and SYSTEM", () =>
        {
            var op = OperatorIdentityStore.GetCurrentUserSid();
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var other = new SecurityIdentifier("S-1-5-21-1111111111-2222222222-3333333333-1001");
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            Check.True(LocalOperatorPipeAuthorizer.IsAllowedPrincipal(op, op), "operator allowed");
            Check.True(LocalOperatorPipeAuthorizer.IsAllowedPrincipal(system, op), "SYSTEM allowed");
            Check.False(LocalOperatorPipeAuthorizer.IsAllowedPrincipal(other, op), "other user rejected");
            Check.False(LocalOperatorPipeAuthorizer.IsAllowedPrincipal(admins, op), "administrators group rejected");
            Check.False(LocalOperatorPipeAuthorizer.IsAllowedPrincipal(null, op), "null rejected");
        });

        yield return ("protocol line reader is bounded and rejects malformed input", () =>
        {
            RunAsync(async () =>
            {
                byte[] valid = Encoding.ASCII.GetBytes("PING\r\n");
                using (var ms = new MemoryStream(valid))
                {
                    string line = await PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(1), CancellationToken.None);
                    Check.Equal("PING", line, "CRLF stripped");
                }
                using (var ms = new MemoryStream(Encoding.ASCII.GetBytes("DUTY|184\n")))
                {
                    string line = await PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(1), CancellationToken.None);
                    Check.Equal("DUTY|184", line, "valid line");
                }
                using (var ms = new MemoryStream())
                {
                    Check.Equal(null, await PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(1), CancellationToken.None), "EOF empty returns null");
                }
                using (var ms = new MemoryStream(Encoding.ASCII.GetBytes("DUTY|1")))
                {
                    await Check.ThrowsAsync<PipeProtocolException>(
                        () => PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(1), CancellationToken.None), "EOF partial");
                }
                using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(new string('A', 17) + "\n")))
                {
                    await Check.ThrowsAsync<PipeProtocolException>(
                        () => PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(1), CancellationToken.None), "oversize");
                }
                using (var ms = new MemoryStream(Encoding.ASCII.GetBytes("PI\x01NG\n")))
                {
                    await Check.ThrowsAsync<PipeProtocolException>(
                        () => PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(1), CancellationToken.None), "control char");
                }
                using (var ms = new MemoryStream(Encoding.ASCII.GetBytes("PI\rNG\n")))
                {
                    await Check.ThrowsAsync<PipeProtocolException>(
                        () => PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromSeconds(1), CancellationToken.None), "embedded CR");
                }
                using (var ms = new HangingStream())
                {
                    await Check.ThrowsAsync<PipeProtocolException>(
                        () => PipeProtocolIo.ReadLineAsync(ms, 16, TimeSpan.FromMilliseconds(120), CancellationToken.None), "read timeout");
                }
            });
        });

        yield return ("service host starts recovery before accepting and handles PING/INFO/SNAP", () =>
        {
            using var fx = new HostFixture();
            Check.Equal("Recover", fx.Controller.Calls.First(), "recovery called before accept");
            using var c = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("PONG", c.SendLine("PING"), "PING");
            string info = c.SendLine("INFO");
            Check.True(info.StartsWith("OK|85|112|2|0|"), "INFO response: " + info);
            string snap = c.SendLine("SNAP");
            Check.Equal("OK|5|64|80|184|2", snap, "SNAP response");
        });

        yield return ("service host requires explicit BEGIN ownership before control commands", () =>
        {
            using var fx = new HostFixture();
            using var c = PipeTestClient.Connect(fx.PipeName);
            foreach (string cmd in new[] { "DUTY|10", "FORCE|10", "OFF", "TEST", "END" })
            {
                string resp = c.SendLine(cmd);
                Check.True(resp.StartsWith("ERR|"), cmd + " rejected before BEGIN: " + resp);
            }
            Check.Equal(0, fx.Controller.BeginCount, "no Begin");
            Check.Equal(0, fx.Controller.Duties.Count, "no duties");
            Check.Equal(0, fx.Controller.TestCount, "no TEST");
            Check.Equal(0, fx.Controller.EndCount, "no End");
        });

        yield return ("service host validates command syntax, argument counts, and duty bounds", () =>
        {
            using var fx = new HostFixture();
            using var c = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("OK", c.SendLine("BEGIN"), "BEGIN");
            Check.Equal("OK", c.SendLine("BEGIN"), "BEGIN idempotent");
            Check.Equal(1, fx.Controller.BeginCount, "Begin called once");

            foreach (string bad in new[]
            {
                "DUTY", "DUTY|", "DUTY|abc", "DUTY|-1", "DUTY|+1", "DUTY| 1", "DUTY|1|2",
                "DUTY|185", "DUTY|999", "DUTY|0x10", "FORCE|185", "FORCE|abc", "OFF|x",
                "END|x", "TEST|x", "PING|x", "INFO|x", "SNAP|x", "BEGIN|x",
                "unknown", "duty|10", "", "DUTY|184|"
            })
            {
                string resp = c.SendLine(bad);
                Check.True(resp.StartsWith("ERR|"), $"malformed '{bad}' rejected: {resp}");
            }
            Check.Equal(0, fx.Controller.Duties.Count, "no rejected duty reached controller");

            Check.Equal("OK", c.SendLine("DUTY|0"), "duty 0");
            Check.Equal("OK", c.SendLine("DUTY|92"), "duty 92");
            Check.Equal("OK", c.SendLine("DUTY|184"), "duty max");
            Check.Equal("OK", c.SendLine("FORCE|184"), "force max");
            Check.Equal("OK", c.SendLine("OFF"), "OFF");
            Check.Equal("OK", c.SendLine("END"), "END");
            Check.False(fx.Controller.Controlling, "control ended");
            Check.Equal(4, fx.Controller.Duties.Count, "valid duties reached controller");
        });

        yield return ("service host rejects replay after END", () =>
        {
            using var fx = new HostFixture();
            using var c = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("OK", c.SendLine("BEGIN"), "BEGIN");
            Check.Equal("OK", c.SendLine("DUTY|10"), "DUTY");
            Check.Equal("OK", c.SendLine("END"), "END");
            string replay = c.SendLine("DUTY|20");
            Check.True(replay.StartsWith("ERR|"), "replay rejected: " + replay);
            string endAgain = c.SendLine("END");
            Check.True(endAgain.StartsWith("ERR|"), "double END rejected: " + endAgain);
            Check.Equal(1, fx.Controller.Duties.Count, "only initial duty");
        });

        yield return ("service host TEST returns logs and DONE only for owner", () =>
        {
            using var fx = new HostFixture();
            using var c = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("OK", c.SendLine("BEGIN"), "BEGIN");
            c.WriteLine("TEST");
            var lines = new List<string>();
            while (true)
            {
                string line = c.ReadLineAsync().GetAwaiter().GetResult();
                Check.True(line != null, "TEST stream ended with DONE");
                lines.Add(line);
                if (line == "DONE") break;
            }
            Check.True(lines.Any(l => l.StartsWith("LOG|")), "LOG line present");
            Check.Equal("DONE", lines.Last(), "ends with DONE");
            Check.Equal(1, fx.Controller.TestCount, "TEST called");
            Check.Equal("OK", c.SendLine("END"), "END after TEST");
        });

        yield return ("service host rejects unauthorized client before commands", () =>
        {
            var auth = new FakeAuthorizer { Allow = false, Reason = "principal klien bukan operator yang diizinkan" };
            using var fx = new HostFixture(new EcServiceHostOptions { Authorizer = auth });
            using var c = PipeTestClient.Connect(fx.PipeName);
            ExpectClosed(c, "PING", "unauthorized client closed without response");
            Check.Equal(1, auth.Calls, "authorizer invoked");
            Check.Equal(0, fx.Controller.Duties.Count, "no duties");
            Check.Equal(1, fx.Controller.RecoverCount, "recovery only");
            Check.True(fx.Logs.Any(l => l.Contains("client rejected")), "rejection logged");
        });

        yield return ("service host rejects remote/unknown identity", () =>
        {
            var auth = new FakeAuthorizer { Allow = false, Reason = "remote/tidak dikenal" };
            using var fx = new HostFixture(new EcServiceHostOptions { Authorizer = auth });
            using var c = PipeTestClient.Connect(fx.PipeName);
            ExpectClosed(c, "BEGIN", "remote identity closed without response");
            Check.Equal(0, fx.Controller.BeginCount, "no Begin");
            Check.True(fx.Logs.Any(l => l.Contains("remote/tidak dikenal")), "remote rejection reason logged");
        });

        yield return ("service host enforces per-connection command rate limit", () =>
        {
            long now = 1000;
            var opts = new EcServiceHostOptions
            {
                MaxCommandsPerSecond = 1,
                BurstCommands = 2,
                ClockMs = () => now
            };
            using var fx = new HostFixture(opts);
            using var c = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("PONG", c.SendLine("PING"), "ping 1");
            Check.Equal("PONG", c.SendLine("PING"), "ping 2");
            string limited = c.SendLine("PING");
            Check.True(limited.StartsWith("ERR|Terlalu banyak perintah"), "rate limited: " + limited);
            now += 1000;
            Check.Equal("PONG", c.SendLine("PING"), "allowed after refill");
        });

        yield return ("service host rejects oversized line and closes connection", () =>
        {
            using var fx = new HostFixture(new EcServiceHostOptions { MaxLineBytes = 16 });
            using var c = PipeTestClient.Connect(fx.PipeName);
            c.WriteLine(new string('A', 32));
            string resp = c.ReadLineAsync().GetAwaiter().GetResult();
            Check.True(resp != null && resp.StartsWith("ERR|"), "oversize rejected: " + resp);
            Check.True(c.TryReadClosed(1000), "connection closed after protocol error");
            Check.Equal(0, fx.Controller.BeginCount, "no controller command");
        });

        yield return ("service host closes idle connection with timeout", () =>
        {
            using var fx = new HostFixture(new EcServiceHostOptions { IdleTimeout = TimeSpan.FromMilliseconds(180) });
            using var c = PipeTestClient.Connect(fx.PipeName);
            string resp = c.ReadLineAsync(2500).GetAwaiter().GetResult();
            Check.True(resp != null && resp.Contains("Waktu tunggu"), "idle timeout response: " + resp);
            Check.True(c.TryReadClosed(1000), "connection closed after idle timeout");
        });

        yield return ("service host rejects second concurrent client as busy", () =>
        {
            using var fx = new HostFixture();
            using var c1 = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("PONG", c1.SendLine("PING"), "first client works");
            bool rejected = false;
            try
            {
                using var c2 = PipeTestClient.Connect(fx.PipeName, 350);
                c2.WriteLine("PING");
                string busyResp = c2.ReadLineAsync(600).GetAwaiter().GetResult();
                rejected = busyResp == null || busyResp.Contains("sedang digunakan");
            }
            catch (TimeoutException) { rejected = true; }
            catch (IOException) { rejected = true; }
            Check.True(rejected, "second concurrent client rejected/busy");
            Check.Equal("PONG", c1.SendLine("PING"), "first client still works");
            Check.False(fx.Logs.Any(l => l.Contains("accept error")), "no accept errors while busy");
        });

        yield return ("service host cleans up owner and restores on disconnect", () =>
        {
            using var fx = new HostFixture();
            var c1 = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("OK", c1.SendLine("BEGIN"), "BEGIN");
            Check.Equal("OK", c1.SendLine("DUTY|10"), "DUTY");
            c1.Dispose();
            WaitUntil(() => fx.Controller.EndCount >= 1 && !fx.Controller.Controlling, 2500, "disconnect cleanup EndControl");
            Thread.Sleep(150);
            using var c2 = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("OK", c2.SendLine("BEGIN"), "new client can BEGIN after disconnect");
            Check.Equal("OK", c2.SendLine("END"), "END");
        });

        yield return ("service host Stop restores control", () =>
        {
            using var fx = new HostFixture();
            using var c = PipeTestClient.Connect(fx.PipeName);
            Check.Equal("OK", c.SendLine("BEGIN"), "BEGIN");
            Check.Equal("OK", c.SendLine("DUTY|10"), "DUTY");
            fx.Host.Stop();
            Check.True(fx.Controller.EndCount >= 1, "EndControl called on Stop");
            Check.False(fx.Controller.Controlling, "controller released");
        });

        yield return ("service host startup recovery failure aborts start and disposes controller", () =>
        {
            string pipe = TestPaths.NewTestPipeName();
            var ctrl = new MockController { RecoverError = new EcException("baseline recovery failed") };
            var opts = new EcServiceHostOptions
            {
                PipeName = pipe,
                OperatorSid = OperatorIdentityStore.GetCurrentUserSid(),
                ControllerFactory = () => ctrl,
                Authorizer = new FakeAuthorizer(),
                Log = _ => { }
            };
            using var host = new EcServiceHost(opts);
            Check.Throws<EcException>(() => host.Start(), "Start fails on recovery error");
            Check.Equal(1, ctrl.DisposeCount, "controller disposed");
            Check.Equal(1, ctrl.RecoverCount, "recovery attempted");
        });

        yield return ("service host refuses custom controller without operator SID before factory", () =>
        {
            bool factoryCalled = false;
            var opts = new EcServiceHostOptions
            {
                PipeName = TestPaths.NewTestPipeName(),
                OperatorSid = null,
                ControllerFactory = () => { factoryCalled = true; return new MockController(); },
                Authorizer = new FakeAuthorizer(),
                Log = _ => { }
            };
            using var host = new EcServiceHost(opts);
            Check.Throws<EcException>(() => host.Start(), "missing operator SID rejected");
            Check.False(factoryCalled, "factory not called without operator SID");
        });

        yield return ("pipe client automatically BEGINs before control and ENDs on dispose/test", () =>
        {
            using var fx = new HostFixture();
            using (var client = PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, new AllowAllTestVerifier()))
            {
                Check.True(client != null, "connected");
                Check.True(client.Ping(), "PING");
                client.SetDutyPwm(0x10);
                Check.Equal(1, fx.Controller.BeginCount, "auto BEGIN before DUTY");
                Check.True(fx.Controller.Duties.Contains(0x10), "DUTY sent");
                client.ForceDuty(0x20);
                Check.Equal(1, fx.Controller.BeginCount, "no duplicate BEGIN");
                client.SetOff();
                client.EndControl();
                Check.Equal(1, fx.Controller.EndCount, "explicit END");
                Check.Equal("Begin", fx.Controller.Calls.First(c => c == "Begin"), "call sequence begins with Begin");
            }
            using (var client = PipeEcClient.ConnectToPipeForTests(fx.PipeName, 2500, new AllowAllTestVerifier()))
            {
                var logs = new List<string>();
                client.RunTestPattern(logs.Add);
                Check.True(logs.Any(l => l.Contains("Dipulihkan")), "test logs received");
                Check.True(fx.Controller.TestCount >= 1, "TEST sent");
                Check.True(fx.Controller.EndCount >= 2, "auto END after TEST");
                client.SetDutyPwm(0x30);
                Check.True(fx.Controller.Controlling, "controlling again");
            }
            WaitUntil(() => !fx.Controller.Controlling && fx.Controller.EndCount >= 3, 2500, "END sent on Dispose");
        });

        yield return ("installer directory ACL has only SYSTEM and Administrators", () =>
        {
            var security = ServiceInstaller.BuildSecureDataDirectorySecurity();
            var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();
            Check.Equal(2, rules.Length, "two explicit rules");
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            Check.True(rules.Any(r => r.IdentityReference.Equals(system) && r.FileSystemRights == FileSystemRights.FullControl), "SYSTEM full");
            Check.True(rules.Any(r => r.IdentityReference.Equals(admins) && r.FileSystemRights == FileSystemRights.FullControl), "Admins full");
            Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null))), "no AuthUsers");
            Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null))), "no Users");
            Check.False(rules.Any(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.WorldSid, null))), "no Everyone");
            Check.True(security.AreAccessRulesProtected, "inheritance disabled");
        });

        yield return ("installer validates service paths and quotes binPath", () =>
        {
            string dataDir = @"D:\Codex\led-security-tests\svc-data";
            string target = ServiceInstaller.ValidateServiceTargetPath(Path.Combine(dataDir, "LedBeatService.exe"), dataDir);
            Check.True(target.EndsWith("LedBeatService.exe", StringComparison.OrdinalIgnoreCase), "valid target");
            Check.Throws<EcException>(() => ServiceInstaller.ValidateServiceTargetPath(Path.Combine(dataDir, "..", "evil.exe"), dataDir), "traversal rejected");
            Check.Throws<EcException>(() => ServiceInstaller.ValidateServiceTargetPath(Path.Combine(dataDir, "Other.exe"), dataDir), "wrong filename rejected");
            Check.Throws<EcException>(() => ServiceInstaller.ValidateServiceTargetPath(@"C:\Windows\evil.exe", dataDir), "outside dir rejected");
            string bin = ServiceInstaller.BuildServiceBinPath(target);
            Check.True(bin.StartsWith("\"") && bin.EndsWith("\" --service"), "binPath quoted: " + bin);
            Check.Throws<EcException>(() => ServiceInstaller.BuildServiceBinPath("bad\"path"), "quote rejected");
            Check.Throws<EcException>(() => ServiceInstaller.BuildServiceBinPath("bad\npath"), "newline rejected");
        });

        yield return ("installer atomic copy replaces file without leftover temp", () =>
        {
            string dir = TestPaths.NewTempDir("copy");
            try
            {
                string src = Path.Combine(dir, "source.exe");
                string dst = Path.Combine(dir, "target.exe");
                File.WriteAllText(src, "version-one");
                ServiceInstaller.CopyFileAtomic(src, dst);
                Check.Equal("version-one", File.ReadAllText(dst), "first copy");
                File.WriteAllText(src, "version-two");
                ServiceInstaller.CopyFileAtomic(src, dst);
                Check.Equal("version-two", File.ReadAllText(dst), "replaced");
                Check.False(File.Exists(dst + ".bak"), "backup cleaned");
                Check.False(Directory.EnumerateFiles(dir, "*.tmp.*").Any(), "temp cleaned");
            }
            finally { TestPaths.TryDelete(dir); }
        });
    }

    private static void RunAsync(Func<Task> action) => action().GetAwaiter().GetResult();

    private sealed class HangingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
