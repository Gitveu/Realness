using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RealnessDesktop.Audio;
using RealnessDesktop.Models;
using RealnessDesktop.Protocols;
using RealnessDesktop.Services;
using RealnessDesktop.Transport;
using Forms = System.Windows.Forms;
using WpfButton = System.Windows.Controls.Button;
using WpfCheckBox = System.Windows.Controls.CheckBox;

namespace RealnessDesktop;

public partial class MainWindow : Window
{
    private readonly WindowsBluetoothTransport _bt = new();
    private readonly FindBudsTonePlayer _findPlayer = new();
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _autoConnectTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly List<Slider> _eqSliders = new();
    private readonly List<DiscoveredDevice> _devices = new();

    private ProtocolEngine? _engine;
    private DiscoveredDevice? _selectedDevice;
    private BudsModelInfo _activeModel = ModelCatalog.Unknown;
    private FindChannel _findChannel = FindChannel.Both;
    private DesktopReleaseInfo? _availableRelease;
    private Icon? _appDrawingIcon;
    private Forms.NotifyIcon? _trayIcon;

    private bool _isConnected;
    private bool _isConnecting;
    private bool _userManuallyDisconnected;
    private bool _isRu = true;
    private bool _suppressEvents;
    private bool _allowExit;

    private readonly string? _startupAction;
    private readonly ulong _startupAddr;
    private readonly bool _startupFlag;

    public MainWindow(string? startupAction = null, ulong startupAddr = 0, bool startupFlag = false)
    {
        _startupAction = startupAction;
        _startupAddr = startupAddr;
        _startupFlag = startupFlag;
        InitializeComponent();
        SourceInitialized += (_, _) => ApplyDarkTitleBar();
        Loaded += MainWindow_Loaded;

        _isRu = LocalStateStore.Get("lang") != "en";
        ChkPrerelease.IsChecked = DesktopAppUpdater.IncludePrereleases;

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _pollTimer.Tick += PollTimer_Tick;

        _autoConnectTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _autoConnectTimer.Tick += AutoConnectTimer_Tick;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ToastBanner.Visibility = Visibility.Collapsed; };

        _bt.BytesReceived += chunk => _engine?.IngestBytes(chunk);
        _bt.Disconnected += reason => Dispatcher.Invoke(() =>
        {
            AppendLog($"Disconnected: {reason}");
            SetDisconnectedUi();
        });

        _findPlayer.StateChanged += (playing, amp) => Dispatcher.Invoke(() =>
        {
            BtnFindQuick.Content = playing ? T("Остановить маяк", "Stop Finder") : T("Поиск наушников", "Find Earbuds");
            BtnFindQuick.Style = (Style)FindResource(playing ? "DangerPillButton" : "PillButton");
            LblFindStatus.Text = playing
                ? T($"Маяк активен · громкость {(int)(amp * 100)}%", $"Locator active · level {(int)(amp * 100)}%")
                : T("Канал маяка:", "Finder channel:");
        });

