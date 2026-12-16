using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using HaDesktopWidget.Models;
using HaDesktopWidget.Services;
using HaDesktopWidget.ViewModels;

namespace HaDesktopWidget;

public partial class MainWindow : Window
{
    private WidgetConfig _config;
    private readonly HomeAssistantService _haService = new();
    private readonly DispatcherTimer _refreshTimer = new();
    private readonly DispatcherTimer _yamlReloadDebounce = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly ObservableCollection<EntityCardViewModel> _cards = new();
    private readonly ObservableCollection<EntityCardViewModel> _bottomCards = new();
    private readonly Dictionary<string, bool> _demoToggleStates = new()
    {
        ["light.obyvak"] = true,
        ["switch.kavovar"] = false
    };
    private readonly Dictionary<string, System.Threading.CancellationTokenSource> _tempDebounceTokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, System.Threading.CancellationTokenSource> _brightnessDebounceTokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, System.Threading.CancellationTokenSource> _colorTempDebounceTokens = new(StringComparer.OrdinalIgnoreCase);
    private TrayIconService? _trayIcon;
    private FileSystemWatcher? _yamlWatcher;
    private string? _yamlParseError;
    private bool _isRefreshing;
    private bool _isExiting;

    public MainWindow()
    {
        InitializeComponent();
        EntitiesList.ItemsSource = _cards;
        BottomCardsList.ItemsSource = _bottomCards;

        _config = ConfigService.Load();
        _config.StartWithWindows = StartupService.IsEnabled();
        DashboardYamlService.EnsureExists(_config);

        InitTrayIcon();
        ApplyConfigToWindow();
        LoadDashboardFromYaml();
        InitYamlWatcher();

        _refreshTimer.Tick += async (_, _) => await RefreshStatesAsync();
        ConfigureTimer();

        _yamlReloadDebounce.Tick += async (_, _) =>
        {
            _yamlReloadDebounce.Stop();
            LoadDashboardFromYaml();
            await RefreshStatesAsync();
        };

        Loaded += async (_, _) => await RefreshStatesAsync();
        Closing += (_, e) =>
        {
            SaveWindowBounds();
            if (!_isExiting)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _refreshTimer.Stop();
            _yamlReloadDebounce.Stop();
            _yamlWatcher?.Dispose();
            _trayIcon?.Dispose();
            _haService.Dispose();
        };
    }

    private void InitYamlWatcher()
    {
        try
        {
            _yamlWatcher?.Dispose();
            var yamlPath = DashboardYamlService.GetDashboardYamlPath(_config);
            var dir = Path.GetDirectoryName(yamlPath) ?? ConfigService.ConfigDirectory;
            var fileName = Path.GetFileName(yamlPath);
            Directory.CreateDirectory(dir);
            _yamlWatcher = new FileSystemWatcher(dir, fileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime
            };
            _yamlWatcher.Changed += (_, _) => Dispatcher.Invoke(() =>
            {
                _yamlReloadDebounce.Stop();
                _yamlReloadDebounce.Start();
            });
            _yamlWatcher.EnableRaisingEvents = true;
        }
        catch
        {
            // Non-fatal if watcher fails
        }
    }

    private void InitTrayIcon()
    {
        _trayIcon = new TrayIconService(
            onToggleVisibility: () => Dispatcher.Invoke(ToggleWindowVisibility),
            onRefresh: () => Dispatcher.Invoke(async () => await RefreshStatesAsync()),
            onOpenSettings: () => Dispatcher.Invoke(() =>
            {
                ShowAndActivate();
                OpenSettings();
            }),
            onToggleTopmost: () => Dispatcher.Invoke(() => ToggleTopmost_Click(this, new RoutedEventArgs())),
            onToggleAutostart: () => Dispatcher.Invoke(() => ToggleAutostart_Click(this, new RoutedEventArgs())),
            onExit: () => Dispatcher.Invoke(ExitApplication));
    }

    private void ToggleWindowVisibility()
    {
        if (IsVisible) Hide();
        else ShowAndActivate();
    }

