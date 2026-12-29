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
    private EcClient _led;
    private List<AudioDeviceItem> _devices = new();
    private AudioEngine _engine;
    private BeatDetector _detector;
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
    private byte _manualDuty;

    // controls
    private StatusLine _lblEc, _lblStatus;
    private ThemedComboBox _cmbDevice, _cmbMode, _cmbIdle, _cmbPreset;
    private ThemedButton _btnRefresh, _btnSavePreset, _btnDelPreset;
    private ThemedTrackBar _trkSens, _trkFade, _trkInterval, _trkBright, _trkManual;
    private ValueBadge _lblSens, _lblFade, _lblInterval, _lblBright, _lblManual;
    private ThemedButton _btnOff, _btnDim, _btnHigh;
    private ThemedButton _btnStart, _btnStop, _btnTest, _btnDiag;
    private VizPanel _viz;
    private HintLabel _lblModeHint, _lblManualHint;
    private GlassCard _cardAudio, _cardMode, _cardSettings, _cardManual;
    private Label _lblPreset, _lblFooter, _lblCreator;
    private Divider _divMode, _divManual;
    private MiniEq _miniEq;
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

    public MainForm(bool preview = false)
    {
        _preview = preview;
        Text = "LED Beat — Lampu Keyboard Mengikuti Irama Lagu";
        ClientSize = new Size(660, 866);
        MinimumSize = new Size(640, 866);
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = true;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(8, 12, 22);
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
        if (_running)
        {
            StopRunning();
            return;
        }
        if (_led == null)
        {
            RestoreFromTray();
            ShowStatus("EC tidak tersedia.");
            return;
        }
        if (_modeIndex == 2)
        {
            RestoreFromTray();
            ShowStatus("Mode Manual aktif — pilih mode Kedip/Pulsa dulu.");
            return;
        }
        StartRunning();
    }

    private void SelectModeFromTray(int idx)
    {
        if (idx == _modeIndex || _busyTest) return;
        if (_running) StopRunning();
        _cmbMode.SelectedIndex = idx;
    }

    private void UpdateTrayMenuState()
    {
        string modeName = _modeIndex == 0 ? "Kedip" : _modeIndex == 1 ? "Pulsa" : "Manual";
        string state = _running ? "Berjalan" : _powerPaused ? "Dijeda" : "Siap";
        try { if (_trayIcon != null) _trayIcon.Text = $"LED Beat — {state} ({modeName})"; } catch { }
        if (_trayStartItem != null)
        {
            _trayStartItem.Text = _running ? "Berhenti" : "Mulai";
            _trayStartItem.Enabled = (_led != null || _preview) && (_running || _modeIndex != 2);
        }
        for (int i = 0; i < _trayModeItems.Length; i++)
            if (_trayModeItems[i] != null) _trayModeItems[i].Checked = _modeIndex == i;
    }

    private void ShowOptionsDialog()
    {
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
        if (_settings != null && _settings.GlobalHotkeys) RegisterHotkeys();
    }

    private void RegisterHotkeys()
    {
        if (!IsHandleCreated) return;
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
                    const int edge = 7;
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
                    else if (p.Y < 82) m.Result = (IntPtr)2;
                }
                else if (WindowState == FormWindowState.Maximized && p.Y < 82)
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
                else if (_modeIndex == 2) ShowStatus("Mode Manual aktif — Ctrl+Alt+1/2 untuk mode Beat/Pulsa.");
                else if (_led != null && !_busyTest) StartRunning();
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
        if (_running)
        {
            StopRunning();
            _resumeAfterPowerPause = true;
            ShowStatus("Dijeda otomatis — " + reason + ".");
        }
        else if (_led != null && _led.Controlling)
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
        if (IsDisposed) return;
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
        if (_led != null && !_running && !_busyTest)
            StartRunning();
    }

    private void CheckIdleAutoOff()
    {
        if (!_running || _busyTest || _settings == null) return;
        int mins = _settings.IdleOffMinutes;
        if (mins <= 0) return;
        long now = Environment.TickCount64;
        if (now - _lastIdleCheckMs < 1000) return;
        _lastIdleCheckMs = now;
        long last = Interlocked.Read(ref _lastSoundMs);
        if (last <= 0) return;
        if (now - last >= mins * 60000L)
        {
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
        _chkAutostart = new ToggleSwitch
        {
            Text = "Autostart",
            Location = new Point(370, 17),
            Size = new Size(120, 30)
        };
        _chkAutostart.CheckedChanged += ChkAutostart_CheckedChanged;
        Controls.Add(_chkAutostart);

        _btnGuide = new ThemedButton
        {
            Text = "Panduan",
            Icon = IconType.Info,
            Location = new Point(536, 16),
            Size = new Size(100, 32),
            Font = Theme.MakeSemibold(9f)
        };
        _btnGuide.Click += (_, _) =>
        {
            if (!Visible) RestoreFromTray();
            using var guide = new GuideForm();
            DialogHelper.ShowDialog(guide, this);
        };
        Controls.Add(_btnGuide);

        _updateTip = new ToolTip();
        _btnUpdate = new ThemedButton
        {
            Icon = IconType.Refresh,
            Location = new Point(332, 16),
            Size = new Size(32, 32),
            Radius = 16f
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
            Location = new Point(496, 16),
            Size = new Size(32, 32),
            Radius = 16f
        };
        _optionsTip.SetToolTip(_btnOptions, "Opsi: mulai diminimalkan, auto-off, hotkey");
        _btnOptions.Click += (_, _) => ShowOptionsDialog();
        Controls.Add(_btnOptions);

        var windowTip = new ToolTip();
        _btnMin = new WindowButton { Kind = WindowButtonKind.Minimize };
        _btnMin.Click += (_, _) => HideToTray();
        windowTip.SetToolTip(_btnMin, "Sembunyikan ke tray");
        Controls.Add(_btnMin);

        _btnMax = new WindowButton { Kind = WindowButtonKind.Maximize };
        _btnMax.Click += (_, _) => ToggleMaximize();
        windowTip.SetToolTip(_btnMax, "Maximize / restore");
        Controls.Add(_btnMax);

        _btnClose = new WindowButton { Kind = WindowButtonKind.Close };
        _btnClose.Click += (_, _) => Close();
        windowTip.SetToolTip(_btnClose, "Keluar");
        Controls.Add(_btnClose);

        _lblEc = new StatusLine
        {
            Location = new Point(24, 86),
            Size = new Size(612, 20),
            Text = "Memeriksa EC…",
            GreenText = true
        };
        Controls.Add(_lblEc);

        BuildAudioCard();
        BuildModeCard();
        BuildSettingsCard();
        BuildManualCard();

        _viz = new VizPanel
        {
            Location = new Point(20, 684),
            Size = new Size(620, 46)
        };
        Controls.Add(_viz);

        _btnStart = new ThemedButton
        {
            Text = "Mulai",
            Icon = IconType.Play,
            Style = ButtonStyle.Primary,
            Location = new Point(20, 742),
            Size = new Size(146, 42)
        };
        _btnStart.Click += (_, _) => StartRunning();
        Controls.Add(_btnStart);

        _btnStop = new ThemedButton
        {
            Text = "Berhenti",
            Icon = IconType.Stop,
            Location = new Point(178, 742),
            Size = new Size(146, 42)
        };
        _btnStop.Click += (_, _) => StopRunning();
        Controls.Add(_btnStop);

        _btnTest = new ThemedButton
        {
            Text = "Tes Lampu",
            Icon = IconType.Bulb,
            Location = new Point(336, 742),
            Size = new Size(146, 42)
        };
        _btnTest.Click += BtnTest_Click;
        Controls.Add(_btnTest);

        _btnDiag = new ThemedButton
        {
            Text = "Info EC",
            Icon = IconType.Info,
            Location = new Point(494, 742),
            Size = new Size(146, 42)
        };
        _btnDiag.Click += BtnDiag_Click;
        Controls.Add(_btnDiag);

        _lblStatus = new StatusLine
        {
            Location = new Point(24, 796),
            Size = new Size(612, 22),
            Text = "Siap.",
            GreenText = false,
            Font = Theme.MakeText(9.5f)
        };
        Controls.Add(_lblStatus);

        _lblFooter = new Label
        {
            Text = "Kontrol LED: ITE IT5570E via PawnIO (DCR1 0x1803 / GPCRA1 0x1611) • Saat berhenti/keluar, state lampu dipulihkan.",
            Font = Theme.MakeText(7.8f),
            ForeColor = Theme.TextMuted,
            BackColor = Color.Transparent,
            Location = new Point(24, 824),
            Size = new Size(462, 30)
        };
        Controls.Add(_lblFooter);

        _lblCreator = new Label
        {
            Text = "Dibuat oleh Joel Hukubun",
            Font = Theme.MakeSemibold(9f),
            ForeColor = Theme.Gold,
            BackColor = Color.Transparent,
            Location = new Point(488, 824),
            Size = new Size(148, 22),
            TextAlign = ContentAlignment.MiddleRight
        };
        Controls.Add(_lblCreator);
        LayoutUi();
    }

    private void BuildAudioCard()
    {
        _cardAudio = new GlassCard
        {
            Number = "1.",
            Title = "Sumber Audio",
            Icon = IconType.Headphone,
            Location = new Point(20, 112),
            Size = new Size(620, 100)
        };
        var card = _cardAudio;
        Controls.Add(card);

        _lblPreset = new Label
        {
            Text = "Preset:",
            Font = Theme.MakeText(8.5f),
            ForeColor = Theme.TextDim,
            BackColor = Color.Transparent,
            Location = new Point(286, 19),
            Size = new Size(46, 18)
        };
        card.Controls.Add(_lblPreset);

        _cmbPreset = new ThemedComboBox
        {
            Location = new Point(332, 12),
            Size = new Size(108, 28),
            Font = Theme.MakeText(8.5f)
        };
        _cmbPreset.SelectedIndexChanged += CmbPreset_SelectedIndexChanged;
        card.Controls.Add(_cmbPreset);

        _btnSavePreset = new ThemedButton
        {
            Text = "Simpan",
            Icon = IconType.Save,
            Location = new Point(446, 11),
            Size = new Size(78, 30),
            Font = Theme.MakeSemibold(8.5f)
        };
        _btnSavePreset.Click += BtnSavePreset_Click;
        card.Controls.Add(_btnSavePreset);

        _btnDelPreset = new ThemedButton
        {
            Text = "Hapus",
            Icon = IconType.Trash,
            Location = new Point(530, 11),
            Size = new Size(72, 30),
            Font = Theme.MakeSemibold(8.5f)
        };
        _btnDelPreset.Click += BtnDelPreset_Click;
        card.Controls.Add(_btnDelPreset);

        _cmbDevice = new ThemedComboBox
        {
            Location = new Point(16, 50),
            Size = new Size(516, 34),
            LeadingIcon = IconType.Headphone
        };
        _cmbDevice.SelectedIndexChanged += (_, _) => ScheduleSave();
        card.Controls.Add(_cmbDevice);

        _btnRefresh = new ThemedButton
        {
            Icon = IconType.Refresh,
            Location = new Point(538, 53),
            Size = new Size(32, 30)
        };
        _btnRefresh.Click += (_, _) => LoadAudioDevices();
        card.Controls.Add(_btnRefresh);
        _refreshTip = new ToolTip();
        _refreshTip.SetToolTip(_btnRefresh, "Muat ulang daftar perangkat audio");

        _miniEq = new MiniEq
        {
            Location = new Point(582, 56),
            Size = new Size(22, 24)
        };
        card.Controls.Add(_miniEq);
    }

    private void BuildModeCard()
    {
        _cardMode = new GlassCard
        {
            Number = "2.",
            Title = "Mode",
            Icon = IconType.Gear,
            Location = new Point(20, 224),
            Size = new Size(620, 124)
        };
        var card = _cardMode;
        Controls.Add(card);

        card.Controls.Add(new Label
        {
            Text = "Mode:",
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Location = new Point(24, 47),
            Size = new Size(54, 22)
        });

        _cmbMode = new ThemedComboBox
        {
            Location = new Point(84, 41),
            Size = new Size(230, 34),
            LeadingIcon = IconType.Link
        };
        _cmbMode.AddItems("Kedip saat Beat (Blink)", "Pulsa Bass (Pulse)", "Manual (Slider)");
        _cmbMode.SelectedIndex = 0;
        _cmbMode.SelectedIndexChanged += CmbMode_SelectedIndexChanged;
        card.Controls.Add(_cmbMode);

        card.Controls.Add(new Label
        {
            Text = "Saat tidak ada beat:",
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Location = new Point(24, 88),
            Size = new Size(154, 22)
        });

        _cmbIdle = new ThemedComboBox
        {
            Location = new Point(180, 81),
            Size = new Size(140, 34),
            LeadingIcon = IconType.Pause
        };
        _cmbIdle.AddItems("Mati (0x00)", "Redup (0x5C)");
        _cmbIdle.SelectedIndex = 0;
        _cmbIdle.SelectedIndexChanged += (_, _) =>
        {
            Volatile.Write(ref _idleDuty, _cmbIdle.SelectedIndex == 1 ? LedController.DutyDim : LedController.DutyOff);
            ScheduleSave();
        };
        card.Controls.Add(_cmbIdle);

        _divMode = new Divider { Location = new Point(332, 42), Size = new Size(1, 68) };
        card.Controls.Add(_divMode);

        _lblModeHint = new HintLabel
        {
            Location = new Point(346, 44),
            Size = new Size(258, 46),
            Text = "Lampu menyala saat bass/beat lalu memudar halus (fade out) ke state diam."
        };
        card.Controls.Add(_lblModeHint);
    }

    private void BuildSettingsCard()
    {
        _cardSettings = new GlassCard
        {
            Number = "3.",
            Title = "Pengaturan Beat / Pulsa",
            Icon = IconType.Wave,
            Location = new Point(20, 360),
            Size = new Size(620, 176)
        };
        var card = _cardSettings;
        Controls.Add(card);

        AddSettingRow(card, 42, IconType.Wave, "Sensitivitas", 12, 40, 18, "1.8×",
            out _trkSens, out _lblSens);
        _trkSens.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _sensitivityX10, _trkSens.Value);
            _lblSens.Text = $"{_trkSens.Value / 10.0:0.0}×";
            ScheduleSave();
        };

        AddSettingRow(card, 75, IconType.Clock, "Fade out (pudar)", 60, 600, 250, "250 ms",
            out _trkFade, out _lblFade);
        _trkFade.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _fadeMs, _trkFade.Value);
            _lblFade.Text = $"{_trkFade.Value} ms";
            ScheduleSave();
        };

        AddSettingRow(card, 108, IconType.Bracket, "Jarak min. kedip", 80, 350, 120, "120 ms",
            out _trkInterval, out _lblInterval);
        _trkInterval.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _minIntervalMs, _trkInterval.Value);
            _lblInterval.Text = $"{_trkInterval.Value} ms";
            ScheduleSave();
        };

        AddSettingRow(card, 141, IconType.Sun, "Kecerahan maks", 60, LedController.DutyMax, LedController.DutyMax, "0xB8 (100%)",
            out _trkBright, out _lblBright);
        _trkBright.ValueChanged += (_, _) =>
        {
            Volatile.Write(ref _maxDuty, _trkBright.Value);
            int pct = (int)Math.Round(_trkBright.Value * 100.0 / LedController.DutyMax);
            _lblBright.Text = $"0x{_trkBright.Value:X2} ({pct}%)";
            ScheduleSave();
        };
    }

    private void AddSettingRow(GlassCard card, int y, IconType icon, string label, int min, int max, int value,
        string badge, out ThemedTrackBar trk, out ValueBadge valLabel)
    {
        var iconCtl = new IconGlyph
        {
            Icon = icon,
            Location = new Point(24, y + 6),
            Size = new Size(16, 16)
        };
        card.Controls.Add(iconCtl);

        card.Controls.Add(new Label
        {
            Text = label,
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Location = new Point(48, y + 3),
            Size = new Size(142, 22)
        });

        trk = new ThemedTrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Location = new Point(196, y + 1),
            Size = new Size(300, 28)
        };
        card.Controls.Add(trk);

        valLabel = new ValueBadge
        {
            Text = badge,
            Location = new Point(508, y + 2),
            Size = new Size(94, 26)
        };
        card.Controls.Add(valLabel);
    }

    private void BuildManualCard()
    {
        _cardManual = new GlassCard
        {
            Number = "4.",
            Title = "Kontrol Manual",
            Icon = IconType.Touch,
            Location = new Point(20, 548),
            Size = new Size(620, 124)
        };
        var card = _cardManual;
        Controls.Add(card);

        card.Controls.Add(new Label
        {
            Text = "Terang manual (0–100%):",
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Location = new Point(24, 48),
            Size = new Size(182, 22)
        });

        _trkManual = new ThemedTrackBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 100,
            Location = new Point(208, 42),
            Size = new Size(288, 28)
        };
        _trkManual.ValueChanged += TrkManual_ValueChanged;
        card.Controls.Add(_trkManual);

        _lblManual = new ValueBadge
        {
            Text = "100% (0xB8)",
            Location = new Point(508, 43),
            Size = new Size(94, 26)
        };
        card.Controls.Add(_lblManual);

        _btnOff = new ThemedButton
        {
            Text = "Mati",
            Icon = IconType.Stop,
            Location = new Point(24, 80),
            Size = new Size(120, 34)
        };
        _btnOff.Click += (_, _) => SetManualSlider(0);
        card.Controls.Add(_btnOff);

        _btnDim = new ThemedButton
        {
            Text = "Redup",
            Icon = IconType.Bulb,
            Location = new Point(154, 80),
            Size = new Size(120, 34)
        };
        _btnDim.Click += (_, _) => SetManualSlider((int)Math.Round(LedController.DutyDim * 100.0 / LedController.DutyMax));
        card.Controls.Add(_btnDim);

        _btnHigh = new ThemedButton
        {
            Text = "Terang",
            Icon = IconType.Sun,
            Location = new Point(284, 80),
            Size = new Size(120, 34)
        };
        _btnHigh.Click += (_, _) => SetManualSlider(100);
        card.Controls.Add(_btnHigh);

        _divManual = new Divider { Location = new Point(414, 78), Size = new Size(1, 38) };
        card.Controls.Add(_divManual);

        _lblManualHint = new HintLabel
        {
            Location = new Point(426, 78),
            Size = new Size(184, 38),
            Text = "Geser slider / klik tombol untuk langsung mengubah."
        };
        card.Controls.Add(_lblManualHint);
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
            _btnGuide == null || _btnUpdate == null || _btnOptions == null || _chkAutostart == null ||
            _btnStart == null || _viz == null || _lblEc == null || _lblStatus == null ||
            _lblFooter == null || _lblCreator == null || _btnMin == null || _btnMax == null || _btnClose == null)
            return;

        int w = ClientSize.Width;
        int h = ClientSize.Height;
        if (w <= 0 || h <= 0) return;
        if (w == _layoutW && h == _layoutH) return;
        _layoutW = w;
        _layoutH = h;
        SuspendLayout();

        const int side = 20;
        int cardW = Math.Max(200, w - side * 2);

        _btnClose.Location = new Point(w - 10 - _btnClose.Width, 8);
        _btnMax.Location = new Point(_btnClose.Left - _btnMax.Width - 2, 8);
        _btnMin.Location = new Point(_btnMax.Left - _btnMin.Width - 2, 8);

        _btnGuide.Location = new Point(w - 24 - _btnGuide.Width, 44);
        _btnOptions.Location = new Point(_btnGuide.Left - 8 - _btnOptions.Width, 44);
        _chkAutostart.Location = new Point(_btnOptions.Left - 6 - _chkAutostart.Width, 45);
        _btnUpdate.Location = new Point(_chkAutostart.Left - 6 - _btnUpdate.Width, 44);

        _lblEc.Location = new Point(24, 86);
        _lblEc.Size = new Size(Math.Max(80, w - 48), 20);

        int extra = Math.Max(0, h - 866);
        int gapExtra = extra / 6;
        int rem = extra % 6;
        int[] adds = new int[6];
        for (int i = 0; i < 6; i++) adds[i] = gapExtra + (i < rem ? 1 : 0);

        int y1 = 112;
        int y2 = y1 + 100 + 12 + adds[0];
        int y3 = y2 + 124 + 12 + adds[1];
        int y4 = y3 + 176 + 12 + adds[2];
        int yViz = y4 + 124 + 12 + adds[3];
        int yButtons = yViz + 46 + 12 + adds[4];
        int yStatus = yButtons + 42 + 12 + adds[5];
        int yFooter = yStatus + 22 + 6;

        _cardAudio.Location = new Point(side, y1);
        _cardAudio.Size = new Size(cardW, 100);
        _cardMode.Location = new Point(side, y2);
        _cardMode.Size = new Size(cardW, 124);
        _cardSettings.Location = new Point(side, y3);
        _cardSettings.Size = new Size(cardW, 176);
        _cardManual.Location = new Point(side, y4);
        _cardManual.Size = new Size(cardW, 124);

        _viz.Location = new Point(side, yViz);
        _viz.Size = new Size(cardW, 46);

        const int btnGap = 12;
        int btnW = (cardW - btnGap * 3) / 4;
        _btnStart.SetBounds(side, yButtons, btnW, 42);
        _btnStop.SetBounds(side + btnW + btnGap, yButtons, btnW, 42);
        _btnTest.SetBounds(side + (btnW + btnGap) * 2, yButtons, btnW, 42);
        _btnDiag.SetBounds(side + (btnW + btnGap) * 3, yButtons, cardW - (btnW + btnGap) * 3, 42);

        _lblStatus.Location = new Point(24, yStatus);
        _lblStatus.Size = new Size(Math.Max(80, w - 48), 22);

        _lblCreator.Location = new Point(w - 24 - _lblCreator.Width, yFooter);
        _lblFooter.Location = new Point(24, yFooter);
        _lblFooter.Size = new Size(Math.Max(80, _lblCreator.Left - 2 - 24), 30);

        int aw = _cardAudio.Width;
        _btnDelPreset.Location = new Point(aw - 18 - _btnDelPreset.Width, 11);
        _btnSavePreset.Location = new Point(_btnDelPreset.Left - 6 - _btnSavePreset.Width, 11);
        _cmbPreset.Location = new Point(_btnSavePreset.Left - 6 - _cmbPreset.Width, 12);
        _lblPreset.Location = new Point(_cmbPreset.Left - _lblPreset.Width, 19);
        _miniEq.Location = new Point(aw - 16 - _miniEq.Width, 56);
        _btnRefresh.Location = new Point(_miniEq.Left - 12 - _btnRefresh.Width, 53);
        _cmbDevice.Location = new Point(16, 50);
        _cmbDevice.Size = new Size(Math.Max(120, _btnRefresh.Left - 6 - 16), 34);

        int mw = _cardMode.Width;
        _divMode.Location = new Point(332, 42);
        _lblModeHint.Location = new Point(346, 44);
        _lblModeHint.Size = new Size(Math.Max(80, mw - 346 - 16), 46);

        int sw = _cardSettings.Width;
        int badgeX = sw - 18 - _lblSens.Width;
        int trackW = Math.Max(80, badgeX - 12 - _trkSens.Left);
        _trkSens.Size = new Size(trackW, 28);
        _trkFade.Size = new Size(trackW, 28);
        _trkInterval.Size = new Size(trackW, 28);
        _trkBright.Size = new Size(trackW, 28);
        _lblSens.Location = new Point(badgeX, 44);
        _lblFade.Location = new Point(badgeX, 77);
        _lblInterval.Location = new Point(badgeX, 110);
        _lblBright.Location = new Point(badgeX, 143);

        int mw4 = _cardManual.Width;
        int badge4X = mw4 - 18 - _lblManual.Width;
        _lblManual.Location = new Point(badge4X, 43);
        _trkManual.Size = new Size(Math.Max(80, badge4X - 12 - _trkManual.Left), 28);
        int manualBtnW = mw4 >= 620 ? 120 : 110;
        _btnOff.SetBounds(24, 80, manualBtnW, 34);
        _btnDim.SetBounds(24 + manualBtnW + 10, 80, manualBtnW, 34);
        _btnHigh.SetBounds(24 + (manualBtnW + 10) * 2, 80, manualBtnW, 34);
        int manualDivX = 24 + (manualBtnW + 10) * 3;
        _divManual.Location = new Point(manualDivX, 78);
        _lblManualHint.Location = new Point(manualDivX + 12, 78);
        _lblManualHint.Size = new Size(Math.Max(80, mw4 - (manualDivX + 12) - 10), 38);
        ResumeLayout(false);
    }

    private void RebuildBackground()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        var old = _bgCache;
        _bgCache = RenderBackground(ClientSize.Width, ClientSize.Height);
        old?.Dispose();
    }

    private static Bitmap RenderBackground(int w, int h)
    {
        var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, w, h);

        using (var baseGrad = new LinearGradientBrush(rect,
                   Color.FromArgb(12, 20, 38),
                   Color.FromArgb(4, 6, 12),
                   60f))
        {
            g.FillRectangle(baseGrad, rect);
        }

        using (var path = new GraphicsPath())
        {
            path.AddEllipse(new RectangleF(w * 0.42f, -h * 0.26f, w * 0.95f, h * 0.86f));
            using var pgb = new PathGradientBrush(path)
            {
                CenterColor = Color.FromArgb(165, 246, 178, 74),
                SurroundColors = new[] { Color.FromArgb(0, 246, 178, 74) },
                CenterPoint = new PointF(w * 0.88f, h * 0.08f)
            };
            g.FillPath(pgb, path);
        }

        var origin = new PointF(w * 0.94f, -h * 0.10f);
        (float angle, float width, int alpha)[] rays =
        {
            (-46f, 2.6f, 18), (-34f, 5.0f, 32), (-24f, 3.2f, 24),
            (-14f, 6.2f, 30), (-4f, 3.0f, 20), (7f, 4.2f, 14), (19f, 2.6f, 10)
        };
        foreach (var (angle, width, alpha) in rays)
        {
            double a1 = (angle - width / 2f) * Math.PI / 180.0;
            double a2 = (angle + width / 2f) * Math.PI / 180.0;
            float len = (float)Math.Sqrt(w * w + h * h) * 1.25f;
            var pts = new[]
            {
                origin,
                new PointF(origin.X + (float)Math.Cos(a1) * len, origin.Y + (float)Math.Sin(a1) * len),
                new PointF(origin.X + (float)Math.Cos(a2) * len, origin.Y + (float)Math.Sin(a2) * len)
            };
            using var path = new GraphicsPath();
            path.AddPolygon(pts);
            using var pgb = new PathGradientBrush(path)
            {
                CenterPoint = origin,
                CenterColor = Color.FromArgb(alpha, 255, 216, 140),
                SurroundColors = new[]
                {
                    Color.FromArgb(0, 255, 216, 140),
                    Color.FromArgb(0, 255, 216, 140),
                    Color.FromArgb(0, 255, 216, 140)
                }
            };
            g.FillPath(pgb, path);
        }

        var rnd = new Random(17);
        for (int i = 0; i < 34; i++)
        {
            float bx = w * (0.46f + (float)rnd.NextDouble() * 0.52f);
            float by = h * (0.02f + (float)rnd.NextDouble() * 0.46f);
            float br = 1.4f + (float)rnd.NextDouble() * 5.5f;
            int alpha = 14 + rnd.Next(34);
            using var b = new SolidBrush(Color.FromArgb(alpha, 255, 220, 150));
            g.FillEllipse(b, bx - br, by - br, br * 2f, br * 2f);
        }

        using (var leftShade = new LinearGradientBrush(rect,
                   Color.FromArgb(110, 3, 6, 14),
                   Color.FromArgb(0, 3, 6, 14),
                   0f))
        {
            g.FillRectangle(leftShade, rect);
        }

        var bottomRect = new RectangleF(0, h * 0.62f, w, h * 0.38f);
        using (var bottomShade = new LinearGradientBrush(bottomRect,
                   Color.FromArgb(0, 2, 4, 9),
                   Color.FromArgb(215, 2, 4, 9),
                   90f))
        {
            g.FillRectangle(bottomShade, bottomRect);
        }

        DrawHeader(g);
        return bmp;
    }

    private void EnsureHeaderStrip()
    {
        if (_headerStrip != null) return;
        var bmp = new Bitmap(420, 92);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(8, 12, 22));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            DrawHeader(g);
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
            e.Graphics.Clear(Color.FromArgb(8, 12, 22));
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

    private static void DrawHeader(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using var titleFont = new Font(Theme.FontDisplay, 32f, FontStyle.Italic);
        const string part1 = "LED ";
        const string part2 = "Beat";
        float x = 24f;
        float y = 2f;
        var size1 = g.MeasureString(part1, titleFont);
        var size2 = g.MeasureString(part2, titleFont);

        using (var shadow = new SolidBrush(Color.FromArgb(130, 0, 0, 0)))
        {
            g.DrawString(part1, titleFont, shadow, x + 2f, y + 2.5f);
            g.DrawString(part2, titleFont, shadow, x + size1.Width - 2f, y + 2.5f);
        }
        using (var white = new LinearGradientBrush(
                   new RectangleF(x, y, size1.Width, size1.Height + 8f),
                   Color.FromArgb(255, 255, 255),
                   Color.FromArgb(214, 224, 236),
                   90f))
        {
            g.DrawString(part1, titleFont, white, x, y);
        }
        using (var gold = new LinearGradientBrush(
                   new RectangleF(x + size1.Width, y, size2.Width, size2.Height + 8f),
                   Color.FromArgb(255, 231, 166),
                   Color.FromArgb(224, 165, 58),
                   90f))
        {
            g.DrawString(part2, titleFont, gold, x + size1.Width - 2f, y);
        }

        using (var subFont = new Font(Theme.FontText, 10.5f, FontStyle.Italic))
        using (var subBrush = new SolidBrush(Color.FromArgb(205, 214, 228)))
        {
            g.DrawString("Lampu keyboard mengikuti irama lagu", subFont, subBrush, 25f, 61f);
        }
    }

    private void MainForm_Shown(object sender, EventArgs e)
    {
        if (_preview || _settings == null || !_settings.StartMinimized) return;
        BeginInvoke(new Action(() =>
        {
            if (!IsDisposed && Visible) HideToTray();
        }));
    }

    private void MainForm_Load(object sender, EventArgs e)
    {
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
        LayoutUi();
        RebuildBackground();
        _settings = AppSettings.Load();

        _suppressAutostart = true;
        try { _chkAutostart.Checked = AutostartManager.IsEnabled(); } catch { }
        _suppressAutostart = false;

        if (_preview)
        {
            _led = null;
            _lblEc.Text = "EC terdeteksi: ITE IT5570 rev 0x02 (port 0x4E)  •  KBLT=0x00 GPCRA1=0x40 DCR1=0xB8 CTR0=0xB8";
            _lblEc.IsError = false;
        }
        else
        {
            try
            {
                _led = EcClient.Open();
                ApplyEcConnected();
            }
            catch (Exception ex)
            {
                if (!ServiceInstaller.IsAdmin() && PawnIo.FindLibrary() != null)
                {
                    var ans = MessageBox.Show(this,
                        "LED Beat butuh layanan kecil agar bisa mengontrol lampu keyboard tanpa meminta izin Administrator setiap kali dibuka.\n\nPasang layanan sekarang? (butuh izin Administrator sekali saja)",
                        "LED Beat — Pasang Layanan", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (ans == DialogResult.Yes)
                    {
                        ShowStatus("Memasang layanan EC… setujui izin Administrator bila muncul.");
                        bool ok = ServiceInstaller.InstallWithElevation(out int code);
                        if (ok)
                        {
                            for (int i = 0; i < 20 && _led == null; i++)
                            {
                                if (EcClient.TryOpenService(out var svc))
                                {
                                    _led = svc;
                                    ApplyEcConnected();
                                    break;
                                }
                                Thread.Sleep(200);
                            }
                        }
                        if (_led == null)
                        {
                            _lblEc.Text = $"EC tidak tersedia: gagal memasang layanan (kode {code}).";
                            _lblEc.IsError = true;
                            ShowStatus("Gagal memasang layanan. Cek C:\\ProgramData\\LedBeat\\install.log atau jalankan sebagai Administrator.");
                        }
                    }
                }
                if (_led == null)
                {
                    if (!_lblEc.IsError)
                    {
                        _lblEc.Text = "EC tidak tersedia: " + ex.Message;
                        _lblEc.IsError = true;
                    }
                    if (_lblStatus.Text == "Siap." || string.IsNullOrEmpty(_lblStatus.Text))
                        ShowStatus("Klik Panduan untuk melihat cara pakai. Pasang layanan EC agar LED Beat bisa dipakai tanpa UAC.");
                }
            }
        }

        LoadAudioDevices();
        ApplyValues(_settings.ToPreset());
        _currentPreset = !string.IsNullOrEmpty(_settings.LastPreset) && _settings.Presets.ContainsKey(_settings.LastPreset)
            ? _settings.LastPreset
            : "";
        RefreshPresetCombo(_currentPreset);

        _saveTimer = new System.Windows.Forms.Timer { Interval = 700 };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveSettingsNow(); };

        _uiTimer = new System.Windows.Forms.Timer { Interval = 33 };
        _uiTimer.Tick += (_, _) => UpdateVisualizer();
        _uiTimer.Start();

        UpdateUiState();
        if (_led != null || _preview)
        {
            if (_modeIndex == 2 && _led != null) ApplyManualFromSlider();
            ShowStatus("Siap. Pilih sumber audio lalu klik Mulai, atau gunakan slider Kontrol Manual.");
        }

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

        if (_settings.AutoStartOnLaunch && _led != null && _modeIndex != 2)
        {
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed && _led != null && !_running && !_busyTest && _settings.AutoStartOnLaunch)
                    StartRunning();
            }));
        }
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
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
        if (_updateChecking || _updating) return;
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
                ShowStatus("Gagal memeriksa update.");
                MessageBox.Show(this, "Tidak bisa memeriksa update:\n\n" + ex.Message,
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
        _btnUpdate.Invalidate();
        _updateTip?.SetToolTip(_btnUpdate, $"Update v{info.VersionText} tersedia — klik untuk memperbarui");
        if (_trayCheckItem != null) _trayCheckItem.Text = $"Update ke v{info.VersionText}";
    }

    private void ApplyNoUpdateUi()
    {
        if (_btnUpdate == null) return;
        _btnUpdate.Style = ButtonStyle.Glass;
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
            Directory.CreateDirectory(dir);
            var progress = new Progress<double>(p =>
            {
                if (!IsDisposed) ShowStatus($"Mengunduh update v{info.VersionText}… {(int)Math.Round(p * 100)}%");
            });
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_updateCts?.Token ?? CancellationToken.None);
            await UpdateChecker.DownloadAssetAsync(info, newFile, progress, cts.Token);
            if (!UpdateChecker.VerifyDownloadedVersion(newFile, info.Version))
                throw new InvalidDataException("File update tidak valid atau versinya tidak cocok.");
            string target = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(target) || !File.Exists(target))
                throw new InvalidOperationException("Lokasi aplikasi tidak ditemukan.");
            if (!UpdateChecker.LaunchSelfUpdate(newFile, target, out string err))
                throw new Exception(err);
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
        string via = _led.IsServiceBacked ? "  •  via layanan" : "";
        _lblEc.Text = $"EC terdeteksi: {_led.Info}  •  KBLT=0x{snap.Kblt:X2} GPCRA1=0x{snap.Gpcra1:X2} DCR1=0x{snap.Dcr1:X2}{via}";
        _lblEc.IsError = false;
    }

    private void ChkAutostart_CheckedChanged(object sender, EventArgs e)
    {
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
        string want = _settings.SelectedDevice;
        _devices = AudioEngine.EnumerateDevices();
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

        if (_running) StopRunning();
        else if (_led != null && _led.Controlling)
        {
            try { _led.EndControl(); } catch { }
        }

        _modeIndex = newMode;
        Volatile.Write(ref _modeForAudio, newMode);
        UpdateUiState();
        UpdateVisualizer();

        if (newMode == 2 && _led != null)
            ApplyManualFromSlider();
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
        if (_suppressManualChange)
        {
            UpdateManualLabel();
            return;
        }

        if (_cmbMode.SelectedIndex != 2)
        {
            if (_running) StopRunning();
            else if (_led != null && _led.Controlling)
            {
                try { _led.EndControl(); } catch { }
            }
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
            _lblBright.Text = $"0x{_trkBright.Value:X2} ({pct}%)";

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

        if (_running) StopRunning();
        else if (_led != null && _led.Controlling)
        {
            try { _led.EndControl(); } catch { }
        }

        ApplyValues(preset);
        _currentPreset = name;
        _settings.ApplyPreset(preset);
        _settings.LastPreset = name;
        UpdateUiState();
        if (_modeIndex == 2 && _led != null) ApplyManualFromSlider();
        ScheduleSave();
        ShowStatus($"Preset \"{name}\" dimuat.");
    }

    private void BtnSavePreset_Click(object sender, EventArgs e)
    {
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
        if (_saveTimer == null) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveSettingsNow()
    {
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

    private void StartRunning()
    {
        if (_led == null || _running || _modeIndex == 2) return;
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
                double env = 0.0;
                if (start != long.MinValue)
                {
                    double elapsed = now - start;
                    env = Math.Clamp(1.0 - elapsed / fadeMs, 0.0, 1.0);
                }
                double shaped = env * env * (3.0 - 2.0 * env);
                int duty = (int)Math.Round(idle + shaped * (maxDuty - idle));
                ApplyDuty(duty);
            }
            else if (mode == 1)
            {
                double target = Math.Pow(Math.Clamp(level, 0f, 1f), 1.4);
                long last = _lastAudioMs;
                double dt = last == 0 ? 0.01 : Math.Clamp((now - last) / 1000.0, 0.002, 0.1);
                _lastAudioMs = now;
                double attack = 1.0 - Math.Exp(-dt / 0.012);
                double release = 1.0 - Math.Exp(-dt / 0.16);
                if (target > _pulseEnv) _pulseEnv += (target - _pulseEnv) * attack;
                else _pulseEnv += (target - _pulseEnv) * release;
                ApplyDuty((int)Math.Round(_pulseEnv * maxDuty));
            }
        }
        catch
        {
            // ignore transient EC errors on audio thread
        }
    }

    private void ApplyDuty(int duty)
    {
        if (_led == null) return;
        duty = Math.Clamp(duty, 0, LedController.DutyMax);
        lock (_applyLock)
        {
            if (!_running) return;
            if (_appliedOn && _appliedDuty == duty) return;
            _led.SetDutyPwm((byte)duty);
            _appliedOn = true;
            _appliedDuty = (byte)duty;
        }
    }

    private async void BtnTest_Click(object sender, EventArgs e)
    {
        if (_led == null || _busyTest) return;
        if (_running) StopRunning();
        else if (_led.Controlling)
        {
            try { _led.EndControl(); } catch { }
        }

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
        if (_led == null) return;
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
        bool manual = _modeIndex == 2;
        bool ecReady = _led != null || _preview;
        _btnStart.Enabled = ecReady && !manual && !_running && !_busyTest;
        _btnStop.Enabled = _running;
        _btnTest.Enabled = ecReady && !_busyTest;
        _btnDiag.Enabled = ecReady;
        _cmbMode.Enabled = !_running && !_busyTest;
        _cmbDevice.Enabled = !_running;
        _btnRefresh.Enabled = !_running;
        _cmbIdle.Enabled = _modeIndex == 0 && !_running;
        _btnOff.Enabled = _btnDim.Enabled = _btnHigh.Enabled = ecReady && !_busyTest;
        _trkManual.Enabled = ecReady && !_busyTest;
        _btnSavePreset.Enabled = !_busyTest;
        _btnDelPreset.Enabled = _cmbPreset.SelectedItem != null && !_busyTest;
        _cmbPreset.Enabled = !_busyTest;

        _lblModeHint.Text = _modeIndex switch
        {
            0 => "Lampu menyala saat bass/beat lalu memudar halus (fade out) ke state diam.",
            1 => "Terang lampu mengikuti kekuatan bass secara kontinu.",
            _ => "Lampu diatur langsung lewat slider Kontrol Manual di bawah."
        };
        UpdateTrayMenuState();
    }

    private void UpdateVisualizer()
    {
        CheckIdleAutoOff();
        bool manual = _modeIndex == 2;
        _viz.ManualMode = manual;
        if (manual)
        {
            _viz.Level = _manualDuty / (float)LedController.DutyMax;
            _viz.Flash = false;
        }
        else if (_running)
        {
            _viz.Level = Volatile.Read(ref _uiLevel);
            _viz.Flash = Environment.TickCount64 < Interlocked.Read(ref _uiBeatFlashUntil);
        }
        else
        {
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
        try { _led?.Dispose(); } catch { }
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
