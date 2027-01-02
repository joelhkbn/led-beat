using System.Globalization;
using System.IO.Pipes;
using System.Security.Principal;
using System.ServiceProcess;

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
    public static readonly string BaselinePath = Path.Combine(DataDir, "ec-baseline.json");
    public static readonly string OperatorSidPath = Path.Combine(DataDir, "operator.sid");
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

public sealed class EcServiceHostOptions
{
    public string PipeName { get; set; } = EcProtocol.PipeName;
    public Func<ILedController> ControllerFactory { get; set; }
    public SecurityIdentifier OperatorSid { get; set; }
    public IPipeClientAuthorizer Authorizer { get; set; }
    public Action<string> Log { get; set; } = EcServiceHost.WriteLog;
    public int MaxLineBytes { get; set; } = 128;
    public int MaxResponseBytes { get; set; } = 4096;
    public int MaxCommandsPerSecond { get; set; } = 120;
    public int BurstCommands { get; set; } = 60;
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan WriteTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public Func<long> ClockMs { get; set; } = () => Environment.TickCount64;
    public int MaxConcurrentClients { get; set; } = 1;
}

public sealed class EcServiceHost : IDisposable
{
    private readonly object _sync = new();
    private readonly EcServiceHostOptions _options;
    private ILedController _led;
    private IPipeClientAuthorizer _authorizer;
    private SecurityIdentifier _operatorSid;
    private CancellationTokenSource _cts;
    private Task _acceptTask;
    private NamedPipeServerStream _activeServer;
    private readonly List<NamedPipeServerStream> _connectedServers = new();
    private readonly List<Task> _clientTasks = new();
    private int _activeClients;
    private Guid? _owner;
    private bool _started;
    private bool _disposed;

    private sealed class ClientSession
    {
        public Guid Id { get; } = Guid.NewGuid();
    }

    public EcServiceHost() : this(new EcServiceHostOptions()) { }

