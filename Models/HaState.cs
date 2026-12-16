using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HaDesktopWidget.Models;

public class HaState
{
    [JsonPropertyName("entity_id")]
    public string EntityId { get; set; } = "";

    [JsonPropertyName("state")]
    public string State { get; set; } = "";

    [JsonPropertyName("attributes")]
    public Dictionary<string, JsonElement> Attributes { get; set; } = new();

    [JsonPropertyName("last_changed")]
    public string? LastChanged { get; set; }

    public string GetAttributeString(string key)
    {
        if (Attributes.TryGetValue(key, out var element))
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => element.GetString() ?? "",
                JsonValueKind.Number => element.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => ""
            };
        }
        return "";
    }

    public double? GetAttributeDouble(string key)
    {
        if (Attributes.TryGetValue(key, out var element))
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var d))
                return d;
            if (element.ValueKind == JsonValueKind.String &&
                double.TryParse(element.GetString(), System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return null;
    }

    public List<string> GetAttributeStringList(string key)
    {
        var result = new List<string>();
        if (Attributes.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var s = item.GetString();
                    if (!string.IsNullOrWhiteSpace(s))
                        result.Add(s);
                }
            }
        }
        return result;
    }

    public List<int> GetAttributeIntList(string key)
    {
        var result = new List<int>();
        if (Attributes.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var val))
                    result.Add(val);
            }
        }
        return result;
    }

    public string FriendlyName
    {
        get
        {
            var name = GetAttributeString("friendly_name");
            return string.IsNullOrWhiteSpace(name) ? EntityId : name;
        }
    }

    public string UnitOfMeasurement => GetAttributeString("unit_of_measurement");
}
