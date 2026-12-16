using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using HaDesktopWidget.Models;

namespace HaDesktopWidget.Services;

public static class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HaDesktopWidget");

    public static string ConfigPath => Path.Combine(ConfigDirectory, "config.json");

    public static WidgetConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var config = JsonSerializer.Deserialize<WidgetConfig>(json, JsonOptions);
                if (config != null)
                {
                    config.Entities ??= new List<EntityConfig>();
                    return config;
                }
            }
        }
        catch
        {
            // Fall back to defaults if config is corrupted
        }

        return CreateDefaultConfig();
    }

    public static void Save(WidgetConfig config)
    {
        Directory.CreateDirectory(ConfigDirectory);
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(ConfigPath, json);
    }

    private static WidgetConfig CreateDefaultConfig()
    {
        return new WidgetConfig
        {
            HaUrl = "http://homeassistant.local:8123",
            AccessToken = "",
            RefreshIntervalSeconds = 5,
            BackgroundOpacity = 0.72,
            AlwaysOnTop = false,
            LockPosition = false,
            WindowLeft = 80,
            WindowTop = 80,
            WindowWidth = 340,
            WindowHeight = 420,
            Entities = new List<EntityConfig>
            {
                new() { EntityId = "light.obyvak", CustomName = "Světlo obývák", Icon = "💡" },
                new() { EntityId = "sensor.teplota_obyvak", CustomName = "Teplota obývák", Icon = "🌡️" },
                new() { EntityId = "sensor.vlhkost_obyvak", CustomName = "Vlhkost", Icon = "💧" },
                new() { EntityId = "switch.kavovar", CustomName = "Kávovar", Icon = "☕" }
            }
        };
    }
}
