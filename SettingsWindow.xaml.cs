using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using HaDesktopWidget.Models;
using HaDesktopWidget.Services;

namespace HaDesktopWidget;

public partial class SettingsWindow : Window
{
    private readonly WidgetConfig _originalConfig;
    private readonly HomeAssistantService _haService;
    private List<HaState> _allFetchedStates = new();
    private string _activeCustomYamlPath;

    public WidgetConfig UpdatedConfig { get; private set; }

    public SettingsWindow(WidgetConfig currentConfig, HomeAssistantService haService)
    {
        InitializeComponent();
        _originalConfig = currentConfig;
        _haService = haService;
        UpdatedConfig = currentConfig;
        _activeCustomYamlPath = currentConfig.CustomDashboardYamlPath ?? "";

        UrlBox.Text = currentConfig.HaUrl;
        TokenBox.Text = currentConfig.AccessToken;
        OpacitySlider.Value = Math.Clamp(Math.Round(currentConfig.BackgroundOpacity * 100), 15, 100);
        OpacityValueText.Text = $"{(int)OpacitySlider.Value} %";
        IntervalBox.Text = currentConfig.RefreshIntervalSeconds.ToString();
        AlwaysOnTopCheck.IsChecked = currentConfig.AlwaysOnTop;
        LockPositionCheck.IsChecked = currentConfig.LockPosition;
        StartWithWindowsCheck.IsChecked = currentConfig.StartWithWindows;

        YamlEditorBox.Text = DashboardYamlService.LoadRawYaml(currentConfig);
        UpdateYamlPathDisplay();
    }

    private string GetCurrentYamlPath() => string.IsNullOrWhiteSpace(_activeCustomYamlPath)
        ? DashboardYamlService.DefaultDashboardYamlPath
        : _activeCustomYamlPath;

