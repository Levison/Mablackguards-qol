# Setup notes

These notes cover installing BepInEx and the QoL plugins into an existing Blackguards 2 install, then checking that the game still reaches the menu.

Cloud-machine preparation lives in [`.cursor/environment.json`](.cursor/environment.json). A Build uses that file to install the 32-bit runtimes, finish the Steam client update, and build the mod toolkit. Sign in to Steam and install Blackguards 2 yourself. Do not put Steam credentials in chat, logs, or this repo.

The working result, confirmed after the game was available on the test machine:

- Vanilla game reached the title screen.
- Patched BepInEx 5.4.23.6 loaded the battle-speed plugin.
- `BepInEx\LogOutput.log` showed `Battle speed plugin loaded` and, after F8, `Time scale set to 2x`, then `3x`, then `1x`.
- `BepInEx\config\qol.mablackguards.battlespeed.cfg` followed the same cycle.
- The main menu opened. At 2x and 3x the player window showed `Speed 2x` and `Speed 3x`. At 1x that label was gone.
- On the earlier test, New Game started the intro cinematic.

## What this game actually is

| Item | Value seen on the installed copy |
| --- | --- |
| Steam app | 314830 |
| Game folder | `C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2` |
| Executable | `Blackguards 2.exe`, 32-bit |
| Game version | 2.5.9139 |
| Engine | Unity 4.6.2f1, reported by BepInEx as `Unity v4.6.2.192254` |
| Runtime | Mono, CLR `2.0.50727.1433` |
| Managed assemblies | `Blackguards 2_Data\Managed\` |
| Unity log | `Blackguards 2_Data\output_log.txt` |
| Install size | about 10.5 GB |

Useful game types seen while inspecting the assemblies: `BattleController`, `BattleManager`, `IgnoreTimeScale`, `AnimationSpeedEffect`, `BattleCameraController`.

## Prerequisites

Blackguards 2 must already be installed. Close the game before installing the toolkit. After the game is installed, set Steam to Offline Mode before launching or testing. The game window has to be focused for keys such as F8 to reach the plugin.

On a cloud Windows machine, wait until the environment Build has installed the runtimes and finished the Steam client update. `SteamSetup.exe /S` installs only the bootstrapper, so the Build launches Steam once, waits for `package\steam_client_win32.installed`, and closes Steam without signing in. A person still signs in and installs the game. After that install, set Steam to Offline Mode. Steam has no `-offline` launch flag. The setup scripts set `WantsOfflineMode` to `1` in `Steam\config\loginusers.vdf` when `Blackguards 2.exe` is present and Steam has a remembered login.

On another Windows PC, install the game from Steam, then use the release installer. That installer installs missing 32-bit runtimes itself.

The test machine was Windows Server 2022. DirectX 9 ran through the software path. Windows audio services were stopped on the first test machine. Treat missing game audio as a machine issue until those services and `XAudio2_7` are both present.

## What failed

### Stock BepInEx 5.4.23.6

The 32-bit Windows build is the right family: `BepInEx_win_x86_5.4.23.6.zip` from [BepInEx v5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6). Doorstop did load. The preloader finished. Then the game crashed.

The crash was in `Chainloader.Initialize` -> `ThreadingHelper.Initialize` -> `GameObject.AddComponent` -> `mono_class_is_subclass_of`. Unity 4 is not ready for that helper this early. A crash dump folder from that attempt was named like `2026-12-23_111308`.

Do not use the x64 BepInEx zip. The game process is 32-bit.

### BepInEx 6.0.0-pre.2

`BepInEx-Unity.Mono-win-x86-6.0.0-pre.2.zip` got as far as the title screen, but the preloader failed earlier. HarmonyX / `MonoMod.Utils.ReflectionHelper` threw a null reference on this Mono 2.0 runtime, so the chainloader never ran. BepInEx 6 is the wrong branch for this game.

### Plugin loaded too early

After the ThreadingHelper patch, BepInEx with zero plugins reached the title screen. Adding the battle-speed plugin then crashed during `Chainloader.Start`. The plugin's `BaseUnityPlugin` object was created with `AddComponent` while `Application.cctor` was still running. A crash dump folder from that attempt was named like `2026-12-23_111756`.

The fix was to change the chainloader entry point after the first launch created `BepInEx\config\BepInEx.cfg`:

```ini
[Preloader.Entrypoint]
Type = MonoBehaviour
```

The default value is `Application`. Leave the `Method` value that BepInEx wrote. On this install that value was `.cctor`.

## Release install

Use the release installer instead of repeating the manual steps below.

1. Close the game.
2. Download `Install-Mablackguards.cmd` from the latest GitHub release: `https://github.com/Levison/Mablackguards-qol/releases/latest/download/Install-Mablackguards.cmd`
3. Run the CMD. Pass the game folder if Steam did not install it in the default library.

