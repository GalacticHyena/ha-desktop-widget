using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HaDesktopWidget.Models;

namespace HaDesktopWidget.Services;

public class HomeAssistantService : IDisposable
{
    private readonly HttpClient _httpClient;

    public HomeAssistantService()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
    }

    private static string NormalizeUrl(string url) => url.Trim().TrimEnd('/');

    private HttpRequestMessage CreateRequest(HttpMethod method, string baseUrl, string token, string relativePath)
    {
        var req = new HttpRequestMessage(method, $"{NormalizeUrl(baseUrl)}{relativePath}");
        if (!string.IsNullOrWhiteSpace(token))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        }
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return req;
    }

    public async Task<(bool Ok, string Message)> TestConnectionAsync(string baseUrl, string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(token))
        {
            return (false, "Vyplňte prosím URL i Access Token.");
        }

        try
        {
            using var req = CreateRequest(HttpMethod.Get, baseUrl, token, "/api/");
            using var resp = await _httpClient.SendAsync(req, ct);
            if (resp.IsSuccessStatusCode)
            {
                return (true, "Připojení k Home Assistantu funguje.");
            }
            return (false, $"Chyba {(int)resp.StatusCode}: {resp.ReasonPhrase}");
        }
        catch (Exception ex)
        {
            return (false, $"Nelze se připojit: {ex.Message}");
        }
    }

    public async Task<List<HaState>> GetAllStatesAsync(string baseUrl, string token, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Get, baseUrl, token, "/api/states");
        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        var states = await JsonSerializer.DeserializeAsync<List<HaState>>(stream, cancellationToken: ct);
        return states ?? new List<HaState>();
    }

    public async Task ToggleEntityAsync(string baseUrl, string token, string entityId, CancellationToken ct = default)
    {
        var dotIndex = entityId.IndexOf('.');
        if (dotIndex <= 0) return;

        var domain = entityId[..dotIndex].ToLowerInvariant();
        string service = domain switch
        {
            "scene" or "script" => "turn_on",
            "button" or "input_button" => "press",
            "lock" => "lock",
            _ => "toggle"
        };

        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, $"/api/services/{domain}/{service}");
        var payload = JsonSerializer.Serialize(new { entity_id = entityId });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task SetClimateTemperatureAsync(string baseUrl, string token, string entityId, double temperature, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, "/api/services/climate/set_temperature");
        var payload = JsonSerializer.Serialize(new { entity_id = entityId, temperature = Math.Round(temperature, 1) });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task SetClimateHvacModeAsync(string baseUrl, string token, string entityId, string hvacMode, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, "/api/services/climate/set_hvac_mode");
        var payload = JsonSerializer.Serialize(new { entity_id = entityId, hvac_mode = hvacMode });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task SetLightBrightnessAsync(string baseUrl, string token, string entityId, int brightnessPct, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, "/api/services/light/turn_on");
        var payload = JsonSerializer.Serialize(new { entity_id = entityId, brightness_pct = Math.Clamp(brightnessPct, 1, 100) });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task SetLightRgbColorAsync(string baseUrl, string token, string entityId, int r, int g, int b, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, "/api/services/light/turn_on");
        var payload = JsonSerializer.Serialize(new { entity_id = entityId, rgb_color = new[] { r, g, b } });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task SetLightColorTempKelvinAsync(string baseUrl, string token, string entityId, int kelvin, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, "/api/services/light/turn_on");
        var payload = JsonSerializer.Serialize(new { entity_id = entityId, color_temp_kelvin = kelvin });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task CallServiceAsync(string baseUrl, string token, string fullServiceName, string? entityId, Dictionary<string, object>? extraData = null, CancellationToken ct = default)
    {
        var dot = fullServiceName.IndexOf('.');
        if (dot <= 0 || dot >= fullServiceName.Length - 1) return;

        var domain = fullServiceName[..dot].Trim();
        var service = fullServiceName[(dot + 1)..].Trim();

        var data = extraData != null
            ? new Dictionary<string, object>(extraData)
            : new Dictionary<string, object>();

        if (!string.IsNullOrWhiteSpace(entityId) && !data.ContainsKey("entity_id"))
        {
            data["entity_id"] = entityId;
        }

        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, $"/api/services/{domain}/{service}");
        var payload = JsonSerializer.Serialize(data);
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task<string> RenderTemplateAsync(string baseUrl, string token, string template, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, baseUrl, token, "/api/template");
        var payload = JsonSerializer.Serialize(new { template });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Template error ({(int)resp.StatusCode}): {text}");
        }
        return text;
    }

    public async Task<List<string>> RenderTemplatesBatchAsync(string baseUrl, string token, IReadOnlyList<string> templates, CancellationToken ct = default)
    {
        if (templates.Count == 0) return new List<string>();
        if (templates.Count == 1)
        {
            try
            {
                return new List<string> { (await RenderTemplateAsync(baseUrl, token, templates[0], ct)).Trim() };
            }
            catch (Exception ex)
            {
                return new List<string> { $"⚠️ {ex.Message}" };
            }
        }

        var marker = $"__HATPL_{Guid.NewGuid():N}__";
        var sb = new StringBuilder();
        for (int i = 0; i < templates.Count; i++)
        {
            if (i > 0) sb.Append(marker);
            sb.Append(templates[i]);
        }

        try
        {
            var rendered = await RenderTemplateAsync(baseUrl, token, sb.ToString(), ct);
            var parts = rendered.Split(marker, StringSplitOptions.None);
            if (parts.Length == templates.Count)
            {
                var results = new List<string>(parts.Length);
                foreach (var p in parts) results.Add(p.Trim());
                return results;
            }
        }
        catch
        {
            // Fall through to individual rendering so one invalid template does not break others
        }

        var fallback = new List<string>(templates.Count);
        foreach (var t in templates)
        {
            try
            {
                fallback.Add((await RenderTemplateAsync(baseUrl, token, t, ct)).Trim());
            }
            catch (Exception ex)
            {
                fallback.Add($"⚠️ {ex.Message}");
            }
        }
        return fallback;
    }

    public static bool IsClimateEntity(string entityId)
        => entityId.StartsWith("climate.", StringComparison.OrdinalIgnoreCase);

    public static bool IsInteractiveDomain(string entityId)
    {
        var dotIndex = entityId.IndexOf('.');
        if (dotIndex <= 0) return false;

        var domain = entityId[..dotIndex].ToLowerInvariant();
        return domain is "light" or "switch" or "input_boolean" or "fan" or "automation"
            or "script" or "scene" or "button" or "input_button" or "cover" or "media_player";
    }

    public static string GetDefaultIcon(string entityId)
    {
        var dotIndex = entityId.IndexOf('.');
        var domain = dotIndex > 0 ? entityId[..dotIndex].ToLowerInvariant() : "";
        var lower = entityId.ToLowerInvariant();

        if (lower.Contains("temp") || lower.Contains("teplot")) return "🌡️";
        if (lower.Contains("humid") || lower.Contains("vlhk")) return "💧";
        if (lower.Contains("power") || lower.Contains("energy") || lower.Contains("watt") || lower.Contains("spotreb")) return "⚡";
        if (lower.Contains("battery") || lower.Contains("bater")) return "🔋";
        if (lower.Contains("door") || lower.Contains("dver")) return "🚪";
        if (lower.Contains("window") || lower.Contains("okn")) return "🪟";

        return domain switch
        {
            "light" => "💡",
            "switch" or "input_boolean" => "🔌",
            "climate" => "🌡️",
            "weather" => "☁️",
            "person" or "device_tracker" => "👤",
            "binary_sensor" => "📡",
            "sensor" => "📊",
            "fan" => "🌀",
            "cover" => "🪟",
            "media_player" => "🎵",
            "scene" => "✨",
            "script" or "button" or "input_button" => "▶️",
            "lock" => "🔒",
            _ => "🔹"
        };
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
