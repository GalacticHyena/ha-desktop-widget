using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using HaDesktopWidget.Models;

namespace HaDesktopWidget.ViewModels;

public enum CardKind
{
    Entity,
    Climate,
    Light,
    Template,
    Grid,
    Expander
}

public class EntityCardViewModel : INotifyPropertyChanged
{
    private CardKind _kind = CardKind.Entity;
    private string _displayName = "";
    private string _secondaryText = "";
    private string _templateContent = "";
    private string _stateText = "—";
    private string _icon = "🔹";
    private bool _isActive;
    private bool _isUnavailable;
    private bool _isInteractive;
    private int _gridColumns = 2;
    private Color? _customColor;
    private bool _isCardVisible = true;

    // Raw YAML template sources
    public string? RawName { get; set; }
    public string? RawIcon { get; set; }
    public string? RawSecondary { get; set; }
    public string? RawContent { get; set; }
    public string? RawColor { get; set; }
    public string? RawShowIf { get; set; }
    public string? RawExpanderTitle { get; set; }
    public YamlTapAction? TapAction { get; set; }
    public bool HasExplicitName { get; set; }

    // Expander / child entities (also used as items for Grid & Standalone Expander)
    private string _expanderTitle = "";
    private bool _isExpanded;
    public ObservableCollection<EntityCardViewModel> Children { get; } = new();

    // Climate-specific fields
    private double? _currentTemp;
    private double? _targetTemp;
    private double? _currentHumidity;
    private double _minTemp = 7;
    private double _maxTemp = 30;
    private double _tempStep = 0.5;
    private string _hvacMode = "off";
    private string _hvacAction = "";
    private List<string> _hvacModes = new();

    // Light-specific fields (RGB + brightness + color_temp_kelvin)
    private double _brightnessPercent;
    private double _colorTempKelvin = 4000;
    private double _minColorTempKelvin = 2700;
    private double _maxColorTempKelvin = 6500;
    private string _lightColorMode = "";
    private Color? _lightRgbColor;
    public bool SuppressBrightnessEvent { get; set; }
    public bool SuppressColorTempEvent { get; set; }

    public string EntityId { get; set; } = "";
    public string ExpandKey { get; set; } = "";

