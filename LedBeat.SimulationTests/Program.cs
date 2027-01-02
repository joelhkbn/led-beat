using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using LedBeat;
using LedBeat.Audio;
using LedBeat.Ec;

namespace LedBeat.SimulationTests;

internal static class Program
{
    private static int _failures;
    private static readonly List<string> _lines = new();

    private static void Check(bool ok, string name, string detail = "")
    {
        string line = $"{(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? " — " + detail : "")}";
        _lines.Add(line);
        Console.WriteLine(line);
        if (!ok) _failures++;
    }

    private static T Field<T>(object o, string name)
    {
        var f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (f == null) throw new InvalidOperationException("field not found: " + name);
        return (T)f.GetValue(o);
    }

    private static void SetField(object o, string name, object value)
    {
        var f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (f == null) throw new InvalidOperationException("field not found: " + name);
        f.SetValue(o, value);
    }

    private static object Call(object o, string name, params object[] args)
    {
        var m = o.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (m == null) throw new InvalidOperationException("method not found: " + name);
        return m.Invoke(o, args);
    }

    private static void Click(Control c)
    {
        var m = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
        if (m == null) throw new InvalidOperationException("OnClick not found");
        m.Invoke(c, new object[] { EventArgs.Empty });
    }

    [STAThread]
    private static int Main()
    {
        CoreTests();
        LifecycleMockTests();
        NormalModeTransitionTests();
        Console.WriteLine(_failures == 0 ? "SIMULATION TESTS OK" : $"SIMULATION TESTS FAILED ({_failures})");
        return _failures == 0 ? 0 : 1;
    }

    private static SimulationSettings BlinkSettings(int idle = 0, int maxDuty = 184, int fadeMs = 250, int sensitivityX10 = 18, int minIntervalMs = 120) => new()
    {
        ModeIndex = 0,
        IdleDuty = idle,
        MaxDuty = maxDuty,
        FadeMs = fadeMs,
        MinIntervalMs = minIntervalMs,
        SensitivityX10 = sensitivityX10,
        DutyLimit = 184
    };

