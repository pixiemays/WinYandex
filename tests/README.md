# WinYandex checks

Run these commands from the repository root with the .NET 8 SDK. Building the app requires Windows.

```powershell
dotnet build src/YMusic.WinUI/YMusic.WinUI.csproj -c Release -r win-x64
dotnet run --project tests/StreamFileInfo.Smoke -c Release
dotnet run --project tests/Regression -c Release
```

The smoke suite checks stream handling, playback order, version comparison and library rules. The regression suite compiles the service and view model sources with a synchronous dispatcher, fake HTTP responses and temporary storage. It covers late responses across account changes, OAuth callback validation and code exchange, search request counts, playlist edits, Spotify imports, cache migration, update decisions and persistence. Neither suite requires a user account.

## Windows release checks

- With a registered test client, set `YANDEX_CLIENT_ID` and `YANDEX_REDIRECT_URI` to its client ID and exact HTTPS callback URL. The built-in configuration expects `https://music.yandex.ru/`. The URL must have no query or fragment. Check the [Yandex ID authorization code flow with PKCE](https://yandex.ru/dev/id/doc/ru/codes/code-url) in both the system browser and WebView2. In the system browser, copy the full redirected address and click the paste button in WinYandex. Cancel and restart sign-in to check that the old address is rejected.
- Use two test accounts. Sign out while the library is loading, sign in to the other account and confirm that the previous profile, search history and likes never appear. The old shared search file is left untouched because its owner is unknown.
- With crossfade enabled, compare a manual transition and an automatic transition. Confirm that Slopless runs once per new track. Change stations during a pending load and check that only the new station contributes tracks. A long station keeps up to 100 played entries when replenished, plus the current track and upcoming entries.
- In an isolated Velopack installation, download an update, skip that version, exit and restart. Confirm the installed version is unchanged. Repeat with explicit approval for a different version. Disconnect the network and check that a failed update check is reported as a failure.