        InitAppIcon();
        AttachSmoothScroll(MainScroller);
        AttachSmoothScroll(DrawerScroller);
        InitTrayIcon();
        ApplyLanguage();
        RefreshDevices();
        SyncWindowsMonoUi();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (Opacity == 0) return; // smoke-test mode
        if (_startupAction == "hfp")
            await ExecuteStartupHfpAsync(_startupAddr, _startupFlag);
        else if (_startupAction == "mono")
            await ExecuteStartupMonoAsync(_startupFlag);
        _autoConnectTimer.Start();
        await TryAutoConnectAsync();
        await CheckUpdatesAsync(force: false);
    }

    private string T(string ru, string en) => _isRu ? ru : en;

    private void ShowToast(string message)
    {
        Dispatcher.Invoke(() =>
        {
            LblToastText.Text = message;
            ToastBanner.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        });
    }

    private void InitAppIcon()
    {
        try
        {
            var exe = Compat.CurrentExePath;
            if (!string.IsNullOrEmpty(exe))
            {
                _appDrawingIcon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
                if (_appDrawingIcon != null)
                {
                    Icon = Imaging.CreateBitmapSourceFromHIcon(
                        _appDrawingIcon.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                }
            }
        }
        catch { }
    }

    private void ApplyDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            int captionColor = 0x000E1411; // BGR for #11140E
            DwmSetWindowAttribute(hwnd, 35, ref captionColor, sizeof(int));
        }
        catch { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static void AttachSmoothScroll(ScrollViewer sv)
    {
        double targetOffset = 0;
        bool animating = false;

        EventHandler? tick = null;
        tick = (_, _) =>
        {
            double current = sv.VerticalOffset;
            double max = sv.ScrollableHeight;
            targetOffset = Compat.Clamp(targetOffset, 0.0, max);
            double diff = targetOffset - current;
            if (Math.Abs(diff) < 0.4)
            {
                sv.ScrollToVerticalOffset(targetOffset);
                animating = false;
                CompositionTarget.Rendering -= tick;
            }
            else
            {
                sv.ScrollToVerticalOffset(current + diff * 0.22);
            }
        };

        sv.PreviewMouseWheel += (_, e) =>
        {
            if (sv.ScrollableHeight <= 0) return;
            e.Handled = true;
            if (!animating) targetOffset = sv.VerticalOffset;
            targetOffset = Compat.Clamp(targetOffset - e.Delta * 0.85, 0.0, sv.ScrollableHeight);
            if (!animating)
            {
                animating = true;
                CompositionTarget.Rendering += tick;
            }
        };

        sv.ScrollChanged += (_, e) =>
        {
            if (!animating && e.VerticalChange != 0) targetOffset = sv.VerticalOffset;
        };
    }

    // ─── DARK MODEL-AWARE SYSTEM TRAY MENU ──────────────────────────────────

    private void InitTrayIcon()
    {
        try
        {
            _trayIcon = new Forms.NotifyIcon
            {
                Icon = _appDrawingIcon ?? SystemIcons.Application,
                Text = "realness 2.2",
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
            RebuildTrayMenu();
        }
        catch { }
    }

    private void RebuildTrayMenu()
    {
        if (_trayIcon == null) return;
        try
        {
            var menu = new Forms.ContextMenuStrip
            {
                Renderer = new DarkTrayMenuRenderer(),
                ShowImageMargin = false,
                BackColor = System.Drawing.Color.FromArgb(0x1A, 0x1D, 0x16),
                ForeColor = System.Drawing.Color.FromArgb(0xE6, 0xE8, 0xE0),
                Font = new Font("Segoe UI", 9.5f),
                Padding = new Forms.Padding(4)
            };

            string headerText = _selectedDevice != null
                ? $"{_selectedDevice.Name} · {(_isConnected ? T("Подключено", "Connected") : T("Отключено", "Disconnected"))}"
                : "realness 2.2";
            var hdr = new Forms.ToolStripMenuItem(headerText) { Enabled = false };
            menu.Items.Add(hdr);
            menu.Items.Add(new Forms.ToolStripSeparator());

            // Model-aware ANC items — NEVER show Adaptive if model doesn't support it!
            if (_activeModel.SupportsAnc)
            {
                var cur = _engine?.State.AncMode;
                string Mark(AncMode m) => cur == m ? "●  " : "    ";

                menu.Items.Add(Mark(AncMode.NoiseReduction) + T("Шумоподавление", "Noise Cancellation"), null,
                    (_, _) => Dispatcher.Invoke(() => _engine?.SetAncMode(AncMode.NoiseReduction)));

                if (_activeModel.SupportsAdaptiveAnc)
                {
                    menu.Items.Add(Mark(AncMode.Adaptive) + T("Адаптивный ANC", "Adaptive ANC"), null,
                        (_, _) => Dispatcher.Invoke(() => _engine?.SetAncMode(AncMode.Adaptive)));
                }

                menu.Items.Add(Mark(AncMode.Transparency) + T("Прозрачность", "Transparency"), null,
                    (_, _) => Dispatcher.Invoke(() => _engine?.SetAncMode(AncMode.Transparency)));

                menu.Items.Add(Mark(AncMode.Off) + T("Выкл.", "ANC Off"), null,
                    (_, _) => Dispatcher.Invoke(() => _engine?.SetAncMode(AncMode.Off)));

                menu.Items.Add(new Forms.ToolStripSeparator());
            }

            menu.Items.Add(T("Открыть realness", "Open realness"), null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
            menu.Items.Add(T("Выход", "Exit"), null, (_, _) => Dispatcher.Invoke(() => { _allowExit = true; Close(); }));

            var old = _trayIcon.ContextMenuStrip;
            _trayIcon.ContextMenuStrip = menu;
            old?.Dispose();
        }
        catch { }
    }

    private sealed class DarkTrayMenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        private static readonly System.Drawing.Color Bg = System.Drawing.Color.FromArgb(0x1A, 0x1D, 0x16);
        private static readonly System.Drawing.Color Hover = System.Drawing.Color.FromArgb(0x3C, 0x4B, 0x31);
        private static readonly System.Drawing.Color BorderCol = System.Drawing.Color.FromArgb(0x2E, 0x36, 0x28);
        private static readonly System.Drawing.Color TextCol = System.Drawing.Color.FromArgb(0xE6, 0xE8, 0xE0);
        private static readonly System.Drawing.Color MutedCol = System.Drawing.Color.FromArgb(0x9A, 0xA0, 0x93);

        public DarkTrayMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e)
        {
            using var b = new SolidBrush(Bg);
            e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
        {
            using var p = new System.Drawing.Pen(BorderCol);
            var r = e.AffectedBounds;
            e.Graphics.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            var r = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            using var b = new SolidBrush(e.Item.Selected && e.Item.Enabled ? Hover : Bg);
            e.Graphics.FillRectangle(b, r);
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? TextCol : MutedCol;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var p = new System.Drawing.Pen(BorderCol);
            e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
        }

        private sealed class DarkColorTable : Forms.ProfessionalColorTable
        {
            public override System.Drawing.Color ToolStripDropDownBackground => Bg;
            public override System.Drawing.Color MenuBorder => BorderCol;
            public override System.Drawing.Color MenuItemBorder => Hover;
            public override System.Drawing.Color MenuItemSelected => Hover;
            public override System.Drawing.Color ImageMarginGradientBegin => Bg;
            public override System.Drawing.Color ImageMarginGradientMiddle => Bg;
            public override System.Drawing.Color ImageMarginGradientEnd => Bg;
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    // ─── LOCALIZATION ───────────────────────────────────────────────────────

    private void ApplyLanguage()
    {
        BtnLang.Content = _isRu ? "RU" : "EN";
        BtnTray.Content = T("Трей", "Tray");
        BtnDrawerRefresh.Content = T("Обновить", "Refresh");
        LblDrawerDevices.Text = T("Устройства (Bluetooth и USB)", "Devices (Bluetooth & USB)");
        LblDrawerModels.Text = T("Протокол / Модель (переопределение)", "Protocol / Model override");
        LblDrawerUpdates.Text = T("Обновления приложения", "App Updates");
        LblPrerelease.Text = T("Включать бета-версии (Pre-release)", "Include beta releases (Pre-release)");
        BtnCheckUpdates.Content = T($"Проверить обновления (v{DesktopAppUpdater.CurrentVersion})", $"Check for updates (v{DesktopAppUpdater.CurrentVersion})");
        BtnUpdateDownload.Content = T("Скачать", "Download");
        BtnUpdateSkip.Content = T("Пропустить", "Skip");

        BtnConnect.Content = _isConnected ? T("Отключить", "Disconnect") : T("Подключить", "Connect");
        BtnFindQuick.Content = _findPlayer.IsPlaying ? T("Остановить маяк", "Stop Finder") : T("Поиск наушников", "Find Earbuds");
        LblFindStatus.Text = T("Канал маяка:", "Finder channel:");
        BtnRename.Content = T("Переименовать", "Rename");

        LblBatterySection.Text = T("Уровень заряда", "Battery");
        LblLeft.Text = T("Левый", "Left");
        LblCase.Text = T("Кейс", "Case");
        LblRight.Text = T("Правый", "Right");
        LblHeadset.Text = T("Гарнитура", "Headset");

        LblAncSection.Text = T("Шумоподавление", "Noise Control");
        BtnAncOn.Content = T("Шумопод.", "ANC");
        BtnAncAdaptive.Content = T("Адаптив.", "Adaptive");
        BtnAncOff.Content = T("Выкл.", "Off");
        BtnAncTrans.Content = T("Прозрачн.", "Aware");
        LblAncLevel.Text = T("Интенсивность", "Intensity");
        BtnLvlComfort.Content = T("Комфорт", "Comfort");
        BtnLvlGeneral.Content = T("Обычный", "General");
        BtnLvlUltra.Content = T("Ультра", "Ultra");
        BtnLvlDynamic.Content = T("Динамич.", "Dynamic");
        LblAmbientVol.Text = T("Прозрачность", "Ambient");
        LblFocusVoice.Text = T("Фокус на голосе", "Focus on voice");

        LblEqSection.Text = T("Звуковые эффекты", "Sound Effects");
        BtnEqSerenade.Content = T("Серенада", "Serenade");
        BtnEqOrig.Content = T("Оригинальный звук", "Original");
        BtnEqPure.Content = T("Чистые басы", "Pure Bass");
        BtnEqDeep.Content = T("Глубокие басы", "Deep Bass");
        BtnEqApply.Content = T("Применить", "Apply");
        BtnEqReset.Content = T("0 дБ", "0 dB");
        BtnEqImport.Content = T("Импорт", "Import");
        LblBalance.Text = T("Баланс L / R", "L / R Balance");

        LblWindowsSection.Text = T("Звук Windows и Hands-Free", "Windows Audio & Hands-Free");
        LblHandsFreeTitle.Text = T("Hands-Free (HFP / микрофон BT)", "Hands-Free (HFP / BT mic)");
        LblWinMonoTitle.Text = T("Моно-аудио Windows", "Windows Mono Audio");
        LblWinMonoSub.Text = T("Объединяет левый и правый аудиоканалы системы в один", "Combines left and right system audio channels");

        LblFeaturesSection.Text = T("Функции наушников", "Headset Features");
        LblGameMode.Text = T("Игровой режим (низкая задержка)", "Game Mode (Low Latency)");
        LblSpatial.Text = T("Пространственное аудио (3D)", "Spatial Audio (3D)");
        LblHeadTrack.Text = T("Отслеживание головы", "Head Tracking");
        LblHqAudio.Text = T("Звук высокой чёткости (LDAC / LHDC / DSEE)", "High Quality Audio (LDAC / LHDC / DSEE)");
        LblDynAudio.Text = T("Динамическое аудио / Volume EQ", "Dynamic Audio / Volume EQ");
        LblDualConn.Text = T("Два устройства (Multipoint)", "Dual-Device Connection (Multipoint)");
        LblAutoPlay.Text = T("Автопауза (обнаружение в ухе)", "Auto Play/Pause (In-Ear Detection)");
        LblAutoAnswer.Text = T("Автоответ на входящие звонки", "Auto Answer Calls");
        LblConvDetect.Text = T("Распознавание речи (Conversation Detection)", "Conversation Detection");
        LblTouchLock.Text = T("Блокировка сенсорного управления", "Lock Touch Controls");
        LblWindNoise.Text = T("Подавление шума ветра", "Wind Noise Reduction");
        LblHwMono.Text = T("Аппаратное моно (на наушниках)", "Hardware Mono Audio");
        LblBatProt.Text = T("Защита батареи (Eco Mode)", "Battery Protection (Eco Mode)");
        LblAncOneBud.Text = T("ANC с одним наушником", "ANC with One Earbud");
        LblSidetone.Text = T("Самопрослушивание голоса (Sidetone)", "Sidetone (Hear Your Voice)");
        LblAutoOff.Text = T("Автоотключение при бездействии", "Auto Power-Off Timer");
        BtnOff0.Content = T("Выкл", "Off");

        LblUseTimeSection.Text = T("Время использования", "Usage Time");
        LblUseLeft.Text = T("Левый", "Left");
        LblUseRight.Text = T("Правый", "Right");

        ExpLog.Header = T("Журнал протокола", "Protocol Log");
        BtnCopyLog.Content = T("Копировать", "Copy");
        BtnClearLog.Content = T("Очистить", "Clear");

        UpdateHeroTexts();
        SyncHandsFreeUi();
        UpdateCachedCaseDisplay();
        RebuildTrayMenu();
    }

    private void UpdateHeroTexts()
    {
        if (_selectedDevice == null)
        {
            LblTopBarTitle.Text = "realness";
            LblHeroName.Text = T("Нет устройства", "No device selected");
            LblHeroAddr.Text = T("Нажмите ☰ для выбора наушников", "Tap ☰ to choose earbuds or USB dongle");
            LblHeroHint.Text = T("Откройте меню ☰ слева сверху, чтобы выбрать Bluetooth-наушники или USB-донгл Logitech.",
                                 "Open the ☰ menu at top-left to select paired Bluetooth earbuds or a Logitech USB dongle.");
        }
        else
        {
            LblTopBarTitle.Text = $"realness · {_selectedDevice.Name}";
            LblHeroName.Text = _selectedDevice.Name;
            LblHeroAddr.Text = $"{_selectedDevice.Address}  ·  {_activeModel.DisplayName}";
            LblHeroHint.Text = _isConnected
                ? (_selectedDevice.IsUsbHid
                    ? T("Подключено по USB HID. Все изменения применяются напрямую к гарнитуре.",
                        "Connected via USB HID. Changes apply directly to the headset.")
                    : T("Подключено по Bluetooth SPP. Телеметрия и управление активны.",
                        "Connected via Bluetooth SPP. Live telemetry and controls active."))
                : T("Ожидание автоподключения или нажмите «Подключить». Hands-Free и Моно работают сразу.",
                    "Waiting for auto-connect or click Connect. Windows Hands-Free & Mono switches work immediately.");
        }
        StatusBadgeText.Text = _isConnected ? T("Подключено", "Connected") : T("Отключено", "Disconnected");
    }

    // ─── DEVICES, DRAWER & ZERO-TOUCH AUTO-CONNECT ──────────────────────────

    private void RefreshDevices()
    {
        _devices.Clear();
        _devices.AddRange(LogitechHidTransport.EnumerateLogitechDongles());
        _devices.AddRange(WindowsBluetoothTransport.EnumeratePairedDevices());

        string? lastMac = LocalStateStore.Get("last_mac");
        if (_selectedDevice == null && _devices.Count > 0)
        {
            // Prefer connected supported device -> last saved MAC -> first device
            _selectedDevice =
                _devices.FirstOrDefault(d => d.IsConnected && d.AutoModel.Family != ProtocolFamily.BtStandard)
                ?? _devices.FirstOrDefault(d => lastMac != null && d.Address == lastMac)
                ?? _devices[0];
            _activeModel = ResolveModelForDevice(_selectedDevice);
        }
        else if (_selectedDevice != null)
        {
            var refreshed = _devices.FirstOrDefault(d => d.Address == _selectedDevice.Address);
            if (refreshed != null) _selectedDevice = refreshed;
        }

        RebuildDrawerLists();
        RebuildCapabilityUi();
        UpdateHeroTexts();
        SyncHandsFreeUi();
        UpdateCachedCaseDisplay();
        RebuildTrayMenu();
        AppendLog($"Found {_devices.Count} Bluetooth/USB devices.");
    }

    private static BudsModelInfo ResolveModelForDevice(DiscoveredDevice dev)
    {
        var savedId = LocalStateStore.Get($"model_{dev.Address.Replace(":", "")}");
        if (!string.IsNullOrEmpty(savedId))
        {
            var m = ModelCatalog.ById(savedId!);
            if (m.Id != "UNKNOWN") return m;
        }
        return dev.AutoModel;
    }

    private async void AutoConnectTimer_Tick(object? sender, EventArgs e)
    {
        if (_isConnected || _isConnecting || _userManuallyDisconnected) return;
        await TryAutoConnectAsync();
    }

    private async Task TryAutoConnectAsync()
    {
        if (_isConnected || _isConnecting || _userManuallyDisconnected) return;

        var fresh = await Task.Run(() =>
        {
            var list = new List<DiscoveredDevice>();
            list.AddRange(LogitechHidTransport.EnumerateLogitechDongles());
            list.AddRange(WindowsBluetoothTransport.EnumeratePairedDevices());
            return list;
        });

        string? lastMac = LocalStateStore.Get("last_mac");
        var target =
            fresh.FirstOrDefault(d => d.IsConnected && !d.IsUsbHid && d.AutoModel.Family != ProtocolFamily.BtStandard && d.Address == lastMac)
            ?? fresh.FirstOrDefault(d => d.IsConnected && !d.IsUsbHid && d.AutoModel.Family != ProtocolFamily.BtStandard)
            ?? fresh.FirstOrDefault(d => d.IsUsbHid);

        if (target == null) return;

        _devices.Clear();
        _devices.AddRange(fresh);
        _selectedDevice = target;
        _activeModel = ResolveModelForDevice(target);
        RebuildDrawerLists();
        RebuildCapabilityUi();
        UpdateHeroTexts();
        SyncHandsFreeUi();
        UpdateCachedCaseDisplay();

        AppendLog($"Auto-connect detected active device: {target.Name} ({target.Address})");
        await ConnectSelectedAsync(isAuto: true);
    }

    private void RebuildDrawerLists()
    {
        DrawerDevicesList.Children.Clear();
        if (_devices.Count == 0)
        {
            DrawerDevicesList.Children.Add(new TextBlock
            {
                Text = T("Сопряжённых Bluetooth-устройств или USB-донглов не найдено.", "No paired Bluetooth devices or USB dongles found."),
                Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 4, 4, 8)
            });
        }
        else
        {
            foreach (var dev in _devices)
            {
                bool active = _selectedDevice != null && dev.Address == _selectedDevice.Address;
                var btn = new WpfButton
                {
                    Style = (Style)FindResource(active ? "AccentPillButton" : "PillButton"),
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 6),
                    Padding = new Thickness(12, 8, 12, 8)
                };
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = dev.Name + (dev.IsUsbHid ? " [USB]" : dev.IsConnected ? " ●" : ""),
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium,
                    FontSize = 13,
                    Foreground = (System.Windows.Media.Brush)FindResource(active ? "AccentOnContainer" : "TextPrimary"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                sp.Children.Add(new TextBlock
                {
                    Text = $"{dev.Address} · {ResolveModelForDevice(dev).DisplayName}",
                    FontSize = 11,
                    Foreground = (System.Windows.Media.Brush)FindResource(active ? "AccentOnContainer" : "TextSecondary"),
                    Opacity = 0.85,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                btn.Content = sp;
                var captured = dev;
                btn.Click += async (_, _) =>
                {
                    if (_isConnected) DisconnectAll(manual: false);
                    _userManuallyDisconnected = false;
                    _selectedDevice = captured;
                    _activeModel = ResolveModelForDevice(captured);
                    LocalStateStore.Set("last_mac", captured.Address);
                    RebuildDrawerLists();
                    RebuildCapabilityUi();
                    UpdateHeroTexts();
                    SyncHandsFreeUi();
                    UpdateCachedCaseDisplay();
                    RebuildTrayMenu();
                    DrawerOverlay.Visibility = Visibility.Collapsed;
                    if (captured.IsConnected || captured.IsUsbHid)
                        await ConnectSelectedAsync(isAuto: false);
                };
                DrawerDevicesList.Children.Add(btn);
            }
        }

        DrawerModelsList.Children.Clear();
        foreach (var group in ModelCatalog.All.GroupBy(m => m.Brand))
        {
            DrawerModelsList.Children.Add(new TextBlock
            {
                Text = group.Key,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                Margin = new Thickness(4, 8, 0, 4)
            });

            foreach (var model in group)
            {
                bool active = _activeModel.Id == model.Id;
                var btn = new WpfButton
                {
                    Content = model.DisplayName,
                    Style = (Style)FindResource(active ? "AccentPillButton" : "PillButton"),
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 5),
                    Padding = new Thickness(12, 7, 12, 7),
                    FontSize = 12.5
                };
                var captured = model;
                btn.Click += (_, _) =>
                {
                    _activeModel = captured;
                    if (_selectedDevice != null) LocalStateStore.Set($"model_{_selectedDevice.Address.Replace(":", "")}", captured.Id);
                    RebuildDrawerLists();
                    RebuildCapabilityUi();
                    UpdateHeroTexts();
                    RebuildTrayMenu();
                    DrawerOverlay.Visibility = Visibility.Collapsed;
                };
                DrawerModelsList.Children.Add(btn);
            }
        }
    }

    private void BtnMenu_Click(object sender, RoutedEventArgs e)
    {
        RebuildDrawerLists();
        DrawerOverlay.Visibility = Visibility.Visible;
    }

    private void BtnCloseDrawer_Click(object sender, RoutedEventArgs e) => DrawerOverlay.Visibility = Visibility.Collapsed;
    private void DrawerBackdrop_MouseDown(object sender, MouseButtonEventArgs e) => DrawerOverlay.Visibility = Visibility.Collapsed;

    // ─── CAPABILITY UI ──────────────────────────────────────────────────────

    private void RebuildCapabilityUi()
    {
        var m = _activeModel;

        TwsBatteryGrid.Visibility = m.IsSingleBattery ? Visibility.Collapsed : Visibility.Visible;
        SingleBatteryPanel.Visibility = m.IsSingleBattery ? Visibility.Visible : Visibility.Collapsed;
        LblSingleIcon.Text = _selectedDevice?.IsUsbHid == true ? "USB" : "BT";

        AncSection.Visibility = m.SupportsAnc ? Visibility.Visible : Visibility.Collapsed;
        BtnAncAdaptive.Visibility = m.SupportsAdaptiveAnc ? Visibility.Visible : Visibility.Collapsed;
        AncLevelPanel.Visibility = m.SupportsAncLevel ? Visibility.Visible : Visibility.Collapsed;
        AmbientVolPanel.Visibility = m.SupportsAmbientVolume ? Visibility.Visible : Visibility.Collapsed;
        SldAmbientVol.Maximum = m.AmbientVolumeMax;
        ChkFocusVoice.Visibility = m.SupportsFocusOnVoice ? Visibility.Visible : Visibility.Collapsed;

        EqSection.Visibility = (m.SupportsEq || m.CustomEq != null || m.SupportsAudioBalance) ? Visibility.Visible : Visibility.Collapsed;
        EqPresetsGrid.Visibility = m.SupportsEq ? Visibility.Visible : Visibility.Collapsed;
        CustomEqPanel.Visibility = m.CustomEq != null ? Visibility.Visible : Visibility.Collapsed;
        BalancePanel.Visibility = m.SupportsAudioBalance ? Visibility.Visible : Visibility.Collapsed;
        RebuildCustomEqSliders(m.CustomEq);

        FirmwareRenamePanel.Visibility = m.SupportsFirmwareRename ? Visibility.Visible : Visibility.Collapsed;

        ChkGameMode.Visibility = Vis(m.SupportsGameMode);
        ChkSpatial.Visibility = Vis(m.SupportsSpatialAudio);
        ChkHeadTrack.Visibility = Vis(m.SupportsHeadTracking);
        ChkHqAudio.Visibility = Vis(m.SupportsHighQualityAudio);
        ChkDynAudio.Visibility = Vis(m.SupportsDynamicAudio);
        ChkDualConn.Visibility = Vis(m.SupportsDualConnection);
        ChkAutoPlay.Visibility = Vis(m.SupportsAutoPlayPause);
        ChkAutoAnswer.Visibility = Vis(m.SupportsAutoAnswer);
        ChkConvDetect.Visibility = Vis(m.SupportsConversationDetection);
        ChkTouchLock.Visibility = Vis(m.SupportsTouchLock);
        ChkWindNoise.Visibility = Vis(m.SupportsWindNoise);
        ChkHwMono.Visibility = Vis(m.SupportsHardwareMono);
        ChkBatProt.Visibility = Vis(m.SupportsBatteryProtection);
        ChkAncOneBud.Visibility = Vis(m.SupportsAncOneBud);
        ChkSidetone.Visibility = Vis(m.SupportsSidetone);
        AutoOffPanel.Visibility = Vis(m.SupportsAutoOff);
        LogitechPanel.Visibility = Vis(m.SupportsLogitechSidetone || m.SupportsRgbLights);

        bool anyFeature = m.SupportsGameMode || m.SupportsSpatialAudio || m.SupportsHeadTracking ||
                          m.SupportsHighQualityAudio || m.SupportsDynamicAudio || m.SupportsDualConnection ||
                          m.SupportsAutoPlayPause || m.SupportsAutoAnswer || m.SupportsConversationDetection ||
                          m.SupportsTouchLock || m.SupportsWindNoise || m.SupportsHardwareMono ||
                          m.SupportsBatteryProtection || m.SupportsAncOneBud || m.SupportsSidetone ||
                          m.SupportsAutoOff || m.SupportsLogitechSidetone || m.SupportsRgbLights;
        FeaturesSection.Visibility = anyFeature ? Visibility.Visible : Visibility.Collapsed;

        UseTimeSection.Visibility = Visibility.Collapsed;
    }

    private void RebuildCustomEqSliders(CustomEqSpec? spec)
    {
        CustomEqBandsGrid.Children.Clear();
        CustomEqBandsGrid.ColumnDefinitions.Clear();
        _eqSliders.Clear();
        if (spec == null) return;

        for (int i = 0; i < spec.BandLabels.Length; i++)
        {
            CustomEqBandsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var sp = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Margin = new Thickness(1, 0, 1, 0) };
            var valLbl = new TextBlock { Text = "0", FontSize = 10.5, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush") };
            var sld = new Slider
            {
                Orientation = System.Windows.Controls.Orientation.Vertical,
                Height = 90,
                Minimum = spec.MinDb,
                Maximum = spec.MaxDb,
                Value = 0,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 3)
            };
            sld.ValueChanged += (_, _) => valLbl.Text = $"{(int)sld.Value:+#;-#;0}";
            var freqLbl = new TextBlock { Text = spec.BandLabels[i], FontSize = 10, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary") };

            sp.Children.Add(valLbl);
            sp.Children.Add(sld);
            sp.Children.Add(freqLbl);
            Grid.SetColumn(sp, i);
            CustomEqBandsGrid.Children.Add(sp);
            _eqSliders.Add(sld);
        }
    }

    private static Visibility Vis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;

    // ─── UPDATES (1:1 Android AppUpdater) ───────────────────────────────────

    private async Task CheckUpdatesAsync(bool force)
    {
        if (force) ShowToast(T("Проверка обновлений...", "Checking for updates..."));
        var (rel, err) = await DesktopAppUpdater.CheckForUpdateAsync(force);
        if (rel != null && (force || !DesktopAppUpdater.IsSkipped(rel.LatestVersion)))
        {
            _availableRelease = rel;
            LblUpdateTitle.Text = T($"Доступна версия v{rel.LatestVersion}", $"Update v{rel.LatestVersion} available");
            LblUpdateSub.Text = string.IsNullOrEmpty(rel.ExeDownloadUrl)
                ? T($"Текущая: v{rel.CurrentVersion} · Откроется страница релиза на GitHub", $"Current: v{rel.CurrentVersion} · Opens GitHub release page")
                : T($"Текущая: v{rel.CurrentVersion} · {rel.AssetName} ({rel.FormattedSize})", $"Current: v{rel.CurrentVersion} · {rel.AssetName} ({rel.FormattedSize})");
            UpdateBanner.Visibility = Visibility.Visible;
            if (force) ShowToast(T($"Найдена новая версия v{rel.LatestVersion}", $"Found update v{rel.LatestVersion}"));
        }
        else if (force)
        {
            ShowToast(err != null
                ? T($"Ошибка проверки обновлений: {err}", $"Update check failed: {err}")
                : T($"Установлена актуальная версия v{DesktopAppUpdater.CurrentVersion}", $"Already on latest v{DesktopAppUpdater.CurrentVersion}"));
        }
    }

    private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        DrawerOverlay.Visibility = Visibility.Collapsed;
        await CheckUpdatesAsync(force: true);
    }

    private void ChkPrerelease_Click(object sender, RoutedEventArgs e)
    {
        DesktopAppUpdater.IncludePrereleases = ChkPrerelease.IsChecked == true;
    }

    private async void BtnUpdateDownload_Click(object sender, RoutedEventArgs e)
    {
        var rel = _availableRelease;
        if (rel == null) return;
        if (string.IsNullOrEmpty(rel.ExeDownloadUrl))
        {
            try { Process.Start(new ProcessStartInfo(rel.HtmlUrl) { UseShellExecute = true }); } catch { }
            return;
        }
        BtnUpdateDownload.IsEnabled = false;
        BarUpdateProgress.Visibility = Visibility.Visible;
        var path = await DesktopAppUpdater.DownloadExeAsync(rel, pct => Dispatcher.Invoke(() => BarUpdateProgress.Value = pct));
        BtnUpdateDownload.IsEnabled = true;
        BarUpdateProgress.Visibility = Visibility.Collapsed;
        if (!string.IsNullOrEmpty(path))
        {
            ShowToast(T($"Скачано: {System.IO.Path.GetFileName(path)} — запускаю...", $"Downloaded {System.IO.Path.GetFileName(path)} — launching..."));
            try
            {
                Process.Start(new ProcessStartInfo(path!) { UseShellExecute = true });
                _allowExit = true;
                Close();
            }
            catch { }
        }
        else ShowToast(T("Не удалось скачать обновление", "Failed to download update"));
    }

    private void BtnUpdateSkip_Click(object sender, RoutedEventArgs e)
    {
        if (_availableRelease != null) DesktopAppUpdater.SkipVersion(_availableRelease.LatestVersion);
        UpdateBanner.Visibility = Visibility.Collapsed;
    }

    // ─── WINDOWS HANDS-FREE (HFP) & MONO ────────────────────────────────────

    private void SyncHandsFreeUi()
    {
        _suppressEvents = true;
        if (_selectedDevice == null || _selectedDevice.IsUsbHid)
        {
            ChkHandsFree.IsEnabled = false;
            ChkHandsFree.IsChecked = false;
            LblHandsFreeSub.Text = _selectedDevice?.IsUsbHid == true
                ? T("Подключено по USB-донглу — Bluetooth HFP не используется", "Connected via USB dongle — Bluetooth HFP not used")
                : T("Выберите Bluetooth-наушники в меню ☰ для управления Hands-Free (HFP)", "Choose Bluetooth headphones in ☰ to toggle Hands-Free (HFP)");
        }
        else
        {
            ChkHandsFree.IsEnabled = true;
            var enabled = WindowsBluetoothTransport.IsHandsFreeEnabled(_selectedDevice.RawAddress);
            ChkHandsFree.IsChecked = enabled ?? false;
            LblHandsFreeSub.Text = enabled switch
            {
                true => T("Включён · BT-микрофон активен (в играх/Discord звук может падать до 8 кГц моно)",
                          "Enabled · BT mic active (audio may drop to 8 kHz mono in games/Discord)"),
                false => T("Отключён · наушники зафиксированы в чистом стерео A2DP",
                           "Disabled · locked to high-quality A2DP stereo"),
                null => T("Не удалось прочитать статус HFP — попробуйте переключить вручную",
                          "Could not read HFP state — try toggling manually")
            };
        }
        _suppressEvents = false;
    }

    private async void ChkHandsFree_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents || _selectedDevice == null || _selectedDevice.IsUsbHid) return;
        bool wantEnabled = ChkHandsFree.IsChecked == true;
        ulong addr = _selectedDevice.RawAddress;

        ChkHandsFree.IsEnabled = false;
        AppendLog($"Setting Windows Hands-Free (HFP) for {_selectedDevice.Name} -> {(wantEnabled ? "ON" : "OFF")}...");

        var (ok, needsElev, err) = await Task.Run(() => WindowsBluetoothTransport.SetHandsFreeState(addr, wantEnabled));
        if (!ok && needsElev)
        {
            AppendLog("Hands-Free toggle requires Administrator privileges — relaunching elevated for this session...");
            if (TryRelaunchElevated($"--elevate-hfp {addr} {(wantEnabled ? 1 : 0)}"))
            {
                DisconnectAll(manual: false);
                _allowExit = true;
                Close();
                return;
            }
            AppendLog("Elevation cancelled by user.");
            ShowToast(T("Отменено (UAC)", "Elevation cancelled (UAC)"));
            SyncHandsFreeUi();
            return;
        }

        AppendLog(ok ? $"Hands-Free (HFP) {(wantEnabled ? "ENABLED" : "DISABLED")}." : $"Hands-Free toggle failed (error {err}).");
        ShowToast(ok
            ? (wantEnabled ? T("Hands-Free (HFP) включён", "Hands-Free (HFP) enabled") : T("Hands-Free отключён — чистый A2DP стерео", "Hands-Free disabled — pure A2DP stereo"))
            : T("Не удалось переключить Hands-Free", "Failed to toggle Hands-Free"));

        await Task.Delay(350);
        SyncHandsFreeUi();
    }

    private async Task ExecuteStartupHfpAsync(ulong addr, bool wantEnabled)
    {
        AppendLog($"Elevated session started — applying Hands-Free (HFP) -> {(wantEnabled ? "ON" : "OFF")}...");
        var (ok, _, err) = await Task.Run(() => WindowsBluetoothTransport.SetHandsFreeState(addr, wantEnabled));
        AppendLog(ok ? $"Hands-Free (HFP) {(wantEnabled ? "ENABLED" : "DISABLED")} (elevated session active — no further UAC)." : $"Hands-Free toggle failed (error {err}).");
        ShowToast(ok
            ? (wantEnabled ? T("Hands-Free (HFP) включён (права выданы на сессию)", "Hands-Free enabled (elevated session)") : T("Hands-Free отключён — чистый A2DP стерео", "Hands-Free disabled — pure A2DP stereo"))
            : T("Не удалось переключить Hands-Free", "Failed to toggle Hands-Free"));
        await Task.Delay(350);
        SyncHandsFreeUi();
    }

    private async Task ExecuteStartupMonoAsync(bool on)
    {
        AppendLog($"Elevated session started — restarting Audiosrv for Mono Audio -> {(on ? "ON" : "OFF")}...");
        var (ok, _, err) = await Task.Run(() => WindowsMonoAudio.RestartAudioService());
        if (!ok)
        {
            AppendLog($"Audiosrv restart failed (err={err}); reverting registry.");
            WindowsMonoAudio.SetRegistryState(!on);
        }
        else
        {
            AppendLog($"Windows Mono Audio -> {(on ? "ON" : "OFF")} applied (elevated session active — no further UAC).");
        }
        ShowToast(ok
            ? (on ? T("Моно-аудио Windows включено (права выданы на сессию)", "Windows Mono Audio enabled (elevated session)") : T("Моно-аудио Windows отключено (стерео)", "Windows Mono Audio disabled (stereo)"))
            : T("Не удалось перезапустить службу звука Windows", "Failed to restart Windows Audio service"));
        SyncWindowsMonoUi();
    }

    private static bool TryRelaunchElevated(string arguments)
    {
        try
        {
            var exePath = Compat.CurrentExePath;
            if (string.IsNullOrEmpty(exePath)) return false;
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas"
            };
            return Process.Start(psi) != null;
        }
        catch { return false; }
    }

    private void SyncWindowsMonoUi()
    {
        _suppressEvents = true;
        ChkWinMono.IsChecked = WindowsMonoAudio.IsEnabled();
        _suppressEvents = false;
    }

    private async void ChkWinMono_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents) return;
        bool on = ChkWinMono.IsChecked == true;
        ChkWinMono.IsEnabled = false;

        bool regOk = WindowsMonoAudio.SetRegistryState(on);
        AppendLog($"Windows Mono Audio registry -> {(on ? "ON" : "OFF")} (ok={regOk}), restarting Audiosrv...");

        bool applied = false;
        if (regOk)
        {
            var (ok, needsElev, err) = await Task.Run(() => WindowsMonoAudio.RestartAudioService());
            if (!ok && needsElev)
            {
                AppendLog("Audiosrv restart requires Administrator privileges — relaunching elevated for this session...");
                if (TryRelaunchElevated($"--elevate-mono {(on ? 1 : 0)}"))
                {
                    DisconnectAll(manual: false);
                    _allowExit = true;
                    Close();
                    return;
                }
                AppendLog("Elevation cancelled by user; reverting registry.");
                WindowsMonoAudio.SetRegistryState(!on);
                ShowToast(T("Отменено (UAC)", "Elevation cancelled (UAC)"));
                ChkWinMono.IsEnabled = true;
                SyncWindowsMonoUi();
                return;
            }
            applied = ok;
            if (!ok)
            {
                AppendLog($"Audiosrv restart failed (err={err}); reverting registry.");
                WindowsMonoAudio.SetRegistryState(!on);
            }
        }

        AppendLog(applied
            ? $"Windows Mono Audio -> {(on ? "ON" : "OFF")} applied."
            : "Windows Mono Audio toggle failed.");
        ShowToast(applied
            ? (on ? T("Моно-аудио Windows включено", "Windows Mono Audio enabled") : T("Моно-аудио Windows отключено (стерео)", "Windows Mono Audio disabled (stereo)"))
            : T("Не удалось перезапустить службу звука Windows", "Failed to restart Windows Audio service"));

        ChkWinMono.IsEnabled = true;
        SyncWindowsMonoUi();
    }

    // ─── CONNECTION & POLLING ───────────────────────────────────────────────

    private bool IsZoneVibeUsb => _selectedDevice?.IsUsbHid == true && _activeModel.Family == ProtocolFamily.LogitechCenturion;

    private async void BtnConnect_Click(object sender, RoutedEventArgs e)
    {
        if (_isConnected) { DisconnectAll(manual: true); return; }
        if (_selectedDevice == null) { DrawerOverlay.Visibility = Visibility.Visible; return; }
        _userManuallyDisconnected = false;
        await ConnectSelectedAsync(isAuto: false);
    }

    private async Task ConnectSelectedAsync(bool isAuto)
    {
        if (_selectedDevice == null || _isConnecting) return;
        _isConnecting = true;
        BtnConnect.IsEnabled = false;
        StatusBadgeText.Text = T("Подключение...", "Connecting...");

        try
        {
            if (_selectedDevice.IsUsbHid || _activeModel.Family == ProtocolFamily.LogitechHid)
            {
                var res = await Task.Run(() => LogitechHidTransport.PollBattery(_activeModel, AppendLog));
                if (res.HasValue)
                {
                    _isConnected = true;
                    LocalStateStore.Set("last_mac", _selectedDevice.Address);
                    UpdateConnectedUi();
                    ApplyLogitechTelemetry(res.Value);
                    _pollTimer.Start();
                }
                else
                {
                    if (!isAuto) ShowToast(T("USB-ресивер Logitech не отвечает — включите гарнитуру", "Logitech USB receiver did not reply"));
                    SetDisconnectedUi();
                }
                return;
            }

            _engine = new ProtocolEngine(_activeModel, bytes => _bt.Send(bytes), AppendLog, () => Dispatcher.Invoke(SyncStateToUi));
            var (ok, detail) = await _bt.ConnectAsync(_selectedDevice.RawAddress, _activeModel, AppendLog);
            if (ok)
            {
                _isConnected = true;
                LocalStateStore.Set("last_mac", _selectedDevice.Address);
                UpdateConnectedUi();
                AppendLog($"Connected via {detail}");
                _engine.SendStartupQueries();
                _pollTimer.Start();
            }
            else
            {
                AppendLog($"Connect failed: {detail}");
                if (!isAuto) ShowToast(T("Не удалось подключиться по Bluetooth SPP", "Bluetooth SPP connection failed"));
                SetDisconnectedUi();
            }
        }
        finally
        {
            _isConnecting = false;
            BtnConnect.IsEnabled = true;
        }
    }

    private void DisconnectAll(bool manual)
    {
        _userManuallyDisconnected = manual;
        _pollTimer.Stop();
        _bt.Disconnect();
        _engine = null;
        SetDisconnectedUi();
    }

    private void UpdateConnectedUi()
    {
        StatusBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("AccentOnContainer");
        StatusBadge.Background = (System.Windows.Media.Brush)FindResource("AccentContainer");
        BtnConnect.Content = T("Отключить", "Disconnect");
        BtnConnect.Style = (Style)FindResource("DangerPillButton");
        UpdateHeroTexts();
        RebuildTrayMenu();
    }

    private void SetDisconnectedUi()
    {
        _isConnected = false;
        _pollTimer.Stop();
        StatusBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary");
        StatusBadge.Background = (System.Windows.Media.Brush)FindResource("BgCardAlt");
        BtnConnect.Content = T("Подключить", "Connect");
        BtnConnect.Style = (Style)FindResource("AccentPillButton");
        UpdateHeroTexts();
        RebuildTrayMenu();
    }

    private async void PollTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isConnected) return;
        if (_selectedDevice?.IsUsbHid == true || _activeModel.Family == ProtocolFamily.LogitechHid)
        {
            var res = await Task.Run(() => LogitechHidTransport.PollBattery(_activeModel, AppendLog));
            if (res.HasValue) ApplyLogitechTelemetry(res.Value);
        }
        else _engine?.PollBattery();
    }

    private void ApplyLogitechTelemetry((int Percent, int VoltageMv, bool Charging, float HoursLeft) t)
    {
        ValSingle.Text = $"{t.Percent}%{(t.Charging ? " ⚡" : "")}";
        BarSingle.Value = t.Percent;
        ValSingleMeta.Text = t.VoltageMv > 0 ? $"{t.VoltageMv} mV · ~{t.HoursLeft:0.0}h" : $"~{t.HoursLeft:0.0}h";
        if (_trayIcon != null) _trayIcon.Text = $"realness: {t.Percent}%";
    }

    private void UpdateCachedCaseDisplay()
    {
        var liveCase = _engine?.State.Case;
        if (liveCase != null && liveCase.Level is >= 0 and <= 100)
        {
            ValCase.Text = $"{liveCase.Level}%{(liveCase.IsCharging ? " ⚡" : "")}";
            BarCase.Value = liveCase.Level;
            ValCaseSub.Visibility = Visibility.Collapsed;
            return;
        }

        var cached = LocalStateStore.GetLastCaseBattery(_selectedDevice?.Address);
        if (cached.HasValue)
        {
            ValCase.Text = $"{cached.Value.Level}%";
            BarCase.Value = cached.Value.Level;
            ValCaseSub.Text = LocalStateStore.FormatRelativeTime(cached.Value.At, _isRu);
            ValCaseSub.Visibility = Visibility.Visible;
        }
        else
        {
            ValCase.Text = "—";
            BarCase.Value = 0;
            ValCaseSub.Visibility = Visibility.Collapsed;
        }
    }

    private void SyncStateToUi()
    {
        var s = _engine?.State;
        if (s == null) return;
        _suppressEvents = true;

        string Fmt(BatteryPart p) => p.Level is >= 0 and <= 100 ? $"{p.Level}%{(p.IsCharging ? " ⚡" : "")}" : "—";
        ValLeft.Text = Fmt(s.Left); BarLeft.Value = Math.Max(0, s.Left.Level);
        ValRight.Text = Fmt(s.Right); BarRight.Value = Math.Max(0, s.Right.Level);

        if (s.Case.Level is >= 0 and <= 100 && _selectedDevice != null)
            LocalStateStore.SaveLastCaseBattery(_selectedDevice.Address, s.Case.Level);
        UpdateCachedCaseDisplay();

        int singleLvl = s.Left.Level >= 0 ? s.Left.Level : s.Right.Level;
        ValSingle.Text = singleLvl >= 0 ? $"{singleLvl}%{(s.Left.IsCharging ? " ⚡" : "")}" : "—";
        BarSingle.Value = Math.Max(0, singleLvl);

        if (_trayIcon != null)
        {
            string tip = _activeModel.IsSingleBattery
                ? $"realness: {(singleLvl >= 0 ? $"{singleLvl}%" : "—")}"
                : $"realness: L {Fmt(s.Left)} · C {ValCase.Text} · R {Fmt(s.Right)}";
            _trayIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        bool hasUseTime = s.LeftUseTimeMinutes is >= 0 || s.RightUseTimeMinutes is >= 0;
        UseTimeSection.Visibility = hasUseTime ? Visibility.Visible : Visibility.Collapsed;
        string FmtMin(int? m) => m is >= 0 ? (m.Value >= 60 ? $"{m.Value / 60} {_t("ч", "h")} {m.Value % 60} {_t("м", "m")}" : $"{m.Value} {_t("м", "m")}") : "—";
        ValUseLeft.Text = FmtMin(s.LeftUseTimeMinutes);
        ValUseRight.Text = FmtMin(s.RightUseTimeMinutes);

        SetSegment(BtnAncOn, s.AncMode == AncMode.NoiseReduction);
        SetSegment(BtnAncAdaptive, s.AncMode == AncMode.Adaptive);
        SetSegment(BtnAncOff, s.AncMode == AncMode.Off);
        SetSegment(BtnAncTrans, s.AncMode == AncMode.Transparency);

        SetSegment(BtnLvlComfort, s.AncLevel == AncLevel.Comfort);
        SetSegment(BtnLvlGeneral, s.AncLevel == AncLevel.General);
        SetSegment(BtnLvlUltra, s.AncLevel == AncLevel.Ultra);
        SetSegment(BtnLvlDynamic, s.AncLevel == AncLevel.Dynamic);

        SetPill(BtnEqOrig, s.EqPreset == EqPreset.OriginalSound);
        SetPill(BtnEqSerenade, s.EqPreset == EqPreset.Serenade);
        SetPill(BtnEqPure, s.EqPreset == EqPreset.PureBass);
        SetPill(BtnEqDeep, s.EqPreset == EqPreset.DeepBass);

        if (s.AmbientVolume.HasValue) { SldAmbientVol.Value = s.AmbientVolume.Value; ValAmbientVol.Text = s.AmbientVolume.Value.ToString(); }
        if (s.FocusOnVoice.HasValue) ChkFocusVoice.IsChecked = s.FocusOnVoice.Value;
        if (s.AudioBalance.HasValue) { SldBalance.Value = s.AudioBalance.Value; ValBalance.Text = FormatBalance(s.AudioBalance.Value); }

        if (s.GameMode.HasValue) ChkGameMode.IsChecked = s.GameMode.Value;
        if (s.SpatialAudio.HasValue) ChkSpatial.IsChecked = s.SpatialAudio.Value;
        if (s.HeadTracking.HasValue) ChkHeadTrack.IsChecked = s.HeadTracking.Value;
        if (s.HighQualityAudio.HasValue) ChkHqAudio.IsChecked = s.HighQualityAudio.Value;
        if (s.DynamicAudio.HasValue) ChkDynAudio.IsChecked = s.DynamicAudio.Value;
        if (s.DualConnection.HasValue) ChkDualConn.IsChecked = s.DualConnection.Value;
        if (s.AutoPlayPause.HasValue) ChkAutoPlay.IsChecked = s.AutoPlayPause.Value;
        if (s.AutoAnswer.HasValue) ChkAutoAnswer.IsChecked = s.AutoAnswer.Value;
        if (s.ConversationDetection.HasValue) ChkConvDetect.IsChecked = s.ConversationDetection.Value;
        if (s.TouchLocked.HasValue) ChkTouchLock.IsChecked = s.TouchLocked.Value;
        if (s.WindNoiseReduction.HasValue) ChkWindNoise.IsChecked = s.WindNoiseReduction.Value;
        if (s.HardwareMono.HasValue) ChkHwMono.IsChecked = s.HardwareMono.Value;
        if (s.BatteryProtection.HasValue) ChkBatProt.IsChecked = s.BatteryProtection.Value;
        if (s.AncOneEarbud.HasValue) ChkAncOneBud.IsChecked = s.AncOneEarbud.Value;
        if (s.ProtocolSidetone.HasValue) ChkSidetone.IsChecked = s.ProtocolSidetone.Value;

        _suppressEvents = false;
        RebuildTrayMenu();
    }

    private string _t(string ru, string en) => _isRu ? ru : en;
    private void SetSegment(WpfButton b, bool active) => b.Style = (Style)FindResource(active ? "SegmentButtonActive" : "SegmentButton");
    private void SetPill(WpfButton b, bool active) => b.Style = (Style)FindResource(active ? "AccentPillButton" : "PillButton");
    private string FormatBalance(int b) => b == 0 ? T("Центр", "Center") : (b < 0 ? $"L {Math.Abs(b)}%" : $"R {b}%");

    // ─── ACTIONS ────────────────────────────────────────────────────────────

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshDevices();
        ShowToast(T($"Найдено устройств: {_devices.Count}", $"Found {_devices.Count} devices"));
    }

    private void BtnLang_Click(object sender, RoutedEventArgs e)
    {
        _isRu = !_isRu;
        LocalStateStore.Set("lang", _isRu ? "ru" : "en");
        ApplyLanguage();
        RebuildDrawerLists();
    }

    private void BtnTray_Click(object sender, RoutedEventArgs e) => Hide();

    private void BtnAncOn_Click(object sender, RoutedEventArgs e) => _engine?.SetAncMode(AncMode.NoiseReduction);
    private void BtnAncAdaptive_Click(object sender, RoutedEventArgs e) => _engine?.SetAncMode(AncMode.Adaptive);
    private void BtnAncOff_Click(object sender, RoutedEventArgs e) => _engine?.SetAncMode(AncMode.Off);
    private void BtnAncTrans_Click(object sender, RoutedEventArgs e) => _engine?.SetAncMode(AncMode.Transparency);

    private void BtnLvlComfort_Click(object sender, RoutedEventArgs e) => _engine?.SetAncLevel(AncLevel.Comfort);
    private void BtnLvlGeneral_Click(object sender, RoutedEventArgs e) => _engine?.SetAncLevel(AncLevel.General);
    private void BtnLvlUltra_Click(object sender, RoutedEventArgs e) => _engine?.SetAncLevel(AncLevel.Ultra);
    private void BtnLvlDynamic_Click(object sender, RoutedEventArgs e) => _engine?.SetAncLevel(AncLevel.Dynamic);

    private void SldAmbientVol_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressEvents || ValAmbientVol == null) return;
        int v = (int)e.NewValue; ValAmbientVol.Text = v.ToString();
        _engine?.SetAmbientVolume(v);
    }

    private void ChkFocusVoice_Click(object sender, RoutedEventArgs e) { if (!_suppressEvents) _engine?.SetSwitchFeature("focusOnVoice", ChkFocusVoice.IsChecked == true); }

    private void ApplyEqPreset(EqPreset p)
    {
        SetPill(BtnEqOrig, p == EqPreset.OriginalSound);
        SetPill(BtnEqSerenade, p == EqPreset.Serenade);
        SetPill(BtnEqPure, p == EqPreset.PureBass);
        SetPill(BtnEqDeep, p == EqPreset.DeepBass);

        if (IsZoneVibeUsb)
        {
            byte[] payload = p switch
            {
                EqPreset.OriginalSound => [0x00, 0, 0, 0, 0, 0],
                EqPreset.PureBass => [0x01, 127, 127, 127, 127, 127],
                EqPreset.Serenade => [0x02, 0, 25, 102, 127, 76],
                _ => [0x03, 127, 76, 25, 25, 25]
            };
            Task.Run(() => LogitechHidTransport.SendZoneVibeDongleFeature(0x0201, 0x1, payload, AppendLog));
        }
        else _engine?.SetEqPreset(p);
    }

    private void BtnEqOrig_Click(object sender, RoutedEventArgs e) => ApplyEqPreset(EqPreset.OriginalSound);
    private void BtnEqSerenade_Click(object sender, RoutedEventArgs e) => ApplyEqPreset(EqPreset.Serenade);
    private void BtnEqPure_Click(object sender, RoutedEventArgs e) => ApplyEqPreset(EqPreset.PureBass);
    private void BtnEqDeep_Click(object sender, RoutedEventArgs e) => ApplyEqPreset(EqPreset.DeepBass);

    private void BtnEqApply_Click(object sender, RoutedEventArgs e)
    {
        var gains = _eqSliders.Select(s => (int)s.Value).ToArray();
        if (IsZoneVibeUsb)
        {
            var payload = new byte[6]; payload[0] = 0x04;
            for (int i = 0; i < 5; i++)
            {
                int db = Compat.Clamp(i < gains.Length ? gains[i] : 0, -6, 6);
                payload[1 + i] = (byte)(sbyte)Compat.Clamp((int)Math.Round(db * 127.0 / 6.0), -128, 127);
            }
            Task.Run(() => LogitechHidTransport.SendZoneVibeDongleFeature(0x0201, 0x1, payload, AppendLog));
        }
        else _engine?.SetCustomEq(gains);
        AppendLog($"Applied Custom EQ: [{string.Join(", ", gains)}]");
        ShowToast(T("Кривая EQ применена", "Custom EQ applied"));
    }

    private void BtnEqReset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var s in _eqSliders) s.Value = 0;
        BtnEqApply_Click(sender, e);
    }

    private void BtnEqExport_Click(object sender, RoutedEventArgs e)
    {
        if (_activeModel.CustomEq == null) return;
        var gains = _eqSliders.Select(s => (int)s.Value).ToArray();
        var code = EqCodec.EncodeShareCode(_activeModel.CustomEq.DefaultFreqs, gains);
        System.Windows.Clipboard.SetText(code);
        AppendLog($"Copied EQ code: {code}");
        ShowToast(T("Код RNQ1: скопирован в буфер обмена", "RNQ1: share code copied to clipboard"));
    }

    private void BtnEqImport_Click(object sender, RoutedEventArgs e)
    {
        if (_activeModel.CustomEq == null) return;
        var clip = System.Windows.Clipboard.GetText();
        var imported = EqCodec.ImportToSpec(clip, _activeModel.CustomEq);
        if (imported == null)
        {
            ShowToast(T("Скопируйте код RNQ1: или AutoEQ / Wavelet (GraphicEQ:) в буфер обмена и нажмите «Импорт» снова",
                        "Copy an RNQ1: code or AutoEQ / Wavelet GraphicEQ: text to clipboard first, then click Import"));
            return;
        }
        for (int i = 0; i < Math.Min(_eqSliders.Count, imported.Length); i++) _eqSliders[i].Value = imported[i];
        BtnEqApply_Click(sender, e);
    }

    private void SldBalance_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressEvents || ValBalance == null) return;
        int b = (int)e.NewValue; ValBalance.Text = FormatBalance(b);
        _engine?.SetAudioBalance(b);
    }

    private void FeatureSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents || sender is not WpfCheckBox cb || cb.Tag is not string key) return;
        bool on = cb.IsChecked == true;
        if (IsZoneVibeUsb)
        {
            if (key == "sidetone") Task.Run(() => LogitechHidTransport.SendZoneVibeDongleFeature(0x0500, 0x3, [(byte)(on ? 0x05 : 0xFF)], AppendLog));
            else if (key == "autoAnswer") Task.Run(() => LogitechHidTransport.SendZoneVibeDongleFeature(0x060F, 0x1, [(byte)(on ? 1 : 0)], AppendLog));
            else if (key == "batteryProtection") Task.Run(() => LogitechHidTransport.SendZoneVibeDongleFeature(0x0618, 0x1, [(byte)(on ? 1 : 0)], AppendLog));
        }
        else _engine?.SetSwitchFeature(key, on);
    }

    private void BtnAutoOff_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton btn || !int.TryParse(btn.Tag?.ToString(), out int mins)) return;
        foreach (var b in new[] { BtnOff0, BtnOff5, BtnOff15, BtnOff30, BtnOff60 }) SetSegment(b, b == btn);
        if (_activeModel.Family == ProtocolFamily.LogitechHid) LogitechHidTransport.SetG733InactiveMinutes(mins);
        else if (IsZoneVibeUsb) Task.Run(() => LogitechHidTransport.SendZoneVibeDongleFeature(0x0108, 0x1, [(byte)Compat.Clamp(mins, 0, 240)], AppendLog));
        else _engine?.SetAutoOffMinutes(mins);
    }

    private void SldG733Sidetone_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressEvents || ValG733Sidetone == null) return;
        int v = (int)e.NewValue; ValG733Sidetone.Text = $"{v}%";
        LogitechHidTransport.SetG733Sidetone(v);
    }

    private void ChkG733Lights_Click(object sender, RoutedEventArgs e) { if (!_suppressEvents) LogitechHidTransport.SetG733Lights(ChkG733Lights.IsChecked == true); }

    private void SetFindChannel(FindChannel ch)
    {
        _findChannel = ch;
        _findPlayer.SetChannel(ch);
        SetSegment(BtnFindL, ch == FindChannel.Left);
        SetSegment(BtnFindB, ch == FindChannel.Both);
        SetSegment(BtnFindR, ch == FindChannel.Right);
    }

    private void BtnFindL_Click(object sender, RoutedEventArgs e) => SetFindChannel(FindChannel.Left);
    private void BtnFindB_Click(object sender, RoutedEventArgs e) => SetFindChannel(FindChannel.Both);
    private void BtnFindR_Click(object sender, RoutedEventArgs e) => SetFindChannel(FindChannel.Right);

    private void BtnFindToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_findPlayer.IsPlaying)
        {
            _findPlayer.Stop();
            if (_activeModel.SupportsHardwareFind) _engine?.SetHardwareFind(false, _findChannel);
        }
        else
        {
            _findPlayer.Start(_findChannel);
            if (_activeModel.SupportsHardwareFind) _engine?.SetHardwareFind(true, _findChannel);
        }
    }

    private void BtnRename_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtRename.Text.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (IsZoneVibeUsb)
        {
            var bytes = Encoding.UTF8.GetBytes(name);
            if (bytes.Length > 31) bytes = Compat.Slice(bytes, 0, 31);
            var p = new byte[1 + bytes.Length]; p[0] = (byte)bytes.Length;
            Buffer.BlockCopy(bytes, 0, p, 1, bytes.Length);
            Task.Run(() => LogitechHidTransport.SendZoneVibeDongleFeature(0x0101, 0x1, p, AppendLog));
        }
        else _engine?.SetFirmwareRename(name);
        AppendLog($"Sent firmware rename: '{name}'");
        ShowToast(T($"Имя «{name}» отправлено в прошивку", $"Sent name '{name}' to firmware"));
    }

    private void BtnCopyLog_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtLog.Text)) return;
        System.Windows.Clipboard.SetText(TxtLog.Text);
        ShowToast(T("Журнал протокола скопирован", "Protocol log copied"));
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e) => TxtLog.Clear();

    private void AppendLog(string msg)
    {
        Dispatcher.InvokeAsync(() =>
        {
            TxtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
            TxtLog.ScrollToEnd();
        });
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowExit && _trayIcon != null && Opacity > 0)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _pollTimer.Stop();
        _autoConnectTimer.Stop();
        _findPlayer.Dispose();
        _bt.Dispose();
        if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
    }
}
