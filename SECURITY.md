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
- Never sends your keys, clicks or screen anywhere.
