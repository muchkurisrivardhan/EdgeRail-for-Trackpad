# EdgeRail for Trackpad

Windows 11 trackpad gestures for your precision touchpad: EdgeRail turns the edges and corners of the trackpad into controls for volume, brightness, scrolling and app switching.

It is for people on Windows 11 with a precision trackpad, on x64 or ARM64 (Snapdragon) PCs.

![The app wheel](docs/app-wheel.png)

## What it does

| Where | At first | Can also be |
|---|---|---|
| Right edge | Volume | Any edge: volume of the app in front, scroll, zoom, switch open apps, switch tabs, undo and redo, or your own shortcuts |
| Left edge | Brightness | |
| Top edge | Skip through YouTube, Netflix or Spotify | |
| Bottom edge | Nothing | |
| Top-left corner, held | Draw a letter to open an app | Any corner: mute, play or pause, next or previous track, screenshot, all windows, desktop, lock, or your own shortcut |

- **App wheel:** set an edge to "Switch open apps", slide to choose and lift to switch. A second finger cancels. The highlight takes its colour from the app's icon.
- **Letters:** Y opens YouTube, W WhatsApp, N Netflix, S Spotify and G Google. Add your own in the settings.
- **Your own shortcuts:** choose "Press my own keys", click the box and press them. An edge has one for each direction.
- **Controls per app:** give an app or website its own edges and corners; the rest stay as usual. PowerPoint comes ready, with the top edge changing slides. A website is recognised by its browser tab's title, so one that leaves its name out is missed.
- **Easy Reach:** wider edges, slower movement, larger high-contrast displays, more time and a touch that allows for a shaky finger. One switch turns it all on, and off again.
- **Guided start:** practise each edge, then pick Simple, Media, Work or Easy Reach. It opens the first time, and from General in the settings.
- **Out of the way:** two fingers, a resting palm or recent typing are ignored, and it can pause in chosen apps such as games.

![Settings](docs/settings.png)

## Get it

Download the zip for your PC from the [latest release](https://github.com/muchkurisrivardhan/EdgeRail-for-Trackpad/releases/latest),
unzip it into a folder of its own and open `EdgeRail.exe`. Nothing else needs installing.

- **windows-x64:** most PCs, with an Intel or AMD processor
- **windows-arm64:** Snapdragon PCs, such as the Surface Laptop 7

You need Windows 11 and a precision trackpad. The program is not signed, so Windows may warn you the first time.
There is no Linux or Mac version: the trackpad, volume, brightness and window controls are all Windows features.

It lives in the system tray. Double-click the icon for settings, which are kept in `%APPDATA%\EdgeRail\settings.json`.
To keep your settings from version 1.0, unzip the new version over the old one before opening it.
Brightness works on built-in screens only.

## Build it

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
dotnet publish -c Release -o app
```

For a single file that runs without .NET installed, use `win-arm64` or `win-x64`:

```powershell
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o out
```

## Test it

```powershell
dotnet build -c Debug
```

Then run `EdgeRail.exe --selftest report.txt` from the `bin\Debug` folder. It takes about 30 seconds, opens a few test
windows, and nudges the volume and brightness before putting them back.

## Like it?

If EdgeRail is useful to you, a star on the repo helps other people find it.
Feedback, bug reports and ideas are welcome on [GitHub Issues](https://github.com/muchkurisrivardhan/EdgeRail-for-Trackpad/issues).

## Privacy

EdgeRail has no network code and collects nothing. To ignore a palm while you type, it notes when a key was last pressed, never which one.
Only while you are choosing a shortcut does it read the keys themselves. The full [privacy policy](PRIVACY.md) is short.

To publish it in the Microsoft Store, see [STORE.md](STORE.md).
