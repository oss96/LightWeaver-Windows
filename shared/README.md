# LightWeaver Core

This repository contains the shared .NET 10 services for LightWeaver. It
provides Jellyfin connections and sign-in, media metadata and browsing, downloads
and offline playback, settings persistence, and SyncPlay. Each app owns its UI,
native player host, updater and OS integration.

## Consume Core

Pin this repository as a submodule in the app. Reference
`src/LightWeaver.Core/LightWeaver.Core.csproj` from .NET clients.
`src/LightWeaver.Localization/LightWeaver.Localization.csproj` embeds the string
catalog for clients that use the .NET resolver. Other clients can read the same
JSON files directly.

Configure `UserDataProtection` with the app's OS-backed provider before loading or
saving protected credentials or settings. Pass the app's version to
`JellyfinService` for its client identification. Use `LoginFailure.Code` and its
arguments to choose a sign-in message in the app. The older display properties
for media, browse and downloads still depend on the catalog while clients are
migrated.

## Catalog and editor

`localization/catalog.json` holds the English strings and translator context.
Locale files are under `localization/locales`. Apps can add their own keys.
Each app checks the keys its source uses. Core checks that every checked-in locale
covers the complete catalog and preserves the placeholders. It also checks keys used
by shared code and the translation editor. Source paths are
translator hints supplied by the owning apps: `src/LightWeaver.WinUI` and
`src/LightWeaver.Windows` are the Windows app, `app-gtk` and `bridge` the Linux app.

Run the shared editor from this checkout:

```powershell
dotnet run --project tools/TranslationEditor
```

The editor saves into this checkout. `?changed=<commit>` takes a commit from
this repository. Give each new or changed translation the SHA-256 hash of its
English text in `sourceHashes`; without a matching hash the apps show English.
Complete a new locale before committing it. Commit the catalog changes here
before advancing the submodule pin in any consuming app.

## Verify

```powershell
dotnet build -warnaserror
Get-ChildItem tests -Filter *.csproj -Recurse | ForEach-Object {
    dotnet run --project $_.FullName --no-build
    if ($LASTEXITCODE -ne 0) { throw "Failed: $_" }
}
```

The imported history comes from the Core, localization and related test
paths of LightWeaver-Windows through `0ff08fbd6bf8999ae916e9c44355484a92f451d1`.
The historical snapshots are partial Windows trees. Standalone builds begin
with the first extraction commit.
