# Security

## Reporting a problem

If you find a security problem in Autoclicker, please don't post the details in a public issue.
Use GitHub's **Report a vulnerability** button on the repository's Security tab instead,
so it can be fixed before anyone else learns about it.

## Checking your download

Only download Autoclicker from this repository's [Releases](../../releases) page.
Every release lists the **SHA-256** of `Autoclicker-Setup.exe`. To check yours, run this in PowerShell:

```powershell
Get-FileHash "$env:USERPROFILE\Downloads\Autoclicker-Setup.exe" -Algorithm SHA256
```

The value must match the one on the release page exactly. If it doesn't, delete the file.

## What the app does and doesn't do

- Installs only for your Windows user. It never asks for admin rights.
- Goes online only to check this repository for updates (you can turn that off) and when you press Report a bug.
- Updates are only accepted from this repository's releases, and only if the file is the real Autoclicker installer.
  If GitHub's download server can't be reached, the same file comes from this repository's `downloads` branch, and only if its
  SHA-256 matches the release.
- Never sends your keys, clicks or screen anywhere.

## If your antivirus flags it

Releases aren't code-signed yet (see [SIGNING.md](SIGNING.md)), and every release is a brand-new file that few
people have run. Some antivirus apps (Norton's **IDP.Generic**, for example) flag unknown files like that by what
they do, not by what they are. An installer that closes the running app, replaces it and sets up an update check
looks a lot like that to them, even though it's normal for any program that updates itself.

1. Check the SHA-256 (above). If it matches, the file is the real release.
2. Restore it from quarantine and allow it in your antivirus.
3. Report it as a false positive so the next people don't see the warning:
   [Norton](https://submissions.norton.com/), [Microsoft Defender](https://www.microsoft.com/wdsi/filesubmission),
   or your antivirus maker's own submission page. Zip the file first if the form asks for it.
