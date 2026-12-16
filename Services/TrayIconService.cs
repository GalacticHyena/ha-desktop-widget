using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using WinForms = System.Windows.Forms;

namespace HaDesktopWidget.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ToolStripMenuItem _topmostItem;
    private readonly WinForms.ToolStripMenuItem _autostartItem;
    private readonly Icon _trayIcon;

    public TrayIconService(
        Action onToggleVisibility,
        Action onRefresh,
        Action onOpenSettings,
        Action onToggleTopmost,
        Action onToggleAutostart,
        Action onExit)
    {
        _trayIcon = CreateHomeIcon();

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Zobrazit / Skrýt widget", null, (_, _) => onToggleVisibility());
        menu.Items.Add("Obnovit teď", null, (_, _) => onRefresh());
        menu.Items.Add("Nastavení a entity...", null, (_, _) => onOpenSettings());
        menu.Items.Add(new WinForms.ToolStripSeparator());

        _topmostItem = new WinForms.ToolStripMenuItem("Vždy navrchu") { CheckOnClick = false };
        _topmostItem.Click += (_, _) => onToggleTopmost();
        menu.Items.Add(_topmostItem);

        _autostartItem = new WinForms.ToolStripMenuItem("Spustit při startu Windows") { CheckOnClick = false };
        _autostartItem.Click += (_, _) => onToggleAutostart();
        menu.Items.Add(_autostartItem);

        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Ukončit", null, (_, _) => onExit());

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Home Assistant Widget",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                onToggleVisibility();
            }
        };
    }

    public void UpdateMenuStates(bool alwaysOnTop, bool startWithWindows)
    {
        _topmostItem.Checked = alwaysOnTop;
        _autostartItem.Checked = startWithWindows;
    }

    private static Icon CreateHomeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Rounded cyan-blue badge background
        using var bgBrush = new SolidBrush(Color.FromArgb(255, 14, 165, 233));
        g.FillEllipse(bgBrush, 1, 1, 30, 30);

        // Crisp white house silhouette
        using var houseBrush = new SolidBrush(Color.White);
        var roof = new[]
        {
            new PointF(16, 6),
            new PointF(26, 15),
            new PointF(6, 15)
        };
        g.FillPolygon(houseBrush, roof);
        g.FillRectangle(houseBrush, 9, 14, 14, 11);

        // Small dark accent door
        using var doorBrush = new SolidBrush(Color.FromArgb(255, 15, 23, 42));
        g.FillRectangle(doorBrush, 14, 19, 4, 6);

        var hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}
