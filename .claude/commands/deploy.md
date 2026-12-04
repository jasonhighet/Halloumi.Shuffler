PRODUCTION DEPLOYMENT ONLY. Builds and copies the 64-bit Halloumi.Shuffler to %LOCALAPPDATA%\Halloumi\Shuffler64 (or, with the argument `x86`, the 32-bit one to %LOCALAPPDATA%\Halloumi\Shuffler).

WARNING: Do NOT use this as a build command. Use /build to compile and check for errors.
Only run this when the user has explicitly asked to deploy a tested, ready build.

Run the following command with the **PowerShell** tool (not Bash: Git Bash rewrites `/c` and `/d` into drive paths) and show the output:

```powershell
cmd /c "cd /d e:\Github\Halloumi.Shuffler && .\deploy.bat < NUL"
```

Deploy 64-bit unless the user asks for 32-bit (x86 / x32); then run `.\deploy.bat x86 < NUL` instead.