    public CardKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsClimate));
            OnPropertyChanged(nameof(IsLight));
            OnPropertyChanged(nameof(StandardVisibility));
            OnPropertyChanged(nameof(ClimateVisibility));
            OnPropertyChanged(nameof(LightVisibility));
            OnPropertyChanged(nameof(TemplateVisibility));
            OnPropertyChanged(nameof(GridVisibility));
            OnPropertyChanged(nameof(StandaloneExpanderVisibility));
            OnPropertyChanged(nameof(NormalCardVisibility));
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
        }
    }

    public bool IsClimate => Kind == CardKind.Climate;
    public bool IsLight => Kind == CardKind.Light;

    public bool IsCardVisible
    {
        get => _isCardVisible;
        set
        {
            _isCardVisible = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardVisibility));
        }
    }

    public Visibility CardVisibility => IsCardVisible ? Visibility.Visible : Visibility.Collapsed;

    public void ApplyShowIfResult(string? rendered)
    {
        var s = (rendered ?? "").Trim().ToLowerInvariant();
        IsCardVisible = s is not ("" or "false" or "0" or "no" or "off" or "none" or "null");
    }

    public Visibility NormalCardVisibility => Kind != CardKind.Grid ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GridVisibility => Kind == CardKind.Grid ? Visibility.Visible : Visibility.Collapsed;
    public Visibility StandardVisibility => Kind == CardKind.Entity ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ClimateVisibility => Kind == CardKind.Climate ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LightVisibility => Kind == CardKind.Light ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TemplateVisibility => Kind == CardKind.Template ? Visibility.Visible : Visibility.Collapsed;
    public Visibility StandaloneExpanderVisibility => Kind == CardKind.Expander ? Visibility.Visible : Visibility.Collapsed;

    public int GridColumns
    {
        get => _gridColumns;
        set { _gridColumns = Math.Clamp(value, 1, 6); OnPropertyChanged(); }
    }

    public bool HasChildren => Children.Count > 0;
    public Visibility AttachedExpanderVisibility => Kind is CardKind.Entity or CardKind.Climate or CardKind.Template && HasChildren
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility ChildrenVisibility => HasChildren && IsExpanded ? Visibility.Visible : Visibility.Collapsed;

    public string ExpanderTitle
    {
        get => _expanderTitle;
        set
        {
            _expanderTitle = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExpanderButtonText));
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            _isExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ChildrenVisibility));
            OnPropertyChanged(nameof(ExpanderButtonText));
        }
    }

    public string ExpanderButtonText
    {
        get
        {
            var arrow = IsExpanded ? "▴" : "▾";
            var label = string.IsNullOrWhiteSpace(ExpanderTitle) ? "Podrobnosti" : ExpanderTitle;
            return $"{arrow}  {label} ({Children.Count})";
        }
    }

    public void NotifyChildrenChanged()
    {
        OnPropertyChanged(nameof(HasChildren));
        OnPropertyChanged(nameof(AttachedExpanderVisibility));
        OnPropertyChanged(nameof(ChildrenVisibility));
        OnPropertyChanged(nameof(ExpanderButtonText));
    }

    public string DisplayName
    {
        get => _displayName;
        set
        {
            _displayName = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TemplateTitleVisibility));
        }
    }

    public Visibility TemplateTitleVisibility => string.IsNullOrWhiteSpace(DisplayName) ? Visibility.Collapsed : Visibility.Visible;

    public string SecondaryText
    {
        get => _secondaryText;
        set
        {
            _secondaryText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SecondaryVisibility));
        }
    }

    public Visibility SecondaryVisibility => string.IsNullOrWhiteSpace(SecondaryText) ? Visibility.Collapsed : Visibility.Visible;

    public string TemplateContent
    {
        get => _templateContent;
        set { _templateContent = value; OnPropertyChanged(); }
    }

    public string StateText
    {
        get => _stateText;
        set { _stateText = value; OnPropertyChanged(); }
    }

    public string Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IconVisibility));
        }
    }

    public Visibility IconVisibility => string.IsNullOrWhiteSpace(Icon) ? Visibility.Collapsed : Visibility.Visible;

    public Color? CustomColor
    {
        get => _customColor;
        set
        {
            _customColor = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
            OnPropertyChanged(nameof(StateBrush));
            OnPropertyChanged(nameof(TemplateAccentBrush));
        }
    }

    public void ApplyColorString(string? colorStr)
    {
        if (string.IsNullOrWhiteSpace(colorStr))
        {
            CustomColor = null;
            return;
        }

        var s = colorStr.Trim().ToLowerInvariant();
        Color? parsed = s switch
        {
            "green" => Color.FromRgb(74, 222, 128),
            "red" => Color.FromRgb(248, 113, 113),
            "orange" => Color.FromRgb(251, 146, 60),
            "amber" or "yellow" => Color.FromRgb(250, 204, 21),
            "blue" or "cyan" => Color.FromRgb(56, 189, 248),
            "purple" or "violet" => Color.FromRgb(192, 132, 252),
            "pink" => Color.FromRgb(244, 114, 182),
            "gray" or "grey" => Color.FromRgb(148, 163, 184),
            "white" => Color.FromRgb(248, 250, 252),
            _ => TryParseHexColor(colorStr.Trim())
        };
        CustomColor = parsed;
    }

    private static Color? TryParseHexColor(string input)
    {
        try
        {
            var obj = ColorConverter.ConvertFromString(input);
            if (obj is Color c) return c;
        }
        catch { }
        return null;
    }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
            OnPropertyChanged(nameof(StateBrush));
            OnPropertyChanged(nameof(LightBadgeText));
            OnPropertyChanged(nameof(LightSubtitleText));
            OnPropertyChanged(nameof(LightAccentBrush));
        }
    }

    public double BrightnessPercent
    {
        get => _brightnessPercent;
        set
        {
            _brightnessPercent = Math.Clamp(value, 0, 100);
            OnPropertyChanged();
            OnPropertyChanged(nameof(BrightnessText));
            OnPropertyChanged(nameof(LightSubtitleText));
        }
    }

    public double ColorTempKelvin
    {
        get => _colorTempKelvin;
        set
        {
            _colorTempKelvin = Math.Clamp(value, MinColorTempKelvin, MaxColorTempKelvin);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ColorTempText));
            OnPropertyChanged(nameof(LightSubtitleText));
            OnPropertyChanged(nameof(LightAccentBrush));
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
        }
    }

    public double MinColorTempKelvin
    {
        get => _minColorTempKelvin;
        set { _minColorTempKelvin = value > 0 ? value : 2700; OnPropertyChanged(); }
    }

    public double MaxColorTempKelvin
    {
        get => _maxColorTempKelvin;
        set { _maxColorTempKelvin = value > _minColorTempKelvin ? value : 6500; OnPropertyChanged(); }
    }

    public string LightColorMode
    {
        get => _lightColorMode;
        set
        {
            _lightColorMode = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(LightSubtitleText));
            OnPropertyChanged(nameof(LightAccentBrush));
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
        }
    }

    public Color? LightRgbColor
    {
        get => _lightRgbColor;
        set
        {
            _lightRgbColor = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LightAccentBrush));
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
        }
    }

    public string BrightnessText => $"{(int)Math.Round(BrightnessPercent)} %";
    public string ColorTempText => $"{(int)Math.Round(ColorTempKelvin)} K";
    public string LightBadgeText => IsActive ? "💡 Zapnuto" : "Vypnuto";
    public string LightSubtitleText
    {
        get
        {
            if (!IsActive) return "Vypnuto";
            if (string.Equals(LightColorMode, "color_temp", StringComparison.OrdinalIgnoreCase))
                return $"Jas {(int)Math.Round(BrightnessPercent)} % · {(int)Math.Round(ColorTempKelvin)} K";
            return $"Jas {(int)Math.Round(BrightnessPercent)} %";
        }
    }

    private Color GetEffectiveLightColor()
    {
        if (string.Equals(LightColorMode, "color_temp", StringComparison.OrdinalIgnoreCase))
        {
            double t = MaxColorTempKelvin > MinColorTempKelvin
                ? Math.Clamp((ColorTempKelvin - MinColorTempKelvin) / (MaxColorTempKelvin - MinColorTempKelvin), 0, 1)
                : 0.5;
            // Warm 2700K (#FFD08A) -> Cool 6500K (#D8F0FF)
            byte r = (byte)Math.Round(255 + (216 - 255) * t);
            byte g = (byte)Math.Round(208 + (240 - 208) * t);
            byte b = (byte)Math.Round(138 + (255 - 138) * t);
            return Color.FromRgb(r, g, b);
        }
        return LightRgbColor ?? Color.FromRgb(250, 204, 21);
    }

    public Brush LightAccentBrush
    {
        get
        {
            if (!IsActive) return new SolidColorBrush(Color.FromRgb(148, 163, 184));
            return new SolidColorBrush(GetEffectiveLightColor());
        }
    }

    public bool IsUnavailable
    {
        get => _isUnavailable;
        set
        {
            _isUnavailable = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StateBrush));
        }
    }

    public bool IsInteractive
    {
        get => _isInteractive;
        set
        {
            _isInteractive = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TooltipText));
        }
    }

    public double? CurrentTemp
    {
        get => _currentTemp;
        set
        {
            _currentTemp = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ClimateSubtitleText));
        }
    }

    public double? CurrentHumidity
    {
        get => _currentHumidity;
        set
        {
            _currentHumidity = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ClimateSubtitleText));
        }
    }

    public double? TargetTemp
    {
        get => _targetTemp;
        set
        {
            _targetTemp = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TargetTempText));
            OnPropertyChanged(nameof(TempRangeProgress));
        }
    }

    public double MinTemp
    {
        get => _minTemp;
        set { _minTemp = value; OnPropertyChanged(); OnPropertyChanged(nameof(TempRangeProgress)); }
    }

    public double MaxTemp
    {
        get => _maxTemp;
        set { _maxTemp = value; OnPropertyChanged(); OnPropertyChanged(nameof(TempRangeProgress)); }
    }

    public double TempStep
    {
        get => _tempStep;
        set { _tempStep = value > 0 ? value : 0.5; OnPropertyChanged(); }
    }

    public string HvacMode
    {
        get => _hvacMode;
        set
        {
            _hvacMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HvacBadgeText));
            OnPropertyChanged(nameof(ClimateAccentBrush));
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
        }
    }

    public string HvacAction
    {
        get => _hvacAction;
        set
        {
            _hvacAction = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HvacBadgeText));
            OnPropertyChanged(nameof(ClimateAccentBrush));
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
        }
    }

    public List<string> HvacModes
    {
        get => _hvacModes;
        set { _hvacModes = value ?? new List<string>(); OnPropertyChanged(); }
    }

    public string TargetTempText => TargetTemp.HasValue
        ? $"{TargetTemp.Value.ToString("0.0", CultureInfo.InvariantCulture)} °C"
        : "— °C";

    public string ClimateSubtitleText
    {
        get
        {
            var parts = new List<string>();
            if (CurrentTemp.HasValue)
                parts.Add($"Aktuálně {CurrentTemp.Value.ToString("0.0", CultureInfo.InvariantCulture)} °C");
            if (CurrentHumidity.HasValue)
                parts.Add($"💧 {CurrentHumidity.Value.ToString("0", CultureInfo.InvariantCulture)} %");
            if (!string.IsNullOrWhiteSpace(SecondaryText))
                parts.Add(SecondaryText);
            return parts.Count > 0 ? string.Join("  ·  ", parts) : EntityId;
        }
    }

    public double TempRangeProgress
    {
        get
        {
            if (!TargetTemp.HasValue || MaxTemp <= MinTemp) return 0;
            return Math.Clamp((TargetTemp.Value - MinTemp) / (MaxTemp - MinTemp) * 100.0, 0, 100);
        }
    }

    public string HvacBadgeText
    {
        get
        {
            var action = HvacAction.ToLowerInvariant();
            if (action == "heating") return "🔥 Topí";
            if (action == "cooling") return "❄️ Chladí";

            return HvacMode.ToLowerInvariant() switch
            {
                "heat" => "Topení",
                "cool" => "Chlazení",
                "heat_cool" => "Auto",
                "auto" => "Automat",
                "dry" => "Odvlhčování",
                "fan_only" => "Ventilátor",
                "off" => "Vypnuto",
                _ => StateText
            };
        }
    }

    public Brush ClimateAccentBrush
    {
        get
        {
            var action = HvacAction.ToLowerInvariant();
            var mode = HvacMode.ToLowerInvariant();
            if (action == "heating" || mode == "heat")
                return new SolidColorBrush(Color.FromRgb(251, 146, 60));
            if (action == "cooling" || mode == "cool")
                return new SolidColorBrush(Color.FromRgb(56, 189, 248));
            if (mode == "auto" || mode == "heat_cool")
                return new SolidColorBrush(Color.FromRgb(74, 222, 128));
            return new SolidColorBrush(Color.FromRgb(148, 163, 184));
        }
    }

    public Brush TemplateAccentBrush => CustomColor.HasValue
        ? new SolidColorBrush(CustomColor.Value)
        : new SolidColorBrush(Color.FromRgb(248, 250, 252));

    public string TooltipText => Kind switch
    {
        CardKind.Climate => $"{EntityId}\nKliknutím na režim ho přepnete, + / − mění cílovou teplotu",
        CardKind.Template => TapAction != null ? "Kliknutím spustíte akci" : "HA Template karta",
        CardKind.Expander => "Kliknutím rozbalíte/sbalíte",
        _ => IsInteractive ? $"{EntityId}\nKliknutím přepnete stav" : EntityId
    };

    public Brush CardBackground
    {
        get
        {
            if (CustomColor.HasValue)
            {
                var c = CustomColor.Value;
                return new SolidColorBrush(Color.FromArgb(46, c.R, c.G, c.B));
            }

            if (IsLight)
            {
                if (IsActive)
                {
                    var c = GetEffectiveLightColor();
                    return new SolidColorBrush(Color.FromArgb(52, c.R, c.G, c.B));
                }
                return new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            }

            if (IsClimate)
            {
                var action = HvacAction.ToLowerInvariant();
                if (action == "heating")
                    return new SolidColorBrush(Color.FromArgb(54, 249, 115, 22));
                if (action == "cooling")
                    return new SolidColorBrush(Color.FromArgb(54, 56, 189, 248));
                return new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
            }

            return IsActive
                ? new SolidColorBrush(Color.FromArgb(62, 56, 189, 248))
                : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
        }
    }

    public Brush CardBorder
    {
        get
        {
            if (CustomColor.HasValue)
            {
                var c = CustomColor.Value;
                return new SolidColorBrush(Color.FromArgb(145, c.R, c.G, c.B));
            }

            if (IsLight)
            {
                if (IsActive)
                {
                    var c = GetEffectiveLightColor();
                    return new SolidColorBrush(Color.FromArgb(155, c.R, c.G, c.B));
                }
                return new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            }

            if (IsClimate)
            {
                var action = HvacAction.ToLowerInvariant();
                if (action == "heating")
                    return new SolidColorBrush(Color.FromArgb(145, 251, 146, 60));
                if (action == "cooling")
                    return new SolidColorBrush(Color.FromArgb(145, 56, 189, 248));
                return new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
            }

            return IsActive
                ? new SolidColorBrush(Color.FromArgb(140, 56, 189, 248))
                : new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
        }
    }

    public Brush StateBrush
    {
        get
        {
            if (CustomColor.HasValue) return new SolidColorBrush(CustomColor.Value);
            if (IsUnavailable) return new SolidColorBrush(Color.FromRgb(248, 113, 113));
            if (IsActive) return new SolidColorBrush(Color.FromRgb(125, 211, 252));
            return new SolidColorBrush(Color.FromRgb(203, 213, 225));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