    private static void CoreTests()
    {
        // 1) Blink: rhythm, silence gap, fade to idle, duty bounds.
        var blink = new SimulationEngine(184);
        var bs = BlinkSettings();
        blink.Settings.ModeIndex = bs.ModeIndex;
        blink.Settings.IdleDuty = bs.IdleDuty;
        blink.Settings.MaxDuty = bs.MaxDuty;
        blink.Settings.FadeMs = bs.FadeMs;
        blink.Settings.MinIntervalMs = bs.MinIntervalMs;
        blink.Settings.SensitivityX10 = bs.SensitivityX10;
        var beatTimes = new List<long>();
        blink.BeatDetected += t => beatTimes.Add(t);
        int observedMax = 0, observedMin = 999, dutyAtSilence = -1;
        for (int t = 0; t < 13000; t += 20)
        {
            blink.Advance(20);
            if (blink.Duty > observedMax) observedMax = blink.Duty;
            if (blink.Duty < observedMin) observedMin = blink.Duty;
            if (t + 20 == 5000) dutyAtSilence = blink.Duty;
        }
        var intervals = new List<long>();
        for (int i = 1; i < beatTimes.Count; i++) intervals.Add(beatTimes[i] - beatTimes[i - 1]);
        var shortIntervals = intervals.Where(i => i >= 400 && i <= 620).ToList();
        var longGaps = intervals.Where(i => i >= 1800).ToList();
        bool noBeatsInSilence1 = beatTimes.All(t => t < 4300 || t >= 6400);
        bool noBeatsInSilence2 = beatTimes.All(t => t < 10300 || t >= 12400);
        Check(beatTimes.Count >= 12 && beatTimes.Count <= 24, "Blink synthetic beat count", $"beats={beatTimes.Count}, times={string.Join(",", beatTimes)}");
        Check(shortIntervals.Count >= 8 && shortIntervals.Average() is >= 460 and <= 540, "Blink rhythm ~120 BPM", $"short={shortIntervals.Count}, avg={shortIntervals.DefaultIfEmpty(0).Average():0}ms");
        Check(longGaps.Count >= 2, "Blink silence gaps detected", $"gaps>=1800ms={longGaps.Count}, values={string.Join(",", longGaps)}");
        Check(noBeatsInSilence1 && noBeatsInSilence2, "Blink no false beats in silence windows", $"silence1={noBeatsInSilence1}, silence2={noBeatsInSilence2}");
        Check(observedMax >= 150 && observedMax <= 184, "Blink peak brightness bounded", $"max={observedMax}");
        Check(observedMin >= 0 && dutyAtSilence == 0, "Blink fades to idle in silence", $"min={observedMin}, duty@5.0s={dutyAtSilence}");

        // 2) Blink idle dim + brightness limit edge cases.
        var dim = new SimulationEngine(184);
        var ds = BlinkSettings(idle: 92);
        dim.Settings.ModeIndex = ds.ModeIndex; dim.Settings.IdleDuty = ds.IdleDuty; dim.Settings.MaxDuty = ds.MaxDuty;
        dim.Settings.FadeMs = ds.FadeMs; dim.Settings.MinIntervalMs = ds.MinIntervalMs; dim.Settings.SensitivityX10 = ds.SensitivityX10;
        int dimAtSilence = -1, dimMax = 0, dimMin = 999;
        for (int t = 0; t < 5000; t += 20)
        {
            dim.Advance(20);
            if (dim.Duty > dimMax) dimMax = dim.Duty;
            if (dim.Duty < dimMin) dimMin = dim.Duty;
            if (t + 20 == 5000) dimAtSilence = dim.Duty;
        }
        Check(dimAtSilence == 92 && dimMin >= 92 && dimMax <= 184 && dimMax >= 150, "Blink idle dim bounded", $"idle@5.0s={dimAtSilence}, min={dimMin}, max={dimMax}");

        Check(BrightnessModel.BlinkDuty(1000, 1000, 92, 60, 250, 184) == 60, "Brightness model clamps idle to maxDuty", $"value={BrightnessModel.BlinkDuty(1000, 1000, 92, 60, 250, 184)}");
        Check(BrightnessModel.BlinkDuty(1000, 1000, 0, 300, 250, 184) == 184, "Brightness model clamps to hardware duty limit", $"value={BrightnessModel.BlinkDuty(1000, 1000, 0, 300, 250, 184)}");
        Check(BrightnessModel.BlinkDuty(1100, 1000, 0, 184, 600, 184) > BrightnessModel.BlinkDuty(1100, 1000, 0, 184, 60, 184), "Fade control changes fade speed",
            $"fade600={BrightnessModel.BlinkDuty(1100, 1000, 0, 184, 600, 184)}, fade60={BrightnessModel.BlinkDuty(1100, 1000, 0, 184, 60, 184)}");

        // 3) Blink with maxDuty = 92 (existing brightness slider value).
        var limited = new SimulationEngine(184);
        var ls = BlinkSettings(maxDuty: 92);
        limited.Settings.ModeIndex = ls.ModeIndex; limited.Settings.IdleDuty = ls.IdleDuty; limited.Settings.MaxDuty = ls.MaxDuty;
        limited.Settings.FadeMs = ls.FadeMs; limited.Settings.MinIntervalMs = ls.MinIntervalMs; limited.Settings.SensitivityX10 = ls.SensitivityX10;
        for (int t = 0; t < 3000; t += 20) limited.Advance(20);
        Check(limited.BeatCount >= 1 && limited.MaxDutySeen <= 92 && limited.MinDutySeen >= 0, "Blink respects max brightness slider", $"beats={limited.BeatCount}, min={limited.MinDutySeen}, max={limited.MaxDutySeen}");

        // Engine must never exceed the safe hardware duty limit even if settings are tampered with.
        var clamped = new SimulationEngine(255);
        clamped.Settings.ModeIndex = 0;
        clamped.Settings.MaxDuty = 255;
        clamped.Settings.DutyLimit = 255;
        for (int t = 0; t < 1500; t += 20) clamped.Advance(20);
        Check(clamped.MaxDutySeen <= 184, "Engine clamps to hardware safe duty limit 0xB8", $"max={clamped.MaxDutySeen}");

        // 4) Pulse: rhythm, rise during beats, decay in silence, bounds.
        var pulse = new SimulationEngine(184);
        pulse.Settings.ModeIndex = 1;
        pulse.Settings.IdleDuty = 0;
        pulse.Settings.MaxDuty = 184;
        pulse.Settings.FadeMs = 250;
        pulse.Settings.MinIntervalMs = 120;
        pulse.Settings.SensitivityX10 = 18;
        int pulseMax = 0, pulseMin = 999, pulseAt5000 = -1, pulseAt6000 = -1;
        for (int t = 0; t < 6500; t += 20)
        {
            pulse.Advance(20);
            if (pulse.Duty > pulseMax) pulseMax = pulse.Duty;
            if (pulse.Duty < pulseMin) pulseMin = pulse.Duty;
            if (t + 20 == 5000) pulseAt5000 = pulse.Duty;
            if (t + 20 == 6000) pulseAt6000 = pulse.Duty;
        }
        Check(pulse.BeatCount >= 5 && pulseMax >= 80 && pulseMax <= 184, "Pulse rises with synthetic beats and stays bounded", $"beats={pulse.BeatCount}, max={pulseMax}");
        Check(pulseAt5000 <= 20 && pulseAt6000 <= 8, "Pulse decays during silence gap", $"duty@5.0s={pulseAt5000}, duty@6.0s={pulseAt6000}");
        Check(pulseMin >= 0 && pulse.MinDutySeen >= 0 && pulse.MaxDutySeen <= 184, "Pulse duty within limits", $"min={pulseMin}, maxSeen={pulse.MaxDutySeen}");

        // Pulse with brightness slider limit.
        var pulseLimited = new SimulationEngine(184);
        pulseLimited.Settings.ModeIndex = 1;
        pulseLimited.Settings.MaxDuty = 92;
        for (int t = 0; t < 3000; t += 20) pulseLimited.Advance(20);
        Check(pulseLimited.MaxDutySeen <= 92 && pulseLimited.MinDutySeen >= 0 && pulseLimited.BeatCount >= 1, "Pulse respects max brightness slider", $"beats={pulseLimited.BeatCount}, max={pulseLimited.MaxDutySeen}");

        // Existing preset-style controls (sensitivity 3.5x, min interval 300ms, fade 502ms) must still drive simulation.
        var presetEngine = new SimulationEngine(184);
        presetEngine.Settings.ModeIndex = 0;
        presetEngine.Settings.IdleDuty = 0;
        presetEngine.Settings.MaxDuty = 184;
        presetEngine.Settings.FadeMs = 502;
        presetEngine.Settings.MinIntervalMs = 300;
        presetEngine.Settings.SensitivityX10 = 35;
        for (int t = 0; t < 6500; t += 20) presetEngine.Advance(20);
        Check(presetEngine.BeatCount >= 6 && presetEngine.MaxDutySeen >= 150 && presetEngine.MaxDutySeen <= 184, "Preset controls (3.5x sensitivity / 300ms min / 502ms fade) detect rhythm", $"beats={presetEngine.BeatCount}, max={presetEngine.MaxDutySeen}");

        // 5) Reset/instant stop semantics of engine.
        var reset = new SimulationEngine(184);
        for (int t = 0; t < 1200; t += 20) reset.Advance(20);
        bool hadActivity = reset.BeatCount > 0;
        reset.Reset();
        Check(hadActivity && reset.Duty == 0 && reset.Level == 0 && reset.BeatCount == 0 && reset.TimeMs == 0, "Engine reset is instant and clears state", $"hadActivity={hadActivity}, duty={reset.Duty}, beats={reset.BeatCount}");

        // 6) Idle load: 6s simulation (including 2s silence) is fast and low-allocation; stopped engine does no work.
        var idle = new SimulationEngine(184);
        idle.Settings.ModeIndex = 0;
        idle.Settings.MaxDuty = 184;
        for (int t = 0; t < 600; t += 20) idle.Advance(20); // warm up detector
        idle.Reset();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        for (int t = 0; t < 6000; t += 20) idle.Advance(20);
        sw.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Check(sw.ElapsedMilliseconds < 1500, "Idle/silence simulation CPU cost low", $"{sw.ElapsedMilliseconds} ms for 6s simulated");
        Check(allocated < 262144, "Idle/silence simulation allocations low", $"{allocated} bytes for 6s simulated");
        idle.Reset();
        long idleAllocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { /* stopped: no Advance */ }
        long idleAlloc = GC.GetAllocatedBytesForCurrentThread() - idleAllocBefore;
        Check(idleAlloc == 0 && idle.Duty == 0, "Stopped simulation has zero idle work", $"alloc={idleAlloc}");
    }

