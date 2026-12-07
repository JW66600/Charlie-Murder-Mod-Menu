@echo off
echo This removes the Charlie Murder mod menu. The game itself was never changed.
pause
del "%~dp0..\CharlieMurder_ModMenu.exe"
del "%~dp0..\CharlieMurder_ModMenu.old" 2>nul
del "%~dp0..\CharlieMurder_ModMenu.exe.old" 2>nul
del "%APPDATA%\CharlieMurder\modmenu.ini" 2>nul
del "%USERPROFILE%\Desktop\Charlie Murder (Mod Menu).lnk"
echo.
echo Mod menu removed. Start the game from Steam like normal.
echo (Your save backup is at %APPDATA%\CharlieMurder\game.sav.backup-before-modmenu)
pause
