# Putting EdgeRail in the Microsoft Store

The Store signs the app with Microsoft's certificate, so Windows does not warn people, and it installs updates by itself.
Nothing here is submitted for you.

## Once
1. **Get a free developer account.** Start at https://storedeveloper.microsoft.com with a personal Microsoft account. Other ways in may ask
   for the old fee. Microsoft checks a government ID and a selfie.
2. **Reserve the name.** In Partner Center: Apps and games > New product > MSIX or PWA app > "EdgeRail for Trackpad".
3. **Copy three values** from Product management > Product identity into `packaging/AppxManifest.xml`, exactly as shown:

   | Partner Center | In the file |
   |---|---|
   | Package/Identity/Name | `Identity Name="..."` |
   | Package/Identity/Publisher | `Identity Publisher="CN=..."` |
   | Publisher display name | `<PublisherDisplayName>` |

## Every version
1. Raise `<Version>` in `EdgeRail.csproj`. The Store only takes a higher number than last time.
2. Run `packaging\build.ps1` (needs the .NET 10 SDK and the Windows SDK), or run "msix" under Actions on GitHub.
3. Upload both `.msix` files, x64 and arm64, under Packages. They are unsigned on purpose.
   If a package stops at "Error", "Paused" or "null Bytes", the upload broke off and the package was never checked, so a new version will not help.
   Security software such as NordVPN Threat Protection can alter downloaded files while they upload. Use files from `build.ps1`, or run
   `Unblock-File` on downloaded ones and pause that software. Then delete the stuck entries and upload one file at a time.
4. Submit, and wait for Microsoft's review.

## What the forms ask
- **Category:** Utilities & tools.
- **Privacy policy (required for this kind of app):** https://github.com/muchkurisrivardhan/EdgeRail-for-Trackpad/blob/main/PRIVACY.md
- **Why it needs runFullTrust** (Submission options > Restricted capabilities):
  > EdgeRail is a Windows desktop (Win32) app. It reads raw precision trackpad input and changes volume, screen brightness and the window in front, which need desktop APIs. It has no network code.
- **Notes for the reviewer:**
  > Needs a precision trackpad. On first start a short guide opens; slide along each edge or press "Go to the choices". EdgeRail then runs in the system tray; double-click its icon for settings.
- **Screenshots:** `docs/settings.png` and `docs/app-wheel.png`.

## How the Store version differs
- "Start with Windows" uses a startup task. If it is turned off in Task Manager, only the person can turn it back on, and EdgeRail says so.
- Windows may keep its settings in the package's own folder, so removing the app removes them.
- Anyone moving from the zip should first turn off "Start with Windows" there and exit it.
