# EdgeRail for Trackpad

Turns the edges and corners of a Windows precision trackpad into controls.

![The app wheel](docs/app-wheel.png)

## What it does

| Where | At first | Can also be |
|---|---|---|
| Right edge | Volume | Any edge: volume of the app in front, scroll, zoom, switch open apps, switch tabs, undo and redo |
| Left edge | Brightness | |
| Top edge | Skip through YouTube, Netflix or Spotify | |
| Bottom edge | Nothing | |
| Top-left corner, held | Draw a letter to open an app | Any corner: mute, play or pause, next or previous track, screenshot, all windows, desktop, lock |

- **App wheel:** set an edge to "Switch open apps", slide to choose and lift to switch. A second finger cancels. The highlight takes its colour from the app's icon.
- **Letters:** Y opens YouTube, W WhatsApp, N Netflix, S Spotify and G Google. Add your own in the settings.
- **Out of the way:** two fingers, a resting palm or recent typing are ignored, and it can pause in chosen apps such as games.

![Settings](docs/settings.png)

## Run it

You need Windows 11, a precision trackpad and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet publish -c Release -o app
app\EdgeRail.exe
```

It lives in the system tray. Double-click the icon for settings, which are kept in `settings.json` beside the program.
Brightness works on built-in screens only.

## Test it

```powershell
dotnet build -c Debug
```

Then run `EdgeRail.exe --selftest report.txt` from the `bin\Debug` folder. It takes about 30 seconds, opens a few test
windows, and nudges the volume and brightness before putting them back.

## Privacy

EdgeRail has no network code and collects nothing. To ignore a palm while you type, it notes when a key was last pressed, never which one.
