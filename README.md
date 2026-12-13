# Air Ninja (Fruit Ninja VR / Air-Sword Edition)

A stylized 3D Fruit Ninja game built in **Unity 6** (Built-in Render Pipeline) with **real-time 3D mesh slicing**, single-player & multiplayer modes, and a **phone-as-a-sword ("Air Sword")** wireless controller over HTTPS/WebSockets.

---

## Features

- **Play Solo or Local Multiplayer:**
  - **Classic Mode** (3 lives, bomb = game over) & **Timed Mode** (60-second frenzy with bomb score penalties).
  - Play with your **Mouse**, one or more **Phones (Air Sword)**, or both together.
- **Built-in Air-Sword Server (Zero External Dependencies):**
  - Hosts an embedded C# HTTPS + WebSocket (`wss://`) + `/pkt` fallback server directly inside the game on port `8443`—no Python installation needed for exported builds.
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
3. When prompted by **Windows Defender Firewall**, allow access on **Private** networks so phones on your LAN can reach port `8443`.

### Connecting Your Phone (Air Sword)

1. Connect your PC and phone to the **same Wi-Fi network** (or mobile hotspot).
2. In the game, open **Multiplayer** (or **Pause** during a match) to view the connection URL:
   - Alias URL: `https://<pc-name>.local:8443` (e.g. `https://tnt.local:8443`)
   - Direct LAN IP fallback shown in parentheses: `https://<LAN-IP>:8443`
3. Open the URL in your phone's browser and accept the self-signed certificate prompt once.
4. Enter your Ninja name and tap **Start Sword**.

> **Troubleshooting:**
> - If `.local` shows *"DNS address could not be found"* on Android, turn off **Private DNS** (and Chrome's *Use secure DNS*) or use the fallback `https://<LAN-IP>:8443` URL directly.
> - If the browser cannot reach the PC at all, make sure your Windows Wi-Fi profile is set to **Private** (not Public) and TCP port `8443` is allowed in Windows Firewall.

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
