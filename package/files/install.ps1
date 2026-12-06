$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
Write-Host "Charlie Murder Mod Menu - installer" -ForegroundColor White
Write-Host ""

# 1. Find the game in any Steam library
$game = $null
$steam = $null
try { $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamPath } catch {}
$libs = @()
if ($steam) {
  $libs += $steam
  $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
  if (Test-Path $vdf) {
    foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) { $libs += ($m.Groups[1].Value -replace '\\','\') }
  }
}
foreach ($l in $libs) {
  $c = Join-Path $l 'steamapps\common\Charlie Murder'
  if (Test-Path (Join-Path $c 'CharlieMurder.exe')) { $game = $c; break }
}
if (-not $game) {
  Write-Host "Couldn't find Charlie Murder automatically. Pick the game folder (the one with CharlieMurder.exe)."
  Add-Type -AssemblyName System.Windows.Forms
  $d = New-Object System.Windows.Forms.FolderBrowserDialog
  $d.Description = 'Pick the Charlie Murder folder (contains CharlieMurder.exe)'
  if ($d.ShowDialog() -eq 'OK' -and (Test-Path (Join-Path $d.SelectedPath 'CharlieMurder.exe'))) { $game = $d.SelectedPath }
  else { Write-Host "No game folder picked - nothing installed." -ForegroundColor Red; exit 1 }
}
Write-Host "Game found: $game"

# 2. Copy the files (ask for admin only if the folder needs it)
function Copy-Mod {
  param($game, $src)
  New-Item -ItemType Directory -Force (Join-Path $game 'ModMenu') | Out-Null
  $exe = Join-Path $game 'CharlieMurder_ModMenu.exe'
  if (Test-Path $exe) {
    try { Remove-Item $exe -Force } catch { Move-Item $exe ($exe -replace '\.exe$', '.old') -Force }
  }
  Copy-Item (Join-Path $src 'CharlieMurder_ModMenu.exe') $game -Force
  Copy-Item (Join-Path $src 'ModMenu\*') (Join-Path $game 'ModMenu') -Force
}
try { Copy-Mod $game $src }
catch {
  Write-Host "Need permission to write to the game folder - Windows will ask..."
  $cmd = "& { `$ErrorActionPreference='Stop'; New-Item -ItemType Directory -Force '$game\ModMenu' | Out-Null; Copy-Item '$src\CharlieMurder_ModMenu.exe' '$game' -Force; Copy-Item '$src\ModMenu\*' '$game\ModMenu' -Force }"
  $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-Command',$cmd
  if (-not (Test-Path (Join-Path $game 'CharlieMurder_ModMenu.exe'))) { Write-Host "Install failed." -ForegroundColor Red; exit 1 }
}
Write-Host "Files copied."

# 3. Back up the save (once)
$saveDir = Join-Path $env:APPDATA 'CharlieMurder'
$save = Join-Path $saveDir 'game.sav'
$bak = Join-Path $saveDir 'game.sav.backup-before-modmenu'
if ((Test-Path $save) -and -not (Test-Path $bak)) { Copy-Item $save $bak; Write-Host "Save backed up." }

# 4. Desktop shortcut
$desk = [Environment]::GetFolderPath('Desktop')
$ws = New-Object -ComObject WScript.Shell
$lnk = $ws.CreateShortcut((Join-Path $desk 'Charlie Murder (Mod Menu).lnk'))
$lnk.TargetPath = Join-Path $game 'CharlieMurder_ModMenu.exe'
$lnk.WorkingDirectory = $game
$lnk.IconLocation = (Join-Path $game 'CharlieMurder_ModMenu.exe') + ',0'
$lnk.Save()

Write-Host ""
Write-Host "Done! Use the 'Charlie Murder (Mod Menu)' shortcut on your desktop. Press F1 in game." -ForegroundColor Green
