using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using LedBeat.Audio;
using LedBeat.Ec;
using LedBeat.Ui;
using LedBeat.Update;

namespace LedBeat;

public sealed class MainForm : Form
{
    private IEcClient _led;
    private List<AudioDeviceItem> _devices = new();
    private AudioEngine _engine;
    private BeatDetector _detector;
    private SimulationEngine _simEngine;
    private bool _simRunning;
    private bool _simulationOnly;
    private string _normalEcText;
    private bool _normalEcIsError;
    private readonly Func<IEcClient> _ecOpener;
    private readonly AppSettings _testSettingsOverride;
    private readonly Func<List<AudioDeviceItem>> _deviceLoader;
    private readonly bool _skipSystemIntegrations;
    private System.Windows.Forms.Timer _uiTimer;
    private System.Windows.Forms.Timer _saveTimer;
    private AppSettings _settings = new();
    private string _currentPreset = "";
    private bool _suppressPresetChange;
    private bool _suppressManualChange;
    private readonly object _applyLock = new();
    private bool _running;
    private bool _busyTest;
    private bool _suppressModeChange;
    private int _modeIndex; // 0 = Beat, 1 = Pulse, 2 = Manual
    private Bitmap _bgCache;
    private Bitmap _headerStrip;

    // audio-thread shared settings
    private int _fadeMs = 250;
    private int _minIntervalMs = 120;
    private int _maxDuty = LedController.DutyMax;
    private int _idleDuty = 0;
    private int _modeForAudio;
    private int _sensitivityX10 = 18;
    private long _beatStartMs = long.MinValue;
    private long _uiBeatFlashUntil;
    private long _lastAudioMs;
    private double _pulseEnv;
    private float _uiLevel;
    private bool _appliedOn;
    private byte _appliedDuty = 255;
    private long _lastDutySentMs;
    private string _lastAudioEcError;
    private string _lastShownAudioEcError;
    private byte _manualDuty;

    // controls
    private StatusLine _lblEc, _lblStatus;
    private ThemedComboBox _cmbDevice, _cmbMode, _cmbIdle, _cmbPreset;
    private ThemedButton _btnRefresh, _btnSavePreset, _btnDelPreset;
    private ThemedTrackBar _trkSens, _trkFade, _trkInterval, _trkBright, _trkManual;
    private ValueBadge _lblSens, _lblFade, _lblInterval, _lblBright, _lblManual;
    private ThemedButton _btnOff, _btnDim, _btnHigh;
    private ThemedButton _btnStart, _btnStop, _btnTest, _btnDiag, _btnSim;
    private VizPanel _viz;
    private GlassCard _cardAudio, _cardMode, _cardSettings, _cardManual;
    private Label _lblPreset, _lblCreator, _lblIdle, _lblMode;
    private SectionToggle _toggleAdvanced, _toggleManual;
    private readonly Label[] _sliderLabels = new Label[4];
    private int _baseHeight = BaseHeight;
    private const int BaseHeight = 612;
    private bool _resizing;
    private Bitmap _dragSnapshot;
    private IntPtr _dragHBitmap;
    private Size _dragStartSize;
    private bool _dragPreviewActive;
    private List<Control> _dragHidden;
    private int _layoutW = -1, _layoutH = -1;
    private ToolTip _refreshTip;
    private ToggleSwitch _chkAutostart;
    private ThemedButton _btnGuide;
    private bool _suppressAutostart;
    private NotifyIcon _trayIcon;
    private ContextMenuStrip _trayMenu;
    private ToolStripMenuItem _trayCheckItem;
    private ToolStripMenuItem _trayStartItem;
    private ToolStripMenuItem _trayOptionsItem;
    private readonly ToolStripMenuItem[] _trayModeItems = new ToolStripMenuItem[3];
    private bool _trayHintShown;
    private ThemedButton _btnUpdate;
    private ToolTip _updateTip;
    private ThemedButton _btnOptions;
    private ThemedButton _btnMore;
    private ToolStripMenuItem _moreUpdateItem;
    private ToolTip _optionsTip;
    private WindowButton _btnMin, _btnMax, _btnClose;
    private IntPtr _displayNotifyHandle;
    private bool _sessionNotifyRegistered;
    private bool _blockLock;
    private bool _blockDisplay;
    private bool _blockSuspend;
    private bool _powerPaused;
    private bool _resumeAfterPowerPause;
    private byte _pausedManualDuty;
    private long _lastSoundMs;
    private long _lastIdleCheckMs;
    private bool _hotkeysRegistered;