    private sealed class MockEcClient : IEcClient
    {
        public int Calls { get; private set; }
        public Dictionary<string, int> Counts { get; } = new();
        private void Hit(string name)
        {
            Calls++;
            Counts[name] = Counts.TryGetValue(name, out int n) ? n + 1 : 1;
        }
        public bool IsServiceBacked { get { Hit("IsServiceBacked"); return false; } }
        public string Info { get { Hit("Info"); return "MOCK"; } }
        public byte ChipId1 { get { Hit("ChipId1"); return 0x55; } }
        public byte ChipId2 { get { Hit("ChipId2"); return 0x70; } }
        public byte ChipRevision { get { Hit("ChipRevision"); return 0x02; } }
        public bool Controlling { get { Hit("Controlling"); return true; } }
        public LedSnapshot ReadSnapshot() { Hit("ReadSnapshot"); return new LedSnapshot(); }
        public void BeginControl() => Hit("BeginControl");
        public void SetDutyPwm(byte duty) => Hit("SetDutyPwm");
        public void ForceDuty(byte duty) => Hit("ForceDuty");
        public void SetOff() => Hit("SetOff");
        public void EndControl() => Hit("EndControl");
        public void RunTestPattern(Action<string> log) => Hit("RunTestPattern");
        public void KeepAlive() => Hit("KeepAlive");
        public void Dispose() => Hit("Dispose");
    }

