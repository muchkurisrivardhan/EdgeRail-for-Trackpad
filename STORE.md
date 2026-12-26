# Publishing EdgeRail for Trackpad to the Microsoft Store (free signing)

This packages EdgeRail as an **MSIX** and submits it through the Store. Microsoft
re-signs the package with its own certificate after it passes certification, so there
are **no SmartScreen warnings and no certificate to buy**. (An EXE/MSI uploaded to the
Store is *not* re-signed — that is why we ship MSIX.)

You do each numbered step once. Nothing here is automated on your behalf.

## 1. Create the free developer account
- Go to **https://storedeveloper.microsoft.com** and start there.
  (Other entry points show the legacy *paid* registration — only this URL gives the
  free individual account.)
- Sign in with the Microsoft account you want to own the app and finish registration.

## 2. Reserve the app name
- Partner Center → **Apps and games → New product → MSIX or PWA app**.
- Reserve the name, e.g. **EdgeRail for Trackpad** (the name must be available).

## 3. Copy the 3 identity values into the manifest
In Partner Center, open the app → **Product management → Product identity**. You will see:

| Partner Center field        | Put it into `packaging/AppxManifest.xml`         |
|-----------------------------|--------------------------------------------------|
| Package/Identity **Name**   | `Identity Name="..."`                            |
| **Publisher** (`CN=...`)    | `Identity Publisher="CN=..."` (exact, incl. CN=) |
| **Publisher display name**  | `<PublisherDisplayName>...</PublisherDisplayName>` |

Replace the three `PLACEHOLDER-...` strings. **Do not invent these** — a mismatch
fails certification. Commit the edit (or edit on a branch and merge after review).
Leave `Version` and `ProcessorArchitecture` alone — the workflow sets them.

## 4. Build the .msix
- GitHub → **Actions → "msix" → Run workflow** (branch `main`), or push a `v*` tag.
- It builds **x64** and **arm64** self-contained, packs each with `makeappx`, and
  uploads them as artifacts.
- Download the artifacts: `EdgeRail-x64.msix` and `EdgeRail-arm64.msix`.
  These are **unsigned on purpose** — that is what the Store expects.

## 5. Submit in Partner Center
- App → **Packages** → upload both `.msix` files (x64 and arm64).
- **Properties**: category (e.g. *Utilities & tools*).
- **Age ratings**: fill the questionnaire. EdgeRail has no ads, no user accounts, and
  does not transmit data → expect an everyone/3+ rating.
- **Privacy policy URL**: EdgeRail stores `settings.json` only on the local device and
  sends nothing off the machine, so a privacy policy is usually **not required**. If
  the form insists, a one-line "EdgeRail stores settings locally and collects/transmits
  no data" page on your site suffices.
- Submit. Certification is typically **a few business days**.

## 6. MSIX container implications (already handled, FYI)
- **Settings file:** the app writes `settings.json` next to the exe. Inside the MSIX
  container that path is **virtualized** — writes are redirected to a per-user
  `...\AppData\Local\Packages\<identity>\LocalCache\...` location and still work; the
  user just won't see the file literally beside `EdgeRail.exe`. No code change needed.
- **Full trust:** declared via `runFullTrust` + `Windows.FullTrustApplication` so all
  the Win32 touchpad/volume/brightness/window APIs keep working.
- **Tray app:** unchanged; it still runs in the system tray.

## 7. Updating later
- Bump the 4-part version. The workflow derives it from the tag: tag `v1.0.1`
  → MSIX `1.0.1.0`. Each Store update must have a **higher** version than the last.
- Run the workflow (or push the tag), download the new `.msix` files, upload them as a
  new submission.

---
Reminder: this repo change is **packaging only** — no app behavior was modified.
