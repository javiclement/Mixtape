# Mixtape

A minimalist, portable Windows desktop app to download YouTube Music albums, playlists, and tracks as **MP3 (highest V0 quality)** with **embedded 1:1 square cover art**, metadata tags, and clean folder organization — zero installation and zero trace left on the host PC.

## Features

- **100% Portable**: Native WPF (.NET Framework 4.x) single executable (`~150 KB`) that does not extract files to `%TEMP%` and writes nothing to the Windows Registry or `AppData`.
- **Album & Track Preview**: Paste any album or playlist URL to inspect its square cover art, title, artist, release year, total duration, and full tracklist before downloading.
- **MP3 + 1:1 Cover Art**: Extracts the best available audio to MP3 (`--audio-quality 0`), center-crops artwork to a square (`crop=ih:ih`), embeds it into every track, saves `cover.jpg` inside the album folder, and automatically cleans up temporary playlist thumbnail folders.
- **Database Tag Normalization (Navidrome / Symphonium Ready)**: Queries **MusicBrainz** and **iTunes Search** after download to normalize album, album artist, track artist, year, track/disc numbers, and genre, strips all comments/residual `yt-dlp` tags, writes clean ID3v2.3 tags via FFmpeg, and normalizes the album folder name.
- **Auto-Move to Local / Network Folder**: Optional toggle to automatically move the finished, tagged album folder to a local or SMB/UNC network path (e.g., `\\SERVIDOR\Musica`).
- **Automatic First-Run Bootstrap**: If `yt-dlp.exe` or `ffmpeg.exe` / `ffprobe.exe` are not found locally or in `PATH`, **Mixtape** downloads them automatically from their official GitHub releases into the portable folder.
- **Built-in `yt-dlp` Updater**: Checks `yt-dlp/yt-dlp` releases on GitHub and updates in place with SHA-256 verification.
- **Quick YouTube Music Access**: One-click button to open `https://music.youtube.com/explore` in your browser.

## Quick Start

1. Download `Mixtape.exe` from **[Releases](../../releases)**.
2. Place it in any folder (or on a USB flash drive).
3. Launch `Mixtape.exe` — on first run it will automatically fetch `yt-dlp` and `FFmpeg` into the same directory.
4. Paste an album or playlist URL, click **Detectar disco**, and then **Descargar CD**.

## Build from Source

Requires Windows 10/11 (uses the built-in .NET Framework 4.x `csc.exe` compiler):

```powershell
powershell -ExecutionPolicy Bypass -File .\src\build.ps1
```

This compiles `Mixtape.exe` in the project root.

## Credits & Third-Party Dependencies

- [yt-dlp](https://github.com/yt-dlp/yt-dlp) (Unlicense) — media extraction and download engine.
- [yt-dlp/FFmpeg-Builds](https://github.com/yt-dlp/FFmpeg-Builds) — portable Windows FFmpeg/FFprobe builds (downloaded on demand at runtime).
