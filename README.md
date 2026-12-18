

[AirNinja_Demo.webm](https://github.com/user-attachments/assets/a0bb0a0e-95e9-42d3-852e-13e27833fdad)


# Air Ninja (Air-Sword Edition)

A stylized 3D fruit-slicing game built in **Unity 6** (Built-in Render Pipeline), inspired by *Fruit Ninja*, featuring **real-time 3D mesh slicing**, single-player & multiplayer modes, and a **phone-as-a-sword ("Air Sword")** wireless controller over HTTPS/WebSockets.

---

<video src="https://github.com/user-attachments/assets/3eb43319-f6b7-45eb-8507-f01dfb83f4eb" controls width="100%"></video>

---

## Features

- **Play Solo or Local Multiplayer:**
  - **Classic Mode** (3 lives, bomb = game over) & **Timed Mode** (60-second frenzy with bomb score penalties).
  - Play with your **Mouse**, one or more **Phones (Air Sword)**, or both together.
- **Built-in Air-Sword Server & QR Pairing (Zero External Dependencies):**
  - Hosts an embedded C# HTTPS + WebSocket (`wss://`) + `/pkt` fallback server directly inside the game on port `8443`—no Python installation needed for exported builds.
  - Displays an in-game **QR code** in the Multiplayer Lobby and Pause menu linking straight to your PC's local HTTPS URL.
  - Phone controller ([`PhoneController/sword.html`](PhoneController/sword.html)) supports **VR / Torch Pointer**, **Air Swing (Gyro)**, **Touchpad fallback**, custom **Ninja Name**, sensitivity adjustment, and re-centering.
- **Dynamic 3D Mesh Slicing & Visuals:**
  - Runtime planar mesh slicing ([`MeshSlicer.cs`](Assets/Scripts/MeshSlicer.cs)) with generated flesh caps, juice splatters, slash flashes, and painterly post-processing ([`PainterlyPostProcess.shader`](Assets/Shaders/PainterlyPostProcess.shader)).
  - 3D rotating showcase props on Main Menu, Pause Menu (fruits only), and Game Over.
- **In-Game Settings & Low-End Optimization:**
  - Accessible from Main Menu and Pause Menu (Mouse & Air-Sword compatible): **Graphics Quality** (`LOW` / `MEDIUM` / `HIGH`), **Painterly FX** (`ON` / `OFF`), **FPS Cap** (`60` / `30`), and **SFX Volume / Mute**.
  - Persistent single-player high-score tracking stored locally (`HighScoreDatabase`).

---

## Quick Start (Windows Release)

1. Download **`FruitNinja-Setup.exe`** (or **`FruitNinja-Windows.zip`**) from the [Releases](../../releases) page.
2. Run `FruitNinja-Setup.exe` (installs to `%LocalAppData%\Programs\Fruit Ninja` with Desktop & Start Menu shortcuts) or extract the `.zip` and launch **`Fruit Ninja.exe`**.
   - *Windows SmartScreen note:* Because the release binaries are not Authenticode-signed, Windows may show *"Windows protected your PC"*. Click **More info → Run anyway** if you trust the download.
3. When prompted by **Windows Defender Firewall**, allow access on **Private** and **Public** networks so phones on your Wi-Fi/hotspot can reach port `8443`.

### Connecting Your Phone (Air Sword)

1. Connect your PC and phone to the **same Wi-Fi network** (or mobile hotspot).
2. In the game, open **Multiplayer** (or **Pause** during a match) and **scan the QR code** with your phone's camera (or type the displayed URL):
   - Direct LAN IP URL (encoded in QR): `https://<LAN-IP>:8443`
   - Optional `.local` alias URL: `https://<pc-name>.local:8443` (e.g. `https://tnt.local:8443`)
3. Tap **Advanced → Proceed** on the one-time self-signed HTTPS certificate notice in your phone's browser. *(Intended for local home/hotspot LAN play only.)*
4. Enter your Ninja name and tap **Start Sword**.

> **Troubleshooting:**
> - If `.local` shows *"DNS address could not be found"* on Android, scan the QR code / open the `https://<LAN-IP>:8443` URL directly, or disable **Private DNS**.
> - If the browser times out completely, check **Windows Defender Firewall** and make sure the game (or Unity Editor in Play mode) is allowed on your current Wi-Fi profile (**Private** or **Public**), and verify your Wi-Fi/hotspot doesn't enable AP/client isolation.

---

## Running & Building from Source

- **Unity Version:** `6000.6.12f1` (Built-in Render Pipeline)
- **Scenes in Build:** `Assets/Scenes/FruitNinja.unity`, `Assets/Scenes/AirNinja.unity`

1. Open the project in Unity and press **Play**—[`AirSwordBridge.cs`](Assets/Scripts/AirSwordBridge.cs) starts the built-in HTTPS/WSS server automatically.
2. *(Optional standalone Python fallback)* If you ever run the controller server manually:
   ```shell
   pip install websockets
   python PhoneController/bridge.py
   ```
3. **Exporting a Windows Release:**
   - Use **`Tools → Fruit Ninja → Build Windows Release (EXE + ZIP + Setup)`** in the Unity Editor (implemented in [`AirSwordBuildProcessor.cs`](Assets/Editor/AirSwordBuildProcessor.cs)).
   - Outputs `Builds/Windows/Fruit Ninja.exe`, `Builds/FruitNinja-Windows.zip`, and `Builds/FruitNinja-Setup.exe` with `PhoneController/` bundled automatically.

---

## License, Credits & Legal Notices

### Code License
- Source code (`Assets/Scripts/`, `Assets/Editor/`, `Assets/Shaders/`, `PhoneController/`) is licensed under the **[MIT License](LICENSE)**.
- Core gameplay architecture originally based on [zigurous/unity-fruit-ninja-tutorial](https://github.com/zigurous/unity-fruit-ninja-tutorial) (MIT License).
- **Third-party assets** in `Assets/` (3D models, fonts, textures, and audio) are **not** covered by the MIT License and remain under their own respective licenses/EULAs listed below.

### Third-Party Assets & Attribution
- **Stylized Low-Poly Fruit Models (`Assets/Resources/StylizedFruits/`, CC-BY 3.0 / CC0):**
  - *Apple*, *Watermelon*, *Lemon* (+ custom stem/leaf), *Strawberry*, *Pineapple*, *Pear* (+ custom leaf) by **jeremy** via Poly Pizza ([CC-BY 3.0](https://creativecommons.org/licenses/by/3.0/))
  - *An Orange* by **Ivan Kraft** via Poly Pizza ([CC-BY 3.0](https://creativecommons.org/licenses/by/3.0/))
  - *Banana* by **Poly by Google** via Poly Pizza ([CC-BY 3.0](https://creativecommons.org/licenses/by/3.0/))
  - *Kiwi* & *Mango*: custom low-poly meshes (**CC0**)
  - Full model links are preserved in [`Assets/Resources/StylizedFruits/ATTRIBUTION.txt`](Assets/Resources/StylizedFruits/ATTRIBUTION.txt).
- **Font:** *Gang of Three* (`Assets/Fonts/go3v2.ttf`) by **Vic Fieger** (free for personal & commercial use).
- **Sound Effects (`Assets/Audio/`):**
  - `freesound_community-cutting-strawberries-35085.mp3` — Freesound Community / Pixabay.
  - `slice_*`, `swosh_*`, `bomb_*`, `click`, `error`, `slide_*`, `timer_over` — sourced via **Soundly** (royalty-free for synchronized use inside the compiled game under Soundly's EULA; **excluded from the MIT License** and not licensed for standalone redistribution or extraction).
- **Textures (`Assets/Textures/DojoWood/`):** Subject to their respective source asset license.

### Trademark Disclaimer
This is an unofficial, non-commercial fan/indie project inspired by *Fruit Ninja*. **"Fruit Ninja"** is a registered trademark of **Halfbrick Studios Pty Ltd**. This project is not affiliated with, sponsored by, or endorsed by Halfbrick Studios.