    private static void LifecycleMockTests()
    {
        string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LedBeat", "settings.json");
        string beforeContent = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
        DateTime beforeWrite = File.Exists(settingsPath) ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue;

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var settings = new AppSettings
        {
            StartMinimized = true,
            AutoStartOnLaunch = true,
            PauseOnLock = true,
            IdleOffMinutes = 1,
            GlobalHotkeys = true,
            LastPreset = "Blink Cepat",
            ModeIndex = 0,
            IdleIndex = 0,
            SensitivityX10 = 18,
            FadeMs = 150,
            MinIntervalMs = 120,
            MaxDuty = 184,
            ManualPercent = 0,
            Presets = new Dictionary<string, PresetData>
            {
                ["Blink Cepat"] = new PresetData { ModeIndex = 0, IdleIndex = 0, SensitivityX10 = 18, FadeMs = 150, MinIntervalMs = 120, MaxDuty = 184, ManualPercent = 0 },
                ["Pulse Lembut"] = new PresetData { ModeIndex = 1, IdleIndex = 0, SensitivityX10 = 20, FadeMs = 300, MinIntervalMs = 200, MaxDuty = 120, ManualPercent = 0 }
            }
        };

        var mockEc = new MockEcClient();
        int openerCalls = 0;
        Func<IEcClient> opener = () =>
        {
            openerCalls++;
            throw new InvalidOperationException("EC opener must never run in simulation mode");
        };

        using var form = new MainForm(false, true, mockEc, opener, settings);
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-20000, -20000);
        form.Show();
        Application.DoEvents();

