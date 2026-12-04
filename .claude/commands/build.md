Build Halloumi.Shuffler (compile only — does NOT deploy). Builds 64-bit; pass `x86` for 32-bit.

Run the following command with the **PowerShell** tool (not Bash: Git Bash rewrites `/c` and `/d` into drive paths) and show the output:

```powershell
cmd /c "cd /d e:\Github\Halloumi.Shuffler && .\build.bat < NUL"
```

Keep the `.\` — Claude Code sets `NoDefaultCurrentDirectoryInExePath`, so cmd won't find a bare `build.bat` in the current folder. `< NUL` stops build.bat's `pause` from waiting. For a 32-bit build (only when the user asks for x86 / x32), run `.\build.bat x86 < NUL` instead.
