<div align="center">

<img src="Assets/AppIcon.png" width="96" alt="Aniki Pack Creator">

# Aniki Pack Creator

**Personalize Aniki ReMake. Create your own packs for personal use or share them with the community.**

Create, preview and customize your packs in a dedicated visual editor. Save your work at any time and export a ZIP ready to import into **Aniki Helper**.

<p>
  <a href="https://github.com/Mike-Aniki/AnikiPackCreator/releases/latest">
    <img src="Assets/DownloadButton.svg" alt="Download latest release">
  </a>
  &nbsp;
  <a href="https://github.com/Mike-Aniki/AnikiPackCreator/releases">
    <img src="Assets/ReleaseButton.svg" alt="Open releases">
  </a>
</p>

**Windows · Portable · No installation required · English / French / Spanish**

</div>

---

## Create your pack

Choose what you want to personalize. Each pack can be created, exported and installed independently, or combined with other packs into a Complete Pack.

| | Pack | Customize |
|---|---|---|
| 🖼️ | **Visual Pack** | Backgrounds and interface images |
| 🔊 | **Sound Pack** | Interface sounds, event sounds and ambient music |
| 🎨 | **Color Pack** | Theme colors and gradients |
| 🎬 | **Login Pack** | Animated login background |
| 📦 | **Complete Pack** | Combine several matching packs into a single ZIP |

### How it works

1. Choose a pack type from the home screen.
2. Add and customize your content.
3. Preview the result and check that all required elements are ready.
4. Save your project to resume your work later.
5. Enter the pack details and choose a community preview image on the Export screen.
6. Export a ZIP for personal use or prepare your pack for community sharing.
7. Import the regular ZIP into **Aniki Helper** and apply your pack in Aniki ReMake.

The home screen provides quick access to every editor and your recent projects. Built-in guides are available in the **Support** tab if you need help getting started.

---

## Visual Packs

Customize **16 image slots** throughout Aniki ReMake: **11 required and 5 optional**.

- Drag and drop images directly into the editor.
- Preview images on their own or within simulated Aniki ReMake interface views.
- Reposition, zoom and flip images horizontally.
- View source and output resolutions, with warnings when an image needs to be upscaled.
- Reuse an image to fill empty slots automatically.
- Track required images and distinguish them from optional ones.
- Review cropped previews in a visual verification gallery before exporting.
- Automatically prepare images at the dimensions required by the theme.

### Special image dimensions

| Image | Output resolution |
|---|---|
| Login banner | 550 × 200 px |
| Home profile card (optional) | 1100 × 300 px |

Older 857 × 238 login banners remain supported by compatible versions of Aniki Helper. Existing packs without a dedicated Home profile card can use the StatView fallback.

**Project:** `.avpc`

---

## Sound Packs

Create your own sound experience with **22 customizable audio slots**.

| Category | Slots |
|---|---:|
| Interface sounds | 11 |
| Event sounds | 7 |
| Ambient music | 4 |

Every audio slot is optional. Customize just one sound or replace the entire soundscape.

- Clear descriptions explain when each sound is played in the theme.
- Listen to the original Aniki audio and compare it with your own files.
- Drag and drop replacement files directly onto their corresponding slots.
- Filter by category or search by name, description or filename.
- Preview audio with play, pause, restart and stop controls.
- View real audio waveforms, seek through playback and adjust the listening volume.
- Automatic audio format processing and validation.
- Sound effects are exported as WAV and ambient music as MP3.
- Unmodified slots continue to use Aniki's default audio.

The sound catalog includes the current panel-opening and secondary-view-closing cues. Legacy sound projects are migrated when opened.

**Project:** `.aspc`

---

## Color Packs

Create a complete theme palette in **Simplified mode**, then refine individual colors and gradients in the **Expert Color Workshop**.

The Creator automatically generates the rest of the Aniki ReMake palette and provides preview scenes for:

**Library · Home · Panels · Shortcuts and social · Game details**

The Expert Workshop combines element navigation, a live theme preview, a visual color picker, draggable gradient stops and before/after comparison. Existing projects remain supported.

**Project:** `.acpc`

---

## Login Packs

Create your own animated background for the Aniki ReMake login screen.

