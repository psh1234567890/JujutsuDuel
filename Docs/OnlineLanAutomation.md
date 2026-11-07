# Automated LAN builds, releases, and laptop updates

## Goal

Do not manually copy a 166 MB game ZIP to the laptop for every change.
The desktop owns the native server, performs the complete one-PC automated
regression suite before a new binary release, and publishes versioned assets
to **private** GitHub Releases. The laptop authenticates to GitHub once using
the official GitHub CLI, verifies each new ZIP SHA-256, installs a new version
beside the old one, and launches the latest Unity client.

Repo: psh1234567890/JujutsuDuel (PRIVATE).
Source HEAD and every release should be identifiable by the tag
lan-v<onlineProtocolVersion>-<gitCommitShort>.

This is a MANUAL trigger build/release pipeline, not an always-running
background daemon. Developers or Codex launch PublishOnlineLan.ps1 after a
coherent tested source change is committed and pushed.

## Desktop: one click to play

Double-click desktop shortcut JujutsuDuel_LAN_Start.lnk, or run:

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/LaunchOnlineLan.ps1

The launcher chooses a private local Wi-Fi/Ethernet IPv4 (or accepts
-BindAddress), binds the v8+ C++ server on UDP port 27888, verifies its
listening endpoint and opens one desktop Gojo Unity client. It will NOT
kill or replace an existing game server/client. The server stops on its
own after 30 minutes (use -Seconds 3600 to extend). Logs and server traces
remain under Logs/OnlineLanManual/ and are ignored by Git.

No public IP binding, global firewall policy, or router port forwarding
is performed. A laptop can connect only if the private LAN/firewall permits
the UDP game port. If desktop DHCP IP changes, update the laptop
ServerAddress.txt (see below).

## Publish a new verified build

After committing/pushing relevant source changes:

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/PublishOnlineLan.ps1

The default command checks the private repository and protocol alignment,
runs Tools/BuildOnlineServer.ps1, builds Unity Windows from
OnlineDuelSetup.Build, runs all five existing online regressions
(Ao, combat, defense, Cleave and air movement) with two local client
processes, and only then packages and publishes GitHub Release assets:

- JujutsuDuel_LAN_Windows_x64.zip: complete Unity client folder and
  bundled server executable (release schema is versioned).
- SHA256.txt: SHA-256 for the ZIP.
- manifest.json: Git tag, protocol version, full Git commit, SHA-256,
  creation timestamp and test/build bypass indicators.

A failure must abort publication. The scripts do not stage/commit other
local changes, do not reset ProjectSettings and do not delete user art.
The exceptional -SkipBuild and -SkipTests flags are only for publishing
an **already verified, unchanged** binary, not the normal workflow.
-NoUpload prepares and verifies the distribution locally.

Do not start a publish build while an unrelated Unity Editor or live
JujutsuDuel server/client is running; native DLLs must not be replaced
under an active session. The publisher should enforce this safety.

## Laptop: ONE-TIME setup

1. Copy the small LaptopUpdater folder from the desktop once. It contains
   StartLaptop.cmd and UpdateAndPlayLaptop.ps1 (NO game ZIP needed).
   Keep the two files together.
2. Install the official GitHub CLI on the laptop. One Windows option:
      winget install --id GitHub.cli -e
3. Open a new PowerShell terminal and authenticate to GitHub using
   browser-based login, to the account with PRIVATE repo read access:
      gh auth login --hostname github.com --web --scopes repo
   Do NOT put GitHub tokens, codes, or passwords in game scripts.
4. Double-click StartLaptop.cmd. It downloads the most recent matching
   lan-vN-SHA release only if not already installed, checks the published
   SHA-256 and manifest, extracts to a temporary directory, moves the
   validated game to a version folder, and launches the Unity client.

Installed binaries go under:
%LOCALAPPDATA%\JujutsuDuel\OnlineLan\Versions\<release-tag>\

Older versions are intentionally retained for rollback. A new release
does not alter the currently running game. Failed downloads do not replace
the previous installation. No admin privilege is needed for game files.

If desktop LAN address changes, edit the user-local
%LOCALAPPDATA%\JujutsuDuel\OnlineLan\ServerAddress.txt to the
desktop's new private IP, or run
UpdateAndPlayLaptop.ps1 -ServerAddress 192.168.x.y to persist it.
Default first-time LAN address is 172.30.1.54, game UDP port 27888.

Private GitHub access is REQUIRED on the laptop because the repository is
private. It cannot use unauthenticated direct downloads. GitHub CLI
stores authentication outside the repository; no credentials are
committed or embedded in the updater.

## Test expectations and limitations

Routine releases: build + 5 two-client automated regression tests.
Major UI, animation or networking changes: manually QA separate desktop
and laptop after release. Automated two processes on one Windows machine
are not a substitute for cross-machine latency or visual judgment.

The Unity project contains substantial pre-existing untracked local art
and four modified ProjectSettings files. A binary packaged from that
local build may contain artifacts not reproducible from the Git tag
alone. Release manifests must not overclaim source reproducibility.

Current legacy screenshot artifacts of Ao are not guaranteed to show
correct human-visible 3D lighting/material quality. Keep manual visual
QA for those changes.
