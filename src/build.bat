@echo off
rem Builds CharlieMurder_ModMenu.exe with the C# compiler built into Windows (.NET Framework 4).
rem Set GAME to your Charlie Murder folder if it's somewhere else.
if "%GAME%"=="" set GAME=C:\Program Files (x86)\Steam\steamapps\common\Charlie Murder
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -platform:anycpu -target:winexe -optimize -win32icon:icon.ico "-r:%GAME%\FNA.dll" -out:CharlieMurder_ModMenu.exe Core.cs Menu.cs Extra.cs V5.cs V6.cs Intro.cs Fair.cs -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll
pause
