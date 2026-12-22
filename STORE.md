# Microsoft Store (no "Windows protected your PC")

Windows shows "Windows protected your PC" (SmartScreen) for downloads that aren't signed and haven't built up
download reputation yet. Even a paid certificate starts with no reputation. Apps installed from the
**Microsoft Store** never show it: Microsoft signs the Store package itself. The Store account is free for individuals.

Every run of **Build and release** makes a Store package (`Autoclicker-<version>.msix`) in its
**Autoclicker-Store** artifact, built from `store/AppxManifest.xml`.

## One-time setup (done 2026-12-18)

1. Sign up at [storedeveloper.microsoft.com](https://storedeveloper.microsoft.com) as an **individual** developer
   (free). Microsoft checks your ID; this can take a day or two.
2. In [Partner Center](https://partner.microsoft.com/dashboard/apps-and-games/overview) > **Apps and games > New product > MSIX or PWA app**,
   reserve the name **Autoclicker by MundoBadi** (or another free name).
3. Open the new app > **Product management > Product identity**. Those values are already in `release.yml`:

   | Manifest field | Value |
   |---|---|
   | Package/Identity/Name | `MundoBadi.AutoclickerbyMundoBadi` |
   | Package/Identity/Publisher | `CN=4DCCBE40-B4D2-4DD8-A24F-4893544C9917` |
   | Package/Properties/PublisherDisplayName | `MundoBadi` |

   If they ever change, set the repository variables `STORE_IDENTITY_NAME`, `STORE_PUBLISHER` and `STORE_PUBLISHER_NAME`
   (Settings > Secrets and variables > Actions > Variables); they override the values in the workflow. They aren't secrets.

## Every release

1. Download `Autoclicker-Store.msix` from the newest [release](https://github.com/MundoBadiPT/Autoclicker/releases/latest) (also in the **Autoclicker-Store** artifact of each Build and release run).
2. Partner Center > your app > **Start your submission** (or **Update** for later versions).
3. **Packages**: drop in the `.msix`. **Device families**: Windows 10/11 Desktop.
4. **Properties**: category *Utilities & tools*. Privacy policy URL: `https://github.com/MundoBadiPT/Autoclicker/blob/main/PRIVACY.md`. **Restricted capabilities**: it asks why `runFullTrust` is needed. Answer:
   *"Autoclicker is a classic Win32 desktop app (Windows Forms) that sends mouse clicks and key presses the user sets up."*
5. **Store listings**: description, at least one screenshot (1366x768 or larger) and the 300x300 logo (`res/app.png` scaled up is fine).
6. **Age ratings**: fill in the questionnaire (no violence, no user chat).
7. **Submit**. Certification usually takes 1 to 3 days. After that the app has a Store link like
   `https://apps.microsoft.com/detail/9XXXXXXXXXXX`: put it on the website download button.

## How the Store copy differs

- **Updates** come from the Store. The app's own updater and background update check are off (Store rule).
- **Start with Windows** uses the package's startup task. Only the person can turn it on (Settings > Apps > Startup);
  the app's toggle opens that page. The Store forbids hidden app entries, so the task starts the normal app with no
  arguments; started within 2 minutes of the desktop, the Store copy opens in the tray (`StoreApp.StartedBySignIn`).
- **Data** lives in the package's own AppData copy, so a Store install doesn't share settings with a setup.exe
  install on the same PC. Settings > Backup moves them across (Back up in one, Restore in the other).
- `.acsession` files and `autoclicker://` links are declared in the manifest instead of the registry.