    public EcServiceHost(EcServiceHostOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        if (_options.Log == null) _options.Log = _ => { };
        if (_options.MaxLineBytes < 8 || _options.MaxLineBytes > 1024)
            throw new ArgumentOutOfRangeException(nameof(options.MaxLineBytes));
        if (_options.MaxResponseBytes < 32 || _options.MaxResponseBytes > 65536)
            throw new ArgumentOutOfRangeException(nameof(options.MaxResponseBytes));
        if (string.IsNullOrWhiteSpace(_options.PipeName))
            throw new ArgumentException("Nama pipe tidak valid.", nameof(options));
        if (_options.IdleTimeout <= TimeSpan.Zero || _options.WriteTimeout <= TimeSpan.Zero)
            throw new ArgumentException("Timeout harus lebih besar dari nol.", nameof(options));
        _options.MaxConcurrentClients = Math.Clamp(_options.MaxConcurrentClients, 1, 4);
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
        lock (_sync)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EcServiceHost));
            if (_started) throw new InvalidOperationException("Host layanan sudah berjalan.");
        }

        ILedController controller = null;
        SecurityIdentifier sid = _options.OperatorSid;
        try
        {
            if (_options.ControllerFactory != null)
            {
                if (sid == null) throw new EcException("SID operator wajib diisi untuk host dengan controller kustom.");
                OperatorIdentityStore.ValidateOperatorSid(sid);
                controller = _options.ControllerFactory() ?? throw new EcException("Controller EC tidak tersedia.");
            }
            else
            {
                ServiceInstaller.EnsureSecureDataDirectory(EcProtocol.DataDir);
                sid ??= OperatorIdentityStore.Load(EcProtocol.DataDir);
                if (sid == null)
                    throw new EcException("SID operator belum dikonfigurasi; pasang ulang layanan EC.");
                OperatorIdentityStore.ValidateOperatorSid(sid);
                controller = LedController.Open();
            }

            controller.RecoverBaselineIfNeeded();
            if (_options.ControllerFactory == null)
                ServiceProcessSecurity.GrantOperatorQuery(sid);
        }
        catch
        {
            try { controller?.Dispose(); } catch { }
            throw;
        }

        _operatorSid = sid;
        _authorizer = _options.Authorizer ?? new LocalOperatorPipeAuthorizer(sid);
        _led = controller;
        _cts = new CancellationTokenSource();
        lock (_sync)
        {
            _started = true;
        }
        _options.Log($"Service started (pid {Environment.ProcessId}): {_led.Info}");
        _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        CancellationTokenSource cts;
        NamedPipeServerStream active;
        NamedPipeServerStream[] connected;
        lock (_sync)
        {
            cts = _cts;
            active = _activeServer;
            _activeServer = null;
            connected = _connectedServers.ToArray();
        }
        try { cts?.Cancel(); } catch { }
        try { active?.Dispose(); } catch { }
        foreach (var s in connected) { try { s.Dispose(); } catch { } }

        Task accept;
        Task[] clients;
        lock (_sync)
        {
            accept = _acceptTask;
            clients = _clientTasks.ToArray();
        }
        try { accept?.Wait(1500); } catch { }
        try { Task.WaitAll(clients, 1500); } catch { }

        lock (_sync)
        {
            try
            {
                if (_led != null && _led.Controlling) _led.EndControl();
            }
            catch { }
            _owner = null;
        }
        _options.Log("Service stopped");
    }

    private NamedPipeServerStream CreatePipe()
    {
        return NamedPipeServerStreamAcl.Create(
            _options.PipeName,
            PipeDirection.InOut,
            4,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            1024,
            4096,
            ServicePipeSecurity.Build(_operatorSid));
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            NamedPipeServerStream server = null;
            try
            {
                while (!token.IsCancellationRequested && Volatile.Read(ref _activeClients) >= _options.MaxConcurrentClients)
                    await Task.Delay(25, token).ConfigureAwait(false);
                if (token.IsCancellationRequested) break;
                server = CreatePipe();
                lock (_sync) _activeServer = server;
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                lock (_sync)
                {
                    if (ReferenceEquals(_activeServer, server)) _activeServer = null;
                }
                var connected = server;
                server = null;

                var auth = _authorizer.Authorize(connected);
                if (auth == null || !auth.Allowed)
                {
                    _options.Log("client rejected: " + (auth?.Reason ?? "otorisasi tidak tersedia"));
                    connected.Dispose();
                    continue;
                }

                if (Interlocked.Increment(ref _activeClients) > _options.MaxConcurrentClients)
                {
                    Interlocked.Decrement(ref _activeClients);
                    _options.Log("client rejected: layanan sedang digunakan klien lain");
                    try
                    {
                        await PipeProtocolIo.WriteLineAsync(connected, "ERR|Layanan sedang digunakan klien lain.",
                            _options.MaxResponseBytes, _options.WriteTimeout, token).ConfigureAwait(false);
                        await Task.Delay(30, token).ConfigureAwait(false);
                    }
                    catch { }
                    connected.Dispose();
                    continue;
                }

                lock (_sync) _connectedServers.Add(connected);
                var task = Task.Run(() => HandleClientAsync(connected, token), CancellationToken.None);
                lock (_sync) _clientTasks.Add(task);
                _ = task.ContinueWith(t =>
                {
                    lock (_sync) _clientTasks.Remove(t);
                }, TaskScheduler.Default);
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch (ObjectDisposedException)
            {
                server?.Dispose();
                if (token.IsCancellationRequested) break;
            }
            catch (Exception ex)
            {
                server?.Dispose();
                if (!token.IsCancellationRequested)
                {
                    _options.Log("accept error: " + ex.Message);
                    try { await Task.Delay(200, token).ConfigureAwait(false); } catch { break; }
                }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken token)
    {
        var session = new ClientSession();
        var limiter = new CommandRateLimiter(_options.MaxCommandsPerSecond, _options.BurstCommands, _options.ClockMs);
        try
        {
            using (server)
            {
                while (!token.IsCancellationRequested)
                {
                    string line;
                    try
                    {
                        line = await PipeProtocolIo.ReadLineAsync(
                            server, _options.MaxLineBytes, _options.IdleTimeout, token).ConfigureAwait(false);
                    }
                    catch (PipeProtocolException ex)
                    {
                        _options.Log("protocol error: " + ex.Message);
                        try
                        {
                            await PipeProtocolIo.WriteLineAsync(server, "ERR|" + ex.Message,
                                _options.MaxResponseBytes, _options.WriteTimeout, token).ConfigureAwait(false);
                        }
                        catch { }
                        break;
                    }

                    if (line == null) break;
                    if (!limiter.TryAcquire())
                    {
                        try
                        {
                            await PipeProtocolIo.WriteLineAsync(server, "ERR|Terlalu banyak perintah; coba lagi.",
                                _options.MaxResponseBytes, _options.WriteTimeout, token).ConfigureAwait(false);
                        }
                        catch { break; }
                        continue;
                    }

                    string[] responses = HandleCommand(line, session);
                    foreach (var response in responses)
                    {
                        await PipeProtocolIo.WriteLineAsync(server, response,
                            _options.MaxResponseBytes, _options.WriteTimeout, token).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (PipeProtocolException ex)
        {
            if (!token.IsCancellationRequested) _options.Log("client error: " + ex.Message);
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) _options.Log("client error: " + ex.Message);
        }
        finally
        {
            lock (_sync)
            {
                _connectedServers.Remove(server);
                if (_owner == session.Id)
                {
                    try
                    {
                        if (_led != null && _led.Controlling) _led.EndControl();
                    }
                    catch (Exception ex)
                    {
                        _options.Log("cleanup EndControl error: " + ex.Message);
                    }
                    _owner = null;
                }
            }
            Interlocked.Decrement(ref _activeClients);
        }
    }

    private string[] HandleCommand(string line, ClientSession session)
    {
        try
        {
            if (string.IsNullOrEmpty(line))
                return new[] { "ERR|Perintah kosong." };
            if (line.Length > _options.MaxLineBytes)
                return new[] { "ERR|Baris perintah terlalu panjang." };

            var parts = line.Split('|');
            string cmd = parts[0];
            switch (cmd)
            {
                case "PING":
                    if (parts.Length != 1) return Error("Argumen PING tidak valid.");
                    return new[] { "PONG" };

                case "INFO":
                    if (parts.Length != 1) return Error("Argumen INFO tidak valid.");
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        string info = Sanitize(_led.Info);
                        if (info.Length > 512) info = info.Substring(0, 512);
                        return new[] { $"OK|{_led.ChipId1}|{_led.ChipId2}|{_led.ChipRevision}|{_led.Slot}|{info}" };
                    }

                case "SNAP":
                    if (parts.Length != 1) return Error("Argumen SNAP tidak valid.");
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        var s = _led.ReadSnapshot();
                        return new[] { $"OK|{s.Kblt}|{s.Gpcra1}|{s.Dcr1}|{s.Ctr0}|{s.Ztier}" };
                    }

                case "BEGIN":
                    if (parts.Length != 1) return Error("Argumen BEGIN tidak valid.");
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        if (_owner == session.Id) return new[] { "OK" };
                        if (_owner != null)
                            return Error("Pipe sedang dikontrol klien lain.");
                        if (_led.Controlling)
                            return Error("Status kontrol EC tidak konsisten.");
                        _led.BeginControl();
                        _owner = session.Id;
                    }
                    return new[] { "OK" };

                case "DUTY":
                    if (parts.Length != 2 || !TryParseDuty(parts[1], out byte duty))
                        return Error("Nilai duty tidak valid.");
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        if (!IsOwner(session)) return Error("Tidak ada kontrol aktif milik klien ini.");
                        _led.SetDutyPwm(duty);
                    }
                    return new[] { "OK" };

                case "FORCE":
                    if (parts.Length != 2 || !TryParseDuty(parts[1], out byte forced))
                        return Error("Nilai duty tidak valid.");
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        if (!IsOwner(session)) return Error("Tidak ada kontrol aktif milik klien ini.");
                        _led.ForceDuty(forced);
                    }
                    return new[] { "OK" };

                case "OFF":
                    if (parts.Length != 1) return Error("Argumen OFF tidak valid.");
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        if (!IsOwner(session)) return Error("Tidak ada kontrol aktif milik klien ini.");
                        _led.SetOff();
                    }
                    return new[] { "OK" };

                case "END":
                    if (parts.Length != 1) return Error("Argumen END tidak valid.");
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        if (_owner == null || _owner != session.Id)
                            return Error("Tidak ada kontrol aktif milik klien ini.");
                        try
                        {
                            _led.EndControl();
                        }
                        finally
                        {
                            _owner = null;
                        }
                    }
                    return new[] { "OK" };

                case "TEST":
                    if (parts.Length != 1) return Error("Argumen TEST tidak valid.");
                    var logs = new List<string>();
                    lock (_sync)
                    {
                        if (_led == null) return Error("EC belum siap.");
                        if (!IsOwner(session)) return Error("Tidak ada kontrol aktif milik klien ini.");
                        _led.RunTestPattern(msg =>
                        {
                            if (logs.Count >= 128) return;
                            string safe = Sanitize(msg ?? "");
                            if (safe.Length > 256) safe = safe.Substring(0, 256);
                            logs.Add("LOG|" + safe);
                        });
                    }
                    logs.Add("DONE");
                    return logs.ToArray();

                default:
                    return Error("Perintah tidak dikenal.");
            }
        }
        catch (Exception ex)
        {
            _options.Log("command error: " + ex.Message);
            return Error(ex.Message);
        }
    }

    private bool IsOwner(ClientSession session) => _owner == session.Id;

    private static string[] Error(string message)
    {
        string safe = Sanitize(message);
        if (safe.Length > 512) safe = safe.Substring(0, 512);
        return new[] { "ERR|" + safe };
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Replace("|", " ").Replace("\r", " ").Replace("\n", " ");
    }

    private static bool TryParseDuty(string text, out byte duty)
    {
        duty = 0;
        if (string.IsNullOrEmpty(text) || text.Length > 3) return false;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] < '0' || text[i] > '9') return false;
        }
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return false;
        if (value < 0 || value > LedController.DutyMax) return false;
        duty = (byte)value;
        return true;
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
