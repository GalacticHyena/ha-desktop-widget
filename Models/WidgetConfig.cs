using System.Collections.Generic;

namespace HaDesktopWidget.Models;

public class WidgetConfig
{
    public string HaUrl { get; set; } = "http://homeassistant.local:8123";
    public string AccessToken { get; set; } = "";
    public int RefreshIntervalSeconds { get; set; } = 5;
    public double BackgroundOpacity { get; set; } = 0.72;
    public bool AlwaysOnTop { get; set; } = false;
    public bool LockPosition { get; set; } = false;
    public bool StartWithWindows { get; set; } = false;
    public double WindowLeft { get; set; } = 80;
    public double WindowTop { get; set; } = 80;
    public double WindowWidth { get; set; } = 340;
    public double WindowHeight { get; set; } = 420;
    public string CustomDashboardYamlPath { get; set; } = "";
    public List<EntityConfig> Entities { get; set; } = new();
}

public class EntityConfig
{
    public string EntityId { get; set; } = "";
    public string CustomName { get; set; } = "";
    public string Icon { get; set; } = "";
    public string ExpanderTitle { get; set; } = "";
    public List<EntityConfig> Children { get; set; } = new();
}
