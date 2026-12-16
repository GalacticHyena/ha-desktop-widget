using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HaDesktopWidget.Models;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace HaDesktopWidget.Services;

public static class DashboardYamlService
{
    public static string DefaultDashboardYamlPath => Path.Combine(ConfigService.ConfigDirectory, "dashboard.yaml");

    public static string GetDashboardYamlPath(WidgetConfig? config)
    {
        if (config != null && !string.IsNullOrWhiteSpace(config.CustomDashboardYamlPath))
        {
            return config.CustomDashboardYamlPath.Trim();
        }
        return DefaultDashboardYamlPath;
    }

    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    public static void EnsureExists(WidgetConfig config)
    {
        var path = GetDashboardYamlPath(config);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        if (File.Exists(path)) return;

        // If switching to a custom path and default file exists, copy it over so user doesn't lose anything
        if (!string.Equals(path, DefaultDashboardYamlPath, StringComparison.OrdinalIgnoreCase) &&
            File.Exists(DefaultDashboardYamlPath))
        {
            File.Copy(DefaultDashboardYamlPath, path);
            return;
        }

        var yaml = GenerateInitialYaml(config);
        File.WriteAllText(path, yaml, Encoding.UTF8);
    }

    public static string LoadRawYaml(WidgetConfig config)
    {
        EnsureExists(config);
        return File.ReadAllText(GetDashboardYamlPath(config), Encoding.UTF8);
    }

    public static void SaveRawYaml(string yaml, WidgetConfig? config = null)
    {
        var path = GetDashboardYamlPath(config);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, yaml, Encoding.UTF8);
    }

    public static bool TryParse(string yaml, out DashboardYaml? dashboard, out string? error)
    {
        dashboard = null;
        error = null;

        if (string.IsNullOrWhiteSpace(yaml))
        {
            dashboard = new DashboardYaml();
            return true;
        }

        try
        {
            var parsed = Deserializer.Deserialize<DashboardYaml>(yaml);
            dashboard = parsed ?? new DashboardYaml();
            dashboard.Cards ??= new List<YamlCardConfig>();
            return true;
        }
        catch (YamlException yex)
        {
            error = $"Chyba YAML (řádek {yex.Start.Line}, sloupec {yex.Start.Column}): {yex.InnerException?.Message ?? yex.Message}";
            return false;
        }
        catch (Exception ex)
        {
            error = $"Chyba při čtení YAML: {ex.Message}";
            return false;
        }
    }

    public static bool ContainsTemplate(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        return text.Contains("{{", StringComparison.Ordinal) || text.Contains("{%", StringComparison.Ordinal);
    }

    private static string GenerateInitialYaml(WidgetConfig config)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Home Assistant Desktop Widget — dashboard.yaml");
        sb.AppendLine("# Podporované typy karet: entity, climate, template, grid, expander");
        sb.AppendLine("# V polích name, icon, secondary, content a color lze použít pravé HA šablony {{ ... }} a {% ... %}");
        sb.AppendLine();
        sb.AppendLine("cards:");

        if (config.Entities is { Count: > 0 })
        {
            foreach (var e in config.Entities)
            {
                var isClimate = HomeAssistantService.IsClimateEntity(e.EntityId);
                sb.AppendLine($"  - type: {(isClimate ? "climate" : "entity")}");
                sb.AppendLine($"    entity: {e.EntityId}");
                if (!string.IsNullOrWhiteSpace(e.CustomName))
                    sb.AppendLine($"    name: {EscapeYamlScalar(e.CustomName)}");
                if (!string.IsNullOrWhiteSpace(e.Icon))
                    sb.AppendLine($"    icon: {EscapeYamlScalar(e.Icon)}");

                if (e.Children is { Count: > 0 })
                {
                    sb.AppendLine("    expander:");
                    sb.AppendLine($"      title: {EscapeYamlScalar(string.IsNullOrWhiteSpace(e.ExpanderTitle) ? "Topení" : e.ExpanderTitle)}");
                    sb.AppendLine("      cards:");
                    foreach (var c in e.Children)
                    {
                        var childClimate = HomeAssistantService.IsClimateEntity(c.EntityId);
                        sb.AppendLine($"        - type: {(childClimate ? "climate" : "entity")}");
                        sb.AppendLine($"          entity: {c.EntityId}");
                        if (!string.IsNullOrWhiteSpace(c.CustomName))
                            sb.AppendLine($"          name: {EscapeYamlScalar(c.CustomName)}");
                        if (!string.IsNullOrWhiteSpace(c.Icon))
                            sb.AppendLine($"          icon: {EscapeYamlScalar(c.Icon)}");
                    }
                }
                sb.AppendLine();
            }
        }
        else
        {
            sb.AppendLine("  - type: entity");
            sb.AppendLine("    entity: light.obyvak");
            sb.AppendLine("    name: Světlo obývák");
            sb.AppendLine("    icon: 💡");
            sb.AppendLine();
            sb.AppendLine("  - type: grid");
            sb.AppendLine("    columns: 2");
            sb.AppendLine("    cards:");
            sb.AppendLine("      - type: entity");
            sb.AppendLine("        entity: sensor.teplota_obyvak");
            sb.AppendLine("        name: Teplota");
            sb.AppendLine("        icon: 🌡️");
            sb.AppendLine("      - type: entity");
            sb.AppendLine("        entity: sensor.vlhkost_obyvak");
            sb.AppendLine("        name: Vlhkost");
            sb.AppendLine("        icon: 💧");
        }

        return sb.ToString();
    }

    private static string EscapeYamlScalar(string value)
    {
        if (value.Contains(':') || value.Contains('#') || value.Contains('{') || value.Contains('}') ||
            value.Contains('"') || value.Contains('\'') || value.StartsWith(' ') || value.EndsWith(' '))
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
        return value;
    }
}