    private void UpdateYamlPathDisplay()
    {
        YamlPathText.Text = GetCurrentYamlPath();
        YamlPathText.ToolTip = GetCurrentYamlPath();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityValueText != null)
        {
            OpacityValueText.Text = $"{(int)Math.Round(OpacitySlider.Value)} %";
        }
    }

    private async void TestConnection_Click(object sender, RoutedEventArgs e)
    {
        TestStatusText.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        TestStatusText.Text = "Testuji...";
        var (ok, message) = await _haService.TestConnectionAsync(UrlBox.Text, TokenBox.Text);
        TestStatusText.Foreground = ok
            ? new SolidColorBrush(Color.FromRgb(74, 222, 128))
            : new SolidColorBrush(Color.FromRgb(248, 113, 113));
        TestStatusText.Text = message;
    }

    private async void FetchEntities_Click(object sender, RoutedEventArgs e)
    {
        FetchEntitiesBtn.IsEnabled = false;
        FetchStatusText.Text = "Načítám entity z Home Assistantu...";
        try
        {
            _allFetchedStates = (await _haService.GetAllStatesAsync(UrlBox.Text, TokenBox.Text))
                .OrderBy(s => s.EntityId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            ApplySearchFilter();
            FetchStatusText.Text = $"Načteno {_allFetchedStates.Count} entit. Dvojklikem vložíte do YAMLu.";
        }
        catch (Exception ex)
        {
            FetchStatusText.Text = $"Chyba: {ex.Message}";
        }
        finally
        {
            FetchEntitiesBtn.IsEnabled = true;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplySearchFilter();

    private void ApplySearchFilter()
    {
        var query = SearchBox.Text.Trim();
        IEnumerable<HaState> filtered = _allFetchedStates;
        if (!string.IsNullOrWhiteSpace(query))
        {
            filtered = filtered.Where(s =>
                s.EntityId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.FriendlyName.Contains(query, StringComparison.OrdinalIgnoreCase));
        }
        AvailableEntitiesList.ItemsSource = filtered.Take(200).ToList();
    }

    private void InsertSelectedEntityToYaml_Click(object sender, RoutedEventArgs e)
    {
        if (AvailableEntitiesList.SelectedItem is HaState state)
        {
            AppendEntitySnippet(state);
        }
    }

    private void AvailableEntitiesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AvailableEntitiesList.SelectedItem is HaState state)
        {
            AppendEntitySnippet(state);
        }
    }

    private void AppendEntitySnippet(HaState state)
    {
        var isClimate = HomeAssistantService.IsClimateEntity(state.EntityId);
        var icon = HomeAssistantService.GetDefaultIcon(state.EntityId);
        var snippet = $"\n  - type: {(isClimate ? "climate" : "entity")}\n" +
                      $"    entity: {state.EntityId}\n" +
                      $"    name: {state.FriendlyName}\n" +
                      $"    icon: {icon}\n";
        AppendYamlSnippet(snippet);
    }

    private void InsertTemplateSnippet_Click(object sender, RoutedEventArgs e)
    {
        const string snippet = """

  - type: template
    icon: 🏠
    title: Přehled domácnosti
    content: |
      Světla: {{ states.light | selectattr('state', 'eq', 'on') | list | count }} zapnuto
      Čas: {{ now().strftime('%H:%M') }}
    color: "{{ 'green' if states.light | selectattr('state', 'eq', 'on') | list | count > 0 else 'gray' }}"
""";
        AppendYamlSnippet(snippet);
    }

    private void InsertConditionalSnippet_Click(object sender, RoutedEventArgs e)
    {
        const string snippet = """

  - type: template
    icon: 🖨️
    title: 3D tiskárna
    color: cyan
    show_if: "{{ states('sensor.3d_tiskarna_stav') not in ['idle', 'off', 'unavailable', 'unknown', 'finish'] }}"
    content: |
      Stav: {{ states('sensor.3d_tiskarna_stav') }}
      Průběh: {{ states('sensor.3d_tiskarna_procenta') }} %
""";
        AppendYamlSnippet(snippet);
    }

    private void InsertClimateExpanderSnippet_Click(object sender, RoutedEventArgs e)
    {
        const string snippet = """

  - type: climate
    entity: climate.thermostat_master
    name: Hlavní termostat
    expander:
      title: Topení
      cards:
        - type: climate
          entity: climate.termostat_loznice
          name: Ložnice
        - type: climate
          entity: climate.termostat_obyvak
          name: Obývák
        - type: climate
          entity: climate.termostat_kuchyne
          name: Kuchyň
""";
        AppendYamlSnippet(snippet);
    }

    private void InsertGridSnippet_Click(object sender, RoutedEventArgs e)
    {
        const string snippet = """

  - type: grid
    columns: 2
    cards:
      - type: entity
        entity: sensor.teplota_obyvak
        name: Teplota
        icon: 🌡️
      - type: entity
        entity: sensor.vlhkost_obyvak
        name: Vlhkost
        icon: 💧
""";
        AppendYamlSnippet(snippet);
    }

    private void AppendYamlSnippet(string snippet)
    {
        var current = YamlEditorBox.Text;
        if (string.IsNullOrWhiteSpace(current))
        {
            current = "cards:\n";
        }
        else if (!current.EndsWith('\n'))
        {
            current += "\n";
        }

        YamlEditorBox.Text = current + snippet.TrimStart('\r', '\n');
        YamlEditorBox.CaretIndex = YamlEditorBox.Text.Length;
        YamlEditorBox.ScrollToEnd();
        YamlEditorBox.Focus();
    }

    private void ValidateYaml_Click(object sender, RoutedEventArgs e)
    {
        ValidateYamlAndReport();
    }

    private bool ValidateYamlAndReport()
    {
        if (DashboardYamlService.TryParse(YamlEditorBox.Text, out var parsed, out var error))
        {
            var count = parsed?.Cards.Count ?? 0;
            YamlValidationText.Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128));
            YamlValidationText.Text = $"✓ YAML je v pořádku ({count} hlavních karet).";
            return true;
        }
        else
        {
            YamlValidationText.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            YamlValidationText.Text = error ?? "Neplatný YAML.";
            return false;
        }
    }

    private void ChangeYamlPath_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Vyberte nové umístění pro dashboard.yaml",
            Filter = "YAML soubory (*.yaml;*.yml)|*.yaml;*.yml|Všechny soubory (*.*)|*.*",
            FileName = "dashboard.yaml",
            OverwritePrompt = false
        };

        var currentDir = Path.GetDirectoryName(GetCurrentYamlPath());
        if (!string.IsNullOrWhiteSpace(currentDir) && Directory.Exists(currentDir))
            dlg.InitialDirectory = currentDir;

        if (dlg.ShowDialog(this) == true)
        {
            _activeCustomYamlPath = dlg.FileName;
            if (File.Exists(_activeCustomYamlPath))
            {
                var answer = MessageBox.Show(
                    "Na vybrané cestě už soubor existuje.\n\nANO = načíst existující soubor do editoru\nNE = přepsat ho aktuálním obsahem z editoru při uložení",
                    "Existující soubor",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (answer == MessageBoxResult.Yes)
                {
                    YamlEditorBox.Text = File.ReadAllText(_activeCustomYamlPath, Encoding.UTF8);
                }
            }

            UpdateYamlPathDisplay();
            YamlValidationText.Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            YamlValidationText.Text = $"Nová cesta nastavena: {_activeCustomYamlPath} (klikněte na „Uložit a použít“).";
        }
    }

    private void ExportYaml_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Zálohovat dashboard.yaml",
            Filter = "YAML soubory (*.yaml;*.yml)|*.yaml;*.yml|Všechny soubory (*.*)|*.*",
            FileName = $"dashboard-zaloha-{DateTime.Now:yyyy-MM-dd}.yaml"
        };

        if (dlg.ShowDialog(this) == true)
        {
            File.WriteAllText(dlg.FileName, YamlEditorBox.Text, Encoding.UTF8);
            YamlValidationText.Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128));
            YamlValidationText.Text = $"✓ Záloha uložena do: {dlg.FileName}";
        }
    }

    private void ImportYaml_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Načíst dashboard ze zálohy (.yaml)",
            Filter = "YAML soubory (*.yaml;*.yml)|*.yaml;*.yml|Všechny soubory (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) == true)
        {
            YamlEditorBox.Text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
            ValidateYamlAndReport();
        }
    }

    private void OpenExternalYaml_Click(object sender, RoutedEventArgs e)
    {
        var tempCfg = new WidgetConfig { CustomDashboardYamlPath = _activeCustomYamlPath };
        if (ValidateYamlAndReport())
        {
            DashboardYamlService.SaveRawYaml(YamlEditorBox.Text, tempCfg);
        }
        else
        {
            DashboardYamlService.EnsureExists(tempCfg);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = DashboardYamlService.GetDashboardYamlPath(tempCfg),
            UseShellExecute = true
        });
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateYamlAndReport())
        {
            return;
        }

        if (!int.TryParse(IntervalBox.Text.Trim(), out var interval) || interval < 2)
        {
            interval = 5;
        }

        UpdatedConfig = new WidgetConfig
        {
            HaUrl = UrlBox.Text.Trim(),
            AccessToken = TokenBox.Text.Trim(),
            RefreshIntervalSeconds = Math.Clamp(interval, 2, 3600),
            BackgroundOpacity = Math.Clamp(OpacitySlider.Value / 100.0, 0.15, 1.0),
            AlwaysOnTop = AlwaysOnTopCheck.IsChecked == true,
            LockPosition = LockPositionCheck.IsChecked == true,
            StartWithWindows = StartWithWindowsCheck.IsChecked == true,
            WindowLeft = _originalConfig.WindowLeft,
            WindowTop = _originalConfig.WindowTop,
            WindowWidth = _originalConfig.WindowWidth,
            WindowHeight = _originalConfig.WindowHeight,
            CustomDashboardYamlPath = _activeCustomYamlPath,
            Entities = _originalConfig.Entities
        };

        DashboardYamlService.SaveRawYaml(YamlEditorBox.Text, UpdatedConfig);

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
