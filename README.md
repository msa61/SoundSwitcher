# Sound Switcher

A small Windows 11 system tray app that toggles the default audio output between two devices you choose.

## Usage

- **Left-click** the tray icon to toggle between Device A and Device B.
- **Right-click** for the menu:
  - **Switch to …**: toggle (same as left-click)
  - **Switch output to**: jump directly to any connected output
  - **Device A / Device B**: choose the two devices to toggle between (lists every active output on the PC)
  - **Start with Windows**: run at sign-in (per-user, no admin needed)
  - **Windows sound settings…**
  - **Exit**

The icon shows which device is active: blue **A**, orange **B**, or grey **?** when the current output is neither.
Hover over it to see the current device name.

Switching sets the default for all three Windows roles (console, multimedia, communications), the same as
choosing an output in Settings. The icon updates on its own when devices are plugged in or removed, or when the
default is changed elsewhere.

Settings are stored in `%APPDATA%\SoundSwitcher\settings.json`.

## Build

Requires the .NET 9 SDK.

```powershell
dotnet build src/SoundSwitcher -c Release
```

Single-file exe (needs the .NET 9 Desktop Runtime on the machine):

```powershell
dotnet publish src/SoundSwitcher -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Fully self-contained (no runtime needed, larger file):

```powershell
dotnet publish src/SoundSwitcher -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

## How it works

It uses the Windows Core Audio API (`IMMDeviceEnumerator`) to list devices and get change notifications, and the
`IPolicyConfig` COM interface (the one Windows' own Sound settings use) to set the default endpoint. No third-party
dependencies.
