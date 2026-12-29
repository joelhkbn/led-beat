using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;

namespace LedBeat.Ec;

internal static class EcProtocol
{
    public const string PipeName = "LedBeat.Ec.v1";
    public const string ServiceName = "LedBeatEcService";
    public const string ServiceDisplayName = "LED Beat EC Service";
    public const string ServiceDescription = "Mengontrol backlight keyboard ADVAN Work Plus 1701 (EC ITE IT5570E) untuk LED Beat tanpa UAC.";
    public static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LedBeat");
    public static readonly string ServiceExePath = Path.Combine(DataDir, "LedBeatService.exe");
    public static readonly string LogPath = Path.Combine(DataDir, "service.log");
}

public sealed class LedBeatEcService : ServiceBase
{
    private EcServiceHost _host;

    public LedBeatEcService()
    {
        ServiceName = EcProtocol.ServiceName;
        CanStop = true;
        CanShutdown = true;
        AutoLog = false;
    }

    protected override void OnStart(string[] args)
    {
        try
        {
            _host = new EcServiceHost();
            _host.Start();
        }
        catch (Exception ex)
        {
            EcServiceHost.WriteLog("OnStart error: " + ex);
            throw;
        }
    }

    protected override void OnStop()
    {
        try { _host?.Stop(); } catch { }
        try { _host?.Dispose(); } catch { }
        _host = null;
    }

    protected override void OnShutdown()
    {
        OnStop();
        base.OnShutdown();
    }
}

public sealed class EcServiceHost : IDisposable
{
    private readonly object _sync = new();
    private readonly Guid _instanceId = Guid.NewGuid();
    private LedController _led;
    private CancellationTokenSource _cts;
    private Task _acceptTask;
    private Guid? _owner;
    private bool _disposed;

    private sealed class ClientSession
    {
        public Guid Id { get; } = Guid.NewGuid();
    }

    public static void WriteLog(string message)
    {
        try
        {
            Directory.CreateDirectory(EcProtocol.DataDir);
            File.AppendAllText(EcProtocol.LogPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch { }
    }

    public void Start()
    {
        Directory.CreateDirectory(EcProtocol.DataDir);
        _led = LedController.Open();
        WriteLog($"Service started (pid {Environment.ProcessId}): {_led.Info}");
        _cts = new CancellationTokenSource();
        _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        lock (_sync)
        {
            try
            {
                if (_led != null && _led.Controlling) _led.EndControl();
            }
            catch { }
            _owner = null;
        }
        try { _acceptTask?.Wait(1500); } catch { }
        WriteLog("Service stopped");
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            NamedPipeServerStream server = null;
            try
            {
                server = CreatePipe();
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                var connected = server;
                server = null;
                _ = Task.Run(() => HandleClientAsync(connected, token), CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                server?.Dispose();
                if (!token.IsCancellationRequested)
                {
                    WriteLog("accept error: " + ex.Message);
                    try { await Task.Delay(300, token).ConfigureAwait(false); } catch { break; }
                }
            }
        }
    }

    private static NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            EcProtocol.PipeName,
            PipeDirection.InOut,
            8,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            4096,
            4096,
            security);
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken token)
    {
        var session = new ClientSession();
        try
        {
            using (server)
            using (var reader = new StreamReader(server, new UTF8Encoding(false), false, 1024, true))
            using (var writer = new StreamWriter(server, new UTF8Encoding(false), 1024, true)
                   {
                       AutoFlush = true,
                       NewLine = "\n"
                   })
            {
                string line;
                while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                {
                    string response = HandleCommand(line, writer, session);
                    if (response != null)
                    {
                        await writer.WriteLineAsync(response).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            WriteLog("client error: " + ex.Message);
        }
        finally
        {
            lock (_sync)
            {
                if (_owner == session.Id)
                {
                    try
                    {
                        if (_led != null && _led.Controlling) _led.EndControl();
                    }
                    catch { }
                    _owner = null;
                }
            }
        }
    }

    private string HandleCommand(string line, StreamWriter writer, ClientSession session)
    {
        try
        {
            var parts = line.Split('|');
            string cmd = parts[0].Trim().ToUpperInvariant();
            switch (cmd)
            {
                case "PING":
                    return "PONG";

                case "INFO":
                    lock (_sync)
                    {
                        return $"OK|{_led.ChipId1}|{_led.ChipId2}|{_led.ChipRevision}|{_led.Slot}|{_led.Info}";
                    }

                case "SNAP":
                    lock (_sync)
                    {
                        var s = _led.ReadSnapshot();
                        return $"OK|{s.Kblt}|{s.Gpcra1}|{s.Dcr1}|{s.Ctr0}|{s.Ztier}";
                    }

                case "BEGIN":
                    lock (_sync)
                    {
                        if (_led.Controlling) _led.EndControl();
                        _led.BeginControl();
                        _owner = session.Id;
                    }
                    return "OK";

                case "DUTY":
                    if (parts.Length < 2 || !byte.TryParse(parts[1], out byte duty))
                        return "ERR|Nilai duty tidak valid.";
                    lock (_sync)
                    {
                        _owner ??= session.Id;
                        _led.SetDutyPwm(duty);
                    }
                    return "OK";

                case "FORCE":
                    if (parts.Length < 2 || !byte.TryParse(parts[1], out byte forced))
                        return "ERR|Nilai duty tidak valid.";
                    lock (_sync)
                    {
                        _owner ??= session.Id;
                        _led.ForceDuty(forced);
                    }
                    return "OK";

                case "OFF":
                    lock (_sync)
                    {
                        _owner ??= session.Id;
                        _led.SetOff();
                    }
                    return "OK";

                case "END":
                    lock (_sync)
                    {
                        if (_owner == null || _owner == session.Id)
                        {
                            _led.EndControl();
                            _owner = null;
                        }
                    }
                    return "OK";

                case "TEST":
                    lock (_sync)
                    {
                        _owner ??= session.Id;
                        _led.RunTestPattern(msg =>
                        {
                            try
                            {
                                writer.WriteLine("LOG|" + (msg ?? "").Replace("\r", "").Replace("\n", " "));
                                writer.Flush();
                            }
                            catch { }
                        });
                    }
                    return "DONE";

                default:
                    return "ERR|Perintah tidak dikenal.";
            }
        }
        catch (Exception ex)
        {
            WriteLog("command error: " + ex.Message);
            return "ERR|" + ex.Message.Replace("\r", " ").Replace("\n", " ");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        try { _cts?.Dispose(); } catch { }
        try { _led?.Dispose(); } catch { }
        _led = null;
    }
}