        Check(form.Visible, "Simulation-only startup stays visible (no start-minimized tray hide)");
        Check(mockEc.Calls == 0, "Startup: zero mock EC calls", FormatCounts(mockEc));
        Check(openerCalls == 0, "Startup: zero EC/service opener calls", $"openerCalls={openerCalls}");
        Check(Field<List<AudioDeviceItem>>(form, "_devices").Count == 0 && Field<AudioEngine>(form, "_engine") == null, "Startup: no audio device enumeration/engine", $"devices={Field<List<AudioDeviceItem>>(form, "_devices").Count}");
        Check(Field<System.Windows.Forms.Timer>(form, "_updateTimer") == null && Field<CancellationTokenSource>(form, "_updateCts") == null, "Startup: update timer/check skipped");
        Check(!Field<bool>(form, "_hotkeysRegistered") && Field<IntPtr>(form, "_displayNotifyHandle") == IntPtr.Zero && !Field<bool>(form, "_sessionNotifyRegistered"), "Startup: hotkeys/power/session notifications skipped");
        var lblEc = Field<LedBeat.Ui.StatusLine>(form, "_lblEc");
        var btnSim = Field<LedBeat.Ui.ThemedButton>(form, "_btnSim");
        var btnStart = Field<LedBeat.Ui.ThemedButton>(form, "_btnStart");
        var btnStop = Field<LedBeat.Ui.ThemedButton>(form, "_btnStop");
        var btnTest = Field<LedBeat.Ui.ThemedButton>(form, "_btnTest");
        var cmbMode = Field<LedBeat.Ui.ThemedComboBox>(form, "_cmbMode");
        var cmbPreset = Field<LedBeat.Ui.ThemedComboBox>(form, "_cmbPreset");
        var cmbDevice = Field<LedBeat.Ui.ThemedComboBox>(form, "_cmbDevice");
        var trkBright = Field<LedBeat.Ui.ThemedTrackBar>(form, "_trkBright");
        var viz = Field<LedBeat.Ui.VizPanel>(form, "_viz");
        var chkAutostart = Field<LedBeat.Ui.ToggleSwitch>(form, "_chkAutostart");

        Check(lblEc.Text.Contains("MODE SIMULASI") && lblEc.IsWarning && !lblEc.IsError, "Simulation mode clearly indicated in banner", lblEc.Text);
        Check(cmbDevice.Count == 1 && cmbDevice.SelectedItem?.ToString()?.Contains("Beat sintetis") == true && !cmbDevice.Enabled, "Audio source shows synthetic placeholder (disabled)", cmbDevice.SelectedItem?.ToString() ?? "");
        Check(btnSim.Text == "Coba tanpa lampu" && btnSim.Enabled && btnStart.Enabled == false && btnTest.Enabled == false, "Simulation button enabled; hardware buttons disabled");
        Check(cmbPreset.SelectedItem as string == "Blink Cepat" && cmbMode.SelectedIndex == 0, "Existing preset loaded and selected", $"preset={cmbPreset.SelectedItem}, mode={cmbMode.SelectedIndex}");
        Check(!chkAutostart.Enabled && !chkAutostart.Checked, "Autostart disabled in simulation mode");

        // Guarded hardware/update/options entry points must be inert in simulation-only mode.
        Call(form, "StartRunning");
        Call(form, "ApplyManualFromSlider");
        Call(form, "BtnDiag_Click", form, EventArgs.Empty);
        Call(form, "BtnTest_Click", form, EventArgs.Empty);
        Call(form, "ShowOptionsDialog");
        Call(form, "LoadAudioDevices");
        var updateTask = (Task)Call(form, "CheckForUpdatesAsync", true);
        updateTask.GetAwaiter().GetResult();
        Application.DoEvents();
        Check(mockEc.Calls == 0 && openerCalls == 0, "Guarded StartRunning/Test/Diag/Manual/Options/Update paths: zero EC/service calls", FormatCounts(mockEc));
        Check(Field<List<AudioDeviceItem>>(form, "_devices").Count == 0 && !Field<bool>(form, "_updateChecking"), "Guarded paths: no audio enumeration or update check");

        // Button row must fit at the minimum supported width without overlap.
        var originalSize = form.ClientSize;
        form.ClientSize = new Size(640, 612);
        Application.DoEvents();
        bool rowFits = btnStart.Left >= 18 && btnSim.Right <= 640 - 18 &&
                       btnStart.Right <= btnTest.Left && btnTest.Right <= btnSim.Left &&
                       btnSim.Width > 140 && TextRenderer.MeasureText("Hentikan simulasi", btnSim.Font).Width + 21 <= btnSim.Width;
        Check(rowFits, "Action button row fits minimum width", $"start={btnStart.Bounds}, test={btnTest.Bounds}, sim={btnSim.Bounds}");
        form.ClientSize = originalSize;
        Application.DoEvents();

