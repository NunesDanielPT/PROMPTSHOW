<p align="center">
  <img src="assets/banner.png" alt="PROMPTSHOW — professional teleprompter" width="100%">
</p>

<p align="center">
  <a href="https://github.com/NunesDanielPT/PROMPTSHOW/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/NunesDanielPT/PROMPTSHOW?label=release&color=ff4d6d"></a>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-1f232c">
  <img alt=".NET 8 WPF" src="https://img.shields.io/badge/.NET%208-WPF-512bd4">
  <img alt="Outputs" src="https://img.shields.io/badge/outputs-HDMI%20%C2%B7%20NDI%20%C2%B7%20Blackmagic-ffb020">
  <a href="https://github.com/NunesDanielPT/launcher-catalog"><img alt="ShowKit" src="https://img.shields.io/badge/part%20of-ShowKit-ff4d6d"></a>
</p>

**PROMPTSHOW** is a teleprompter built for live events, conferences and broadcast. You write or paste the script in a Word-like editor, then run it on a mirrored prompter screen, an NDI source or a Blackmagic SDI/HDMI output. The speed is controlled from the keyboard, numpad, a foot pedal, a gamepad, your phone or Bitfocus Companion.

It is designed to be **fast to operate and hard to break**: one keypress jumps to any section, the editor is protected while you are live, everything is autosaved, and a crash never takes the script with it.

---

## ✨ Highlights

| | |
|---|---|
| 📝 **Word-like editor** | Fonts, sizes, colours, highlight, bold/italic/underline, alignment, bullets, line and paragraph spacing, UPPER/lower case, find & replace. |
| 📐 **What you see is what they read** | "Fit to prompter" view: lines break in the editor exactly as on the presenter's screen. |
| 📥 **Import anything** | Word `.docx`, `.rtf`, `.txt` and `.pdf`, plus drag & drop. Pasting from Word adapts dark text colours and font sizes to the prompter. |
| 🔑 **Jump keys ("chaves")** | Put the cursor in a paragraph, press `Ctrl+K`, and give it a `Shift+key` shortcut. When you are live, that shortcut jumps straight to the paragraph. Duplicate shortcuts are refused. |
| 🗒️ **Technical notes** | `Ctrl+M` turns a paragraph into a note for the operator. Notes are visible in the editor and never shown to the presenter. |
| 🎚️ **Smooth engine** | V-synced scrolling with configurable acceleration. Speeds 1–9 on the number row and numpad, fine `+ / −` adjustment, `→` forward and `←` reverse. |
| 🪞 **Every output its own way** | Horizontal mirror for beam-splitter glass, vertical mirror, rotation, safe area per output, and page aspect 16:9, 9:16 (phone), 4:3, 1:1, 21:9 or custom. |
| 📺 **Outputs** | Fullscreen screen/HDMI, test window, **NDI®** and **Blackmagic DeckLink / UltraStudio** (SDI/HDMI, scheduled playback). Several outputs can run at once. |
| 🎙️ **Voice follow** | Press `F7`: the text follows the presenter's voice and stops when they stop. Recognition is offline (Vosk) and only listens for the script's words. The engine (~60 MB) is **downloaded only when you turn it on**, with a live download log. |
| 🎓 **Guided introduction** | An illustrated walkthrough opens on first launch and can be reopened anytime from the **?** button. It ends with an example script that already has jump keys and a note. |
| 📱 **Remote control** | A phone remote page on your local network, Companion over HTTP or OSC, and Xbox/XInput gamepads. |
| 🎛️ **Controllers & templates** | vMix-style Controllers window: a drawing of your keyboard, Contour ShuttlePro v2 / ShuttleXpress, Xbox controller or MIDI device with each button's action printed on it. Click or press a button to change it, and keep as many templates as you like. |
| 🛟 **Safe for live shows** | Live mode with a protected editor, countdown, blackout, clock and elapsed/remaining time. Autosave with crash recovery, and errors are logged instead of closing the app. |
| 🔄 **Auto-update** | On startup PROMPTSHOW asks whether to install a new version. It never shows a dialog while you are live. |

---

## 🚀 Install

