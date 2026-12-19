# Changelog

All notable user-facing changes to **Dial** are documented in this file.

## [1.0.0-beta] - 2026-12-19
### Added
- Added a retro broadcast-style VU meter to the mini-player with an accurate dB scale (-48 to 0 dB) and fixed green, yellow, and red zones, plus a toggle in Settings to show or hide it.
- Added an off-air ON AIR badge when playback is stopped and a subtle click animation on the Play/Pause button.
### Changed
- First beta release ready for broader testing and fine-tuning; the executable is now named `Dialed In Radio.exe` while the app name remains **Dial**.
- Titlebar taglines now highlight *Dialed in* in italics, and the unfinished feedback button is hidden until it is ready.
- Updated mini-player buttons to match the main player and Windows 11 style, and automatically adjusted the mini-player height when the VU meter is hidden.
- Hovering over a station now displays its audio quality (kbps) as glowing colored text without a pill border.
- Cleaned up older name references from the favorites view mode labels.
### Fixed
- Kept the VU meter running smoothly across pause and resume by automatically reconnecting to the active audio session.
- Stabilized the now-playing area height, smoothed the ON AIR glow fade, and refined badge alignment.
- Fixed compact mini-player spacing so the Play/Pause button has full breathing room and is never clipped.
- Strengthened link and stream safety checks for safer everyday listening.

## [0.1.8-alpha] - 2026-12-15
### Added
- Mark stations as favorites with a gold star in Edit mode.
- Personalize stations with a custom icon or emoji and an optional description when adding or editing a preset.
- Adjust the volume in 5% steps by scrolling the mouse wheel over the volume slider in the main player and mini-player.
- Hover over any station to see its audio quality (kbps) in a color-coded badge.
### Changed
- Refined button styling, Dark Mode contrast, and smooth tab transitions.
### Fixed
- Settings cards, pop-up menus, and status labels now update immediately and consistently when switching between light and dark mode.
- Removed the brief visual flash when closing the station preset dialog.

## [0.1.7-alpha] - 2026-12-13
### Changed
- Updated application foundation for more reliable startup and smoother Windows 11 operation.
### Fixed
- Safer local data handling and stricter encrypted HTTPS checks when looking for updates.

## [0.1.6-alpha] - 2026-11-25
### Changed
- General improvements and minor fixes for a smoother, more reliable experience.
- Dial now officially targets Windows 11 (x64).

## [0.1.5-alpha] - 2026-11-25
### Changed
- Switched to a lightweight portable folder with loose app files instead of one large executable, reducing file size and preventing false antivirus alerts.
- Lighter background behavior, and updates now open safely and directly on the official GitHub release page.
### Added
- Dial is now open source under the GNU GPLv3 license.

## [0.1.3-alpha] - 2026-11-23
### Added
- Clicking the system tray icon now toggles Dial directly: bring it to the front or minimize it back to the tray.
- The mini-player now also displays the red ON AIR badge (plus buffering, stopped, or error status).
### Changed
- Easier to share via a compact zip package with clear startup instructions.
### Fixed
- Fixed the brief white flash when reopening from the tray and made background startup lighter.

## [0.1.2-alpha] - 2026-11-22
### Added
- Added automatic update checks (on startup, daily, weekly, or manual).
- Added an update dialog and a 'What's New' overview after updating.
### Changed
- Automated release packaging and verification for new versions.

## [0.1.1-alpha] - 2026-11-22
### Added
- The titlebar now shows the active station and current song.
- Added a red ON AIR badge to the player and the active favorite station.
- Look up the current song in Spotify, YouTube Music, Deezer, or Tidal with one click.
- Filter stations in Discover by minimum audio quality (e.g. 128 or 192 kbps).
### Changed
- Smoother volume control, faster tab switching, and more reliable long listening sessions.
- The titlebar feedback button is temporarily disabled until GitHub issue integration is ready.
### Fixed
- Fixed minor UI and translation issues and added an indicator dot for unread updates.

## [0.1.0-alpha] - 2026-11-21
### Added
- First official Alpha release combining all earlier test iterations.