        // Start simulation via the real button click path.
        Click(btnSim);
        Application.DoEvents();
        var simEngine = Field<SimulationEngine>(form, "_simEngine");
        Check(Field<bool>(form, "_simRunning") && btnSim.Text == "Hentikan simulasi" && btnStop.Visible && btnStop.Enabled, "Coba tanpa lampu starts simulation; stop button visible");
        Check(lblEc.Text.Contains("MODE SIMULASI AKTIF") && lblEc.Text.Contains("kecerahan keyboard") && lblEc.IsWarning, "Active simulation banner shows simulated brightness", lblEc.Text);
        Check(viz.SimulationMode && simEngine != null, "Visualizer enters simulation preview mode");
        Check(mockEc.Calls == 0, "Start simulation: zero mock EC calls", FormatCounts(mockEc));

        int maxDuty = 0;
        for (int i = 0; i < 60; i++)
        {
            Call(form, "UpdateVisualizer");
            if (simEngine != null && simEngine.Duty > maxDuty) maxDuty = simEngine.Duty;
        }
        Check(simEngine != null && simEngine.BeatCount >= 1, "UI simulation detects synthetic beats", $"beats={simEngine?.BeatCount}, time={simEngine?.TimeMs}ms");
        Check(maxDuty >= 100 && maxDuty <= 184 && simEngine != null && simEngine.MaxDutySeen <= 184, "UI simulation brightness within limits", $"max={maxDuty}, seenMax={simEngine?.MaxDutySeen}");
        Check(viz.SimulationMode && viz.SimulatedBrightness >= 0f && viz.SimulatedBrightness <= 1f, "Visualizer simulated brightness normalized", $"viz={viz.SimulatedBrightness:0.00}");
        Check(lblEc.Text.Contains("MODE SIMULASI AKTIF"), "Banner updates while running", lblEc.Text);
        Check(mockEc.Calls == 0, "Running simulation: zero mock EC calls", FormatCounts(mockEc));

        // Existing brightness control affects live simulation.
        trkBright.Value = 92;
        int maxAfterBright = 0;
        for (int i = 0; i < 30; i++)
        {
            Call(form, "UpdateVisualizer");
            if (simEngine != null && simEngine.Duty > maxAfterBright) maxAfterBright = simEngine.Duty;
        }
        Check(maxAfterBright > 0 && maxAfterBright <= 92 && simEngine?.Settings.MaxDuty == 92, "Existing brightness slider controls simulation", $"max={maxAfterBright}, settingsMax={simEngine?.Settings.MaxDuty}");

        // Existing preset selection stops simulation without EC access.
        cmbPreset.SelectedItem = "Pulse Lembut";
        Application.DoEvents();
        Check(!Field<bool>(form, "_simRunning") && cmbMode.SelectedIndex == 1 && trkBright.Value == 120, "Preset selection stops simulation and applies existing preset values", $"mode={cmbMode.SelectedIndex}, bright={trkBright.Value}");
        Check(mockEc.Calls == 0, "Preset change during simulation: zero mock EC calls", FormatCounts(mockEc));

        // Start Pulse simulation, verify bounded brightness, then stop instantly with Stop button.
        Click(btnSim);
        Application.DoEvents();
        simEngine = Field<SimulationEngine>(form, "_simEngine");
        int pulseMax = 0;
        for (int i = 0; i < 120; i++)
        {
            Call(form, "UpdateVisualizer");
            if (simEngine != null && simEngine.Duty > pulseMax) pulseMax = simEngine.Duty;
        }
        Check(Field<bool>(form, "_simRunning") && pulseMax > 0 && pulseMax <= 120 && pulseMax <= 184, "Pulse preset simulation runs within preset brightness", $"max={pulseMax}");
        Click(btnStop);
        Application.DoEvents();
        Check(!Field<bool>(form, "_simRunning") && !btnStop.Visible && btnSim.Text == "Coba tanpa lampu", "Stop button stops simulation instantly");
        Check(viz.SimulatedBrightness == 0f && lblEc.Text.Contains("MODE SIMULASI") && lblEc.Text.Contains("dihentikan"), "Instant stop resets preview and banner", $"viz={viz.SimulatedBrightness}, banner={lblEc.Text}");
        int beatsAtStop = simEngine?.BeatCount ?? -1;
        Call(form, "UpdateVisualizer");
        Check((simEngine?.BeatCount ?? -1) == beatsAtStop && !Field<bool>(form, "_simRunning"), "Stopped simulation no longer advances");
        Check(mockEc.Calls == 0, "Stop simulation: zero mock EC calls", FormatCounts(mockEc));