The CMD always downloads the latest `Mablackguards-qol.zip` from this repository and checks the published SHA256. The installer inside that zip installs missing 32-bit runtimes, installs BepInEx 5.4.23.6 x86, patches `ThreadingHelper.Initialize`, sets `[Preloader.Entrypoint] Type = MonoBehaviour`, and copies the plugin DLLs into the game's `BepInEx\plugins` folder.

`tools\build-release.ps1` builds that zip. The release workflow cuts a new tag and release with it when `main` changes.

On a cloud machine where the game is already present, `.cursor\install.ps1` builds that same zip from the checked-out source and runs the packaged installer. If the game is missing, it still builds the zip, then exits successfully and leaves the toolkit uninstalled.

## Working install order

1. Confirm the vanilla game launches and reaches **Press any key to enter**. If this fails, the game or its runtimes are not ready yet.
2. Close the game. Extract `BepInEx_win_x86_5.4.23.6.zip` into the game folder so `winhttp.dll`, `doorstop_config.ini`, and `BepInEx\` sit next to `Blackguards 2.exe`.
3. Back up the stock loader DLL:

```bat
copy "BepInEx\core\BepInEx.dll" "BepInEx\core\BepInEx.dll.original"
```

The unpatched file was 129024 bytes. The patched file was 128000 bytes.

4. Build and run the patcher from this repo:

```bat
tools\build-patcher.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
bin\PatchBepInExThreading.exe "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\core\BepInEx.dll"
```

The patcher uses `Mono.Cecil.dll` from `BepInEx\core`. It replaces the `ThreadingHelper.Initialize` call inside `BepInEx.Bootstrap.Chainloader.Initialize` with a nop. Running it twice is safe.

If `bin\PatchBepInExThreading.exe` fails with `Could not load file or assembly 'Mono.Cecil'`, copy `BepInEx\core\Mono.Cecil.dll` into `bin\` next to the patcher and run it again.

5. Optional, but useful on this machine: in `BepInEx.cfg`, set `[Logging.Console] Enabled = true` so the BepInEx console window appears.
6. Launch once through Steam with an empty `BepInEx\plugins` folder. Success is the title screen plus `Chainloader startup complete` in `BepInEx\LogOutput.log`.
7. Close the game. Set `[Preloader.Entrypoint] Type = MonoBehaviour`.
8. Build and copy the plugin:

```bat
tools\build-plugin.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
copy /Y bin\Mablackguards.BattleSpeed.dll "BepInEx\plugins\Mablackguards.BattleSpeed.dll"
```

9. Launch again. Success looks like this in `BepInEx\LogOutput.log`:

```text
[Info   :   BepInEx] Running under Unity v4.6.2.192254
[Info   :   BepInEx] CLR runtime version: 2.0.50727.1433
[Info   :   BepInEx] Loading [Blackguards 2 Battle Speed 0.1.0]
[Info   :Blackguards 2 Battle Speed] Battle speed plugin loaded. Press F8 to cycle 1x/2x/3x. Current scale: 1
[Message:   BepInEx] Chainloader startup complete
```

10. Focus the game window and press F8. The log should add `Time scale set to 2x`, and `BepInEx\config\qol.mablackguards.battlespeed.cfg` should contain `TimeScale = 2`.

## Build notes

There is no .NET SDK requirement. The .NET Framework compiler is enough:

`C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe`

The plugin must be compiled against the game's own `mscorlib.dll`, `System.dll`, and `UnityEngine.dll`, plus the installed `BepInEx\core\BepInEx.dll`. Use `/noconfig /nostdlib /platform:x86`. A normal desktop .NET Framework reference set is the wrong runtime for this Unity 4 player.

`tools\build-plugin.bat` and `tools\build-patcher.bat` both take the game folder as the only argument. Built files land in `bin\`, which is gitignored. Do not commit the game, BepInEx, or the built plugin DLLs.

Skipping `ThreadingHelper.Initialize` means BepInEx threading helpers are unavailable. The current plugin does not use them. A later plugin that needs `ThreadingHelper` will need a different Unity 4 workaround.

## Editing BepInEx.cfg

Windows PowerShell 5.1 `Set-Content` writes UTF-16 by default. That can break BepInEx config parsing. Edit `BepInEx.cfg` with a tool that preserves the encoding BepInEx wrote, or write UTF-8 without a BOM. After editing, confirm the file still starts with the BepInEx comment header and that the game creates `LogOutput.log`.

## Log lines that are not setup failures

These showed up on a successful launch:

```text
[Warning:  HarmonyX] AccessTools.Property: Could not find property for type UnityEngine.Application and name isBatchMode
```

Unity 4 has no `Application.isBatchMode`. HarmonyX warns and continues.

The BepInEx console also showed repeated Unity log errors from Daedalic banner and update requests: TLS authentication failures, then `Banner Request Failed, Retrying at next update in 5 seconds.` Those are failed HTTP calls from the old player. They did not stop the title screen or the plugin.

## Seeing and driving the game window

The game process can own two visible windows:

- `Blackguards 2`, the player, which filled the 1024x768 desktop
- `BepInEx 5.4.23.6 - Blackguards 2`, the console, when console logging is enabled

`Get-Process 'Blackguards 2'` often reports the console as `MainWindowTitle`, not the game. Enumerate windows for that process and pick the one titled exactly `Blackguards 2`.

A desktop screenshot can show Steam even while the game window exists, because Steam stays in front. `SetForegroundWindow` is not always enough. On the retest, `GetForegroundWindow` was Steam's **Friends List**, so Space and F8 never reached the game. Minimize these Steam windows before focusing the game:

- `Friends List`
- `Special Offers`
- `Steam`

Then attach to the game thread, call `SetForegroundWindow`, and confirm the foreground title is exactly `Blackguards 2` before sending a key. Capture that window with `PrintWindow`. `PrintWindow` with flag `2` (`PW_RENDERFULLCONTENT`) captured the Unity 4 frame on this machine.

Two Steam dialogs blocked the first launches after reinstall:

- **Steam - Cloud Conflict** / **Cloud Status: Out of sync**. Click **Play Anyway**. On the 1024x768 desktop that button sat near `(618, 468)`.
- **Steam Replay 2026**, a full modal over the desktop. Close it before judging the game window. While that dialog was up, the game window was minimized to an iconic rect around `-32000,-32000`. Restore the game window with `ShowWindow` before sending input. Do not treat a tiny `PrintWindow` capture as the game frame.

Input that was actually tried:

- **Space** dismissed **Press any key to enter** and opened the main menu.
- **Enter** did not activate the highlighted **New Game** button.
- A mouse click on **New Game** started the intro cinematic.
- **F8** reached the plugin when the game window was focused. The log recorded `Time scale set to 2x`, `3x`, and `1x`, and the on-screen label matched `Speed 2x` and `Speed 3x`.
- **ESC**, **X**, and **A** were not confirmed. The intro-skip attempt was interrupted by a machine reset. Try Space, X, A, and ESC if a later screen ignores Enter.

OCR on the 1024x768 frame missed the small menu labels until the menu region was cropped and scaled 3x. **New Game** sat near `(520, 412)` on that frame. Treat that point as a hint for this resolution, then confirm with a screenshot.

## After a machine reset

A Build restores the updated Steam client, the 32-bit runtimes, and the built mod toolkit. It does not restore a Steam sign-in or the Blackguards 2 files. After the VM disk is replaced, sign in, install the game, and run `.cursor\install.ps1` again. That install sets Steam to Offline Mode when a remembered login is present.

Before repeating BepInEx work, check that `Blackguards 2.exe` exists and that Steam is in Offline Mode.

## Fast checklist

1. Confirm Blackguards 2 is installed and Steam is in Offline Mode.
2. Install the toolkit with the release CMD, or with `.cursor\install.ps1` on a cloud checkout.
3. Launch through Steam, focus the `Blackguards 2` window, press F8, and read `BepInEx\LogOutput.log`.
4. If keys do nothing, minimize Steam's Friends List and confirm `Blackguards 2` is the foreground window, then press F8 again. At 2x the player window should show `Speed 2x`.