- Drag and drop an MP4 video into the editor.
- Preview the video on its own or with a simulated Aniki ReMake login screen.
- Play, pause, restart, seek and toggle looping.
- Preview your creation in fullscreen.
- View resolution, duration, codec, file size and audio track information.
- Check video compatibility before exporting.

**Requirements:** MP4 · H.264 / H.265 · Maximum 50 MB

H.264 is recommended for the best playback compatibility. H.265 preview playback depends on the video decoders installed on Windows. The login video is played without sound in Aniki ReMake.

**Project:** `.alpc`

---

## Complete Packs

Combine previously exported packs into a single ZIP for easy installation.

| Pack | Requirement |
|---|---|
| Visual Pack | Required |
| Login Pack | Required |
| Sound Pack | Optional |
| Color Pack | Optional |

- Drag and drop existing pack ZIPs into their corresponding slots.
- Choose from recently exported packs or browse for a ZIP.
- View the community preview, pack name, author, version and file size.
- Automatically validate imported pack types and contents.
- Track required packs and the combined size of the selected files.

After installation, each included pack remains independent. Users can replace one part of a Complete Pack without replacing the others.

**Project:** `.acmp`

---

## Save your projects

Project files let you resume editing without having to recreate your pack. You can save an unfinished project before all required content or export details are ready.

| Shortcut | Action |
|---|---|
| `Ctrl + N` | New project |
| `Ctrl + O` | Open project |
| `Ctrl + S` | Save project |
| `Ctrl + Shift + S` | Save project as |

The redesigned editors provide a dedicated **Project** menu and access to ZIP restoration. Recent projects can also be reopened directly from the home screen.

## Install a pack

1. Export a regular ZIP from Aniki Pack Creator.
2. Open Playnite in Desktop mode and go to the Aniki Helper settings.
3. Open the **Packs** section and import the ZIP.
4. Select and apply your pack in the Aniki ReMake settings.

Use a compatible version of Aniki Helper and Aniki ReMake for the type of pack you are importing.

## Export requirements

Before exporting, complete the required pack content and provide:

- Pack name
- Author name
- Version number
- Description (maximum 160 characters)
- Community preview image (JPG or PNG, maximum 20 MB)

The Export screen shows which requirements are still missing. The preview image is included in the exported pack.

## Share with the community

Sharing is optional. You can create and install packs exclusively for personal use.

If you want to publish your creation, use **Share Community Pack** on the Export screen. The Creator prepares the files required for submission to the community repository, including split archives when necessary.

A GitHub account is required to submit a pack. Community submissions are subject to validation and approval. Follow the contribution guide for the current submission procedure.

- **[Browse Aniki Community Packs](https://github.com/Mike-Aniki/AnikiCommunityPacks)**
- [Community contribution guide](https://github.com/Mike-Aniki/AnikiCommunityPacks/blob/main/CONTRIBUTING.md)

## Updating a pack

**Keep your original project file.**

Each project contains a persistent Pack ID used by Aniki Helper to recognize future updates.

To release an update, reopen the **same project**, make your changes and increase its version:

```text
1.0.0 → 1.1.0
```

Export the updated pack and, if it is published, submit the new version to the community catalog. A brand-new project receives a different Pack ID and is treated as a separate pack.

---

## Support

The built-in **Support** tab includes offline guides covering:

- Creating your first pack
- Installing a pack with Aniki Helper
- Sharing a pack with the community
- Updating a published pack
- Requesting the removal of a published pack
- Frequently asked questions and troubleshooting

You can also find community links, application information and the option to check for Creator updates in the same tab.

## Aniki ecosystem

- **[Aniki ReMake](https://github.com/Mike-Aniki/Aniki-ReMake)** — Fullscreen Playnite theme
- **[Aniki Helper](https://github.com/Mike-Aniki/AnikiHelper)** — Companion plugin used to install and manage packs
- **[Aniki Community Packs](https://github.com/Mike-Aniki/AnikiCommunityPacks)** — Browse and share community creations
- **[Aniki Pack Creator](https://github.com/Mike-Aniki/AnikiPackCreator)** — This project

Aniki Pack Creator is an independent application designed for Aniki ReMake and is not affiliated with Playnite.

---

<div align="center">

**Create it. Export it. Share it. Make Aniki yours.**

</div>
