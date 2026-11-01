# Microsoft account sign-in

MinePortal uses Microsoft authentication so you can launch Minecraft online with the account you own.

## Sign in

1. Open **Accounts** from the shell header (avatar / username), or use **Sign in with Microsoft** on Home when no account is connected.
2. Complete the Microsoft login in the in-app browser (WebView).
3. After success, your profile appears on Accounts and launches use that session.

MinePortal can restore the last signed-in account silently on startup when Settings lists an active account.

## Multiple accounts

- Add another account from **Accounts** (sign in again with a different Microsoft login).
- Switch the active account in Settings or Accounts before launching an instance.
- Sign out or remove an account from **Accounts**; removed accounts no longer contribute tokens to launch.

## Troubleshooting

| Issue | What to try |
|-------|-------------|
| Login window blank or stuck | Check network; retry. Corporate proxies may block Microsoft hosts. |
| “Login failed” after redirect | Confirm the Microsoft account owns Minecraft Java; try signing out and back in. |
| Custom OAuth app (developers) | Set `MINEPORTAL_MICROSOFT_CLIENT_ID` to your Azure app registration client id. |

Interactive WebView login is validated on Windows; Linux/macOS builds compile but CI does not run live OAuth there.

## Developers: live MSAL WebView tests

Unit tests cover redirect matching and WebView navigation policy without opening a browser window. Full interactive login is optional and **skipped in normal CI**.

To run the live-gated tests on Windows:

```powershell
$env:MINEPORTAL_LIVE_MSAL = '1'
dotnet test MinePortal.sln --filter "FullyQualifiedName~MsalWebViewE2ETests"
```

Those tests document the manual checklist: run the app (`dotnet run --project MinePortal/MinePortal.csproj`), open **Accounts**, choose **Sign in with Microsoft**, and confirm the account session after redirect. Automated WebView driving is not part of CI yet.

Optional OAuth client override for local dev (same as troubleshooting above): `MINEPORTAL_MSAL_CLIENT_ID` or legacy `MINEPORTAL_MICROSOFT_CLIENT_ID`.
