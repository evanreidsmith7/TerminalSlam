# TerminalSlam

Press Enter in Windows Terminal and the whole window hops up and slams back down.

![A Windows Terminal window hopping up and slamming down each time Enter is pressed](media/slam.gif)

It works in every shell (PowerShell, Git Bash, WSL and so on) because it watches the Windows Terminal window, not the shell inside it.

## Install

You need 64-bit Windows 10 or 11, Windows Terminal and Git. The installer builds the program with the C# compiler that comes with Windows. Run these commands in PowerShell:

```powershell
git clone https://github.com/evanreidsmith7/TerminalSlam.git
cd TerminalSlam
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

This starts TerminalSlam and adds a shortcut to your Startup folder, so it also runs when you sign in. Keep the folder, because the program runs from it.

## Change the hop

Run the installer again with different numbers:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Up 12 -Ms 150 -Fps 60
```

| Option | Default | What it does |
|---|---|---|
| `-Up` | 8 | Height of the hop in pixels |
| `-Ms` | 100 | Length of the whole hop in milliseconds |
| `-Fps` | 60 | Frames drawn per second (0 draws every frame your monitor shows) |

## Stop or remove it

Stop it until you next sign in (the pause lets the hop from that Enter finish first):

```powershell
Start-Sleep 1; Stop-Process -Name TerminalSlam
```

Stop it and remove it from startup:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall
```

## How it works

- While Windows Terminal is focused, it listens for Enter using Windows raw input.
- On Enter, it moves the real window up and back down with `SetWindowPos`, then leaves it exactly where it was.
- If something else moves the window mid-hop, it stops and leaves the window alone.

**It listens to your keyboard, so here is what it does with it:** it only listens while Windows Terminal is focused, it ignores every key except Enter, and it never saves or sends anything. It is one short file, [TerminalSlam.cs](TerminalSlam.cs), so you can check for yourself.

## Limits

- Every Enter counts, including in vim or any other program running in the terminal. Alt+Enter (full screen) is the exception.
- Windows Terminal closes its own pop-ups when its window moves, so pressing Enter in one, such as the multi-line paste warning, may cancel it. Click the button instead.
- It probably won't work in a terminal running as administrator, because Windows keeps normal programs from controlling elevated windows.
- It may not start on a PC with Smart App Control turned on, because the program you build is not signed.