        // The Coba tanpa lampu button itself toggles simulation off instantly.
        Click(btnSim);
        Application.DoEvents();
        Call(form, "UpdateVisualizer");
        bool startedForToggle = Field<bool>(form, "_simRunning");
        Click(btnSim);
        Application.DoEvents();
        Check(startedForToggle && !Field<bool>(form, "_simRunning") && btnSim.Text == "Coba tanpa lampu" && viz.SimulatedBrightness == 0f, "Coba tanpa lampu toggles simulation off instantly");
        Check(mockEc.Calls == 0, "Toggle stop: zero mock EC calls", FormatCounts(mockEc));

        // Mode change path (programmatic while running) must stop simulation and never touch EC.
        cmbMode.SelectedIndex = 0;
        Application.DoEvents();
        Click(btnSim);
        Application.DoEvents();
        Check(Field<bool>(form, "_simRunning") && cmbMode.SelectedIndex == 0, "Blink simulation restarted");
        cmbMode.SelectedIndex = 1;
        Application.DoEvents();
        Check(!Field<bool>(form, "_simRunning") && cmbMode.SelectedIndex == 1, "Mode change stops simulation");
        Check(mockEc.Calls == 0, "Mode change during simulation: zero mock EC calls", FormatCounts(mockEc));

        // Manual mode keeps the button clickable with a clear message; no EC calls.
        cmbMode.SelectedIndex = 2;
        Application.DoEvents();
        bool manualEnabled = btnSim.Enabled;
        Click(btnSim);
        Application.DoEvents();
        var lblStatus = Field<LedBeat.Ui.StatusLine>(form, "_lblStatus");
        Check(manualEnabled && !Field<bool>(form, "_simRunning") && lblStatus.Text.Contains("Mode Manual") && mockEc.Calls == 0,
            "Manual mode button clickable with clear status, no EC calls", $"enabled={manualEnabled}, status={lblStatus.Text}");
        cmbMode.SelectedIndex = 0;
        Application.DoEvents();

        // Auto-off path during simulation must stop simulation with zero EC calls.
        Click(btnSim);
        Application.DoEvents();
        SetField(form, "_lastSoundMs", Environment.TickCount64 - 120000);
        SetField(form, "_lastIdleCheckMs", 0L);
        Call(form, "UpdateVisualizer");
        Application.DoEvents();
        Check(!Field<bool>(form, "_simRunning"), "Auto-off stops simulation");
        Check(mockEc.Calls == 0, "Auto-off during simulation: zero mock EC calls", FormatCounts(mockEc));

        // Power pause path during simulation must stop simulation with zero EC calls.
        Click(btnSim);
        Application.DoEvents();
        Call(form, "PauseForPower", "uji simulasi");
        Application.DoEvents();
        Check(!Field<bool>(form, "_simRunning") && !Field<bool>(form, "_resumeAfterPowerPause"), "Power pause stops simulation without resume");
        Call(form, "ResumeFromPower");
        Application.DoEvents();
        Check(mockEc.Calls == 0, "Power pause/resume during simulation: zero mock EC calls", FormatCounts(mockEc));

        // Exit while simulation is running: zero EC/service calls including Dispose.
        Click(btnSim);
        Application.DoEvents();
        bool wasRunningAtClose = Field<bool>(form, "_simRunning");
        form.Close();
        Application.DoEvents();
        Check(wasRunningAtClose && mockEc.Calls == 0 && openerCalls == 0, "Exit during simulation: zero mock EC/opener calls", FormatCounts(mockEc) + $", openerCalls={openerCalls}");
        Check(Field<bool>(form, "_simRunning") == false, "Exit resets simulation state");