    private void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        Close();
        Application.Current.Shutdown();
    }

    private void ApplyConfigToWindow()
    {
        Left = _config.WindowLeft;
        Top = _config.WindowTop;
        Width = Math.Max(MinWidth, _config.WindowWidth);
        Height = Math.Max(MinHeight, _config.WindowHeight);
        Topmost = _config.AlwaysOnTop;

        MenuAlwaysOnTop.IsChecked = _config.AlwaysOnTop;
        MenuLockPosition.IsChecked = _config.LockPosition;
        MenuAutostart.IsChecked = _config.StartWithWindows;
        PinButton.Opacity = _config.AlwaysOnTop ? 1.0 : 0.45;
        _trayIcon?.UpdateMenuStates(_config.AlwaysOnTop, _config.StartWithWindows);

        var alpha = (byte)Math.Clamp((int)Math.Round(_config.BackgroundOpacity * 255), 35, 255);
        RootBgBrush.Color = Color.FromArgb(alpha, 16, 22, 36);
    }

    private void SaveWindowBounds()
    {
        if (WindowState == WindowState.Normal)
        {
            _config.WindowLeft = Left;
            _config.WindowTop = Top;
            _config.WindowWidth = Width;
            _config.WindowHeight = Height;
            ConfigService.Save(_config);
        }
    }

    private void ConfigureTimer()
    {
        _refreshTimer.Stop();
        var seconds = Math.Clamp(_config.RefreshIntervalSeconds, 2, 3600);
        _refreshTimer.Interval = TimeSpan.FromSeconds(seconds);
        _refreshTimer.Start();
    }

    private void LoadDashboardFromYaml()
    {
        var expandedState = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        CollectExpandedState(_cards, expandedState);
        CollectExpandedState(_bottomCards, expandedState);

        try
        {
            var rawYaml = DashboardYamlService.LoadRawYaml(_config);
            if (!DashboardYamlService.TryParse(rawYaml, out var dashboard, out var error) || dashboard == null)
            {
                _yamlParseError = error ?? "Neplatný YAML.";
                ShowBanner(_yamlParseError, isError: true);
                return;
            }

            _yamlParseError = null;
            _cards.Clear();
            _bottomCards.Clear();
            int idx = 0;
            foreach (var cfg in dashboard.Cards)
            {
                var vm = BuildCardFromYaml(cfg, $"root_{idx++}", expandedState);
                if (string.Equals(cfg.Dock?.Trim(), "bottom", StringComparison.OrdinalIgnoreCase))
                {
                    _bottomCards.Add(vm);
                }
                else
                {
                    _cards.Add(vm);
                }
            }
        }
        catch (Exception ex)
        {
            _yamlParseError = $"Chyba načtení dashboard.yaml: {ex.Message}";
            ShowBanner(_yamlParseError, isError: true);
        }
    }

    private static void CollectExpandedState(IEnumerable<EntityCardViewModel> cards, Dictionary<string, bool> map)
    {
        foreach (var c in cards)
        {
            if (!string.IsNullOrEmpty(c.ExpandKey))
                map[c.ExpandKey] = c.IsExpanded;
            if (c.Children.Count > 0)
                CollectExpandedState(c.Children, map);
        }
    }

    private static EntityCardViewModel BuildCardFromYaml(YamlCardConfig cfg, string key, Dictionary<string, bool> expandedState)
    {
        var type = (cfg.Type ?? "").Trim().ToLowerInvariant();
        var entityId = (cfg.Entity ?? "").Trim();

        CardKind kind = type switch
        {
            "grid" or "horizontal-stack" => CardKind.Grid,
            "expander" or "custom:expander-card" => CardKind.Expander,
            "template" or "markdown" => CardKind.Template,
            "light" or "custom:mushroom-light-card" => CardKind.Light,
            "climate" or "custom:mushroom-climate-card" => CardKind.Climate,
            _ => HomeAssistantService.IsClimateEntity(entityId) ? CardKind.Climate : CardKind.Entity
        };

        var rawName = !string.IsNullOrWhiteSpace(cfg.Name) ? cfg.Name : cfg.Title;
        var hasExplicitName = !string.IsNullOrWhiteSpace(rawName);
        var defaultIcon = kind == CardKind.Template
            ? ""
            : string.IsNullOrWhiteSpace(entityId) ? "" : HomeAssistantService.GetDefaultIcon(entityId);

        var vm = new EntityCardViewModel
        {
            Kind = kind,
            EntityId = entityId,
            ExpandKey = $"{key}_{entityId}_{cfg.Title}",
            HasExplicitName = hasExplicitName,
            RawName = rawName,
            RawIcon = cfg.Icon,
            RawSecondary = cfg.Secondary,
            RawContent = cfg.Content,
            RawColor = cfg.Color,
            RawShowIf = cfg.ShowIf,
            RawExpanderTitle = cfg.Expander?.Title ?? cfg.Title,
            TapAction = cfg.TapAction,
            DisplayName = hasExplicitName ? rawName! : entityId,
            Icon = cfg.Icon != null ? cfg.Icon : defaultIcon,
            SecondaryText = cfg.Secondary ?? "",
            TemplateContent = cfg.Content ?? "",
            ExpanderTitle = cfg.Expander?.Title ?? cfg.Title ?? "Podrobnosti",
            GridColumns = type == "horizontal-stack" ? Math.Max(1, cfg.Cards?.Count ?? 2) : Math.Max(1, cfg.Columns),
            StateText = "…",
            IsInteractive = kind == CardKind.Template
                ? cfg.TapAction != null && !string.IsNullOrWhiteSpace(cfg.TapAction.Service)
                : kind == CardKind.Entity && (cfg.TapAction != null || HomeAssistantService.IsInteractiveDomain(entityId))
        };

        if (!string.IsNullOrWhiteSpace(cfg.Color) && !DashboardYamlService.ContainsTemplate(cfg.Color))
        {
            vm.ApplyColorString(cfg.Color);
        }

        if (!string.IsNullOrWhiteSpace(cfg.ShowIf))
        {
            if (DashboardYamlService.ContainsTemplate(cfg.ShowIf))
                vm.IsCardVisible = false; // Stay hidden until HA template evaluates to true
            else
                vm.ApplyShowIfResult(cfg.ShowIf);
        }

        // Populate children for Grid, Standalone Expander, or Attached Expander
        var childConfigs = kind is CardKind.Grid or CardKind.Expander
            ? cfg.Cards
            : cfg.Expander?.Cards;

        if (childConfigs is { Count: > 0 })
        {
            int cIdx = 0;
            foreach (var childCfg in childConfigs)
            {
                vm.Children.Add(BuildCardFromYaml(childCfg, $"{key}_c{cIdx++}", expandedState));
            }
            vm.NotifyChildrenChanged();
        }

        bool initialExpanded = kind == CardKind.Expander ? cfg.Expanded : (cfg.Expander?.Expanded ?? false);
        vm.IsExpanded = expandedState.TryGetValue(vm.ExpandKey, out var prev) ? prev : initialExpanded;

        return vm;
    }

    private async Task RefreshStatesAsync()
    {
        if (_isRefreshing) return;
        _isRefreshing = true;

        try
        {
            if (!string.IsNullOrEmpty(_yamlParseError))
            {
                ShowBanner(_yamlParseError, isError: true);
                return;
            }

            if (string.IsNullOrWhiteSpace(_config.AccessToken))
            {
                ApplyDemoStates();
                return;
            }

            if (_cards.Count == 0 && _bottomCards.Count == 0)
            {
                ShowBanner("dashboard.yaml neobsahuje žádné karty — klikněte na ⚙ a upravte YAML.", isError: false);
                StatusDot.Fill = new SolidColorBrush(Color.FromRgb(56, 189, 248));
                return;
            }

            var allStates = await _haService.GetAllStatesAsync(_config.HaUrl, _config.AccessToken);
            var lookup = allStates.ToDictionary(s => s.EntityId, StringComparer.OrdinalIgnoreCase);

            // 1) Update all entity & climate states recursively
            foreach (var card in _cards.Concat(_bottomCards))
            {
                UpdateCardStatesRecursive(card, lookup);
            }

            // 2) Collect and evaluate all HA Jinja2 templates in ONE batched /api/template call
            var templateJobs = new List<(string Template, Action<string> Apply)>();
            foreach (var card in _cards.Concat(_bottomCards))
            {
                CollectTemplateJobsRecursive(card, templateJobs);
            }

            if (templateJobs.Count > 0)
            {
                var templates = templateJobs.Select(j => j.Template).ToList();
                var rendered = await _haService.RenderTemplatesBatchAsync(_config.HaUrl, _config.AccessToken, templates);
                for (int i = 0; i < rendered.Count && i < templateJobs.Count; i++)
                {
                    templateJobs[i].Apply(rendered[i]);
                }
            }

            HideBanner();
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(74, 222, 128));
            StatusDot.ToolTip = $"Připojeno k {_config.HaUrl}";
            LastUpdatedText.Text = $"Aktualizováno {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            StatusDot.ToolTip = ex.Message;
            ShowBanner($"Nelze načíst data z HA: {ex.Message}", isError: true);
            LastUpdatedText.Text = $"Chyba připojení ({DateTime.Now:HH:mm:ss})";
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private static void UpdateCardStatesRecursive(EntityCardViewModel card, Dictionary<string, HaState> lookup)
    {
        if (card.Kind is CardKind.Entity or CardKind.Climate or CardKind.Light && !string.IsNullOrWhiteSpace(card.EntityId))
        {
            if (lookup.TryGetValue(card.EntityId, out var state))
            {
                if (!card.HasExplicitName)
                {
                    card.DisplayName = state.FriendlyName;
                }

                if (card.IsClimate)
                {
                    ApplyClimateStateToCard(card, state);
                }
                else if (card.IsLight)
                {
                    ApplyLightStateToCard(card, state);
                }
                else
                {
                    ApplyStateToCard(card, state.State, state.UnitOfMeasurement);
                }
            }
            else
            {
                card.StateText = "Nenalezeno";
                card.IsActive = false;
                card.IsUnavailable = true;
            }
        }

        foreach (var child in card.Children)
        {
            UpdateCardStatesRecursive(child, lookup);
        }
    }

    private static void CollectTemplateJobsRecursive(EntityCardViewModel card, List<(string Template, Action<string> Apply)> jobs)
    {
        if (DashboardYamlService.ContainsTemplate(card.RawName))
            jobs.Add((card.RawName!, val => card.DisplayName = val));

        if (DashboardYamlService.ContainsTemplate(card.RawIcon))
            jobs.Add((card.RawIcon!, val => card.Icon = val));

        if (DashboardYamlService.ContainsTemplate(card.RawSecondary))
            jobs.Add((card.RawSecondary!, val => card.SecondaryText = val));

        if (DashboardYamlService.ContainsTemplate(card.RawContent))
            jobs.Add((card.RawContent!, val => card.TemplateContent = val));

        if (DashboardYamlService.ContainsTemplate(card.RawColor))
            jobs.Add((card.RawColor!, val => card.ApplyColorString(val)));

        if (DashboardYamlService.ContainsTemplate(card.RawShowIf))
            jobs.Add((card.RawShowIf!, val => card.ApplyShowIfResult(val)));

        if (DashboardYamlService.ContainsTemplate(card.RawExpanderTitle))
            jobs.Add((card.RawExpanderTitle!, val => card.ExpanderTitle = val));

        foreach (var child in card.Children)
        {
            CollectTemplateJobsRecursive(child, jobs);
        }
    }

    private void ApplyDemoStates()
    {
        ShowBanner("Demo režim — klikněte zde nebo na ⚙ a zadejte URL + token z HA.", isError: false);
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(250, 204, 21));
        StatusDot.ToolTip = "Demo režim (není nastaven Access Token)";

        foreach (var card in _cards)
        {
            ApplyDemoRecursive(card);
        }

        LastUpdatedText.Text = "Demo data";
    }

    private void ApplyDemoRecursive(EntityCardViewModel card)
    {
        if (card.EntityId == "light.obyvak")
        {
            var on = _demoToggleStates.GetValueOrDefault(card.EntityId, true);
            ApplyStateToCard(card, on ? "on" : "off", "");
        }
        else if (card.EntityId == "sensor.teplota_obyvak")
        {
            ApplyStateToCard(card, "22.4", "°C");
        }
        else if (card.EntityId == "sensor.vlhkost_obyvak")
        {
            ApplyStateToCard(card, "46", "%");
        }
        else if (card.EntityId == "switch.kavovar")
        {
            var on = _demoToggleStates.GetValueOrDefault(card.EntityId, false);
            ApplyStateToCard(card, on ? "on" : "off", "");
        }
        else if (card.Kind == CardKind.Entity)
        {
            ApplyStateToCard(card, "ok", "");
        }

        foreach (var child in card.Children)
        {
            ApplyDemoRecursive(child);
        }
    }

    private static void ApplyStateToCard(EntityCardViewModel card, string rawState, string unit)
    {
        var lower = rawState.Trim().ToLowerInvariant();
        card.IsUnavailable = lower is "unavailable" or "unknown";
        card.IsActive = lower is "on" or "open" or "playing" or "home" or "heating" or "cooling";

        string formatted = lower switch
        {
            "on" => "Zapnuto",
            "off" => "Vypnuto",
            "home" => "Doma",
            "not_home" => "Mimo domov",
            "open" => "Otevřeno",
            "closed" => "Zavřeno",
            "playing" => "Přehrává",
            "paused" => "Pozastaveno",
            "idle" => "Nečinné",
            "locked" => "Zamčeno",
            "unlocked" => "Odemčeno",
            "unavailable" => "Nedostupné",
            "unknown" => "Neznámé",
            _ => string.IsNullOrWhiteSpace(unit) ? rawState : $"{rawState} {unit}"
        };

        card.StateText = formatted;
    }

    private static void ApplyClimateStateToCard(EntityCardViewModel card, HaState state)
    {
        card.HvacMode = state.State;
        card.HvacAction = state.GetAttributeString("hvac_action");
        card.CurrentTemp = state.GetAttributeDouble("current_temperature");
        card.TargetTemp = state.GetAttributeDouble("temperature")
            ?? state.GetAttributeDouble("target_temp_high")
            ?? state.GetAttributeDouble("target_temp_low");
        card.CurrentHumidity = state.GetAttributeDouble("current_humidity");

        var min = state.GetAttributeDouble("min_temp");
        var max = state.GetAttributeDouble("max_temp");
        var step = state.GetAttributeDouble("target_temp_step");
        if (min.HasValue) card.MinTemp = min.Value;
        if (max.HasValue) card.MaxTemp = max.Value;
        if (step.HasValue && step.Value > 0) card.TempStep = step.Value;

        var modes = state.GetAttributeStringList("hvac_modes");
        if (modes.Count > 0) card.HvacModes = modes;

        ApplyStateToCard(card, state.State, "");
    }

    private static void ApplyLightStateToCard(EntityCardViewModel card, HaState state)
    {
        ApplyStateToCard(card, state.State, "");

        card.LightColorMode = state.GetAttributeString("color_mode");

        var minK = state.GetAttributeDouble("min_color_temp_kelvin");
        var maxK = state.GetAttributeDouble("max_color_temp_kelvin");
        if (minK.HasValue && minK.Value > 0) card.MinColorTempKelvin = minK.Value;
        if (maxK.HasValue && maxK.Value > card.MinColorTempKelvin) card.MaxColorTempKelvin = maxK.Value;

        var brightness = state.GetAttributeDouble("brightness");
        card.SuppressBrightnessEvent = true;
        if (brightness.HasValue)
        {
            card.BrightnessPercent = Math.Clamp(Math.Round(brightness.Value / 255.0 * 100.0), 1, 100);
        }
        else if (!card.IsActive)
        {
            card.BrightnessPercent = 0;
        }
        card.SuppressBrightnessEvent = false;

        var kelvin = state.GetAttributeDouble("color_temp_kelvin");
        if (kelvin.HasValue && kelvin.Value > 0)
        {
            card.SuppressColorTempEvent = true;
            card.ColorTempKelvin = kelvin.Value;
            card.SuppressColorTempEvent = false;
        }

        var rgb = state.GetAttributeIntList("rgb_color");
        if (rgb.Count >= 3)
        {
            card.LightRgbColor = Color.FromRgb(
                (byte)Math.Clamp(rgb[0], 0, 255),
                (byte)Math.Clamp(rgb[1], 0, 255),
                (byte)Math.Clamp(rgb[2], 0, 255));
        }
        else if (!card.IsActive)
        {
            card.LightRgbColor = null;
        }
    }

    private async void LightColorTemp_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is not Slider { DataContext: EntityCardViewModel card }) return;
        if (card.SuppressColorTempEvent || !IsLoaded) return;
        if (string.IsNullOrWhiteSpace(_config.AccessToken)) return;

        var kelvin = Math.Clamp((int)Math.Round(e.NewValue), (int)card.MinColorTempKelvin, (int)card.MaxColorTempKelvin);
        card.IsActive = true;
        card.LightColorMode = "color_temp";

        if (_colorTempDebounceTokens.TryGetValue(card.EntityId, out var existingCts))
        {
            existingCts.Cancel();
            existingCts.Dispose();
        }

        var cts = new System.Threading.CancellationTokenSource();
        _colorTempDebounceTokens[card.EntityId] = cts;

        try
        {
            await Task.Delay(250, cts.Token);
            await _haService.SetLightColorTempKelvinAsync(_config.HaUrl, _config.AccessToken, card.EntityId, kelvin, cts.Token);
            await Task.Delay(350, cts.Token);
            await RefreshStatesAsync();
        }
        catch (TaskCanceledException) { }
        catch (Exception ex)
        {
            ShowBanner($"Nepodařilo se nastavit teplotu bílé pro {card.DisplayName}: {ex.Message}", isError: true);
        }
    }

    private async void LightToggle_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { DataContext: EntityCardViewModel card }) return;
        if (string.IsNullOrWhiteSpace(_config.AccessToken)) return;

        try
        {
            await _haService.ToggleEntityAsync(_config.HaUrl, _config.AccessToken, card.EntityId);
            await Task.Delay(350);
            await RefreshStatesAsync();
        }
        catch (Exception ex)
        {
            ShowBanner($"Nepodařilo se přepnout světlo {card.DisplayName}: {ex.Message}", isError: true);
        }
    }

    private async void LightBrightness_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is not Slider { DataContext: EntityCardViewModel card }) return;
        if (card.SuppressBrightnessEvent || !IsLoaded) return;
        if (string.IsNullOrWhiteSpace(_config.AccessToken)) return;

        var pct = Math.Clamp((int)Math.Round(e.NewValue), 1, 100);
        card.IsActive = true;

        if (_brightnessDebounceTokens.TryGetValue(card.EntityId, out var existingCts))
        {
            existingCts.Cancel();
            existingCts.Dispose();
        }

        var cts = new System.Threading.CancellationTokenSource();
        _brightnessDebounceTokens[card.EntityId] = cts;

        try
        {
            await Task.Delay(250, cts.Token);
            await _haService.SetLightBrightnessAsync(_config.HaUrl, _config.AccessToken, card.EntityId, pct, cts.Token);
            await Task.Delay(350, cts.Token);
            await RefreshStatesAsync();
        }
        catch (TaskCanceledException) { }
        catch (Exception ex)
        {
            ShowBanner($"Nepodařilo se nastavit jas pro {card.DisplayName}: {ex.Message}", isError: true);
        }
    }

    private async void LightColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { DataContext: EntityCardViewModel card, Tag: string tag }) return;

        if (tag.StartsWith("kelvin:", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(tag["kelvin:".Length..], out var kelvin))
        {
            var clampedK = Math.Clamp(kelvin, (int)card.MinColorTempKelvin, (int)card.MaxColorTempKelvin);
            card.IsActive = true;
            card.LightColorMode = "color_temp";
            card.SuppressColorTempEvent = true;
            card.ColorTempKelvin = clampedK;
            card.SuppressColorTempEvent = false;

            if (string.IsNullOrWhiteSpace(_config.AccessToken)) return;

            try
            {
                await _haService.SetLightColorTempKelvinAsync(_config.HaUrl, _config.AccessToken, card.EntityId, clampedK);
                await Task.Delay(350);
                await RefreshStatesAsync();
            }
            catch (Exception ex)
            {
                ShowBanner($"Nepodařilo se nastavit bílou pro {card.DisplayName}: {ex.Message}", isError: true);
            }
            return;
        }

        var rgbRaw = tag.StartsWith("rgb:", StringComparison.OrdinalIgnoreCase) ? tag["rgb:".Length..] : tag;
        var parts = rgbRaw.Split(',');
        if (parts.Length != 3 ||
            !int.TryParse(parts[0], out var r) ||
            !int.TryParse(parts[1], out var g) ||
            !int.TryParse(parts[2], out var b))
            return;

        card.IsActive = true;
        card.LightColorMode = "rgb";
        card.LightRgbColor = Color.FromRgb((byte)r, (byte)g, (byte)b);

        if (string.IsNullOrWhiteSpace(_config.AccessToken)) return;

        try
        {
            await _haService.SetLightRgbColorAsync(_config.HaUrl, _config.AccessToken, card.EntityId, r, g, b);
            await Task.Delay(350);
            await RefreshStatesAsync();
        }
        catch (Exception ex)
        {
            ShowBanner($"Nepodařilo se nastavit barvu pro {card.DisplayName}: {ex.Message}", isError: true);
        }
    }

    private void ExpanderToggle_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { DataContext: EntityCardViewModel card })
        {
            card.IsExpanded = !card.IsExpanded;
        }
    }

    private async void ClimateTempUp_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { DataContext: EntityCardViewModel card })
            await AdjustClimateTemperatureAsync(card, +card.TempStep);
    }

    private async void ClimateTempDown_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { DataContext: EntityCardViewModel card })
            await AdjustClimateTemperatureAsync(card, -card.TempStep);
    }

    private async Task AdjustClimateTemperatureAsync(EntityCardViewModel card, double delta)
    {
        var currentTarget = card.TargetTemp ?? card.CurrentTemp ?? 21.0;
        var nextTarget = Math.Clamp(Math.Round(currentTarget + delta, 1), card.MinTemp, card.MaxTemp);
        card.TargetTemp = nextTarget;

        if (string.IsNullOrWhiteSpace(_config.AccessToken)) return;

        if (_tempDebounceTokens.TryGetValue(card.EntityId, out var existingCts))
        {
            existingCts.Cancel();
            existingCts.Dispose();
        }

        var cts = new System.Threading.CancellationTokenSource();
        _tempDebounceTokens[card.EntityId] = cts;

        try
        {
            await Task.Delay(350, cts.Token);
            await _haService.SetClimateTemperatureAsync(_config.HaUrl, _config.AccessToken, card.EntityId, nextTarget, cts.Token);
            await Task.Delay(350, cts.Token);
            await RefreshStatesAsync();
        }
        catch (TaskCanceledException) { }
        catch (Exception ex)
        {
            ShowBanner($"Nepodařilo se nastavit teplotu pro {card.DisplayName}: {ex.Message}", isError: true);
        }
    }

    private async void ClimateMode_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { DataContext: EntityCardViewModel card }) return;

        var modes = card.HvacModes.Count > 0 ? card.HvacModes : new List<string> { "heat", "off" };
        var currentIdx = modes.FindIndex(m => m.Equals(card.HvacMode, StringComparison.OrdinalIgnoreCase));
        var nextMode = modes[(currentIdx + 1) % modes.Count];
        card.HvacMode = nextMode;

        if (string.IsNullOrWhiteSpace(_config.AccessToken))
        {
            card.HvacAction = nextMode == "heat" ? "heating" : nextMode == "cool" ? "cooling" : "off";
            return;
        }

        try
        {
            await _haService.SetClimateHvacModeAsync(_config.HaUrl, _config.AccessToken, card.EntityId, nextMode);
            await Task.Delay(350);
            await RefreshStatesAsync();
        }
        catch (Exception ex)
        {
            ShowBanner($"Nepodařilo se přepnout režim pro {card.DisplayName}: {ex.Message}", isError: true);
        }
    }

    private void ShowBanner(string text, bool isError)
    {
        BannerText.Text = text;
        BannerBorder.Visibility = Visibility.Visible;
        if (isError)
        {
            BannerBorder.Background = new SolidColorBrush(Color.FromArgb(65, 239, 68, 68));
            BannerBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(130, 239, 68, 68));
            BannerText.Foreground = new SolidColorBrush(Color.FromRgb(254, 226, 226));
        }
        else
        {
            BannerBorder.Background = new SolidColorBrush(Color.FromArgb(50, 245, 158, 11));
            BannerBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(110, 245, 158, 11));
            BannerText.Foreground = new SolidColorBrush(Color.FromRgb(254, 243, 199));
        }
    }

    private void HideBanner() => BannerBorder.Visibility = Visibility.Collapsed;

    private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_config.LockPosition && e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private async void EntityCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: EntityCardViewModel card }) return;
        if (!card.IsInteractive) return;

        e.Handled = true;

        if (string.IsNullOrWhiteSpace(_config.AccessToken))
        {
            if (!string.IsNullOrWhiteSpace(card.EntityId))
            {
                _demoToggleStates[card.EntityId] = !_demoToggleStates.GetValueOrDefault(card.EntityId, false);
                ApplyDemoStates();
            }
            return;
        }

        try
        {
            if (card.TapAction != null && !string.IsNullOrWhiteSpace(card.TapAction.Service))
            {
                var targetEntity = !string.IsNullOrWhiteSpace(card.TapAction.EntityId) ? card.TapAction.EntityId : card.EntityId;
                await _haService.CallServiceAsync(_config.HaUrl, _config.AccessToken, card.TapAction.Service, targetEntity, card.TapAction.Data);
            }
            else if (!string.IsNullOrWhiteSpace(card.EntityId))
            {
                await _haService.ToggleEntityAsync(_config.HaUrl, _config.AccessToken, card.EntityId);
            }

            await Task.Delay(350);
            await RefreshStatesAsync();
        }
        catch (Exception ex)
        {
            ShowBanner($"Akce pro {card.DisplayName} selhala: {ex.Message}", isError: true);
        }
    }

    private void BannerBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenSettings();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshStatesAsync();

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void OpenYamlExternal_Click(object sender, RoutedEventArgs e)
    {
        DashboardYamlService.EnsureExists(_config);
        Process.Start(new ProcessStartInfo
        {
            FileName = DashboardYamlService.GetDashboardYamlPath(_config),
            UseShellExecute = true
        });
    }

    private async void OpenSettings()
    {
        SaveWindowBounds();
        var settings = new SettingsWindow(_config, _haService) { Owner = this };
        if (settings.ShowDialog() == true)
        {
            _config = settings.UpdatedConfig;
            StartupService.SetEnabled(_config.StartWithWindows);
            ConfigService.Save(_config);
            ApplyConfigToWindow();
            InitYamlWatcher();
            LoadDashboardFromYaml();
            ConfigureTimer();
            await RefreshStatesAsync();
        }
    }

    private void ToggleTopmost_Click(object sender, RoutedEventArgs e)
    {
        _config.AlwaysOnTop = !_config.AlwaysOnTop;
        ApplyConfigToWindow();
        ConfigService.Save(_config);
    }

    private void ToggleLock_Click(object sender, RoutedEventArgs e)
    {
        _config.LockPosition = !_config.LockPosition;
        ApplyConfigToWindow();
        ConfigService.Save(_config);
    }

    private void ToggleAutostart_Click(object sender, RoutedEventArgs e)
    {
        _config.StartWithWindows = !_config.StartWithWindows;
        StartupService.SetEnabled(_config.StartWithWindows);
        ApplyConfigToWindow();
        ConfigService.Save(_config);
    }

    private void HideToTray_Click(object sender, RoutedEventArgs e) => Hide();

    private void Exit_Click(object sender, RoutedEventArgs e) => ExitApplication();
}