    private const int HotkeyToggle = 1;
    private const int HotkeyModeBeat = 2;
    private const int HotkeyModePulse = 3;
    private const int HotkeyModeManual = 4;
    private const int HotkeyToggleWindow = 5;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]
    private static extern int SetStretchBltMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")]
    private static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr prev);
    [DllImport("gdi32.dll")]
    private static extern bool StretchBlt(IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest,
        IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, uint rop);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegisterWindowMessage(string lpString);
    private static readonly int WmShowExistingInstance = RegisterWindowMessage("LedBeat.ShowExistingInstance");
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSRegisterSessionNotification(IntPtr hWnd, uint flags);
    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSUnRegisterSessionNotification(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerBroadcastSetting
    {
        public Guid PowerSetting;
        public uint DataLength;
        public byte Data;
    }

    private static readonly Guid GuidConsoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");
    private UpdateInfo _availableUpdate;
    private bool _updateChecking;
    private bool _updating;
    private bool _updateNotified;
    private System.Windows.Forms.Timer _updateTimer;
    private CancellationTokenSource _updateCts;

    private readonly bool _preview;

    public MainForm(bool preview = false, bool simulationOnly = false)
        : this(preview, simulationOnly, null, null, null, null, false)
    {
    }

    internal MainForm(bool preview, bool simulationOnly, IEcClient testHardware,
        Func<IEcClient> testEcOpener = null, AppSettings testSettings = null,
        Func<List<AudioDeviceItem>> testDeviceLoader = null, bool testSkipSystemIntegrations = false)
    {
        _preview = preview && !simulationOnly;
        _simulationOnly = simulationOnly;
        _ecOpener = testEcOpener;
        _testSettingsOverride = testSettings;
        _deviceLoader = testDeviceLoader;
        _skipSystemIntegrations = testSkipSystemIntegrations;
        if (simulationOnly) _led = testHardware;
        Text = "LED Beat — Lampu Keyboard Mengikuti Irama Lagu";
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = Theme.Sz(this, 660, BaseHeight);
        MinimumSize = Theme.Sz(this, 640, BaseHeight);
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = true;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Charcoal;
        ForeColor = Theme.TextMain;
        Font = Theme.MakeText(9.5f);
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);

        Icon appIcon = SystemIcons.Application;
        try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; } catch { }
        Icon = appIcon;
        WindowChrome.ApplyDarkTitleBar(this);
        InitTrayIcon(appIcon);

        BuildUi();
        DpiChanged += MainForm_DpiChanged;
        Load += MainForm_Load;
        FormClosing += MainForm_FormClosing;
        Shown += MainForm_Shown;
        ResizeBegin += (_, _) => BeginInteractiveResize();
        ResizeEnd += (_, _) => EndInteractiveResize();
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
            {
                BeginInvoke(new Action(HideToTray));
                return;
            }
            if (_dragPreviewActive ||
                (_resizing && _dragSnapshot != null && ClientSize != _dragStartSize))
            {
                ActivateDragPreview();
                Invalidate();
                return;
            }
            if (WindowState != FormWindowState.Normal) _resizing = false;
            UpdateWindowButtons();
            LayoutUi();
            if (!_resizing) RebuildBackground();
            Invalidate();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000;
            return cp;
        }
    }

    private void MainForm_DpiChanged(object sender, DpiChangedEventArgs e)
    {
        float oldS = e.DeviceDpiOld / 96f;
        float newS = e.DeviceDpiNew / 96f;
        _layoutW = _layoutH = -1;
        int minW = (int)Math.Round(640 * newS);
        int minH = (int)Math.Round(_baseHeight * newS);
        MinimumSize = new Size(minW, minH);
        if (WindowState == FormWindowState.Normal && oldS > 0f)
        {
            int w = (int)Math.Round(ClientSize.Width * newS / oldS);
            int h = (int)Math.Round(ClientSize.Height * newS / oldS);
            ClientSize = new Size(Math.Max(minW, w), Math.Max(minH, h));
        }
        else if (WindowState == FormWindowState.Maximized)
        {
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
        }
        LayoutUi();
        RebuildBackground();
        Invalidate(true);
    }

    private void ToggleMaximize()
    {
        if (WindowState == FormWindowState.Maximized)
        {
            WindowState = FormWindowState.Normal;
        }
        else
        {
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = FormWindowState.Maximized;
        }
        UpdateWindowButtons();
    }

    private void UpdateWindowButtons()
    {
        if (_btnMax == null) return;
        var kind = WindowState == FormWindowState.Maximized ? WindowButtonKind.Restore : WindowButtonKind.Maximize;
        if (_btnMax.Kind != kind)
        {
            _btnMax.Kind = kind;
            _btnMax.Invalidate();
        }
    }

    private void InitTrayIcon(Icon appIcon)
    {
        _trayMenu = new ContextMenuStrip();
        var openItem = new ToolStripMenuItem("Buka LED Beat");
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        openItem.Click += (_, _) => RestoreFromTray();
        _trayStartItem = new ToolStripMenuItem("Mulai");
        _trayStartItem.Click += (_, _) => TrayToggleStart();
        var modeMenu = new ToolStripMenuItem("Mode");
        string[] modeNames = { "Kedip saat Beat", "Pulsa Bass", "Manual (Slider)" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var item = new ToolStripMenuItem(modeNames[i]);
            item.Click += (_, _) => SelectModeFromTray(idx);
            _trayModeItems[i] = item;
            modeMenu.DropDownItems.Add(item);
        }
        var exitItem = new ToolStripMenuItem("Keluar");
        exitItem.Click += (_, _) => ExitFromTray();
        _trayCheckItem = new ToolStripMenuItem("Cek Update");
        _trayCheckItem.Click += async (_, _) =>
        {
            RestoreFromTray();
            if (_availableUpdate != null) await ShowUpdateDialogAsync();
            else await CheckForUpdatesAsync(true);
        };
        _trayOptionsItem = new ToolStripMenuItem("Opsi…");
        _trayOptionsItem.Click += (_, _) =>
        {
            RestoreFromTray();
            ShowOptionsDialog();
        };
        _trayMenu.Items.Add(openItem);
        _trayMenu.Items.Add(_trayStartItem);
        _trayMenu.Items.Add(modeMenu);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(_trayCheckItem);
        _trayMenu.Items.Add(_trayOptionsItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(exitItem);
        _trayMenu.Opening += (_, _) => UpdateTrayMenuState();

        Icon trayGlyph = SystemIcons.Application;
        try { trayGlyph = new Icon(appIcon, SystemInformation.SmallIconSize); } catch { }
        _trayIcon = new NotifyIcon
        {
            Icon = trayGlyph,
            Text = "LED Beat",
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) RestoreFromTray();
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    private void HideToTray()
    {
        if (!Visible || IsDisposed) return;
        Hide();
        if (!_trayHintShown)
        {
            _trayHintShown = true;
            try
            {
                string how = _settings != null && _settings.GlobalHotkeys
                    ? " Klik ikonnya atau tekan Ctrl+Alt+M untuk membuka jendela."
                    : " Klik ikonnya untuk membuka jendela.";
                _trayIcon.ShowBalloonTip(3000, "LED Beat",
                    "LED Beat berjalan di tray." + how, ToolTipIcon.Info);
            }
            catch { }
        }
    }

    private void RestoreFromTray()
    {
        if (IsDisposed) return;
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        ShowInTaskbar = true;
        Activate();
        BringToFront();
        try
        {
            IntPtr fg = GetForegroundWindow();
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
            uint curThread = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != curThread &&
                            AttachThreadInput(curThread, fgThread, true);
            try
            {
                if (IsHandleCreated) SetForegroundWindow(Handle);
            }
            finally
            {
                if (attached) AttachThreadInput(curThread, fgThread, false);
            }
        }
        catch { }
    }

    private void ExitFromTray()
    {
        if (_trayIcon != null) _trayIcon.Visible = false;
        Close();
    }

    private void TrayToggleStart()
    {
        if (_simRunning)
        {
            StopSimulation();
            UpdateVisualizer();
            return;
        }
        if (_running)
        {
            StopRunning();
            return;
        }
        if (_modeIndex == 2)
        {
            RestoreFromTray();
            ShowStatus("Mode Manual aktif — pilih mode Kedip/Pulsa dulu.");
            return;
        }
        if (_simulationOnly)
        {
            StartSimulation();
            return;
        }
        if (_led == null)
        {
            RestoreFromTray();
            ShowStatus("EC tidak tersedia — klik Coba tanpa lampu untuk simulasi tanpa perangkat.");
            return;
        }
        StartRunning();
    }

    private void SelectModeFromTray(int idx)
    {
        if (idx == _modeIndex || _busyTest) return;
        if (_running) StopRunning();
        if (_simRunning) StopSimulation(false);
        _cmbMode.SelectedIndex = idx;
    }

    private void UpdateTrayMenuState()
    {
        string modeName = _modeIndex == 0 ? "Kedip" : _modeIndex == 1 ? "Pulsa" : "Manual";
        string state = _running ? "Berjalan" : _simRunning ? "Simulasi" : _simulationOnly ? "Mode simulasi" : _powerPaused ? "Dijeda" : "Siap";
        try { if (_trayIcon != null) _trayIcon.Text = $"LED Beat — {state} ({modeName})"; } catch { }
        if (_trayStartItem != null)
        {
            _trayStartItem.Text = (_running || _simRunning) ? "Berhenti" : "Mulai";
            _trayStartItem.Enabled = _simulationOnly
                ? (_running || _simRunning || _modeIndex != 2)
                : ((_led != null || _preview) && (_running || _simRunning || _modeIndex != 2));
        }
        if (_trayOptionsItem != null) _trayOptionsItem.Enabled = !_simulationOnly;
        if (_trayCheckItem != null) _trayCheckItem.Enabled = !_simulationOnly;
        for (int i = 0; i < _trayModeItems.Length; i++)
            if (_trayModeItems[i] != null) _trayModeItems[i].Checked = _modeIndex == i;
    }

    private void ShowOptionsDialog()
    {
        if (_simulationOnly) return;
        if (!Visible) RestoreFromTray();
        using var dlg = new OptionsForm(_settings);
        if (DialogHelper.ShowDialog(dlg, this) != DialogResult.OK) return;
        _settings.StartMinimized = dlg.StartMinimized;
        _settings.AutoStartOnLaunch = dlg.AutoStartOnLaunch;
        _settings.PauseOnLock = dlg.PauseOnLock;
        _settings.IdleOffMinutes = dlg.IdleOffMinutes;
        _settings.GlobalHotkeys = dlg.GlobalHotkeys;
        SaveSettingsNow();
        ApplyHotkeys();
        UpdatePowerPause();
        ShowStatus("Opsi disimpan.");
    }

    private void ApplyHotkeys()
    {
        UnregisterHotkeys();
        if (_simulationOnly || _skipSystemIntegrations) return;
        if (_settings != null && _settings.GlobalHotkeys) RegisterHotkeys();
    }

    private void RegisterHotkeys()
    {
        if (_simulationOnly || _skipSystemIntegrations || !IsHandleCreated) return;
        const uint mods = 0x0001 | 0x0002 | 0x4000;
        RegisterHotKey(Handle, HotkeyToggle, mods, (uint)Keys.L);
        RegisterHotKey(Handle, HotkeyModeBeat, mods, (uint)Keys.D1);
        RegisterHotKey(Handle, HotkeyModePulse, mods, (uint)Keys.D2);
        RegisterHotKey(Handle, HotkeyModeManual, mods, (uint)Keys.D3);
        RegisterHotKey(Handle, HotkeyToggleWindow, mods, (uint)Keys.M);
        _hotkeysRegistered = true;
    }

    private void UnregisterHotkeys()
    {
        if (!_hotkeysRegistered || !IsHandleCreated) return;
        try
        {
            UnregisterHotKey(Handle, HotkeyToggle);
            UnregisterHotKey(Handle, HotkeyModeBeat);
            UnregisterHotKey(Handle, HotkeyModePulse);
            UnregisterHotKey(Handle, HotkeyModeManual);
            UnregisterHotKey(Handle, HotkeyToggleWindow);
        }
        catch { }
        _hotkeysRegistered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (WmShowExistingInstance != 0 && m.Msg == WmShowExistingInstance)
        {
            RestoreFromTray();
            return;
        }
        if (m.Msg == 0x0084)
        {
            base.WndProc(ref m);
            if ((int)m.Result == 1 && WindowState != FormWindowState.Minimized)
            {
                long lp = m.LParam.ToInt64();
                int sx = (short)(lp & 0xFFFF);
                int sy = (short)((lp >> 16) & 0xFFFF);
                Point p = PointToClient(new Point(sx, sy));
                if (WindowState == FormWindowState.Normal)
                {
                    int edge = Theme.Si(this, 7);
                    bool left = p.X < edge;
                    bool right = p.X >= ClientSize.Width - edge;
                    bool top = p.Y < edge;
                    bool bottom = p.Y >= ClientSize.Height - edge;
                    if (left && top) m.Result = (IntPtr)13;
                    else if (right && top) m.Result = (IntPtr)14;
                    else if (left && bottom) m.Result = (IntPtr)16;
                    else if (right && bottom) m.Result = (IntPtr)17;
                    else if (left) m.Result = (IntPtr)10;
                    else if (right) m.Result = (IntPtr)11;
                    else if (top) m.Result = (IntPtr)12;
                    else if (bottom) m.Result = (IntPtr)15;
                    else if (p.Y < Theme.Si(this, 72)) m.Result = (IntPtr)2;
                }
                else if (WindowState == FormWindowState.Maximized && p.Y < Theme.Si(this, 72))
                {
                    m.Result = (IntPtr)2;
                }
            }
            return;
        }
        if (m.Msg == 0x00A3)
        {
            if (m.WParam.ToInt32() == 2)
            {
                ToggleMaximize();
                return;
            }
        }
        if (m.Msg == 0x0312)
        {
            HandleHotkey(m.WParam.ToInt32());
        }
        else if (m.Msg == 0x0218)
        {
            HandlePowerBroadcast(m.WParam, m.LParam);
        }
        else if (m.Msg == 0x02B1)
        {
            HandleSessionChange(m.WParam);
        }
        base.WndProc(ref m);
    }

    private void HandleHotkey(int id)
    {
        switch (id)
        {
            case HotkeyToggle:
                if (_running) StopRunning();
                else if (_simRunning) { StopSimulation(); UpdateVisualizer(); }
                else if (_modeIndex == 2) ShowStatus("Mode Manual aktif — Ctrl+Alt+1/2 untuk mode Beat/Pulsa.");
                else if (_simulationOnly && !_busyTest) StartSimulation();
                else if (!_simulationOnly && _led != null && !_busyTest) StartRunning();
                break;
            case HotkeyModeBeat:
                SelectModeFromTray(0);
                break;
            case HotkeyModePulse:
                SelectModeFromTray(1);
                break;
            case HotkeyModeManual:
                SelectModeFromTray(2);
                break;
            case HotkeyToggleWindow:
                if (Visible) HideToTray();
                else RestoreFromTray();
                break;
        }
    }

    private void HandleSessionChange(IntPtr wParam)
    {
        int code = wParam.ToInt32();
        if (code == 0x7 || code == 0x2)
        {
            _blockLock = true;
            UpdatePowerPause("layar terkunci");
        }
        else if (code == 0x8 || code == 0x1)
        {
            _blockLock = false;
            UpdatePowerPause();
        }
    }

    private void HandlePowerBroadcast(IntPtr wParam, IntPtr lParam)
    {
        int code = wParam.ToInt32();
        if (code == 0x0004)
        {
            _blockSuspend = true;
            UpdatePowerPause("laptop sleep");
        }
        else if (code == 0x0007 || code == 0x0012)
        {
            _blockSuspend = false;
            UpdatePowerPause();
        }
        else if (code == 0x8013 && lParam != IntPtr.Zero)
        {
            try
            {
                var setting = Marshal.PtrToStructure<PowerBroadcastSetting>(lParam);
                if (setting.PowerSetting == GuidConsoleDisplayState)
                {
                    byte state = setting.Data;
                    if (state == 0)
                    {
                        _blockDisplay = true;
                        UpdatePowerPause("layar mati");
                    }
                    else
                    {
                        _blockDisplay = false;
                        UpdatePowerPause();
                    }
                }
            }
            catch { }
        }
    }

    private void UpdatePowerPause(string reason = null)
    {
        bool blocked = (_settings?.PauseOnLock ?? true) && (_blockLock || _blockDisplay || _blockSuspend);
        if (blocked && !_powerPaused)
        {
            _powerPaused = true;
            PauseForPower(reason ?? "laptop tidak aktif");
        }
        else if (!blocked && _powerPaused)
        {
            _powerPaused = false;
            ResumeFromPower();
        }
    }

    private void PauseForPower(string reason)
    {
        if (_busyTest || IsDisposed) return;
        _resumeAfterPowerPause = false;
        if (_simRunning)
        {
            StopSimulation(false);
            UpdateVisualizer();
            ShowStatus("Simulasi dijeda — " + reason + ".");
            UpdateTrayMenuState();
            return;
        }
        if (_running)
        {
            StopRunning();
            _resumeAfterPowerPause = true;
            ShowStatus("Dijeda otomatis — " + reason + ".");
        }
        else if (!_simulationOnly && _led != null && _led.Controlling)
        {
            _pausedManualDuty = _manualDuty;
            _resumeAfterPowerPause = true;
            try { _led.EndControl(); } catch { }
            ShowStatus("Lampu dimatikan sementara — " + reason + ".");
        }
        UpdateTrayMenuState();
    }

    private void ResumeFromPower()
    {
        if (!_resumeAfterPowerPause) return;
        _resumeAfterPowerPause = false;
        if (IsDisposed || _simulationOnly) return;
        if (_modeIndex == 2)
        {
            if (_led != null)
            {
                try
                {
                    byte duty = _pausedManualDuty;
                    if (duty == 0) _led.SetOff();
                    else _led.ForceDuty(duty);
                    _appliedDuty = duty;
                    _appliedOn = duty > 0;
                    ShowStatus($"Manual dilanjutkan: duty 0x{duty:X2}");
                }
                catch (Exception ex)
                {
                    ShowStatus("Gagal melanjutkan lampu: " + ex.Message);
                }
            }
            UpdateTrayMenuState();
            return;
        }
        if (_led != null && !_running && !_simRunning && !_busyTest)
            StartRunning();
    }

    private void CheckIdleAutoOff()
    {
        if ((!_running && !_simRunning) || _busyTest || _settings == null) return;
        int mins = _settings.IdleOffMinutes;
        if (mins <= 0) return;
        long now = Environment.TickCount64;
        if (now - _lastIdleCheckMs < 1000) return;
        _lastIdleCheckMs = now;
        long last = Interlocked.Read(ref _lastSoundMs);
        if (last <= 0) return;
        if (now - last >= mins * 60000L)
        {
            if (_simRunning)
            {
                StopSimulation(false);
                ShowStatus($"Simulasi auto-off: tidak ada audio sintetis selama {mins} menit.");
                return;
            }
            StopRunning();
            ShowStatus($"Auto-off: tidak ada audio selama {mins} menit.");
            try
            {
                _trayIcon?.ShowBalloonTip(3000, "LED Beat auto-off",
                    $"Lampu dimatikan karena tidak ada audio selama {mins} menit.", ToolTipIcon.Info);
            }
            catch { }
        }
    }

    private void BuildUi()
    {
        _btnGuide = new ThemedButton
        {
            Text = "Panduan",
            Icon = IconType.Info,
            Visible = false,
            Size = new Size(1, 1)
        };
        _btnGuide.Click += (_, _) => ShowGuideDialog();
        Controls.Add(_btnGuide);

        _updateTip = new ToolTip();
        _btnUpdate = new ThemedButton
        {
            Icon = IconType.Refresh,
            Style = ButtonStyle.Ghost,
            Radius = 8f,
            IconSize = 16f,
            Size = new Size(30, 30),
            Visible = false
        };
        _updateTip.SetToolTip(_btnUpdate, "Cek update (versi sekarang v" + UpdateChecker.CurrentVersionText + ")");
        _btnUpdate.Click += async (_, _) =>
        {
            if (_availableUpdate != null) await ShowUpdateDialogAsync();
            else await CheckForUpdatesAsync(true);
        };
        Controls.Add(_btnUpdate);

        _optionsTip = new ToolTip();
        _btnOptions = new ThemedButton
        {
            Icon = IconType.Gear,
            Style = ButtonStyle.Ghost,
            Radius = 8f,
            IconSize = 17f,
            Size = new Size(30, 30)
        };
        _optionsTip.SetToolTip(_btnOptions, "Opsi: mulai diminimalkan, auto-off, hotkey");
        _btnOptions.Click += (_, _) => ShowOptionsDialog();
        Controls.Add(_btnOptions);

        _btnMore = new ThemedButton
        {
            Icon = IconType.More,
            Style = ButtonStyle.Ghost,
            Radius = 8f,
            IconSize = 18f,
            Size = new Size(30, 30)
        };
        var moreTip = new ToolTip();
        moreTip.SetToolTip(_btnMore, "Lainnya: cek update, panduan, info EC");
        _btnMore.Click += (_, _) => ShowMoreMenu();
        Controls.Add(_btnMore);

        var windowTip = new ToolTip();
        _btnMin = new WindowButton { Kind = WindowButtonKind.Minimize, Size = new Size(32, 30) };
        _btnMin.Click += (_, _) => HideToTray();
        windowTip.SetToolTip(_btnMin, "Sembunyikan ke tray");
        Controls.Add(_btnMin);

        _btnMax = new WindowButton { Kind = WindowButtonKind.Maximize, Size = new Size(32, 30) };
        _btnMax.Click += (_, _) => ToggleMaximize();
        windowTip.SetToolTip(_btnMax, "Maximize / restore");
        Controls.Add(_btnMax);

        _btnClose = new WindowButton { Kind = WindowButtonKind.Close, Size = new Size(32, 30) };
        _btnClose.Click += (_, _) => Close();
        windowTip.SetToolTip(_btnClose, "Keluar");
        Controls.Add(_btnClose);

        _lblEc = new StatusLine
        {
            Location = new Point(22, 45),
            Size = new Size(616, 18),
            Text = "Memeriksa EC…",
            GreenText = true,
            Font = Theme.MakeText(9f)
        };
        Controls.Add(_lblEc);

        BuildAudioCard();
        BuildModeCard();
        BuildSettingsCard();
        BuildManualCard();
        ApplySectionVisibility(false, false);

        _viz = new VizPanel();
        Controls.Add(_viz);

        _btnStart = new ThemedButton
        {
            Text = "Mulai",
            Icon = IconType.Play,
            Style = ButtonStyle.Primary,
            Radius = 12f,
            IconSize = 15f,
            IconGap = 8f,
            Font = Theme.MakeSemibold(10.5f)
        };
        _btnStart.Click += (_, _) => StartRunning();
        Controls.Add(_btnStart);

        _btnStop = new ThemedButton
        {
            Text = "Berhenti",
            Icon = IconType.Stop,
            Style = ButtonStyle.Primary,
            Radius = 12f,
            IconSize = 14f,
            IconGap = 8f,
            Font = Theme.MakeSemibold(10.5f),
            Visible = false
        };
        _btnStop.Click += (_, _) => StopRunning();
        Controls.Add(_btnStop);

        _btnTest = new ThemedButton
        {
            Text = "Tes Lampu",
            Icon = IconType.Bulb,
            Style = ButtonStyle.Glass,
            Radius = 12f,
            IconSize = 15f,
            IconGap = 8f,
            Font = Theme.MakeSemibold(10f)
        };
        _btnTest.Click += BtnTest_Click;
        Controls.Add(_btnTest);

        _btnSim = new ThemedButton
        {
            Text = "Coba tanpa lampu",
            Icon = IconType.Play,
            Style = ButtonStyle.Glass,
            Radius = 12f,
            IconSize = 14f,
            IconGap = 7f,
            Font = Theme.MakeSemibold(9.5f)
        };
        _optionsTip.SetToolTip(_btnSim,
            "Coba tanpa lampu: jalankan preset Blink/Pulse dengan beat sintetis tanpa EC, audio, atau lampu keyboard.");
        _btnSim.Click += (_, _) =>
        {
            if (_simRunning)
            {
                StopSimulation();
                UpdateVisualizer();
            }
            else
            {
                StartSimulation();
            }
        };
        Controls.Add(_btnSim);

        _btnDiag = new ThemedButton
        {
            Text = "Info EC",
            Icon = IconType.Info,
            Visible = false,
            Size = new Size(1, 1)
        };
        _btnDiag.Click += BtnDiag_Click;
        Controls.Add(_btnDiag);

        _lblStatus = new StatusLine
        {
            Location = new Point(18, 588),
            Size = new Size(460, 18),
            Text = "Siap.",
            GreenText = false,
            Font = Theme.MakeText(8.6f)
        };
        Controls.Add(_lblStatus);

        _lblCreator = new Label
        {
            Text = "Dibuat oleh Joel Hukubun",
            Font = Theme.MakeSemibold(8.2f),
            ForeColor = Theme.Gold,
            BackColor = Color.Transparent,
            Location = new Point(492, 588),
            Size = new Size(150, 18),
            TextAlign = ContentAlignment.MiddleRight
        };
        Controls.Add(_lblCreator);
        LayoutUi();
    }

    private void ShowGuideDialog()
    {
        if (!Visible) RestoreFromTray();
        using var guide = new GuideForm();
        DialogHelper.ShowDialog(guide, this);
    }

    private void ShowMoreMenu()
    {
        int itemW = Theme.Si(this, 190);
        int itemH = Theme.Si(this, 30);
        int padH = Theme.Si(this, 8);
        int pad = Theme.Si(this, 4);
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColorTable()) { RoundedEdges = false },
            BackColor = Theme.Surface,
            ForeColor = Theme.TextMain,
            ShowImageMargin = false,
            Padding = new Padding(pad),
            Font = Theme.MakeText(9.5f),
            MinimumSize = new Size(itemW, 0)
        };
        ToolStripMenuItem MakeItem(string text, Color color)
        {
            return new ToolStripMenuItem(text)
            {
                ForeColor = color,
                AutoSize = false,
                Height = itemH,
                Width = itemW,
                Padding = new Padding(padH, 0, padH, 0)
            };
        }
        _moreUpdateItem = MakeItem(
            _availableUpdate != null ? $"Update ke v{_availableUpdate.VersionText}" : "Cek update",
            _availableUpdate != null ? Theme.GoldLight : Theme.TextMain);
        _moreUpdateItem.Click += async (_, _) =>
        {
            if (_availableUpdate != null) await ShowUpdateDialogAsync();
            else await CheckForUpdatesAsync(true);
        };
        var guideItem = MakeItem("Panduan", Theme.TextMain);
        guideItem.Click += (_, _) => ShowGuideDialog();
        var diagItem = MakeItem("Info EC", Theme.TextMain);
        diagItem.Click += (_, _) => BtnDiag_Click(this, EventArgs.Empty);
        if (_simulationOnly)
        {
            _moreUpdateItem.Text = "Cek update (nonaktif di simulasi)";
            _moreUpdateItem.Enabled = false;
            _moreUpdateItem.ForeColor = Theme.TextMuted;
            diagItem.Enabled = false;
            diagItem.ForeColor = Theme.TextMuted;
        }
        menu.Items.Add(_moreUpdateItem);
        menu.Items.Add(guideItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(diagItem);
        menu.Closed += (_, _) =>
        {
            Invalidate();
            if (IsHandleCreated && !IsDisposed)
            {
                try { BeginInvoke(new Action(() => menu.Dispose())); } catch { }
            }
        };
        menu.Show(_btnMore, new Point(_btnMore.Width - itemW, _btnMore.Height + Theme.Si(this, 4)));
    }

    private void BuildAudioCard()
    {
        _cardAudio = new GlassCard
        {
            Title = "Sumber audio",
            Location = new Point(18, 74),
            Size = new Size(624, 66)
        };
        var card = _cardAudio;
        Controls.Add(card);

        _cmbDevice = new ThemedComboBox
        {
            Location = new Point(0, 24),
            Size = new Size(586, 36),
            LeadingIcon = IconType.Headphone,
            Font = Theme.MakeText(10.2f)
        };
        _cmbDevice.SelectedIndexChanged += (_, _) => ScheduleSave();
        card.Controls.Add(_cmbDevice);

        _btnRefresh = new ThemedButton
        {
            Icon = IconType.Refresh,
            Style = ButtonStyle.Ghost,
            Radius = 8f,
            IconSize = 16f,
            Location = new Point(594, 27),
            Size = new Size(30, 30)
        };
        _btnRefresh.Click += (_, _) => LoadAudioDevices();
        card.Controls.Add(_btnRefresh);
        _refreshTip = new ToolTip();
        _refreshTip.SetToolTip(_btnRefresh, "Muat ulang daftar perangkat audio");
    }

    private void BuildModeCard()
    {
        _cardMode = new GlassCard
        {
            Location = new Point(18, 148),
            Size = new Size(624, 68)
        };
        var card = _cardMode;
        Controls.Add(card);

        _lblMode = new Label
        {
            Text = "Mode",
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Font = Theme.MakeSemibold(9.4f),
            Location = new Point(2, 1),
            Size = new Size(120, 20)
        };
        card.Controls.Add(_lblMode);

        _cmbMode = new ThemedComboBox
        {
            Location = new Point(0, 24),
            Size = new Size(300, 36),
            Font = Theme.MakeText(10.2f)
        };
        _cmbMode.AddItems("Blink", "Pulse", "Manual");
        _cmbMode.SelectedIndex = 0;
        _cmbMode.SelectedIndexChanged += CmbMode_SelectedIndexChanged;
        card.Controls.Add(_cmbMode);

        _lblPreset = new Label
        {
            Text = "Preset",
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Font = Theme.MakeSemibold(9.4f),
            Location = new Point(320, 1),
            Size = new Size(120, 20)
        };
        card.Controls.Add(_lblPreset);

        _cmbPreset = new ThemedComboBox
        {
            Location = new Point(318, 24),
            Size = new Size(240, 36),
            Font = Theme.MakeText(10.2f)
        };
        _cmbPreset.SelectedIndexChanged += CmbPreset_SelectedIndexChanged;
        card.Controls.Add(_cmbPreset);

        _btnSavePreset = new ThemedButton
        {
            Icon = IconType.Save,
            Style = ButtonStyle.Ghost,
            Radius = 8f,
            IconSize = 16f,
            Location = new Point(562, 28),
            Size = new Size(28, 28)
        };
        _optionsTip.SetToolTip(_btnSavePreset, "Simpan preset");
        _btnSavePreset.Click += BtnSavePreset_Click;
        card.Controls.Add(_btnSavePreset);

        _btnDelPreset = new ThemedButton
        {
            Icon = IconType.Trash,
            Style = ButtonStyle.Ghost,
            Radius = 8f,
            IconSize = 16f,
            Location = new Point(594, 28),
            Size = new Size(28, 28)
        };
        _optionsTip.SetToolTip(_btnDelPreset, "Hapus preset");
        _btnDelPreset.Click += BtnDelPreset_Click;
        card.Controls.Add(_btnDelPreset);

        _optionsTip.SetToolTip(_cmbMode,
            "Blink: menyala saat beat lalu memudar halus.\nPulse: terang mengikuti bass.\nManual: atur langsung lewat slider.");
    }

    private void BuildSettingsCard()
    {
        _cardSettings = new GlassCard
        {
            Location = new Point(18, 224),
            Size = new Size(624, 128)
        };
        var card = _cardSettings;
        Controls.Add(card);

        AddSliderRow(card, 0, "Sensitivitas", 12, 40, 18, "1.8×", out _trkSens, out _lblSens);
        _trkSens.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _sensitivityX10, _trkSens.Value);
            _lblSens.Text = $"{_trkSens.Value / 10.0:0.0}×";
            ScheduleSave();
        };

        AddSliderRow(card, 1, "Kecerahan", 60, LedController.DutyMax, LedController.DutyMax, "100%",
            out _trkBright, out _lblBright);
        _trkBright.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _maxDuty, _trkBright.Value);
            int pct = (int)Math.Round(_trkBright.Value * 100.0 / LedController.DutyMax);
            _lblBright.Text = $"{pct}%";
            ScheduleSave();
        };

        AddSliderRow(card, 2, "Fade out", 60, 600, 250, "250 ms", out _trkFade, out _lblFade);
        _trkFade.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _fadeMs, _trkFade.Value);
            _lblFade.Text = $"{_trkFade.Value} ms";
            ScheduleSave();
        };

        AddSliderRow(card, 3, "Jarak min.", 80, 350, 120, "120 ms", out _trkInterval, out _lblInterval);
        _trkInterval.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _minIntervalMs, _trkInterval.Value);
            _lblInterval.Text = $"{_trkInterval.Value} ms";
            ScheduleSave();
        };

        _toggleAdvanced = new SectionToggle
        {
            Text = "Pengaturan lanjutan",
            Location = new Point(0, 94),
            Size = new Size(624, 32)
        };
        _toggleAdvanced.Toggled += (_, _) => OnSectionToggled();
        card.Controls.Add(_toggleAdvanced);

        _lblIdle = new Label
        {
            Text = "Saat diam",
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Font = Theme.MakeSemibold(9.4f),
            Location = new Point(2, 229),
            Size = new Size(144, 24)
        };
        card.Controls.Add(_lblIdle);

        _cmbIdle = new ThemedComboBox
        {
            Location = new Point(150, 224),
            Size = new Size(220, 34),
            LeadingIcon = IconType.Pause,
            Font = Theme.MakeText(9.8f)
        };
        _cmbIdle.AddItems("Mati (0x00)", "Redup (0x5C)");
        _cmbIdle.SelectedIndex = 0;
        _cmbIdle.SelectedIndexChanged += (_, _) =>
        {
            Volatile.Write(ref _idleDuty, _cmbIdle.SelectedIndex == 1 ? LedController.DutyDim : LedController.DutyOff);
            ScheduleSave();
        };
        card.Controls.Add(_cmbIdle);
        _optionsTip.SetToolTip(_cmbIdle, "Kondisi lampu saat tidak ada beat (mode Blink).");

        _chkAutostart = new ToggleSwitch
        {
            Text = "Autostart",
            Location = new Point(150, 264),
            Size = new Size(160, 26),
            Font = Theme.MakeSemibold(9.2f)
        };
        _chkAutostart.CheckedChanged += ChkAutostart_CheckedChanged;
        card.Controls.Add(_chkAutostart);
    }

    private void AddSliderRow(GlassCard card, int index, string label, int min, int max, int value,
        string badge, out ThemedTrackBar trk, out ValueBadge valLabel)
    {
        var labelCtl = new Label
        {
            Text = label,
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Font = Theme.MakeSemibold(9.4f),
            Location = new Point(2, 3),
            Size = new Size(144, 24)
        };
        _sliderLabels[index] = labelCtl;
        card.Controls.Add(labelCtl);

        trk = new ThemedTrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Location = new Point(150, 0),
            Size = new Size(300, 44)
        };
        card.Controls.Add(trk);

        valLabel = new ValueBadge
        {
            Text = badge,
            Location = new Point(500, 3),
            Size = new Size(84, 24)
        };
        card.Controls.Add(valLabel);
    }

    private void BuildManualCard()
    {
        _cardManual = new GlassCard
        {
            Location = new Point(18, 360),
            Size = new Size(624, 34)
        };
        var card = _cardManual;
        Controls.Add(card);

        _toggleManual = new SectionToggle
        {
            Text = "Kontrol manual",
            Location = new Point(0, 0),
            Size = new Size(624, 32)
        };
        _toggleManual.Toggled += (_, _) => OnSectionToggled();
        card.Controls.Add(_toggleManual);

        _trkManual = new ThemedTrackBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 100,
            Location = new Point(0, 36),
            Size = new Size(500, 44)
        };
        _trkManual.ValueChanged += TrkManual_ValueChanged;
        card.Controls.Add(_trkManual);

        _lblManual = new ValueBadge
        {
            Text = "100% (0xB8)",
            Location = new Point(516, 39),
            Size = new Size(84, 24)
        };
        card.Controls.Add(_lblManual);

        _btnOff = new ThemedButton
        {
            Text = "Mati",
            Icon = IconType.Stop,
            Style = ButtonStyle.Glass,
            Radius = 9f,
            IconSize = 13f,
            IconGap = 5f,
            Location = new Point(0, 86),
            Size = new Size(92, 32),
            Font = Theme.MakeSemibold(8.8f)
        };
        _btnOff.Click += (_, _) => SetManualSlider(0);
        card.Controls.Add(_btnOff);

        _btnDim = new ThemedButton
        {
            Text = "Redup",
            Icon = IconType.Bulb,
            Style = ButtonStyle.Glass,
            Radius = 9f,
            IconSize = 13f,
            IconGap = 5f,
            Location = new Point(100, 86),
            Size = new Size(92, 32),
            Font = Theme.MakeSemibold(8.8f)
        };
        _btnDim.Click += (_, _) => SetManualSlider((int)Math.Round(LedController.DutyDim * 100.0 / LedController.DutyMax));
        card.Controls.Add(_btnDim);

        _btnHigh = new ThemedButton
        {
            Text = "Terang",
            Icon = IconType.Sun,
            Style = ButtonStyle.Glass,
            Radius = 9f,
            IconSize = 13f,
            IconGap = 5f,
            Location = new Point(200, 86),
            Size = new Size(92, 32),
            Font = Theme.MakeSemibold(8.8f)
        };
        _btnHigh.Click += (_, _) => SetManualSlider(100);
        card.Controls.Add(_btnHigh);

        _refreshTip.SetToolTip(_trkManual, "Geser slider atau klik Mati / Redup / Terang untuk mengubah terang langsung.");
        _refreshTip.SetToolTip(_btnOff, "Matikan lampu (0%)");
        _refreshTip.SetToolTip(_btnDim, "Redup sedang (50%)");
        _refreshTip.SetToolTip(_btnHigh, "Terang penuh (100%)");
    }

    private void ApplySectionVisibility(bool advanced, bool manual)
    {
        if (_toggleAdvanced == null || _toggleManual == null) return;
        _toggleAdvanced.Expanded = advanced;
        _toggleManual.Expanded = manual;
        Control[] advControls =
        {
            _trkFade, _lblFade, _sliderLabels[2], _trkInterval, _lblInterval, _sliderLabels[3],
            _lblIdle, _cmbIdle, _chkAutostart
        };
        foreach (var c in advControls)
            if (c != null) c.Visible = advanced;
        Control[] manControls = { _trkManual, _lblManual, _btnOff, _btnDim, _btnHigh };
        foreach (var c in manControls)
            if (c != null) c.Visible = manual;
    }

    private void BeginInteractiveResize()
    {
        _resizing = true;
        _dragStartSize = ClientSize;
        ReleaseDragSnapshot();
        try
        {
            if (IsHandleCreated && Visible && ClientSize.Width > 0 && ClientSize.Height > 0)
            {
                var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
                using (var g = Graphics.FromImage(bmp))
                {
                    Point origin = PointToScreen(Point.Empty);
                    g.CopyFromScreen(origin.X, origin.Y, 0, 0, ClientSize, CopyPixelOperation.SourceCopy);
                }
                _dragSnapshot = bmp;
            }
        }
        catch
        {
            _dragSnapshot?.Dispose();
            _dragSnapshot = null;
        }
        if (_dragSnapshot == null)
        {
            try
            {
                int winW = Math.Max(1, Width);
                int winH = Math.Max(1, Height);
                Point clientOrigin = PointToScreen(Point.Empty);
                int ox = Math.Clamp(clientOrigin.X - Left, 0, winW - 1);
                int oy = Math.Clamp(clientOrigin.Y - Top, 0, winH - 1);
                using var full = new Bitmap(winW, winH);
                bool ok;
                using (var g = Graphics.FromImage(full))
                {
                    IntPtr hdc = g.GetHdc();
                    ok = PrintWindow(Handle, hdc, 2);
                    g.ReleaseHdc(hdc);
                }
                if (ok)
                {
                    int cw = Math.Min(ClientSize.Width, winW - ox);
                    int ch = Math.Min(ClientSize.Height, winH - oy);
                    if (cw > 0 && ch > 0)
                        _dragSnapshot = full.Clone(new Rectangle(ox, oy, cw, ch), full.PixelFormat);
                }
            }
            catch
            {
                _dragSnapshot?.Dispose();
                _dragSnapshot = null;
            }
        }
        if (_dragSnapshot != null)
        {
            try { _dragHBitmap = _dragSnapshot.GetHbitmap(); }
            catch { _dragHBitmap = IntPtr.Zero; }
        }
    }

    private void ReleaseDragSnapshot()
    {
        if (_dragHBitmap != IntPtr.Zero)
        {
            try { DeleteObject(_dragHBitmap); } catch { }
            _dragHBitmap = IntPtr.Zero;
        }
        _dragSnapshot?.Dispose();
        _dragSnapshot = null;
    }

    private void ActivateDragPreview()
    {
        if (_dragPreviewActive) return;
        _dragPreviewActive = true;
        _dragHidden ??= new List<Control>();
        _dragHidden.Clear();
        SuspendLayout();
        foreach (Control c in Controls)
        {
            if (c.Visible)
            {
                _dragHidden.Add(c);
                c.Visible = false;
            }
        }
    }

    private void EndInteractiveResize()
    {
        _resizing = false;
        bool wasPreview = _dragPreviewActive;
        _dragPreviewActive = false;
        ReleaseDragSnapshot();
        if (wasPreview)
        {
            if (_dragHidden != null)
            {
                foreach (var c in _dragHidden)
                    if (!c.IsDisposed) c.Visible = true;
                _dragHidden.Clear();
            }
            ResumeLayout(false);
            LayoutUi();
            RebuildBackground();
            Invalidate();
        }
        else if (ClientSize != _dragStartSize)
        {
            LayoutUi();
            RebuildBackground();
            Invalidate();
        }
    }

    private void LayoutUi()
    {
        if (_cardAudio == null || _cardMode == null || _cardSettings == null || _cardManual == null ||
            _btnGuide == null || _btnUpdate == null || _btnOptions == null || _btnMore == null || _chkAutostart == null ||
            _btnStart == null || _btnStop == null || _btnTest == null || _btnDiag == null || _btnSim == null || _viz == null ||
            _lblEc == null || _lblStatus == null || _lblCreator == null || _btnMin == null || _btnMax == null ||
            _btnClose == null || _toggleAdvanced == null || _toggleManual == null || _lblMode == null ||
            _lblPreset == null || _cmbDevice == null || _btnRefresh == null || _cmbMode == null ||
            _cmbPreset == null || _btnSavePreset == null || _btnDelPreset == null || _cmbIdle == null ||
            _lblIdle == null || _trkSens == null || _trkBright == null || _trkFade == null ||
            _trkInterval == null || _trkManual == null || _lblSens == null || _lblBright == null ||
            _lblFade == null || _lblInterval == null || _lblManual == null ||
            _sliderLabels[0] == null || _sliderLabels[1] == null || _sliderLabels[2] == null ||
            _sliderLabels[3] == null)
            return;

        int w = ClientSize.Width;
        int h = ClientSize.Height;
        if (w <= 0 || h <= 0) return;
        if (w == _layoutW && h == _layoutH) return;
        _layoutW = w;
        _layoutH = h;
        SuspendLayout();

        float s = Theme.ScaleOf(this);
        int I(float v) => Theme.Si(this, v);
        int side = I(18);
        int cardW = Math.Max(I(240), w - side * 2);

        int headerY = I(10);
        _btnClose.Size = new Size(I(32), I(30));
        _btnMax.Size = new Size(I(32), I(30));
        _btnMin.Size = new Size(I(32), I(30));
        _btnClose.Location = new Point(w - I(10) - _btnClose.Width, headerY);
        _btnMax.Location = new Point(_btnClose.Left - _btnMax.Width, headerY);
        _btnMin.Location = new Point(_btnMax.Left - _btnMin.Width, headerY);
        _btnMore.SetBounds(_btnMin.Left - I(4) - I(30), headerY, I(30), I(30));
        _btnOptions.SetBounds(_btnMore.Left - I(2) - I(30), headerY, I(30), I(30));
        _btnUpdate.SetBounds(_btnOptions.Left - I(2) - I(30), headerY, I(30), I(30));
        _btnGuide.SetBounds(0, 0, 1, 1);

        _lblEc.SetBounds(I(22), I(45), Math.Max(I(120), w - I(44)), I(18));

        bool adv = _toggleAdvanced.Expanded;
        bool man = _toggleManual.Expanded;
        int hAudio = I(66);
        int hMode = I(68);
        int hSettings = I(adv ? 296 : 128);
        int hManual = I(man ? 122 : 34);

        int basePx = I(_baseHeight);
        int extraPx = h - basePx;
        int gapLogical = 8;
        int vizLogical = 120;
        int topLogical = 74;
        int btnLogical = 50;
        int footLogical = 18;
        int vizGrow = 0;
        if (extraPx >= 0)
        {
            vizGrow = Math.Min(extraPx, I(260));
        }
        else
        {
            float needLogical = -extraPx / s;
            float saved = 0f;
            while (saved < needLogical && gapLogical > 4) { gapLogical--; saved += 6f; }
            while (saved < needLogical && vizLogical > 0) { vizLogical--; saved += 1f; }
            while (saved < needLogical && gapLogical > 2) { gapLogical--; saved += 6f; }
            while (saved < needLogical && gapLogical > 0) { gapLogical--; saved += 6f; }
            while (saved < needLogical && topLogical > 70) { topLogical--; saved += 1f; }
            while (saved < needLogical && btnLogical > 46) { btnLogical--; saved += 1f; }
            while (saved < needLogical && footLogical > 16) { footLogical--; saved += 1f; }
        }
        int gap = extraPx >= 0 ? I(8) + (extraPx - vizGrow) / 6 : I(gapLogical);
        int hViz = extraPx >= 0 ? I(120) + vizGrow : I(vizLogical);
        int btnH = I(btnLogical);
        int footH = I(footLogical);

        int y1 = I(topLogical);
        int y2 = y1 + hAudio + gap;
        int y3 = y2 + hMode + gap;
        int y4 = y3 + hSettings + gap;
        int yViz = y4 + hManual + gap;
        int yButtons = yViz + hViz + gap;
        int yFooter = yButtons + btnH + gap;

        _cardAudio.SetBounds(side, y1, cardW, hAudio);
        _cardMode.SetBounds(side, y2, cardW, hMode);
        _cardSettings.SetBounds(side, y3, cardW, hSettings);
        _cardManual.SetBounds(side, y4, cardW, hManual);
        _viz.SetBounds(side, yViz, cardW, hViz);

        int btnGap = I(8);
        int innerW = cardW - btnGap * 2;
        int primaryW = (int)Math.Round(innerW * 0.42);
        int testW = (int)Math.Round(innerW * 0.27);
        int simW = innerW - primaryW - testW;
        _btnStart.SetBounds(side, yButtons, primaryW, btnH);
        _btnStop.SetBounds(side, yButtons, primaryW, btnH);
        _btnTest.SetBounds(side + primaryW + btnGap, yButtons, testW, btnH);
        _btnSim.SetBounds(side + primaryW + btnGap + testW + btnGap, yButtons, simW, btnH);
        _btnDiag.SetBounds(0, 0, 1, 1);

        _lblCreator.SetBounds(w - side - I(150), yFooter, I(150), footH);
        _lblStatus.SetBounds(side, yFooter, Math.Max(I(80), _lblCreator.Left - I(8) - side), footH);

        _cmbDevice.SetBounds(0, I(24), Math.Max(I(120), cardW - I(38)), I(36));
        _btnRefresh.SetBounds(cardW - I(32), I(27), I(30), I(30));

        int leftW = (cardW - I(14)) / 2;
        int rightX = leftW + I(14);
        _lblMode.SetBounds(I(2), I(1), Math.Max(I(80), leftW - I(4)), I(20));
        _cmbMode.SetBounds(0, I(24), leftW, I(36));
        _btnDelPreset.SetBounds(cardW - I(28), I(28), I(28), I(28));
        _btnSavePreset.SetBounds(cardW - I(28) - I(4) - I(28), I(28), I(28), I(28));
        _cmbPreset.SetBounds(rightX, I(24), Math.Max(I(90), _btnSavePreset.Left - I(6) - rightX), I(36));
        _lblPreset.SetBounds(rightX + I(2), I(1), Math.Max(I(80), cardW - rightX - I(4)), I(20));

        int badgeX = cardW - I(86);
        int trackX = I(150);
        int trackW = Math.Max(I(100), badgeX - I(8) - trackX);
        void PlaceRow(int index, ThemedTrackBar trk, ValueBadge badge, float rowY)
        {
            int y = I(rowY);
            _sliderLabels[index].SetBounds(I(2), y + I(3), I(144), I(24));
            trk.SetBounds(trackX, y, trackW, I(44));
            badge.SetBounds(badgeX, y + I(3), I(84), I(24));
        }
        PlaceRow(0, _trkSens, _lblSens, 0f);
        PlaceRow(1, _trkBright, _lblBright, 46f);
        _toggleAdvanced.SetBounds(0, I(94), cardW, I(32));
        PlaceRow(2, _trkFade, _lblFade, 130f);
        PlaceRow(3, _trkInterval, _lblInterval, 176f);
        _lblIdle.SetBounds(I(2), I(229), I(144), I(24));
        _cmbIdle.SetBounds(I(150), I(224), Math.Min(I(240), Math.Max(I(140), cardW - I(152))), I(34));
        _chkAutostart.SetBounds(I(150), I(264), I(160), I(26));

        _toggleManual.SetBounds(0, 0, cardW, I(32));
        _trkManual.SetBounds(0, I(36), Math.Max(I(120), cardW - I(92)), I(44));
        _lblManual.SetBounds(cardW - I(84), I(39), I(84), I(24));
        _btnOff.SetBounds(0, I(86), I(92), I(32));
        _btnDim.SetBounds(I(100), I(86), I(92), I(32));
        _btnHigh.SetBounds(I(200), I(86), I(92), I(32));

        ResumeLayout(false);
    }

    private void OnSectionToggled()
    {
        if (_toggleAdvanced == null || _toggleManual == null) return;
        bool adv = _toggleAdvanced.Expanded;
        bool man = _toggleManual.Expanded;
        ApplySectionVisibility(adv, man);
        int newBase = BaseHeight + (adv ? 168 : 0) + (man ? 88 : 0);
        int oldBase = _baseHeight;
        int oldH = ClientSize.Height;
        _baseHeight = newBase;
        float s = Theme.ScaleOf(this);
        int I(float v) => Theme.Si(this, v);
        int minLogical = newBase > BaseHeight ? newBase - 178 : BaseHeight;
        int minH = I(minLogical);
        int targetH = oldH + (I(newBase) - I(oldBase));
        var wa = Screen.FromControl(this).WorkingArea;
        int workingMax = Math.Max(minH, wa.Height);
        targetH = Math.Clamp(targetH, minH, workingMax);
        MinimumSize = new Size(I(640), minH);
        if (WindowState == FormWindowState.Normal)
        {
            _layoutW = _layoutH = -1;
            ClientSize = new Size(ClientSize.Width, targetH);
        }
        else
        {
            _layoutW = _layoutH = -1;
        }
        LayoutUi();
        RebuildBackground();
        Invalidate();
    }

    private void RebuildBackground()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        var old = _bgCache;
        _bgCache = RenderBackground(ClientSize.Width, ClientSize.Height, Theme.ScaleOf(this));
        old?.Dispose();
    }

    private static Bitmap RenderBackground(int w, int h, float s)
    {
        var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, w, h);

        using (var baseGrad = new LinearGradientBrush(rect,
                   Color.FromArgb(15, 16, 19),
                   Color.FromArgb(8, 9, 11),
                   90f))
        {
            g.FillRectangle(baseGrad, rect);
        }

        DrawHeader(g, s);
        return bmp;
    }

    private void EnsureHeaderStrip()
    {
        if (_headerStrip != null) return;
        float s = Theme.ScaleOf(this);
        var bmp = new Bitmap(Theme.Si(this, 420), Theme.Si(this, 72));
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Theme.Charcoal);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            DrawHeader(g, s);
        }
        _headerStrip = bmp;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (_dragPreviewActive && _dragHBitmap != IntPtr.Zero && _dragSnapshot != null)
        {
            IntPtr target = e.Graphics.GetHdc();
            try
            {
                IntPtr mem = CreateCompatibleDC(target);
                if (mem != IntPtr.Zero)
                {
                    IntPtr old = SelectObject(mem, _dragHBitmap);
                    SetStretchBltMode(mem, 4);
                    SetBrushOrgEx(mem, 0, 0, IntPtr.Zero);
                    StretchBlt(target, 0, 0, ClientSize.Width, ClientSize.Height,
                        mem, 0, 0, _dragSnapshot.Width, _dragSnapshot.Height, 0x00CC0020);
                    SelectObject(mem, old);
                    DeleteDC(mem);
                }
            }
            finally
            {
                e.Graphics.ReleaseHdc(target);
            }
            return;
        }
        if (_resizing)
        {
            e.Graphics.Clear(Theme.Charcoal);
            EnsureHeaderStrip();
            if (e.ClipRectangle.IntersectsWith(new Rectangle(0, 0, _headerStrip.Width, _headerStrip.Height)))
                e.Graphics.DrawImageUnscaled(_headerStrip, 0, 0);
            return;
        }
        if (_bgCache != null)
        {
            if (_bgCache.Width == ClientSize.Width && _bgCache.Height == ClientSize.Height)
                e.Graphics.DrawImageUnscaled(_bgCache, 0, 0);
            else
                e.Graphics.DrawImage(_bgCache, 0, 0, ClientSize.Width, ClientSize.Height);
        }
        else
        {
            base.OnPaintBackground(e);
        }
    }

    private static void DrawHeader(Graphics g, float s)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float baseline = 42f * s;
        float barW = 4f * s;
        float gap = 3f * s;
        float x0 = 20f * s;
        float[] heights = { 12f, 20f, 28f, 17f, 24f };
        using (var barBrush = new LinearGradientBrush(
                   new RectangleF(x0, 12f * s, 34f * s, 30f * s),
                   Theme.GoldLight,
                   Theme.Gold,
                   90f))
        {
            for (int i = 0; i < heights.Length; i++)
            {
                float x = x0 + i * (barW + gap);
                float bh = heights[i] * s;
                float top = baseline - bh;
                using (var glow = new SolidBrush(Color.FromArgb(38, Theme.Gold)))
                using (var gp = Theme.RoundRect(new RectangleF(x - 1.5f * s, top - 1.5f * s, barW + 3f * s, bh + 3f * s), (barW + 3f * s) / 2f))
                    g.FillPath(glow, gp);
                using var p = Theme.RoundRect(new RectangleF(x, top, barW, bh), barW / 2f);
                g.FillPath(barBrush, p);
            }
        }

        using var titleFont = Theme.MakeDisplay(23f);
        var typo = StringFormat.GenericTypographic;
        const string part1 = "LED";
        const string part2 = "Beat";
        float tx = 61f * s;
        SizeF s1 = g.MeasureString(part1, titleFont, 1000, typo);
        SizeF s2 = g.MeasureString(part2, titleFont, 1000, typo);
        float beatX = tx + s1.Width + 5f * s;
        using var sf = new StringFormat(typo)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoClip
        };
        using (var white = new SolidBrush(Theme.TextMain))
            g.DrawString(part1, titleFont, white, new RectangleF(tx, 4f * s, 200f * s, 40f * s), sf);
        using (var gold = new LinearGradientBrush(
                   new RectangleF(beatX, 12f * s, Math.Max(8f * s, s2.Width), 28f * s),
                   Color.FromArgb(255, 204, 104),
                   Color.FromArgb(238, 148, 20),
                   90f))
            g.DrawString(part2, titleFont, gold, new RectangleF(beatX, 4f * s, 200f * s, 40f * s), sf);
    }

    private void MainForm_Shown(object sender, EventArgs e)
    {
        if (_preview || _simulationOnly || _settings == null || !_settings.StartMinimized) return;
        BeginInvoke(new Action(() =>
        {
            if (!IsDisposed && Visible) HideToTray();
        }));
    }

    private void MainForm_Load(object sender, EventArgs e)
    {
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
        MinimumSize = Theme.Sz(this, 640, _baseHeight);
        LayoutUi();
        RebuildBackground();
        _settings = _testSettingsOverride ?? AppSettings.Load();

        _suppressAutostart = true;
        try
        {
            _chkAutostart.Checked = !_simulationOnly && !_skipSystemIntegrations && AutostartManager.IsEnabled();
        }
        catch { }
        _suppressAutostart = false;
        _chkAutostart.Enabled = !_simulationOnly;

        if (_simulationOnly)
        {
            _lblEc.Text = SimulationIdleText("pilih Blink/Pulse lalu klik Coba tanpa lampu");
            _lblEc.IsError = false;
            _lblEc.IsWarning = true;
            _cmbDevice.ClearItems();
            _cmbDevice.AddItem("Beat sintetis 120 BPM — tanpa perangkat audio");
            _cmbDevice.SelectedIndex = 0;
            if (_cardAudio != null) _cardAudio.Title = "Sumber audio (simulasi tanpa perangkat)";
            _refreshTip?.SetToolTip(_btnRefresh, "Nonaktif di simulasi tanpa perangkat audio");
        }
        else if (_preview)
        {
            _led = null;
            _lblEc.Text = "Keyboard terhubung — ITE IT5570 rev 0x02 • KBLT=0x00 GPCRA1=0x40 DCR1=0xB8 CTR0=0xB8";
            _lblEc.IsError = false;
            _lblEc.IsWarning = false;
        }
        else
        {
            try
            {
                _led = _ecOpener != null ? _ecOpener() : EcClient.Open();
                ApplyEcConnected();
            }
            catch (Exception ex)
            {
                bool trustFailure = ex is PipeServerTrustException;
                if (!trustFailure && !ServiceInstaller.IsAdmin() && PawnIo.FindLibrary() != null)
                {
                    var ans = MessageBox.Show(this,
                        "LED Beat butuh layanan kecil agar bisa mengontrol lampu keyboard tanpa meminta izin Administrator setiap kali dibuka.\n\nPasang layanan sekarang? (butuh izin Administrator sekali saja)",
                        "LED Beat — Pasang Layanan", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (ans == DialogResult.Yes)
                    {
                        ShowStatus("Memasang layanan EC… setujui izin Administrator bila muncul.");
                        bool ok = ServiceInstaller.InstallWithElevation(out int code);
                        string serviceOpenError = null;
                        if (ok)
                        {
                            for (int i = 0; i < 20 && _led == null; i++)
                            {
                                if (EcClient.TryOpenService(out var svc, out string svcError))
                                {
                                    _led = svc;
                                    ApplyEcConnected();
                                    break;
                                }
                                if (!string.IsNullOrEmpty(svcError)) serviceOpenError = svcError;
                                Thread.Sleep(200);
                            }
                        }
                        if (_led == null)
                        {
                            _lblEc.Text = "EC tidak tersedia: " + (serviceOpenError ?? $"gagal memasang layanan (kode {code}).");
                            _lblEc.IsError = true;
                            ShowStatus(serviceOpenError != null
                                ? "Layanan EC tidak dapat diverifikasi: " + serviceOpenError
                                : "Gagal memasang layanan. Cek C:\\ProgramData\\LedBeat\\install.log atau jalankan sebagai Administrator.");
                        }
                    }
                }
                if (_led == null)
                {
                    if (trustFailure || !_lblEc.IsError)
                    {
                        bool serviceUpdateNeeded = ex is PipeServerTrustException trust && trust.ReasonCode == "process-access-denied";
                        _lblEc.Text = trustFailure
                            ? (serviceUpdateNeeded
                                ? "Layanan EC ditolak: layanan perlu diperbarui. Jalankan LedBeat.exe --install-service sebagai Administrator."
                                : "Layanan EC ditolak: " + ex.Message)
                            : "EC tidak tersedia: " + ex.Message;
                        _lblEc.IsError = true;
                    }
                    if (trustFailure)
                        ShowStatus("Layanan EC tidak tepercaya: " + ex.Message +
                            " Jalankan LedBeat.exe --install-service sebagai Administrator untuk memperbarui layanan.");
                    else if (_lblStatus.Text == "Siap." || string.IsNullOrEmpty(_lblStatus.Text))
                        ShowStatus("Klik Panduan untuk melihat cara pakai. Pasang layanan EC agar LED Beat bisa dipakai tanpa UAC.");
                }
            }
        }

        if (!_simulationOnly) LoadAudioDevices();
        ApplyValues(_settings.ToPreset());
        _currentPreset = !string.IsNullOrEmpty(_settings.LastPreset) && _settings.Presets.ContainsKey(_settings.LastPreset)
            ? _settings.LastPreset
            : "";
        RefreshPresetCombo(_currentPreset);

        if (!_simulationOnly)
        {
            _normalEcText = _lblEc.Text;
            _normalEcIsError = _lblEc.IsError;
        }

        _saveTimer = new System.Windows.Forms.Timer { Interval = 700 };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveSettingsNow(); };

        _uiTimer = new System.Windows.Forms.Timer { Interval = 33 };
        _uiTimer.Tick += (_, _) => UpdateVisualizer();
        if (!_simulationOnly) _uiTimer.Start();

        UpdateUiState();
        if (_simulationOnly)
        {
            ShowStatus("Mode simulasi tanpa lampu — pilih preset Blink/Pulse lalu klik Coba tanpa lampu.");
            UpdateVisualizer();
        }
        else if (_led != null || _preview)
        {
            if (_modeIndex == 2 && _led != null) ApplyManualFromSlider();
            ShowStatus("Siap. Pilih sumber audio lalu klik Mulai, atau buka Kontrol manual.");
        }

        if (!_simulationOnly && !_skipSystemIntegrations)
        {
            _updateCts = new CancellationTokenSource();
            _updateTimer = new System.Windows.Forms.Timer { Interval = 6 * 60 * 60 * 1000 };
            _updateTimer.Tick += async (_, _) =>
            {
                _updateTimer.Stop();
                await CheckForUpdatesAsync(false);
                if (!IsDisposed && !_updating) _updateTimer.Start();
            };
            _updateTimer.Start();
            _ = CheckForUpdatesOnStartupAsync();

            try { _sessionNotifyRegistered = WTSRegisterSessionNotification(Handle, 0); } catch { }
            try
            {
                var displayGuid = GuidConsoleDisplayState;
                _displayNotifyHandle = RegisterPowerSettingNotification(Handle, ref displayGuid, 0);
            }
            catch { }
            ApplyHotkeys();
        }

        if (!_simulationOnly && !_skipSystemIntegrations && _settings.AutoStartOnLaunch && _led != null && _modeIndex != 2)
        {
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed && _led != null && !_running && !_simRunning && !_busyTest && _settings.AutoStartOnLaunch)
                    StartRunning();
            }));
        }
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        if (_simulationOnly || _skipSystemIntegrations) return;
        try
        {
            await Task.Delay(900, _updateCts.Token);
            await CheckForUpdatesAsync(false);
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_simulationOnly || _skipSystemIntegrations || _updateChecking || _updating) return;
        _updateChecking = true;
        if (manual && !IsDisposed) ShowStatus("Memeriksa update…");
        try
        {
            var token = _updateCts?.Token ?? CancellationToken.None;
            var info = await UpdateChecker.CheckLatestAsync(token);
            if (info == null)
            {
                _availableUpdate = null;
                if (!IsDisposed) ApplyNoUpdateUi();
                if (manual && !IsDisposed) ShowStatus($"LED Beat sudah versi terbaru (v{UpdateChecker.CurrentVersionText}).");
                return;
            }
            _availableUpdate = info;
            if (IsDisposed) return;
            ApplyUpdateAvailableUi(info);
            if (!_updateNotified)
            {
                _updateNotified = true;
                try
                {
                    _trayIcon?.ShowBalloonTip(4000, "Update LED Beat tersedia",
                        $"Versi v{info.VersionText} sudah tersedia. Klik tombol update di aplikasi untuk memperbarui.",
                        ToolTipIcon.Info);
                }
                catch { }
            }
            if (manual)
            {
                await ShowUpdateDialogAsync();
            }
            else if (!_running && !_busyTest)
            {
                ShowStatus($"Update v{info.VersionText} tersedia — klik tombol update di kanan atas.");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (manual && !IsDisposed)
            {
                ShowStatus(ex is UpdateRejectedException ? "Update ditolak." : "Gagal memeriksa update.");
                string prefix = ex is UpdateRejectedException ? "Update ditolak:\n\n" : "Tidak bisa memeriksa update:\n\n";
                MessageBox.Show(this, prefix + ex.Message,
                    "Cek Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _updateChecking = false;
        }
    }

    private void ApplyUpdateAvailableUi(UpdateInfo info)
    {
        if (_btnUpdate == null) return;
        _btnUpdate.Style = ButtonStyle.Primary;
        _btnUpdate.Visible = true;
        _btnUpdate.Invalidate();
        _updateTip?.SetToolTip(_btnUpdate, $"Update v{info.VersionText} tersedia — klik untuk memperbarui");
        if (_trayCheckItem != null) _trayCheckItem.Text = $"Update ke v{info.VersionText}";
    }

    private void ApplyNoUpdateUi()
    {
        if (_btnUpdate == null) return;
        _btnUpdate.Style = ButtonStyle.Ghost;
        _btnUpdate.Visible = false;
        _btnUpdate.Invalidate();
        _updateTip?.SetToolTip(_btnUpdate, $"Cek update (versi sekarang v{UpdateChecker.CurrentVersionText})");
        if (_trayCheckItem != null) _trayCheckItem.Text = "Cek Update";
    }

    private async Task ShowUpdateDialogAsync()
    {
        if (_availableUpdate == null || _updating) return;
        var info = _availableUpdate;
        if (!Visible) RestoreFromTray();
        if (!UpdateForm.Show(this, info, UpdateChecker.CurrentVersionText)) return;
        await StartUpdateAsync(info);
    }

    private async Task StartUpdateAsync(UpdateInfo info)
    {
        if (_updating) return;
        _updating = true;
        if (_btnUpdate != null) _btnUpdate.Enabled = false;
        ShowStatus($"Mengunduh update v{info.VersionText}… 0%");
        string dir = Path.Combine(Path.GetTempPath(), "LedBeatUpdate");
        string newFile = Path.Combine(dir, "LedBeat.new.exe");
        try
        {
            var progress = new Progress<double>(p =>
            {
                if (!IsDisposed) ShowStatus($"Mengunduh update v{info.VersionText}… {(int)Math.Round(p * 100)}%");
            });
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_updateCts?.Token ?? CancellationToken.None);
            await UpdateChecker.DownloadAssetAsync(info, newFile, progress, cts.Token);
            if (!UpdateChecker.VerifyDownloadedHash(newFile, info.Sha256, info.DownloadSize))
                throw new UpdateRejectedException("hash-mismatch", "Hash file update tidak cocok setelah diunduh.");
            if (!UpdateChecker.VerifyDownloadedVersion(newFile, info.Version))
                throw new InvalidDataException("File update tidak valid atau versinya tidak cocok.");
            string target = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(target) || !File.Exists(target))
                throw new InvalidOperationException("Lokasi aplikasi tidak ditemukan.");
            if (!UpdateChecker.LaunchSelfUpdate(newFile, target, info.Sha256, out string err))
                throw new UpdateRejectedException("launch-failed", err);
            ShowStatus("Update siap — LED Beat akan terbuka lagi sebentar…");
            Close();
        }
        catch (OperationCanceledException)
        {
            _updating = false;
            if (!IsDisposed)
            {
                if (_btnUpdate != null) _btnUpdate.Enabled = true;
                ShowStatus("Update dibatalkan.");
            }
        }
        catch (Exception ex)
        {
            _updating = false;
            if (!IsDisposed)
            {
                if (_btnUpdate != null) _btnUpdate.Enabled = true;
                ShowStatus("Gagal update.");
                MessageBox.Show(this, "Gagal memperbarui LED Beat:\n\n" + ex.Message +
                    (string.IsNullOrEmpty(info.ReleaseUrl) ? "" : "\n\nHalaman rilis:\n" + info.ReleaseUrl),
                    "Update LED Beat", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private void ApplyEcConnected()
    {
        var snap = _led.ReadSnapshot();
        string via = _led.IsServiceBacked ? " • via layanan" : "";
        _lblEc.Text = $"Keyboard terhubung — {_led.Info} • KBLT=0x{snap.Kblt:X2} GPCRA1=0x{snap.Gpcra1:X2} DCR1=0x{snap.Dcr1:X2}{via}";
        _lblEc.IsError = false;
        _lblEc.IsWarning = false;
        _normalEcText = _lblEc.Text;
        _normalEcIsError = false;
    }

    private void ChkAutostart_CheckedChanged(object sender, EventArgs e)
    {
        if (_simulationOnly)
        {
            _suppressAutostart = true;
            try { _chkAutostart.Checked = false; } catch { }
            _suppressAutostart = false;
            return;
        }
        if (_suppressAutostart) return;
        try
        {
            AutostartManager.SetEnabled(_chkAutostart.Checked);
            ShowStatus(_chkAutostart.Checked
                ? "Autostart aktif — LED Beat akan terbuka otomatis saat Windows menyala."
                : "Autostart dimatikan.");
        }
        catch (Exception ex)
        {
            ShowStatus("Gagal mengubah autostart: " + ex.Message);
            _suppressAutostart = true;
            try { _chkAutostart.Checked = AutostartManager.IsEnabled(); } catch { }
            _suppressAutostart = false;
        }
    }

    private void LoadAudioDevices()
    {
        if (_simulationOnly) return;
        string want = _settings.SelectedDevice;
        _devices = _deviceLoader != null ? _deviceLoader() : AudioEngine.EnumerateDevices();
        _cmbDevice.ClearItems();
        foreach (var d in _devices) _cmbDevice.AddItem(d);
        if (_cmbDevice.Count > 0)
        {
            int idx = 0;
            if (!string.IsNullOrEmpty(want))
            {
                for (int i = 0; i < _devices.Count; i++)
                {
                    if (string.Equals(_devices[i].DisplayName, want, StringComparison.Ordinal))
                    {
                        idx = i;
                        break;
                    }
                }
            }
            _cmbDevice.SelectedIndex = idx;
        }
        else ShowStatus("Tidak ada perangkat audio yang terdeteksi.");
    }

    private void CmbMode_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (_suppressModeChange) return;
        int newMode = _cmbMode.SelectedIndex;
        if (newMode == _modeIndex) return;

        bool wasSim = _simRunning;
        if (wasSim) StopSimulation(false);
        if (_running) StopRunning();
        else if (!wasSim) ReleaseHardwareControl();

        _modeIndex = newMode;
        Volatile.Write(ref _modeForAudio, newMode);
        UpdateUiState();
        if (_simulationOnly)
        {
            SetSimulationBanner(false, 0, stopped: false);
            UpdateVisualizer();
        }
        else
        {
            UpdateVisualizer();
        }

        if (newMode == 2 && !wasSim && !_simulationOnly && _led != null)
            ApplyManualFromSlider();
        else if (newMode == 2 && _simulationOnly)
            ShowStatus("Mode Manual tidak memakai simulasi — pilih Blink atau Pulse.");
        else
            ShowStatus(newMode == 0 ? "Mode Kedip saat Beat dipilih." : "Mode Pulsa Bass dipilih.");
        ScheduleSave();
    }

    private void SetManualSlider(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (_trkManual.Value == percent)
        {
            TrkManual_ValueChanged(_trkManual, EventArgs.Empty);
        }
        else
        {
            _trkManual.Value = percent;
        }
    }

    private void TrkManual_ValueChanged(object sender, EventArgs e)
    {
        if (_suppressManualChange || _simulationOnly || _simRunning)
        {
            UpdateManualLabel();
            return;
        }

        if (_cmbMode.SelectedIndex != 2)
        {
            if (_running) StopRunning();
            else ReleaseHardwareControl();
            _suppressModeChange = true;
            _cmbMode.SelectedIndex = 2;
            _suppressModeChange = false;
            _modeIndex = 2;
            Volatile.Write(ref _modeForAudio, 2);
            UpdateUiState();
        }

        ApplyManualFromSlider();
    }

    private void UpdateManualLabel()
    {
        int pct = _trkManual.Value;
        byte duty = (byte)Math.Round(pct / 100.0 * LedController.DutyMax);
        _lblManual.Text = $"{pct}% (0x{duty:X2})";
        _btnOff.Active = duty == 0;
        _btnDim.Active = duty == LedController.DutyDim;
        _btnHigh.Active = pct == 100;
    }

    private void ApplyManualFromSlider()
    {
        int pct = _trkManual.Value;
        byte duty = (byte)Math.Round(pct / 100.0 * LedController.DutyMax);
        _manualDuty = duty;
        UpdateManualLabel();

        if (_simulationOnly || _simRunning)
        {
            ShowStatus(_simulationOnly
                ? "Mode Manual tidak memakai simulasi — pilih Blink atau Pulse."
                : "Hentikan simulasi dulu untuk kontrol manual.");
            return;
        }
        if (_led == null)
        {
            ShowStatus("EC tidak tersedia — kontrol manual tidak bisa dipakai.");
            return;
        }
        try
        {
            if (duty == 0) _led.SetOff();
            else _led.ForceDuty(duty);
            _appliedDuty = duty;
            _appliedOn = duty > 0;
            ShowStatus($"Manual: duty 0x{duty:X2} ({pct}%)");
        }
        catch (Exception ex)
        {
            ShowStatus("Gagal menulis EC: " + ex.Message);
        }
        ScheduleSave();
    }

    private PresetData CaptureCurrentPreset()
    {
        return new PresetData
        {
            ModeIndex = _modeIndex,
            IdleIndex = _cmbIdle.SelectedIndex,
            SensitivityX10 = _trkSens.Value,
            FadeMs = _trkFade.Value,
            MinIntervalMs = _trkInterval.Value,
            MaxDuty = _trkBright.Value,
            ManualPercent = _trkManual.Value
        };
    }

    private void ApplyValues(PresetData p)
    {
        if (p == null) return;
        _suppressModeChange = true;
        _suppressPresetChange = true;
        _suppressManualChange = true;
        try
        {
            int mode = Math.Clamp(p.ModeIndex, 0, 2);
            _cmbMode.SelectedIndex = mode;
            _modeIndex = mode;
            Volatile.Write(ref _modeForAudio, mode);

            int idleIdx = Math.Clamp(p.IdleIndex, 0, 1);
            _cmbIdle.SelectedIndex = idleIdx;
            Volatile.Write(ref _idleDuty, idleIdx == 1 ? LedController.DutyDim : LedController.DutyOff);

            _trkSens.Value = Math.Clamp(p.SensitivityX10, _trkSens.Minimum, _trkSens.Maximum);
            Volatile.Write(ref _sensitivityX10, _trkSens.Value);
            _lblSens.Text = $"{_trkSens.Value / 10.0:0.0}×";

            _trkFade.Value = Math.Clamp(p.FadeMs, _trkFade.Minimum, _trkFade.Maximum);
            Volatile.Write(ref _fadeMs, _trkFade.Value);
            _lblFade.Text = $"{_trkFade.Value} ms";

            _trkInterval.Value = Math.Clamp(p.MinIntervalMs, _trkInterval.Minimum, _trkInterval.Maximum);
            Volatile.Write(ref _minIntervalMs, _trkInterval.Value);
            _lblInterval.Text = $"{_trkInterval.Value} ms";

            _trkBright.Value = Math.Clamp(p.MaxDuty, _trkBright.Minimum, _trkBright.Maximum);
            Volatile.Write(ref _maxDuty, _trkBright.Value);
            int pct = (int)Math.Round(_trkBright.Value * 100.0 / LedController.DutyMax);
            _lblBright.Text = $"{pct}%";

            _trkManual.Value = Math.Clamp(p.ManualPercent, _trkManual.Minimum, _trkManual.Maximum);
            UpdateManualLabel();
        }
        finally
        {
            _suppressModeChange = false;
            _suppressPresetChange = false;
            _suppressManualChange = false;
        }
        UpdateUiState();
    }

    private void RefreshPresetCombo(string selectName)
    {
        _suppressPresetChange = true;
        try
        {
            _cmbPreset.ClearItems();
            foreach (var name in _settings.Presets.Keys.OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase))
                _cmbPreset.AddItem(name);
            if (!string.IsNullOrEmpty(selectName) && _settings.Presets.ContainsKey(selectName))
                _cmbPreset.SelectedItem = selectName;
            else
                _cmbPreset.SelectedIndex = -1;
        }
        finally
        {
            _suppressPresetChange = false;
        }
        UpdateUiState();
    }

    private void CmbPreset_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (_suppressPresetChange) return;
        string name = _cmbPreset.SelectedItem as string;
        if (string.IsNullOrEmpty(name)) { UpdateUiState(); return; }
        if (!_settings.Presets.TryGetValue(name, out var preset) || preset == null) return;

        bool wasSim = _simRunning;
        if (wasSim) StopSimulation(false);
        if (_running) StopRunning();
        else if (!wasSim) ReleaseHardwareControl();

        ApplyValues(preset);
        _currentPreset = name;
        _settings.ApplyPreset(preset);
        _settings.LastPreset = name;
        UpdateUiState();
        if (_modeIndex == 2 && !wasSim && !_simulationOnly && _led != null) ApplyManualFromSlider();
        if (_simulationOnly) SetSimulationBanner(false, 0, stopped: false);
        ScheduleSave();
        ShowStatus($"Preset \"{name}\" dimuat.");
    }

    private void BtnSavePreset_Click(object sender, EventArgs e)
    {
        if (_simulationOnly) return;
        string selected = _cmbPreset.SelectedItem as string;
        string initial = !string.IsNullOrEmpty(selected) ? selected : $"Preset {_settings.Presets.Count + 1}";
        string name = PromptForm.ShowDialog(this, "Simpan Preset", "Nama preset:", initial);
        if (string.IsNullOrEmpty(name)) return;
        name = name.Trim();
        if (_settings.Presets.ContainsKey(name) && name != selected)
        {
            var ans = MessageBox.Show(this, $"Preset \"{name}\" sudah ada. Timpa?", "LED Beat",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ans != DialogResult.Yes) return;
        }
        _settings.Presets[name] = CaptureCurrentPreset();
        _currentPreset = name;
        _settings.LastPreset = name;
        RefreshPresetCombo(name);
        SaveSettingsNow();
        ShowStatus($"Preset \"{name}\" disimpan.");
    }

    private void BtnDelPreset_Click(object sender, EventArgs e)
    {
        if (_simulationOnly) return;
        string name = _cmbPreset.SelectedItem as string;
        if (string.IsNullOrEmpty(name)) return;
        var ans = MessageBox.Show(this, $"Hapus preset \"{name}\"?", "LED Beat",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (ans != DialogResult.Yes) return;
        _settings.Presets.Remove(name);
        if (_currentPreset == name) _currentPreset = "";
        if (_settings.LastPreset == name) _settings.LastPreset = "";
        RefreshPresetCombo("");
        SaveSettingsNow();
        ShowStatus($"Preset \"{name}\" dihapus.");
    }

    private void ScheduleSave()
    {
        if (_simulationOnly || _skipSystemIntegrations || _saveTimer == null) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveSettingsNow()
    {
        if (_simulationOnly || _skipSystemIntegrations) return;
        try
        {
            _settings.SelectedDevice = (_cmbDevice.SelectedItem as AudioDeviceItem)?.DisplayName ?? _settings.SelectedDevice;
            _settings.ModeIndex = _modeIndex;
            _settings.IdleIndex = _cmbIdle.SelectedIndex;
            _settings.SensitivityX10 = _trkSens.Value;
            _settings.FadeMs = _trkFade.Value;
            _settings.MinIntervalMs = _trkInterval.Value;
            _settings.MaxDuty = _trkBright.Value;
            _settings.ManualPercent = _trkManual.Value;
            _settings.LastPreset = _currentPreset;
            _settings.Save();
        }
        catch
        {
            // ignore settings write errors
        }
    }

    private void ReleaseHardwareControl()
    {
        if (_simulationOnly || _led == null) return;
        if (!_led.Controlling) return;
        try { _led.EndControl(); } catch { }
    }

    private string SimulationModeName() => _modeIndex == 1 ? "Pulse" : "Blink";

    private static string SimulationIdleText(string note) =>
        "MODE SIMULASI — tanpa lampu/EC/audio • " + note;

    private void RestoreEcStatus()
    {
        if (_lblEc == null) return;
        if (_simulationOnly)
        {
            SetSimulationBanner(false, 0, stopped: false);
            return;
        }
        _lblEc.IsWarning = false;
        _lblEc.IsError = _normalEcIsError;
        _lblEc.Text = _normalEcText ?? "EC tidak tersedia.";
    }

    private void SetSimulationBanner(bool active, int duty, bool stopped = false)
    {
        if (_lblEc == null) return;
        if (active)
        {
            int pct = (int)Math.Round(duty * 100.0 / LedController.DutyMax);
            string text = $"MODE SIMULASI AKTIF — kecerahan keyboard {pct}% (0x{duty:X2}) • {SimulationModeName()} • tanpa EC/lampu/audio";
            if (_lblEc.Text != text) _lblEc.Text = text;
            _lblEc.IsError = false;
            _lblEc.IsWarning = true;
            return;
        }
        if (_simulationOnly)
        {
            string text = stopped
                ? SimulationIdleText("dihentikan • klik Coba tanpa lampu untuk ulang")
                : SimulationIdleText("pilih Blink/Pulse lalu klik Coba tanpa lampu");
            if (_lblEc.Text != text) _lblEc.Text = text;
            _lblEc.IsError = false;
            _lblEc.IsWarning = true;
        }
        else
        {
            RestoreEcStatus();
        }
    }

    private void StartSimulation()
    {
        if (_busyTest || _simRunning) return;
        if (_modeIndex == 2)
        {
            ShowStatus("Mode Manual aktif — pilih mode Blink atau Pulse dulu untuk Coba tanpa lampu.");
            return;
        }
        if (_modeIndex != 0 && _modeIndex != 1) return;
        if (_running)
        {
            StopRunning();
            if (_running) return;
        }
        if (!_simulationOnly && _normalEcText == null)
        {
            _normalEcText = _lblEc.Text;
            _normalEcIsError = _lblEc.IsError;
        }
        if (_simEngine == null) _simEngine = new SimulationEngine(LedController.DutyMax);
        _simEngine.Reset();
        ApplySimulationSettings();
        _resumeAfterPowerPause = false;
        _simRunning = true;
        _lastIdleCheckMs = 0;
        Interlocked.Exchange(ref _lastSoundMs, Environment.TickCount64);
        Interlocked.Exchange(ref _uiBeatFlashUntil, 0);
        Volatile.Write(ref _uiLevel, 0f);
        if (_uiTimer != null && !_uiTimer.Enabled) _uiTimer.Start();
        SetSimulationBanner(true, 0);
        UpdateUiState();
        ShowStatus($"Simulasi tanpa lampu — {SimulationModeName()} • beat sintetis 120 BPM • tanpa EC/audio.");
        UpdateVisualizer();
    }

    private void StopSimulation(bool announce = true)
    {
        bool wasRunning = _simRunning;
        _simRunning = false;
        _resumeAfterPowerPause = false;
        _simEngine?.Reset();
        Volatile.Write(ref _uiLevel, 0f);
        Interlocked.Exchange(ref _uiBeatFlashUntil, 0);
        lock (_applyLock)
        {
            _appliedOn = false;
            _appliedDuty = 255;
        }
        SetSimulationBanner(false, 0, stopped: wasRunning);
        if (_viz != null)
        {
            _viz.Paused = _simulationOnly;
            _viz.SimulationMode = _simulationOnly;
            _viz.SimulatedBrightness = 0f;
            _viz.Level = 0f;
            _viz.Flash = false;
            _viz.Invalidate();
        }
        if (_simulationOnly) _uiTimer?.Stop();
        UpdateUiState();
        if (wasRunning && announce)
            ShowStatus("Simulasi dihentikan — tidak ada lampu/EC yang diubah.");
    }

    private void ApplySimulationSettings()
    {
        var engine = _simEngine;
        if (engine == null) return;
        var sim = engine.Settings;
        sim.ModeIndex = _modeIndex == 1 ? 1 : 0;
        sim.IdleDuty = _cmbIdle.SelectedIndex == 1 ? LedController.DutyDim : LedController.DutyOff;
        sim.MaxDuty = Math.Clamp(Volatile.Read(ref _maxDuty), 0, LedController.DutyMax);
        sim.FadeMs = Math.Clamp(Volatile.Read(ref _fadeMs), 30, 2000);
        sim.MinIntervalMs = Math.Clamp(Volatile.Read(ref _minIntervalMs), 1, 2000);
        sim.SensitivityX10 = Math.Clamp(Volatile.Read(ref _sensitivityX10), 1, 100);
        sim.DutyLimit = LedController.DutyMax;
    }

    private void AdvanceSimulation(int elapsedMs)
    {
        if (!_simRunning || _simEngine == null) return;
        ApplySimulationSettings();
        _simEngine.Advance(elapsedMs);
        Volatile.Write(ref _uiLevel, _simEngine.Level);
        long lastBeat = _simEngine.LastBeatTimeMs;
        bool flashing = lastBeat != long.MinValue && _simEngine.TimeMs - lastBeat <= 140;
        Interlocked.Exchange(ref _uiBeatFlashUntil, flashing ? Environment.TickCount64 + 140 : 0);
        if (_simEngine.Level > 0.003f || (lastBeat != long.MinValue && _simEngine.TimeMs - lastBeat < 300))
            Interlocked.Exchange(ref _lastSoundMs, Environment.TickCount64);
        SetSimulationBanner(true, _simEngine.Duty);
    }

    private void StartRunning()
    {
        if (_simulationOnly || _led == null || _running || _simRunning || _modeIndex == 2) return;
        _resumeAfterPowerPause = false;
        var dev = _cmbDevice.SelectedItem as AudioDeviceItem;
        if (dev == null)
        {
            ShowStatus("Pilih sumber audio terlebih dahulu.");
            return;
        }

        try
        {
            if (_led.Controlling) _led.EndControl();

            _engine = new AudioEngine(dev.Device, dev.Loopback);
            _detector = new BeatDetector(_engine.SampleRate)
            {
                Sensitivity = Volatile.Read(ref _sensitivityX10) / 10.0,
                MinIntervalMs = Volatile.Read(ref _minIntervalMs)
            };
            _engine.MonoSamples += OnAudioSamples;
            _engine.Error += msg => SafeInvoke(() =>
            {
                ShowStatus("Audio error: " + msg);
                if (_running) StopRunning();
            });

            lock (_applyLock)
            {
                _appliedOn = false;
                _appliedDuty = 255;
                _lastDutySentMs = 0;
                Volatile.Write(ref _lastAudioEcError, null);
                _lastShownAudioEcError = null;
                _beatStartMs = long.MinValue;
                _lastAudioMs = 0;
                _pulseEnv = 0;
                _lastIdleCheckMs = 0;
                Interlocked.Exchange(ref _lastSoundMs, Environment.TickCount64);
                _led.BeginControl();
                _running = true;
            }
            Volatile.Write(ref _modeForAudio, _modeIndex);
            _engine.Start();
            UpdateUiState();
            ShowStatus($"Berjalan — {dev.DisplayName}  ({_engine.SampleRate} Hz, {_engine.Channels} ch)");
        }
        catch (Exception ex)
        {
            _running = false;
            CleanupAudio();
            try { _led.EndControl(); } catch { }
            UpdateUiState();
            ShowStatus("Gagal memulai: " + ex.Message);
        }
    }

    private void StopRunning()
    {
        if (_simRunning)
        {
            StopSimulation();
            UpdateVisualizer();
            return;
        }
        if (_simulationOnly)
        {
            UpdateUiState();
            return;
        }
        bool wasRunning = _running;
        _resumeAfterPowerPause = false;
        lock (_applyLock)
        {
            _running = false;
            if (_led != null)
            {
                try { _led.EndControl(); } catch { }
            }
            _appliedOn = false;
            _appliedDuty = 255;
            _lastDutySentMs = 0;
            Volatile.Write(ref _lastAudioEcError, null);
            _lastShownAudioEcError = null;
        }
        CleanupAudio();
        UpdateUiState();
        UpdateVisualizer();
        if (wasRunning) ShowStatus("Berhenti — state lampu dipulihkan.");
    }

    private void CleanupAudio()
    {
        var eng = _engine;
        _engine = null;
        _detector = null;
        if (eng != null)
        {
            try
            {
                eng.MonoSamples -= OnAudioSamples;
                eng.Stop();
                eng.Dispose();
            }
            catch { }
        }
    }

    private void OnAudioSamples(float[] mono, int count)
    {
        if (!_running) return;
        var detector = _detector;
        if (detector == null) return;

        try
        {
            float peak = 0f;
            for (int i = 0; i < count; i++)
            {
                float a = mono[i];
                if (a < 0f) a = -a;
                if (a > peak) peak = a;
            }
            if (peak > 0.003f) Interlocked.Exchange(ref _lastSoundMs, Environment.TickCount64);

            detector.Sensitivity = Volatile.Read(ref _sensitivityX10) / 10.0;
            detector.MinIntervalMs = Volatile.Read(ref _minIntervalMs);

            var beats = detector.Process(mono, count);
            long now = Environment.TickCount64;

            if (beats.Count > 0)
            {
                Interlocked.Exchange(ref _beatStartMs, now);
                Interlocked.Exchange(ref _uiBeatFlashUntil, now + 140);
            }

            float level = detector.Level;
            Volatile.Write(ref _uiLevel, level);

            int mode = Volatile.Read(ref _modeForAudio);
            int maxDuty = Volatile.Read(ref _maxDuty);
            int idle = Volatile.Read(ref _idleDuty);
            int fadeMs = Math.Max(30, Volatile.Read(ref _fadeMs));

            if (mode == 0)
            {
                long start = Interlocked.Read(ref _beatStartMs);
                ApplyDuty(BrightnessModel.BlinkDuty(now, start, idle, maxDuty, fadeMs, LedController.DutyMax));
            }
            else if (mode == 1)
            {
                long last = _lastAudioMs;
                double dt = last == 0 ? 0.01 : Math.Clamp((now - last) / 1000.0, 0.002, 0.1);
                _lastAudioMs = now;
                ApplyDuty(BrightnessModel.PulseDuty(ref _pulseEnv, level, dt, maxDuty, LedController.DutyMax));
            }
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _lastAudioEcError, ex.Message);
        }
    }

    private void ApplyDuty(int duty)
    {
        if (_simulationOnly || _simRunning || _led == null) return;
        duty = Math.Clamp(duty, 0, LedController.DutyMax);
        lock (_applyLock)
        {
            if (!_running) return;
            long now = Environment.TickCount64;
            if (_appliedOn && _appliedDuty == duty)
            {
                if (now - _lastDutySentMs >= 10000)
                {
                    _lastDutySentMs = now;
                    _led.KeepAlive();
                }
                Volatile.Write(ref _lastAudioEcError, null);
                return;
            }
            _led.SetDutyPwm((byte)duty);
            _appliedOn = true;
            _appliedDuty = (byte)duty;
            _lastDutySentMs = now;
            Volatile.Write(ref _lastAudioEcError, null);
        }
    }

    private async void BtnTest_Click(object sender, EventArgs e)
    {
        if (_simulationOnly || _simRunning || _led == null || _busyTest) return;
        if (_running) StopRunning();
        else ReleaseHardwareControl();

        _busyTest = true;
        UpdateUiState();
        ShowStatus("Tes lampu: off → redup → terang → kedip 5× → dipulihkan…");
        try
        {
            await Task.Run(() => _led.RunTestPattern(msg => SafeInvoke(() => ShowStatus(msg))));
            ShowStatus("Tes lampu selesai — state lampu dipulihkan.");
        }
        catch (Exception ex)
        {
            ShowStatus("Tes lampu gagal: " + ex.Message);
        }
        finally
        {
            _busyTest = false;
            UpdateUiState();
        }
    }

    private void BtnDiag_Click(object sender, EventArgs e)
    {
        if (_simulationOnly || _led == null) return;
        try
        {
            var s = _led.ReadSnapshot();
            string text =
                $"EC: {_led.Info}\n" +
                $"Chip ID: 0x{_led.ChipId1:X2} 0x{_led.ChipId2:X2}  rev 0x{_led.ChipRevision:X2}\n\n" +
                $"KBLT  (0x0409) = 0x{s.Kblt:X2}\n" +
                $"GPCRA1(0x1611) = 0x{s.Gpcra1:X2}  ({(s.PwmMuxActive ? "PWM1 / AltFunc" : "GPIO / nonaktif")})\n" +
                $"DCR1  (0x1803) = 0x{s.Dcr1:X2}  ({s.BrightnessPercent}% dari CTR0)\n" +
                $"CTR0  (0x1801) = 0x{s.Ctr0:X2}\n" +
                $"ZTIER (0x1823) = 0x{s.Ztier:X2}  (clock PWM {(((s.Ztier & 0x02) != 0) ? "ON" : "OFF")})\n\n" +
                $"Sumber audio terdeteksi: {_devices.Count}";
            MessageBox.Show(this, text, "Info EC", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowStatus("Gagal membaca EC: " + ex.Message);
        }
    }

    private void UpdateUiState()
    {
        if (_btnStart == null || _btnStop == null || _btnTest == null || _btnDiag == null || _btnSim == null) return;
        bool manual = _modeIndex == 2;
        bool ecReady = (_led != null || _preview) && !_simulationOnly;
        _btnStart.Visible = !_running && !_simRunning;
        _btnStop.Visible = _running || _simRunning;
        _btnStart.Enabled = ecReady && !manual && !_running && !_simRunning && !_busyTest;
        _btnStop.Enabled = _running || _simRunning;
        _btnTest.Enabled = ecReady && !_busyTest && !_simRunning;
        _btnDiag.Enabled = ecReady && !_simRunning;
        _btnSim.Enabled = !_busyTest && !_simRunning;
        _btnSim.Text = _simRunning ? "Hentikan simulasi" : "Coba tanpa lampu";
        _btnSim.Icon = _simRunning ? IconType.Stop : IconType.Play;
        _btnSim.Active = _simRunning;
        _btnSim.Invalidate();
        _cmbMode.Enabled = !_running && !_simRunning && !_busyTest;
        _cmbDevice.Enabled = !_running && !_simRunning && !_simulationOnly;
        _btnRefresh.Enabled = !_running && !_simRunning && !_simulationOnly;
        _cmbIdle.Enabled = _modeIndex == 0 && !_running && !_simRunning;
        _btnOff.Enabled = _btnDim.Enabled = _btnHigh.Enabled = ecReady && !_busyTest && !_simRunning;
        _trkManual.Enabled = ecReady && !_busyTest && !_simRunning;
        _btnSavePreset.Enabled = !_busyTest && !_simulationOnly;
        _btnDelPreset.Enabled = _cmbPreset.SelectedItem != null && !_busyTest && !_simulationOnly;
        _cmbPreset.Enabled = !_busyTest;
        _chkAutostart.Enabled = !_simulationOnly;
        if (_btnOptions != null) _btnOptions.Enabled = !_simulationOnly;
        if (_simulationOnly && _btnUpdate != null) _btnUpdate.Visible = false;

        _optionsTip.SetToolTip(_cmbMode, _modeIndex switch
        {
            0 => "Blink: lampu menyala saat beat lalu memudar halus ke kondisi diam.",
            1 => "Pulse: terang lampu mengikuti kekuatan bass secara kontinu.",
            _ => "Manual: atur terang langsung lewat slider Kontrol manual."
        });
        UpdateTrayMenuState();
    }

    private void UpdateVisualizer()
    {
        string audioEcError = Volatile.Read(ref _lastAudioEcError);
        if (audioEcError != null)
        {
            if (!string.Equals(audioEcError, _lastShownAudioEcError, StringComparison.Ordinal))
            {
                _lastShownAudioEcError = audioEcError;
                ShowStatus("Kontrol EC gagal: " + audioEcError);
            }
        }
        else if (_lastShownAudioEcError != null)
        {
            _lastShownAudioEcError = null;
            if (_running) ShowStatus("Koneksi layanan EC pulih.");
        }
        CheckIdleAutoOff();
        bool manual = _modeIndex == 2;
        _viz.ManualMode = manual && !_simulationOnly && !_simRunning;
        if (_simRunning && _simEngine != null)
        {
            AdvanceSimulation(33);
            _viz.Paused = false;
            _viz.SimulationMode = true;
            _viz.SimulationLabel = "SIMULASI TANPA LAMPU • " + SimulationModeName();
            _viz.SimulatedBrightness = _simEngine.Duty / (float)LedController.DutyMax;
            _viz.Level = Volatile.Read(ref _uiLevel);
            _viz.Flash = Environment.TickCount64 < Interlocked.Read(ref _uiBeatFlashUntil);
        }
        else if (_simulationOnly)
        {
            _viz.Paused = true;
            _viz.SimulationMode = true;
            _viz.SimulationLabel = "SIMULASI TANPA LAMPU • " + SimulationModeName();
            _viz.SimulatedBrightness = 0f;
            _viz.Level = 0f;
            _viz.Flash = false;
        }
        else if (manual)
        {
            _viz.Paused = false;
            _viz.SimulationMode = false;
            _viz.Level = _manualDuty / (float)LedController.DutyMax;
            _viz.Flash = false;
        }
        else if (_running)
        {
            _viz.Paused = false;
            _viz.SimulationMode = false;
            _viz.Level = Volatile.Read(ref _uiLevel);
            _viz.Flash = Environment.TickCount64 < Interlocked.Read(ref _uiBeatFlashUntil);
        }
        else
        {
            _viz.Paused = false;
            _viz.SimulationMode = false;
            _viz.Level = 0f;
            _viz.Flash = false;
        }
    }

    private void ShowStatus(string text)
    {
        _lblStatus.IsError = false;
        _lblStatus.Text = text;
    }

    private void SafeInvoke(Action action)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(action); } catch { }
        }
        else
        {
            action();
        }
    }

    private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
    {
        _saveTimer?.Stop();
        SaveSettingsNow();
        _running = false;
        _simRunning = false;
        _simEngine?.Reset();
        _uiTimer?.Stop();
        try { _updateTimer?.Stop(); _updateTimer?.Dispose(); } catch { }
        try { _updateCts?.Cancel(); } catch { }
        UnregisterHotkeys();
        if (_displayNotifyHandle != IntPtr.Zero)
        {
            try { UnregisterPowerSettingNotification(_displayNotifyHandle); } catch { }
            _displayNotifyHandle = IntPtr.Zero;
        }
        if (_sessionNotifyRegistered)
        {
            try { WTSUnRegisterSessionNotification(Handle); } catch { }
            _sessionNotifyRegistered = false;
        }
        CleanupAudio();
        if (!_simulationOnly)
        {
            try { _led?.Dispose(); } catch { }
        }
        if (_trayIcon != null)
        {
            try
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            catch { }
            _trayIcon = null;
        }
        _trayMenu?.Dispose();
        _trayMenu = null;
        _bgCache?.Dispose();
        _headerStrip?.Dispose();
        _headerStrip = null;
        ReleaseDragSnapshot();
    }
}

public sealed class IconGlyph : Control
{
    public IconType Icon { get; set; } = IconType.None;
    public Color Color { get; set; } = Theme.Gold;

    public IconGlyph()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Enabled = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.DrawIcon(e.Graphics, Icon, new RectangleF(0, 0, Width, Height), Color, 1.8f);
    }
}
