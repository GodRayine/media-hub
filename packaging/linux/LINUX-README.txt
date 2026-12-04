Media Hub alpha2026.4.10.48 | Debian13 amd64, X11 | GPL-3.0-only

Run ./media-hub from the complete extracted directory. .NET10.0.12 is included;
no .NET SDK/system runtime or installed Windows VLC is needed.

System dependencies (Debian13 packages; install with your package manager):
  libx11-6 libice6 libsm6 libfontconfig1 libicu76 libssl3t64 libpulse0
  libvlc5 libvlc-dev libvlccore9 vlc-plugin-base vlc-plugin-video-output
  python3 util-linux xdg-utils libsecret-tools gnome-keyring
  fonts-noto-color-emoji (for emoji and ZWJ sequences in books)
Tested libVLC:3.0.24. Python3 runs preflight/user installer; util-linux provides
flock. An X11 desktop/session bus, audio server, and system browser are required
for their corresponding functions. Tray needs a StatusNotifier-compatible panel
(tested Xfce4.20); desktops without a tray should use --no-tray and full exit.
Wayland/ARM64/HDR/physical-GPU qualification is not implied by this x64 build.

User install/update: python3 install.py
Default program directory: ${XDG_DATA_HOME:-~/.local/share}/media-hub
Menu item: Media Hub; command: ~/.local/bin/media-hub
No sudo, system service, firewall changes or global SDK installation.
Close Media Hub completely before updating; a running installed copy blocks it.
Releases stay in releases/VERSION; current switches atomically after SHA-256
verification. Previous versions remain available:
  python3 install.py --rollback VERSION
Rollback is for an already installed version, with the same supported schema4. Do not roll back a schema4 profile to alpha30/schema3.
Uninstall program files/integration: python3 install.py --uninstall
Media and the separate profile are preserved. No automatic backup/media cleanup.

Installed media: program root/Media (separate from versioned binaries).
Portable media: Media beside executable. Override: --media-root /absolute/path
Default profile: ${XDG_DATA_HOME:-~/.local/share}/MediaHub
Override profile: --profile /absolute/path
Preserve covers, subtitles, SQLite/profile and recovery journal when moving data.
Case-sensitive Linux paths remain distinct (Case.mp4 and case.mp4).

Documents: PDF/EPUB/FB2, search/bookmarks/position, PDF annotations and immutable revisions.
Documents are ordinary files in Documents beside Media; preserve both data directories.
Unsupported EPUB CSS/DRM/OCR/signature editing are described in STAGE8-COMPLETION.md.
The embedded fonts cover the interface/Cyrillic; other glyphs use system fallback.
Install fonts-noto-color-emoji to display sequences such as woman-technologist.

Single click selects a card; double click/Enter opens the document or player. Folder tree
comes from actual Media subdirectories. Import (+) previews and copies files,
preserving originals. Torrent/magnet/HTTP queue and library use real data.
Saved HTTP/HTTPS sites open in the system browser; there is no embedded browser.
Close asks hide/exit; remembered choice/reduced movement can change in Settings.

This alpha is unsigned. publish-manifest.json verifies content integrity, not
publisher identity. Source and qualification: project docs/architecture/
STAGE8-COMPLETION.md (documents) and STAGE7-COMPLETION.md (previous OS qualification).
License: LICENSE; third-party notices: assets/CREDITS.html and
assets/Documents-THIRD-PARTY-NOTICES.txt.

External extensions: docs/INSTALL-DESKTOP.md; standalone SDK and human/AI guides ship separately.
Offline profile backup/inspect/restore uses the bundled runtime, no Python required:
  ./MediaHub.Desktop --profile-recovery backup --profile /absolute/profile --file /absolute/new.mhbackup --report /absolute/report.json
Close the app first. Media/Documents are backed up separately. Restore keeps the previous profile directory, disables third-party modules, pauses unfinished downloads and clears peer trust. Full steps: docs/BACKUP-RESTORE.md.
Desktop peer protected identity requires an unlocked Secret Service session; keys never travel in a backup. Phone integration and dependent Android qualification remain WIP.
