@echo off
setlocal
where.exe winget.exe >nul 2>&1
if errorlevel 1 (
    echo WinGet is required. Install or update App Installer from the Microsoft Store.
    pause
    exit /b 1
)

call :install yt-dlp.yt-dlp
if errorlevel 1 goto failed
call :install Gyan.FFmpeg
if errorlevel 1 goto failed
call :install DenoLand.Deno
if errorlevel 1 goto failed

echo.
echo Setup complete. You can return to aoym ytdl.
pause
exit /b 0

:install
winget.exe install --id %~1 --exact --source winget --scope user --accept-package-agreements --accept-source-agreements --disable-interactivity
set "aoym_setup_result=%errorlevel%"
if "%aoym_setup_result%"=="-1978335189" exit /b 0
exit /b %aoym_setup_result%

:failed
echo.
echo Setup failed. See the WinGet output above for details.
pause
exit /b 1
