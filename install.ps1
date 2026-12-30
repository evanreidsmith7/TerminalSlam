# Builds TerminalSlam, starts it, and makes it start when you sign in.
#
#   .\install.ps1                          install, or reinstall with the default hop
#   .\install.ps1 -Up 5 -Ms 120 -Fps 60    change the hop
#   .\install.ps1 -Uninstall               stop it and remove it from startup
param([double]$Up = 8, [double]$Ms = 100, [double]$Fps = 60, [switch]$Uninstall)
$ErrorActionPreference = 'Stop'

$exe = Join-Path $PSScriptRoot 'TerminalSlam.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'TerminalSlam.lnk'

# Let the hop from the Enter that ran this finish, or the window would be left partway up.
Start-Sleep -Seconds 1
# Only one copy can run at a time, so stop any copy, even one from another folder.
Get-Process TerminalSlam -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.Id; $_.WaitForExit() }

if ($Uninstall) {
    if (Test-Path $shortcut) { Remove-Item $shortcut }
    "TerminalSlam is stopped and will not start again. You can delete $PSScriptRoot."
    return
}

& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /optimize+ /target:winexe "/out:$exe" /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'TerminalSlam.cs')
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

$culture = [Globalization.CultureInfo]::InvariantCulture
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.Arguments = '--up {0} --ms {1} --fps {2}' -f $Up.ToString($culture), $Ms.ToString($culture), $Fps.ToString($culture)
$link.WorkingDirectory = $PSScriptRoot
$link.Description = 'Hops Windows Terminal when you press Enter'
$link.Save()

# Start it through Explorer so it does not belong to, or close with, this terminal.
Start-Process explorer.exe -ArgumentList "`"$shortcut`""
Start-Sleep -Seconds 2
$running = Get-Process TerminalSlam -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) { "TerminalSlam is running (process $($running.Id)) with $($link.Arguments), and starts when you sign in." } else { throw 'TerminalSlam did not start.' }
