# Home Assistant Desktop Widget (Windows)

Lehký, průhledný Windows widget (WPF / .NET 10) pro ovládání a přehled domácnosti z **Home Assistantu** přímo na ploše.

## Hlavní funkce
- **Průhledné okno bez rámečku** s nastavitelnou průhledností, přetahováním myší, připnutím *Vždy navrchu* a zamknutím pozice.
- **System Tray & Autostart** — běží jako ikona u hodin (nezabírá místo v hlavním panelu) a umí se spouštět se startem Windows.
- **YAML dashboard (`dashboard.yaml`) + pravé HA Jinja2 šablony (`{{ ... }}`)** vyhodnocované přímo Home Assistantem přes `/api/template`, s vestavěným editorem i automatickým znovunačtením při uložení souboru.
- **Specializované karty:**
  - `entity` — přepínání kliknutím, vlastní ikona, barva, `secondary` text i `tap_action`
  - `climate` — termostat s aktuální teplotou, režimem, ukazatelem, tlačítky `−` / `+` a rozbalovacími pod-kartami (`expander`)
  - `light` — RGBCCT světlo s posuvníkem jasu, posuvníkem teploty bílé (`color_temp_kelvin`) a paletou barev
  - `template`, `grid`, `expander` — plus podmíněná viditelnost `show_if` a připnutí ke spodku okna `dock: bottom`
- **Záloha a vlastní cesta** — v Nastavení lze změnit umístění `dashboard.yaml` a zálohovat/obnovovat konfiguraci.

## Sestavení a spuštění
Vyžaduje **.NET 10 SDK** (Windows):
```powershell
# Spuštění
dotnet run

# Samostatný jedno-souborový .exe
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\publish
```

## Rychlé nastavení
1. V Home Assistantu vytvořte **Dlouhodobý přístupový token** (*Profil → Zabezpečení*).
2. Ve widgetu klikněte na **`⚙`**, vložte URL vašeho HA a token.
3. Upravte `dashboard.yaml` přímo v okně Nastavení (nebo externě — např. ve VS Code).

### Krátká ukázka `dashboard.yaml`
```yaml
cards:
  - type: climate
    entity: climate.thermostat_master
    name: Topení
    expander:
      title: Místnosti
      cards:
        - type: climate
          entity: climate.termostat_obyvak
          name: Obývák

  - type: light
    entity: light.rgb_svetlo
    name: RGB světlo

  - type: template
    icon: ⚠️
    title: "Home Watchdog ({{ states('sensor.home_watchdog_issues') }})"
    color: amber
    dock: bottom
    show_if: "{{ is_state('binary_sensor.home_watchdog_alert', 'on') }}"
    content: "{{ state_attr('sensor.home_watchdog_issues', 'summary') }}"
```
