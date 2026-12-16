# Home Assistant Desktop Widget (Windows)

A lightweight, transparent Windows desktop widget (WPF / .NET 10) for monitoring and controlling **Home Assistant** directly from your desktop.

## Features
- **Frameless transparent glass UI** with adjustable opacity, drag & resize, *Always on Top*, and position lock.
- **System Tray & Autostart** — hides from the taskbar into a tray icon next to the clock, with optional *Start with Windows*.
- **YAML Dashboard (`dashboard.yaml`) + Native HA Jinja2 Templates (`{{ ... }}`)** — templates are evaluated live by Home Assistant via `/api/template`, with a built-in YAML editor and automatic live reload on file save.
- **Built-in Card Types:**
  - `entity` — click-to-toggle entities, custom icons, colors, `secondary` text, and custom `tap_action`
  - `climate` — thermostat overview with current temp, HVAC mode toggle, target bar, `−` / `+` controls, and expandable sub-cards (`expander`)
  - `light` — RGBCCT light card with brightness slider, white color temperature slider (`color_temp_kelvin`), white presets, and RGB color swatches
  - `template`, `grid`, `expander` — plus conditional visibility (`show_if`) and bottom pinning (`dock: bottom`)
- **Backup & Custom Path** — change the `dashboard.yaml` location or export/import backups right from Settings.

## Build & Run
Requires **.NET 10 SDK** on Windows:
```powershell
# Run directly
dotnet run

# Build a standalone single-file .exe
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\publish
```

## Quick Setup
1. In Home Assistant, create a **Long-Lived Access Token** (*Profile → Security*).
2. Click **`⚙`** in the widget and enter your Home Assistant URL and token.
3. Edit `dashboard.yaml` in the built-in editor (or externally in VS Code — changes reload automatically).

### Example `dashboard.yaml`
```yaml
cards:
  - type: climate
    entity: climate.thermostat_master
    name: Heating
    expander:
      title: Rooms
      cards:
        - type: climate
          entity: climate.termostat_obyvak
          name: Living Room

  - type: light
    entity: light.rgb_light
    name: RGB Light

  - type: template
    icon: ⚠️
    title: "Home Watchdog ({{ states('sensor.home_watchdog_issues') }})"
    color: amber
    dock: bottom
    show_if: "{{ is_state('binary_sensor.home_watchdog_alert', 'on') }}"
    content: "{{ state_attr('sensor.home_watchdog_issues', 'summary') }}"
```
