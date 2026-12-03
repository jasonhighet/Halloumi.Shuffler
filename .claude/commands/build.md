Build Halloumi.Shuffler (compile only — does NOT deploy).

Run the following command with the **PowerShell** tool (not Bash: Git Bash rewrites `/c` and `/d` into drive paths) and show the output:

```powershell
cmd /c "cd /d e:\Github\Halloumi.Shuffler && .\build.bat < NUL"
```

Keep the `.\` — Claude Code sets `NoDefaultCurrentDirectoryInExePath`, so cmd won't find a bare `build.bat` in the current folder. `< NUL` stops build.bat's `pause` from waiting.
