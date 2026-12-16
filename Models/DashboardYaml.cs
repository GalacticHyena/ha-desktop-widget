using System.Collections.Generic;

namespace HaDesktopWidget.Models;

public class DashboardYaml
{
    public List<YamlCardConfig> Cards { get; set; } = new();
}

public class YamlCardConfig
{
    public string? Type { get; set; }
    public string? Entity { get; set; }
    public string? Name { get; set; }
    public string? Title { get; set; }
    public string? Icon { get; set; }
    public string? Secondary { get; set; }
    public string? Content { get; set; }
    public string? Color { get; set; }
    public string? ShowIf { get; set; }
    public string? Dock { get; set; }
    public int Columns { get; set; } = 2;
    public bool Expanded { get; set; } = false;
    public YamlExpanderConfig? Expander { get; set; }
    public List<YamlCardConfig>? Cards { get; set; }
    public YamlTapAction? TapAction { get; set; }
}

public class YamlExpanderConfig
{
    public string? Title { get; set; }
    public bool Expanded { get; set; } = false;
    public List<YamlCardConfig>? Cards { get; set; }
}

public class YamlTapAction
{
    public string? Action { get; set; }
    public string? Service { get; set; }
    public string? EntityId { get; set; }
    public Dictionary<string, object>? Data { get; set; }
}
