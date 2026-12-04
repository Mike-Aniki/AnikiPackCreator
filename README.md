<div align="center">

<img src="Assets/AppIcon.png" width="96" alt="Aniki Pack Creator">

# Aniki Pack Creator

A Windows editor for creating, previewing and exporting custom packs for **Aniki ReMake**, a fullscreen theme for Playnite.

<p>
  <a href="https://github.com/Mike-Aniki/AnikiPackCreator/releases/latest">
    <img src="Assets/DownloadButton.svg" alt="Download the latest release">
  </a>
  &nbsp;
  <a href="https://github.com/Mike-Aniki/AnikiPackCreator/releases">
    <img src="Assets/ReleaseButton.svg" alt="View all releases">
  </a>
</p>

**Windows x64 · Installer and portable ZIP**

</div>

## Download

| Download | How it works |
| --- | --- |
| **AnikiPackCreator-Setup.exe** | Choose an installation folder during setup. The installed Creator can download updates and lets you choose when to restart. |
| **AnikiPackCreator-Portable.zip** | Extract the ZIP and run `AnikiPackCreator.exe`. When an update is available, the Creator links to the download page. |

Change the interface language in **Settings → Creator language**. The Creator is available in English, French, Spanish, German, Brazilian Portuguese and European Portuguese.

## Create a pack

Choose an editor on Home, customize your content and save your project. When you are ready to export, enter the pack name, author, version and a description of up to 160 characters. Add a JPG or PNG preview of up to 20 MB. The Export screen shows what still needs to be completed.

| Pack | What you can customize | Project |
| --- | --- | --- |
| **Visual Pack** | Backgrounds and interface images across 16 views | `.avpc` |
| **Sound Pack** | Interface sounds, event sounds and ambient music | `.aspc` |
| **Color Pack** | Theme palettes, individual colors and gradients | `.acpc` |
| **Login Pack** | A muted video background for the login screen | `.alpc` |
| **Complete Pack** | A Visual Pack and a Login Pack, with optional Sound and Color Packs, in one ZIP | `.acmp` |

### Visual Packs

- Add images by dropping files into the editor or copying an image and pasting it with `Ctrl+V`.
- Reposition, zoom or flip each image. View it on its own or inside a reference scene from Aniki ReMake.
- Apply the same image to selected views or use it to fill empty slots. The verification gallery shows what is ready across **11 required and 5 optional views**.
- The editor shows the source and output dimensions and warns when an image will be enlarged.

| Special image | Export size |
| --- | --- |
| Settings background | 1920 × 1080 px |
| Login profile banner | 550 × 200 px |
| Home profile card (optional) | 1100 × 300 px |

Compatible versions of Aniki Helper still accept older 857 × 238 login banners. The theme can use the StatView fallback for packs without a dedicated Home profile card.

### Sound Packs

Customize any of the **22 audio slots** across interface sounds (11), events (7) and ambient music (4). Search by name, description or filename, listen to the original sounds and compare them with your replacements. Use the waveform to seek through a recording and adjust your listening volume. Sound effects export as WAV, music exports as MP3, and unchanged slots use the theme defaults.

### Color Packs

Start with the main colors and see the generated palette in reference scenes for the library, Home, panels, social features and game details. The **Expert Color Workshop** lets you find individual theme elements, edit solid colors or gradients, adjust transparency and compare the result with the original.

### Login Packs

Preview an MP4 on its own or with the login interface. Use playback and looping controls and check the codec, resolution, duration and size before export.

Login Packs accept **MP4 video under 50 MB**, encoded in **H.264 or H.265**. H.264 is recommended for playback compatibility. If a video is too large, the Creator can compress the full clip or a selected excerpt into a silent H.264 copy. It caps resolution at 1080p, preserves lower source resolutions and asks you to shorten the clip or choose another video if it cannot meet the limit within its quality settings.

### Complete Packs

Combine current projects or existing pack ZIPs. The Creator checks pack types, required content, previews and the total size before export. After installation, each included pack can be managed independently in Aniki Helper.

## Install or test a pack in Playnite

**Direct import and in-theme testing require Aniki Helper 2.0.7 or later.** The Creator can detect Playnite automatically. You can also select your installation folder under **Settings → Playnite folder**.

- **Import into Playnite** sends the pack to the matching library in Aniki Helper from the Export screen. You can then select and apply it in Aniki ReMake.
- **Test in theme** starts Playnite in fullscreen with a temporary preview of your pack. Close Playnite first so the Creator can start the test session. Your usual pack selection is used again when you launch Playnite normally.

You can also export the regular ZIP and import it from the matching pack library in **Aniki Helper settings** while Playnite is in Desktop mode.

## Projects and updates

You can save a project before it is ready to export, reopen it from Home or restore a supported exported ZIP from the **Project** menu. Recovery drafts can help you resume work after an unexpected shutdown.

**Keep the original project to update an existing pack.** Reopen it, make your changes and increase its version. The project keeps the same Pack ID so Aniki Helper can identify the update. A new project gets its own Pack ID.

| Shortcut | Action |
| --- | --- |
| `Ctrl+N` | New project |
| `Ctrl+O` | Open project |
| `Ctrl+S` | Save project |
| `Ctrl+Shift+S` | Save project as |
| `F11` | Toggle fullscreen |

## Share with the community

Choose **Share Community Pack** on the Export screen to prepare a submission. The Creator splits large uploads when needed. A GitHub account is required, and submissions are reviewed before appearing in the community catalog.

- [Browse Aniki Community Packs](https://github.com/Mike-Aniki/AnikiCommunityPacks)
- [Read the submission guide](https://github.com/Mike-Aniki/AnikiCommunityPacks/blob/main/CONTRIBUTING.md)

## Support

The **Support** tab includes guides for creating, installing, sharing and updating packs, plus troubleshooting and community links. To check for Creator updates, use **Settings → Application**.

- [Aniki ReMake](https://github.com/Mike-Aniki/Aniki-ReMake) — Fullscreen Playnite theme
- [Aniki Helper](https://github.com/Mike-Aniki/AnikiHelper) — Companion extension for installing and managing packs

Developed by Mike Aniki. Thanks to Ammz for the preview UI assets. Aniki Pack Creator is an independent application for Aniki ReMake.

## Build a Windows release

Build on Windows with the .NET 8 SDK and the [FFmpeg build inputs](Tools/README.txt). From the repository root, run:

```powershell
.\Build-WindowsRelease.ps1 -Version 3.0.2
```

The installer, portable ZIP and Velopack update files are generated in `publish/releases/3.0.2`. For GitHub releases with automatic updates, include the full `.nupkg` package and its matching `releases.win.json` alongside the installer and portable ZIP. The Windows build workflow also produces a release artifact.
