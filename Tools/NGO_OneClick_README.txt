JUJUTSU DUEL - NGO FRIENDS LAN ONE-CLICK LAUNCHER
================================================

This launcher updates only the new Unity NGO test version.
It NEVER replaces or upgrades the old C++ LAN v8 version.

FIRST-TIME SETUP ON EACH PC
1. Extract JujutsuDuel_NGO_OneClick_Launcher.zip to any folder.
   Keep StartNgoLaptop.cmd / StartNgoHost.cmd and UpdateAndPlayNgo.ps1 together.
2. Install GitHub CLI (gh), then run "gh auth login" once.
   Your GitHub account must have access to the PRIVATE JujutsuDuel repository.
3. PC hosting the game: double-click StartNgoHost.cmd.
   Laptop joining the game: double-click StartNgoLaptop.cmd.
   On the FIRST client run, enter the host PC's current LAN IPv4 address.
4. The updater downloads the latest NGO test release, checks SHA-256,
   installs it to %LOCALAPPDATA%\JujutsuDuel\NgoFriends\Versions\, then starts it.
   Future runs only download a new version when one is published.

DEFAULT PORT
- UDP 27890; both PCs must use the same port and game version.
- To change the address/port, open Command Prompt in the launcher folder:
    StartNgoLaptop.cmd -ServerAddress 172.30.1.81 -Port 27890
    StartNgoHost.cmd -Port 27890
- To run without an update check if a version is already installed:
    StartNgoLaptop.cmd -Offline
    StartNgoHost.cmd -Offline
- To only update without launching:
    StartNgoLaptop.cmd -NoLaunch

NOTES
- Both host and guest need this updater. The old NGO game build does NOT update itself.
- If UDP 27890 is busy, close the old NGO host first (or choose a different port).
- Use private LAN only; never forward the prototype UDP port to the public internet.
- Private GitHub repository access is required for online updates.
- If connection fails, check both PCs are on reachable local networks,
  use the host's CURRENT IPv4 address, and allow only the game on trusted LAN
  in Windows Firewall. Do not disable the whole firewall.
- This is a TEST build: combat/VFX parity and 8-player performance remain under review.
- Existing C++ v8 StartLaptop.cmd and UpdateAndPlayLaptop.ps1 stay unchanged.