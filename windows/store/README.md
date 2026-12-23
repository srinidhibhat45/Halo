# Halo in the Microsoft Store

The Store edition is the same app in Microsoft's package format (MSIX). Microsoft signs it, installs
its updates and shows no SmartScreen warning. The normal `HaloSetup.exe` is not affected.

| File | What it is |
|---|---|
| `store.json` | Halo's identity in the Store. Partner Center gives you these four values. |
| `AppxManifest.xml` | What Windows needs to know about the package. Filled in from `store.json`. |
| `listing.md` | Text to paste into the Store page and the submission form. |
| `../build/pack-store.ps1` | Builds the package. |
| `../build/test-store.ps1` | Installs and checks it on a throwaway machine (CI does this on every push). |

## Submitting it the first time

1. **Open a developer account.** Go to <https://storedeveloper.microsoft.com>, choose an individual
   account and sign in with your Microsoft account. It is free. Microsoft checks your ID and a selfie.
2. **Reserve the name.** In [Partner Center](https://partner.microsoft.com/dashboard): **Apps and
   games › New product › MSIX or PWA app**. Microsoft owns the trademark "Halo" for its games, so
   this edition is called FlickRing. If that is taken, choose another name for the next step. The reservation lasts three months.
3. **Copy the identity.** Open the product's **Product identity** page and copy into `store.json`:
   | Partner Center | `store.json` |
   |---|---|
   | Package/Identity/Name | `identityName` |
   | Package/Identity/Publisher (starts with `CN=`) | `publisher` |
   | Package/Properties/PublisherDisplayName | `publisherDisplayName` |
   | The name you reserved | `displayName` (Halo's own windows and menus use it too) |

   These values are public; they are not passwords.
4. **Build the package.** On GitHub: **Actions › Microsoft Store package › Run workflow**, then download
   the result. Or on a PC with the .NET 10 SDK: `./build/pack-store.ps1 -Version 1.0.0`, which writes
   `artifacts/store/Halo-store-1.0.0.msix`.
5. **Start a submission** in Partner Center. Upload the `.msix` under **Packages** and fill in the rest
   from `listing.md`. Partner Center may warn that `runFullTrust` needs approval; that is normal for
   desktop apps, and `listing.md` has the explanation to paste.
6. **Submit.** Microsoft's review usually takes a few working days.

## Updates

Raise `VERSION`, build the package again and create a new submission with it. Every package needs a higher
version than the last. The Store edition never uses GitHub Releases.

## What differs from the normal edition

- **Updates** come from the Store, so there is no update check. *Check for Updates* opens the Store.
- **Start with Windows** is a startup task. If someone switches it off in Windows' Settings › Apps ›
  Startup, only they can switch it on again, there.
- **Settings** live in the app's private folder and are removed with the app. If `%APPDATA%\Halo` already
  exists, from the edition on GitHub, both editions use that one and it stays when either is removed.
- **Running both:** only one runs at a time; starting the second opens the first one's settings.
- **Dark Mode** is switched through `reg.exe`, because a package's own registry changes stay private to it.

The code for this is in `src/Halo.App/Platform/Store` and behind `#if STORE`.