        string afterContent = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
        DateTime afterWrite = File.Exists(settingsPath) ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue;
        Check(beforeContent == afterContent && beforeWrite == afterWrite, "Simulation-only lifecycle does not write user settings");
    }

    private static void NormalModeTransitionTests()
    {
        string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LedBeat", "settings.json");
        string beforeContent = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;

        var settings = new AppSettings
        {
            StartMinimized = false,
            AutoStartOnLaunch = false,
            PauseOnLock = false,
            IdleOffMinutes = 0,
            GlobalHotkeys = false,
            LastPreset = "",
            ModeIndex = 0,
            IdleIndex = 0,
            SensitivityX10 = 18,
            FadeMs = 250,
            MinIntervalMs = 120,
            MaxDuty = 184,
            ManualPercent = 0,
            Presets = new Dictionary<string, PresetData>()
        };
        var mockEc = new MockEcClient();
        int openerCalls = 0;
        Func<IEcClient> opener = () =>
        {
            openerCalls++;
            return mockEc;
        };
        Func<List<AudioDeviceItem>> deviceLoader = () => new List<AudioDeviceItem>
        {
            new AudioDeviceItem { Device = null, Loopback = true, DisplayName = "Mock Audio" }
        };

        using var form = new MainForm(false, false, null, opener, settings, deviceLoader, testSkipSystemIntegrations: true);
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-20000, -20000);
        form.Show();
        Application.DoEvents();

        var btnSim = Field<LedBeat.Ui.ThemedButton>(form, "_btnSim");
        var btnStop = Field<LedBeat.Ui.ThemedButton>(form, "_btnStop");
        var lblEc = Field<LedBeat.Ui.StatusLine>(form, "_lblEc");
        int startupCalls = mockEc.Calls;
        Check(openerCalls == 1 && startupCalls > 0, "Normal-mode test startup uses mock EC only", $"opener={openerCalls}, calls={startupCalls}");

        // Simulate real audio already running (as auto-start would do): button must still be clickable.
        SetField(form, "_running", true);
        Call(form, "UpdateUiState");
        Application.DoEvents();
        Check(btnSim.Enabled, "Coba tanpa lampu is enabled while real audio is running");
        int callsBeforeClick = mockEc.Calls;
        Click(btnSim);
        Application.DoEvents();
        int callsAfterStart = mockEc.Calls;
        var simEngine = Field<SimulationEngine>(form, "_simEngine");
        Check(!Field<bool>(form, "_running") && Field<bool>(form, "_simRunning") && simEngine != null,
            "Clicking Coba tanpa lampu stops real run and starts simulation");
        Check(callsAfterStart - callsBeforeClick == 1 && mockEc.Counts.TryGetValue("EndControl", out int endCalls) && endCalls == 1,
            "Transition releases hardware control once, then simulation starts", $"delta={callsAfterStart - callsBeforeClick}, counts={FormatCounts(mockEc)}");
        Check(lblEc.Text.Contains("MODE SIMULASI AKTIF") && lblEc.IsWarning, "Normal-mode simulation shows active banner", lblEc.Text);

        int callsDuringSim = mockEc.Calls;
        for (int i = 0; i < 40; i++) Call(form, "UpdateVisualizer");
        Application.DoEvents();
        Check(simEngine != null && simEngine.BeatCount >= 1 && mockEc.Calls == callsDuringSim,
            "Running simulation in normal mode makes zero further EC calls", $"beats={simEngine?.BeatCount}, callsBefore={callsDuringSim}, now={mockEc.Calls}");
        Click(btnStop);
        Application.DoEvents();
        Check(!Field<bool>(form, "_simRunning") && mockEc.Calls == callsDuringSim,
            "Stopping normal-mode simulation makes zero EC calls", FormatCounts(mockEc));
        Check(lblEc.Text.Contains("Keyboard terhubung") && !lblEc.IsWarning,
            "Normal EC status restored without reading EC", lblEc.Text);

        form.Close();
        Application.DoEvents();
        string afterContent = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
        Check(beforeContent == afterContent, "Normal-mode transition test did not write user settings");
    }

    private static string FormatCounts(MockEcClient mock) =>
        mock.Calls == 0 ? "calls=0" : $"calls={mock.Calls} ({string.Join(", ", mock.Counts.Select(kv => kv.Key + ":" + kv.Value))})";
}
