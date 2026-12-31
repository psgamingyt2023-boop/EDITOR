# Banasthali editor (Windows app)

A window onto the school's site. It opens the real site in edit mode and injects
the editing layer the site already serves, so what the office sees in the app is
exactly what visitors get.

- **Stack:** .NET 8 WinForms hosting WebView2 (the Edge engine already on Windows 10 and 11).
- **Built:** on GitHub Actions, `windows-latest`, `dotnet publish` to one self-contained `.exe`.
- **Talks to:** `api.php` on the site. Token in a header. Whole-document saves.
- **Local mode:** carries `php/php.exe`, so a folder on this PC can be edited with nothing installed.

## Build it

The build is reproducible from the repo. On any Windows machine with the .NET 8 SDK:

```bat
dotnet publish src\BanasthaliEditor.csproj -c Release -r win-x64 ^
  --self-contained true -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true -o ..\dist
```

Or push to `main` and download the artifact from the Actions run. The workflow
also fetches the static PHP build into `src/php/` so local mode works.

## Pairing

1. On the server (or in the site folder): `php tools/token.php` prints a token.
2. In the app: Site → Change site, paste the address and the token, Test, Save.
3. The app posts that token to `api.php?action=session` in a header, receives a
   signed 12-hour cookie, puts it in the web view and opens `/?edit=1`. The token
   is never part of a URL, a page or a log line.

For a folder on this PC, tick "Use a copy of the site on this PC" and pick the
folder. The app starts PHP itself on a free port.

## Notes

- The token is stored per Windows user in `%APPDATA%\BanasthaliEditor\settings.json`.
  For a shared machine, revoke it by running `tools/token.php` again on the server.
- No cloud service, no database, no subscription. Content lives beside the site.
