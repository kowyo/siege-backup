# Siege Backup

Back up and restore Rainbow Six Siege settings and equipped operator customization on Windows without a terminal.

[Download the Windows x64 installer](https://github.com/kowyo/rainbow-six-config-backup/releases/latest/download/SiegeBackupSetup-x64.exe)

![Siege Backup in dark mode, with the Back up and Restore panels](docs/siege-backup.png)

Run `SiegeBackupSetup-x64.exe` and open **Siege Backup** from the Start menu. The unsigned installer includes the .NET and Windows App SDK runtimes.

## Back up

1. Close Rainbow Six Siege.
2. Open Siege Backup and select **Create backup**.
3. Choose where to save the ZIP. It contains your `GameSettings.ini` and numbered Ubisoft Connect saves, including equipped operator skins and card backgrounds.

Use **Game folders** if your Documents or Ubisoft Connect save folders are in custom locations.

## Restore

1. On a new PC, install the same edition of Siege and sign in with the same Ubisoft account used for the backup.
2. Temporarily disable cloud save synchronization in Ubisoft Connect. Then fully quit Siege and Ubisoft Connect, including from the system tray. [Ubisoft cloud-sync guide](https://www.ubisoft.com/en-gb/help/connectivity-and-performance/article/disabling-cloud-sync-in-ubisoft-connect-pc/000063189)
3. Select **Open ZIP** for a backup ZIP or **Open folder** for an extracted backup. You can also open a GitHub ZIP or a local checkout of this repository to restore its saved profiles.
4. Select your Ubisoft account, review the file count, and choose **Restore files**. The app verifies the backup and keeps copies of any existing files it replaces. If Windows denies access, use **Restart as administrator** and reopen the backup.
5. Launch Siege and verify your settings and customization. Re-enable cloud sync once they look right. If Ubisoft Connect asks which save to keep, choose **Local save**. [Ubisoft local-save guide](https://www.ubisoft.com/en-gb/help/rainbow-six-siege/connectivity-and-performance/article/error-message-failed-to-load-player-profile-in-rainbow-six-siege/000061964)

## Repository snapshot

`Rainbow Six - Siege/` contains settings, launcher saves, and historical benchmark results. `manifest.json` records the file sizes and SHA-256 checksums. Launcher saves are grouped by Ubisoft account and game ID. Steam uses `1843`, and Ubisoft Connect and Epic use `635`.

## Build from source

The app in `app/` uses WinUI 3 and was scaffolded with Microsoft WinApp CLI. Install .NET 10 and Inno Setup 6 on a Windows development PC. [Microsoft WinApp CLI](https://github.com/microsoft/WinAppCli) · [Inno Setup](https://jrsoftware.org/inno-setup)

```powershell
.\app\Build-Installer.ps1
```

The build writes `app/artifacts/SiegeBackupSetup-x64.exe`.

Siege Backup is an independent utility. The Rainbow Six Siege wordmark belongs to Ubisoft. [Ubisoft’s Rainbow Six Siege site](https://www.ubisoft.com/en-us/game/rainbow-six/siege)
