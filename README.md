# Loadout

One app that installs, updates and removes [Mickey Perry's](https://mickeyperry.github.io) tools for After Effects, Premiere Pro, music and Windows. You can also point it at your own folders of plug-ins and scripts.

![Loadout](docs/screenshot.png)

## Install

1. Download **[Loadout.exe](https://github.com/mickeyperry/loadout/releases/latest/download/Loadout.exe)** and double-click it.
2. Windows may say "Windows protected your PC", because the app isn't code-signed. Click **More info > Run anyway**.

It installs for your Windows account only, without admin. Windows 10 or 11, 64-bit. Windows 10 may need the free [WebView2 Runtime](https://go.microsoft.com/fwlink/p/?LinkId=2124703); Loadout tells you if so.

## The tools

| Tool | For | What it does |
|---|---|---|
| [Piece Maker](https://github.com/mickeyperry/piece-maker) | After Effects | Rebuilds a PSD as separate, animation-ready layers |
| [RenderGever](https://github.com/mickeyperry/rendergever) | After Effects | Renders the queue in the background while you keep working |
| [TikTalk](https://github.com/mickeyperry/TikTalk) | After Effects | TikTok-style animated captions |
| [Whisper Captions](https://github.com/mickeyperry/whisper-captions) | After Effects | Local transcription to captions, with Hebrew support |
| [EzDepth](https://github.com/mickeyperry/ezdepth) | After Effects | Depth maps of your comp |
| [Isaac3D](https://github.com/mickeyperry/isaac3d) | After Effects | 3D rigid-body physics |
| [Physics](https://github.com/mickeyperry/ae-physics) | After Effects | 2D physics |
| [AE Paste Image](https://github.com/mickeyperry/ae-paste-image) | After Effects | Pastes the clipboard image into your comp |
| [PDF to AE](https://github.com/mickeyperry/pdf-to-ae) | After Effects | Right-click a PDF, get an image sequence |
| [AE MCP Watcher](https://github.com/mickeyperry/ae-mcp-watcher) | After Effects | Lets an AI agent drive After Effects |
| [Mr. Bin](https://github.com/mickeyperry/premiere-bin-sorter) | Premiere Pro | Sorts the project into bins |
| [Astral Throat](https://github.com/mickeyperry/astral-throat) | Music | Throat-singing vocal synth, VST3 and standalone |
| [Warp](https://github.com/mickeyperry/warp) | Windows | Opens Google Drive links as Explorer folders |
| [HebrewFix](https://github.com/mickeyperry/hebrew-fix) | Windows | Fixes text typed in the wrong keyboard layout |

## My Folders

Add a folder and Loadout lists what's in it, ready to install:

- **After Effects files.** Plug-ins (`.aex`), scripts and panels (`.jsx`, `.jsxbin`), presets (`.ffx`) and zips with any of them go to the right place in the After Effects version you choose.
- **Something else.** Any files, for any program. You pick the folder they go to.

If a file is replaced, the old one is kept in `%LOCALAPPDATA%\Loadout\replaced`. Remove takes out only what Loadout added.

## Safety and privacy

- Tools are downloaded only from this GitHub account. Each one has a SHA-256 checksum in [the catalog](app/catalog.json), and a file that doesn't match is deleted and never run.
- Loadout connects to GitHub to read the catalog and download tools. It has no accounts, tracking or analytics. Some tools download their own components when you install or first use them, and their pages say so.
- Admin rights are only asked for where Windows requires them: After Effects plug-ins and Astral Throat.
- To load panels that aren't signed by Adobe, installing a panel turns on Adobe's `PlayerDebugMode` setting for your account.

## Uninstall

**Settings > Apps > Loadout.** The tools you installed stay. Remove those in Loadout first if you don't want them.

## Build

`build.ps1` makes `dist\Loadout.exe` with the C# compiler that comes with Windows. `tools/release.ps1` publishes a new version of a tool and updates the catalog. Other software that ships with Loadout is listed in [THIRD_PARTY.md](THIRD_PARTY.md).
