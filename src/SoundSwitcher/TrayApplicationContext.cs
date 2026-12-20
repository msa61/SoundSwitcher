using System.Diagnostics;

namespace SoundSwitcher;

/// <summary>
/// The whole app: a tray icon. Left-click toggles between Device A and Device B;
/// right-click opens a menu to pick those devices, switch directly, and set options.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private const int MaxTooltipLength = 127;

    private readonly AppSettings _settings;
    private readonly AudioDeviceManager _audio;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private Icon? _icon;

    public TrayApplicationContext()
    {
        _settings = AppSettings.Load();
        _audio = new AudioDeviceManager();
        _audio.DevicesChanged += UpdateTrayState;

        _menu = new ContextMenuStrip();
        _menu.Opening += (_, e) =>
        {
            BuildMenu();
            e.Cancel = false; // an empty strip cancels Opening by default
        };

        _tray = new NotifyIcon { ContextMenuStrip = _menu, Visible = true };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) Toggle();
        };

        ErrorLog.Logged += ex =>
            ShowBalloon("Sound Switcher hit an error", $"{ex.Message}\nDetails: {ErrorLog.FilePath}", ToolTipIcon.Error);

        UpdateTrayState();

        if (!_settings.IsConfigured)
        {
            ShowBalloon("Set up Sound Switcher",
                "Right-click the tray icon and choose Device A and Device B. Then left-click to switch between them.",
                ToolTipIcon.Info);
        }
    }

    private void Toggle()
    {
        if (!_settings.IsConfigured)
        {
            ShowBalloon("Choose your two devices first",
                "Right-click the tray icon and pick Device A and Device B.", ToolTipIcon.Info);
            return;
        }

        var devices = _audio.GetOutputDevices();
        ReconcileDevices(devices);

        var current = _audio.GetDefaultOutputId();
        bool switchToB = current == _settings.DeviceAId;
        var targetId = switchToB ? _settings.DeviceBId! : _settings.DeviceAId!;
        var targetName = switchToB ? _settings.DeviceBName : _settings.DeviceAName;

        if (!devices.Any(d => d.Id == targetId))
        {
            ShowBalloon("Device not available",
                $"{targetName ?? "The selected device"} isn't connected or is disabled.", ToolTipIcon.Warning);
            return;
        }

        SwitchTo(targetId);
    }

    private void SwitchTo(string deviceId)
    {
        try
        {
            _audio.SetDefaultOutput(deviceId);
        }
        catch (Exception ex)
        {
            ShowBalloon("Couldn't switch output", ex.Message, ToolTipIcon.Error);
        }
        UpdateTrayState();
    }

    private void UpdateTrayState()
    {
        var devices = _audio.GetOutputDevices();
        var currentId = _audio.GetDefaultOutputId();
        var currentName = devices.FirstOrDefault(d => d.Id == currentId)?.Name ?? "No output device";

        ReconcileDevices(devices);

        (string letter, Color color) = currentId switch
        {
            _ when currentId != null && currentId == _settings.DeviceAId => ("A", TrayIconRenderer.ColorA),
            _ when currentId != null && currentId == _settings.DeviceBId => ("B", TrayIconRenderer.ColorB),
            _ => ("?", TrayIconRenderer.ColorOther),
        };

        var oldIcon = _icon;
        _icon = TrayIconRenderer.Create(letter, color);
        _tray.Icon = _icon;
        oldIcon?.Dispose();

        var tooltip = $"Sound Switcher\n{currentName}";
        _tray.Text = tooltip.Length > MaxTooltipLength ? tooltip[..(MaxTooltipLength - 1)] + "…" : tooltip;
    }

    /// <summary>
    /// Re-links Device A/B to the connected devices. Windows can assign a USB/Bluetooth
    /// device a new endpoint ID (after a reboot, driver update or different port), so if
    /// the saved ID is gone we fall back to the saved name, but only when exactly one
    /// connected device has that name. Also picks up devices that were renamed.
    /// </summary>
    private void ReconcileDevices(IReadOnlyList<AudioDevice> devices)
    {
        bool changed = false;

        var a = Resolve(devices, _settings.DeviceAId, _settings.DeviceAName, excludeId: _settings.DeviceBId);
        if (a != null && (a.Id != _settings.DeviceAId || a.Name != _settings.DeviceAName))
        {
            _settings.DeviceAId = a.Id;
            _settings.DeviceAName = a.Name;
            changed = true;
        }

        var b = Resolve(devices, _settings.DeviceBId, _settings.DeviceBName, excludeId: _settings.DeviceAId);
        if (b != null && (b.Id != _settings.DeviceBId || b.Name != _settings.DeviceBName))
        {
            _settings.DeviceBId = b.Id;
            _settings.DeviceBName = b.Name;
            changed = true;
        }

        if (changed) TrySaveSettings();
    }

    private static AudioDevice? Resolve(IReadOnlyList<AudioDevice> devices, string? id, string? name, string? excludeId)
    {
        if (string.IsNullOrEmpty(id)) return null;

        var byId = devices.FirstOrDefault(d => d.Id == id);
        if (byId != null) return byId;

        if (string.IsNullOrEmpty(name)) return null;
        var byName = devices
            .Where(d => d.Id != excludeId && string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return byName.Count == 1 ? byName[0] : null; // ambiguous or absent: leave as-is
    }

    private void BuildMenu()
    {
        var devices = _audio.GetOutputDevices();
        ReconcileDevices(devices);
        var currentId = _audio.GetDefaultOutputId();

        _menu.Items.Clear();

        var toggle = new ToolStripMenuItem(ToggleLabel())
        {
            Font = new Font(_menu.Font, FontStyle.Bold),
            Enabled = _settings.IsConfigured,
        };
        toggle.Click += (_, _) => Toggle();
        _menu.Items.Add(toggle);
        _menu.Items.Add(new ToolStripSeparator());

        // Direct switching to any device.
        _menu.Items.Add(new ToolStripMenuItem("Switch output to") { Enabled = false });
        if (devices.Count == 0)
        {
            _menu.Items.Add(new ToolStripMenuItem("(no output devices found)") { Enabled = false });
        }
        foreach (var device in devices)
        {
            var item = new ToolStripMenuItem(Escape(device.Name)) { Checked = device.Id == currentId };
            item.Click += (_, _) => SwitchTo(device.Id);
            _menu.Items.Add(item);
        }
        _menu.Items.Add(new ToolStripSeparator());

        // Toggle pair configuration.
        _menu.Items.Add(BuildDevicePicker("Device A", devices, isA: true));
        _menu.Items.Add(BuildDevicePicker("Device B", devices, isA: false));
        _menu.Items.Add(new ToolStripSeparator());

        var startup = new ToolStripMenuItem("Start with Windows") { Checked = StartupManager.IsEnabled };
        startup.Click += (_, _) =>
        {
            try
            {
                StartupManager.SetEnabled(!startup.Checked);
            }
            catch (Exception ex)
            {
                ShowBalloon("Couldn't change startup setting", ex.Message, ToolTipIcon.Error);
            }
        };
        _menu.Items.Add(startup);

        var soundSettings = new ToolStripMenuItem("Windows sound settings…");
        soundSettings.Click += (_, _) =>
            Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
        _menu.Items.Add(soundSettings);

        _menu.Items.Add(new ToolStripSeparator());
        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (_, _) => ExitThread();
        _menu.Items.Add(exit);
    }

    private ToolStripMenuItem BuildDevicePicker(string label, IReadOnlyList<AudioDevice> devices, bool isA)
    {
        var selectedId = isA ? _settings.DeviceAId : _settings.DeviceBId;
        var selectedName = isA ? _settings.DeviceAName : _settings.DeviceBName;
        var otherId = isA ? _settings.DeviceBId : _settings.DeviceAId;

        var summary = selectedName ?? "not set";
        var parent = new ToolStripMenuItem($"{label}: {Escape(Shorten(summary, 40))}");

        foreach (var device in devices)
        {
            var item = new ToolStripMenuItem(Escape(device.Name))
            {
                Checked = device.Id == selectedId,
                // Picking the same device for both slots would make toggling pointless.
                Enabled = device.Id != otherId,
            };
            item.Click += (_, _) =>
            {
                if (isA)
                {
                    _settings.DeviceAId = device.Id;
                    _settings.DeviceAName = device.Name;
                }
                else
                {
                    _settings.DeviceBId = device.Id;
                    _settings.DeviceBName = device.Name;
                }
                TrySaveSettings();
                UpdateTrayState();
            };
            parent.DropDownItems.Add(item);
        }

        // Keep showing a configured device that's currently unplugged.
        if (selectedId != null && devices.All(d => d.Id != selectedId))
        {
            parent.DropDownItems.Add(new ToolStripMenuItem($"{Escape(selectedName ?? "Unknown device")} (not connected)")
            {
                Checked = true,
                Enabled = false,
            });
        }

        if (parent.DropDownItems.Count == 0)
        {
            parent.DropDownItems.Add(new ToolStripMenuItem("(no output devices found)") { Enabled = false });
        }

        return parent;
    }

    private string ToggleLabel()
    {
        if (!_settings.IsConfigured) return "Toggle (choose Device A and B below)";
        var current = _audio.GetDefaultOutputId();
        var target = current == _settings.DeviceAId ? _settings.DeviceBName : _settings.DeviceAName;
        return $"Switch to {Escape(Shorten(target ?? "device", 45))}";
    }

    private void TrySaveSettings()
    {
        try
        {
            _settings.Save();
        }
        catch (Exception ex)
        {
            ShowBalloon("Couldn't save settings", ex.Message, ToolTipIcon.Error);
        }
    }

    private void ShowBalloon(string title, string text, ToolTipIcon icon) =>
        _tray.ShowBalloonTip(5000, title, text, icon);

    private static string Shorten(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    // '&' in a menu label would otherwise be treated as a mnemonic marker.
    private static string Escape(string s) => s.Replace("&", "&&");

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _menu.Dispose();
            _icon?.Dispose();
            _audio.Dispose();
        }
        base.Dispose(disposing);
    }
}
