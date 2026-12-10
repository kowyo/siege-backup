# Rainbow Six Siege International Configuration Backup

Initial backup captured on November 5, 2026 at 23:42:31 (UTC+08:00).

## Contents

The international edition backup contains account `GameSettings.ini` files, historical benchmark results, and local Ubisoft Connect saves. The saves under `Rainbow Six - Siege/Launcher Saves/<account>/<game ID>/` include equipped operator skins and card backgrounds. The game ID is `1843` for Steam or `635` for Ubisoft Connect and Epic.

`manifest.json` records each original file's full path, size, modification time, and SHA-256 checksum. `.gitattributes` prevents Git from changing line endings, preserving the backup bytes.

## Backup

Exit the game and Ubisoft Connect, open PowerShell in this repository, and run:

```powershell
.\Backup.ps1
```

The script copies the international edition directory from Windows Documents and the numbered `.save` files for matching Ubisoft account IDs. It verifies the copies and replaces `Rainbow Six - Siege/` and `manifest.json` with the new snapshot. The script prints the temporary recovery directory containing the previous snapshot.

For a custom installation or a preview:

```powershell
.\Backup.ps1 -GameDirectory 'D:\My Games\Rainbow Six - Siege'
.\Backup.ps1 -LauncherSaveDirectory 'D:\Ubisoft\Ubisoft Game Launcher\savegames'
.\Backup.ps1 -LauncherAccountId '2c10a7b7-1685-43ba-9bfc-4b367cb414ff'
.\Backup.ps1 -WhatIf
```

## Restore

Exit the game and Ubisoft Connect, then run:

```powershell
.\Restore.ps1 -WhatIf
.\Restore.ps1
```

The script verifies the selected backup files before writing, saves any current files it will replace in a temporary recovery directory, and restores account settings and launcher saves. It prints the recovery directory and rolls back files if restoration fails. Benchmark reports are retained for reference.

Settings go under your current Windows Documents folder and launcher saves go under the Ubisoft Connect `savegames` folder. The script uses the account and game IDs in the snapshot to rebuild those paths. To select one account or a custom destination:

```powershell
.\Restore.ps1 -AccountId '2c10a7b7-1685-43ba-9bfc-4b367cb414ff'
.\Restore.ps1 -GameDirectory 'D:\My Games\Rainbow Six - Siege'
.\Restore.ps1 -LauncherSaveDirectory 'D:\Ubisoft\Ubisoft Game Launcher\savegames'
```

Both scripts support Windows PowerShell 5.1 and PowerShell 7. `-BackupDirectory` selects an alternative repository folder. Use a private repository if you want to upload the snapshot, which includes account IDs and local paths.

## Verify a file

Run the following in PowerShell, replacing the example path with the file you want to check, and compare the result with its SHA256 value in `manifest.json`:

```powershell
(Get-FileHash -LiteralPath '.\path\to\GameSettings.ini' -Algorithm SHA256).Hash
```
