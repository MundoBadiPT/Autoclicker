# Code signing (optional)

> **Want no warning at all, right away and for free?** Publish in the Microsoft Store: see [STORE.md](STORE.md).
> A certificate (below) only makes the warning fade over time, as downloads build reputation.

Unsigned downloads make Windows show "Windows protected your PC" (SmartScreen), and some antivirus apps are
stricter with them. The release workflow can sign `Autoclicker.exe`, the portable exe and the installer,
but only when signing secrets are set. Without them it builds unsigned, exactly as before.

Signing happens in `build.sh` (the app is signed before the installer embeds it) with
[Jsign](https://github.com/ebourg/jsign), which runs on the Linux build machine and talks to cloud signing services.

## 1. Get a certificate

Since June 2023 code signing keys must live in secure hardware, so you can't buy a plain `.pfx` file any more.
Pick a service that signs in the cloud:

| Option | Rough cost | Notes | `SIGN_STORETYPE` |
|---|---|---|---|
| [Azure Artifact Signing](https://learn.microsoft.com/azure/artifact-signing/quickstart) (was Trusted Signing) | Basic plan, about $10 a month | Cheapest. Identity check by Microsoft. Individual developers were limited to the US and Canada; organizations also in the EU and UK. Check when you sign up. | `TRUSTEDSIGNING` |
| [SSL.com eSigner](https://www.ssl.com/esigner/) | Yearly OV certificate plus eSigner plan | Works for individuals in more countries. | `ESIGNER` |
| [Certum SimplySign](https://www.certum.eu/en/code-signing-certificates/) | Yearly, has a cheaper open source developer option | EU based. | `CERTUM` |
| [DigiCert KeyLocker](https://docs.digicert.com/en/digicert-keylocker.html) | Yearly OV or EV certificate | Most expensive. | `DIGICERTONE` |

Any certificate starts with no SmartScreen reputation: the warning fades as more people download signed releases.

## 2. Add the secrets

GitHub repository > **Settings > Secrets and variables > Actions > New repository secret**.
Never put these in a file, an issue or a chat.

| Secret | What goes in it | Azure Artifact Signing example |
|---|---|---|
| `SIGN_STORETYPE` | The service type from the table above | `TRUSTEDSIGNING` |
| `SIGN_KEYSTORE` | The service endpoint or keystore name | `weu.codesigning.azure.net` (your account's region) |
| `SIGN_ALIAS` | Which certificate to use | `<account name>/<certificate profile name>` |
| `SIGN_STOREPASS` | The password or API credentials | `<tenant id>\|<client id>\|<client secret>` of an app registration with the "Artifact Signing Certificate Profile Signer" role |
| `SIGN_TSA` | Optional timestamp server. Leave it out to use DigiCert, then Sectigo | |

For the other services, see the [Jsign documentation](https://ebourg.github.io/jsign/) for what goes in each field.

Signing turns on when `SIGN_STORETYPE` and `SIGN_ALIAS` are set. Delete them to turn it off.

## 3. Check it

1. **Actions > Build and release > Run workflow** (on any branch: only `main` publishes a release).
2. The log says "Signing is on" and "Signed: out/Autoclicker.exe".
3. Download the build artifact. Right-click each exe > **Properties > Digital Signatures**: your name is listed, with a timestamp.
4. Install with the signed setup, then let the app update itself once to check that updates still work.