**Option 1 — ShowKit (recommended):** open [ShowKit](https://github.com/NunesDanielPT/launcher-catalog) and click **Install** on PROMPTSHOW. ShowKit also keeps it updated.

**Option 2 — Installer:** download `PROMPTSHOW-Setup-x.y.z.exe` from the [latest release](https://github.com/NunesDanielPT/PROMPTSHOW/releases/latest).

Requirements: Windows 10/11 (64-bit). Everything else is optional:

| Feature | Needs |
|---|---|
| NDI output | [NDI Runtime / NDI Tools](https://ndi.video) (free) |
| Blackmagic output | Blackmagic Desktop Video 12 or newer |
| Gamepad | Any XInput (Xbox-compatible) controller |
| Jog/shuttle | Contour ShuttlePro v2, ShuttlePro, ShuttleXpress (no Contour driver needed) |
| MIDI | Any MIDI controller (notes and CCs) |
| Voice follow | A microphone. The Vosk engine and a Portuguese or English model (~60 MB) are downloaded from *Settings › Voice* when you enable it |

---

## ⌨️ Keyboard (live mode)

Press **F5** to go live: the keyboard drives the prompter and the editor is locked. Press **Esc** or **F5** again to edit. Every key can be changed in *Settings › Keys*, and an action can have several keys.

| Key | Action |
|---|---|
| `Space` | Play / pause (with countdown when starting from the top) |
| `1`–`9` · `Num 1`–`Num 9` | Speed presets |
| `→` / `←` | Scroll forward / reverse |
| `↑` `↓` · `+` `−` | Faster / slower |
| `Ctrl+↑` / `Ctrl+↓` · mouse wheel | Back / forward one line |
| `PgUp` / `PgDn` | Back / forward one screen |
| `Home` / `End` | Start / end of the script |
| `Shift+⟨key⟩` | Jump to that key's paragraph |
| `Shift+←` / `Shift+→` | Previous / next jump key |
| `F6` | Jump to the editor cursor |
| `B` | Blackout (hide the text) |
| `F8` | Outputs on / off |
| `F7` | Voice follow on / off (Space or the arrows switch back to manual) |

**Editor:** `Ctrl+K` jump key · `Ctrl+M` technical note · `Ctrl+F` find & replace · `Ctrl+[` / `Ctrl+]` font size · `Ctrl+S` save.

---

## 📱 Phone remote & Companion

With *Settings › Remote control* enabled (on by default), open `http://<computer-ip>:8095` on any phone or tablet on the same network. Settings lists the exact addresses.

**Bitfocus Companion — Generic HTTP** (`GET` or `POST http://<ip>:8095/api/<command>`):

```
toggle  play  pause  forward  reverse  faster  slower
speed/1 … speed/9      speed/set/120      start  end
line/back  line/forward  screen/back  screen/forward
marker/1 … marker/N    marker/next  marker/prev
blackout  blackout/on  blackout/off
live  live/on  live/off  outputs/on  outputs/off
voice  voice/on  voice/off
cursor  position/50
```

`GET /api/state` returns JSON for feedback: playing, speed, preset, progress, remaining time, live, blackout and jump keys.

**OSC** (UDP `9095`): send the same commands under `/promptshow/`, with numbers as arguments, for example `/promptshow/speed 3`, `/promptshow/marker 2` or `/promptshow/blackout 1`.

**Gamepad:** by default `A` play/pause · `B` blackout · `X`/`Y` previous/next jump key · D-pad `←` `→` reverse/forward and `↑` `↓` speed · `LB`/`RB` one screen · `Start` top · `Back` live · left stick jogs the text by hand. Change any of it in **Controllers**.

## 🎛️ Controllers

Open **Controllers** at the top of the window. Pick a device on the left and you get a picture of it with what every button does written on top:

- **Keyboard**: a full keyboard showing each key's action alone, with Shift and with Ctrl.
- **ShuttlePro v2 / ShuttleXpress**: all buttons, plus the shuttle ring (hold to run at variable speed and direction, let go to stop) and the jog wheel (line by line or fine speed).
- **Xbox controller**: every button and the D-pad.
- **MIDI**: press a pad or knob and it appears; give it an action.

Click a button on the drawing, or simply press it on the device, then choose the action on the right. Each device ships with presets (for example *ShuttlePro v2 — prompter* and *ShuttlePro v2 — jump keys*). Edit one, **Save as new…**, keep several templates, and switch with **Use this one**. Templates can be exported and imported as `.json` to take them to another machine.

---

## 🖥️ Outputs

Configure them in *Settings › Outputs*. Each output has its own mirror, rotation and safe area.

| Output | Use it for |
|---|---|
| **Screen / HDMI** | Prompter monitors and HDMI/SDI cards that appear as a display. *Identify* shows each screen's number on that screen. |
| **Window** | Testing on a single monitor. |
| **NDI** | OBS, vMix, Resolume, Studio Monitor, or a tablet/phone with an NDI viewer. Resolution and fps are configurable. |
| **Blackmagic** | DeckLink / UltraStudio SDI or HDMI in 1080p25–60, 1080i50/59.94, 720p50/59.94 or 2160p25–50. |

All screen outputs show the same master page through the GPU, so they always show identical frames. NDI and Blackmagic frames are assembled from pre-rendered text tiles, so even 100-page scripts scroll at a steady frame rate.

---

## 🛠️ Build from source

```powershell
git clone https://github.com/NunesDanielPT/PROMPTSHOW
cd PROMPTSHOW
dotnet publish src/PromptShow/PromptShow.csproj -c Release -r win-x64 --self-contained true -o publish
```

**Releases:** bump `<Version>` in `src/PromptShow/PromptShow.csproj` and push to `main`. GitHub Actions builds the Inno Setup installer and publishes release `v<Version>`. ShowKit and PROMPTSHOW's auto-update pick it up from there.

```
src/PromptShow/
├── Core/      settings, keys, jump keys, .promptshow files, Word/PDF import, updater
├── Engine/    scroll engine + master prompter page
├── Output/    screen windows, NDI, Blackmagic DeckLink, tile renderer
├── Remote/    HTTP + phone page, OSC, gamepad
├── Voice/     on-demand Vosk install, microphone, script alignment
└── Dialogs/   settings, jump keys, find & replace
```

---

## 👤 Credits

Developed by **Daniel Nunes** — [github.com/NunesDanielPT](https://github.com/NunesDanielPT) · part of **ShowKit**.

<sub>NDI® is a registered trademark of Vizrt NDI AB. Blackmagic Design and DeckLink are trademarks of Blackmagic Design Pty. Ltd. PDF text extraction by [PdfPig](https://github.com/UglyToad/PdfPig) (Apache-2.0). Speech recognition by [Vosk](https://alphacephei.com/vosk) (Apache-2.0), downloaded on demand. Audio input by [NAudio](https://github.com/naudio/NAudio) (MIT).</sub>
