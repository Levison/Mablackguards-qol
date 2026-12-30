# Mablackguards QoL

BepInEx plugins for Blackguards 2 (Steam app 314830).

The game is 32-bit Unity 4.6.2f1. Stock BepInEx 5.4.23.6 loads, then crashes in `ThreadingHelper.Initialize` because that helper creates a Unity `GameObject` too early on Unity 4. This repo includes a small Cecil patch that skips that call so the chainloader can start.

BepInEx 6.0.0-pre.2 does not work here. HarmonyX fails during preload on this Mono 2.0 runtime.

Cloud-machine setup lives in [`.cursor/environment.json`](.cursor/environment.json). That file installs the 32-bit runtimes, finishes the Steam client update, builds the mod toolkit, and starts Steam when an agent boots. It does not sign in to Steam or download the game. After the game is present and Steam has a remembered login, the setup scripts set Steam to start in Offline Mode.

The mod and toolkit notes are in [SETUP.md](SETUP.md).

## Install the mod

Blackguards 2 needs to be installed already. Set Steam to Offline Mode, then close the game.

Download [Install-Mablackguards.cmd](https://github.com/Levison/Mablackguards-qol/releases/latest/download/Install-Mablackguards.cmd) from the latest release and run it. If the game is not in the default Steam library, pass the folder:

```bat
Install-Mablackguards.cmd "D:\SteamLibrary\steamapps\common\Blackguards 2"
```

The CMD always downloads the latest `Mablackguards-qol.zip` from this repository, checks its SHA256, and runs the installer inside that zip. The installer:

- finds the Blackguards 2 folder from the argument or from Steam library folders
- installs the 32-bit DirectX June 2010 and Visual C++ 2010/2013 runtimes when they are missing
- downloads BepInEx 5.4.23.6 x86 and checks its SHA256
- patches `BepInEx.dll` so Unity 4 can start the chainloader
- sets `[Preloader.Entrypoint] Type = MonoBehaviour`
- copies the plugin DLLs into `BepInEx\plugins`

If a runtime is missing, run the CMD as administrator.

Launch the game through Steam. Press **F8** to cycle time scale through 1x, 2x, and 3x. Speeds above 1x show a small `Speed 2x` or `Speed 3x` label in the top-left of the player window. The game window must be focused. Steam's Friends List can steal that focus on the cloud desktop.

The installer also copies `Mablackguards.CombatWalkSpeed`. In combat that plugin multiplies walk speed, knockback and scripted moves, turn speed, action animations, camera pans, and projectile flight. Options > Game has a **Combat speed** slider. The slider is logarithmic: normal 1x sits at about 25% of the track, and the right end is 15x. Default multiplier is 2x. It does not change `Time.timeScale` or music pitch. [COMBAT_SPEED.md](COMBAT_SPEED.md) lists every sped-up and still-open timing.

The installer also copies `Mablackguards.SkipFrozenTurns`. If a combat turn makes no progress for 45 seconds, a **Skip frozen turn** button appears. Options > Game has **Offer to skip frozen turns**.

## Build a release package

```bat
powershell -NoProfile -ExecutionPolicy Bypass -File tools\build-release.ps1
```

That writes `dist\Install-Mablackguards.cmd`, `dist\Mablackguards-qol.zip`, and `dist\SHA256SUMS.txt`. Pass `-GameDir` to compile the plugins against the installed game assemblies. Without the game, the build uses the compile-only references in `refs\` and retargets the plugins to the Unity mscorlib identity. The stub `Assembly` type lives in `System.Reflection`, matching Unity 4 / Mono 2.0. `Dictionary<,>.GetEnumerator()` and `List<>.GetEnumerator()` return the nested `Enumerator` structs from that runtime. After compile, `tools\VerifyPluginRefs.cs` rejects TypeRefs such as `System.Assembly` and MemberRef signatures that the game runtime cannot bind, including a `Dictionary<,>.GetEnumerator()` that returns `IEnumerator<KeyValuePair<,>>`.

The GitHub Actions workflow cuts a new tag and release with those three files whenever `main` changes.

## Manual build

The older source build is still available when you want to compile against a local game install:

```bat
tools\build-patcher.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
tools\build-plugin.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
```

## Combat walk plugins

[DESIGN.md](DESIGN.md) describes the shared walk-window gate. `Mablackguards.CombatWalkDebug` logs battle enter/exit, walk-window open/close, and a music snapshot. It does not change speed or audio.

`Mablackguards.CombatWalkSpeed` uses a battle-wide playback gate. While the battle is live it multiplies `MobileObject` walk speed, turn speed, animator scales, camera pan speed, and projectile speed. Walk speed stays raised for the whole fight so knockback, trip-back, and scripted moves follow the same slider. Attack and cast waits follow the animator hotspots. It restores those values when the battle ends or pause starts. It does not change `Time.timeScale` or music pitch. Options > Game has a **Combat speed** slider. The slider is logarithmic, with 1x at about 25% and 15x at the right end. Default multiplier is 2x. The full timing inventory is in [COMBAT_SPEED.md](COMBAT_SPEED.md).

`Mablackguards.SkipFrozenTurns` watches the active combat actor. After 45 seconds with no movement or turn change, it shows a **Skip frozen turn** button. Clicking it ends that turn. Options > Game has **Offer to skip frozen turns**.

```bat
tools\build-combat-walk-debug.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
tools\build-combat-walk-speed.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
tools\build-skip-frozen-turns.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
copy bin\Mablackguards.CombatWalkDebug.dll "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\plugins\"
copy bin\Mablackguards.CombatWalkSpeed.dll "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\plugins\"
copy bin\Mablackguards.SkipFrozenTurns.dll "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\plugins\"
```

In a battle, `BepInEx\LogOutput.log` should show `Walk window open` and `Walk speed applied` while a unit is moving. **F9** toggles the overlays.

## Battle camera

`Mablackguards.BattleCamera` is a separate plugin. It adds free battle-camera rotation, screen-relative pan, a wider zoom range, Home to center on the active unit, and Backspace to restore the authored facing. Q and E stay combat hotkeys. The plugin does not use the combat-walk gate and does not change the other plugins.

```bat
tools\build-battle-camera.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
copy bin\Mablackguards.BattleCamera.dll "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\plugins\"
```

Hold the middle mouse button and drag, or hold Delete and End, to rotate. The mouse wheel still zooms, and Page Up / Page Down do the same. O toggles the overhead view.

## Inspection tools

These scripts were used to reverse the walk and Options hooks on Unity 4 / Mono 2.0, where ILSpy and dnSpy were not available:

```bat
powershell -NoProfile -ExecutionPolicy Bypass -File tools\dump-members.ps1 -Type MobileObject,ObjectAnimator
powershell -NoProfile -ExecutionPolicy Bypass -File tools\dump-il.ps1 -Type MobileObject -Method get_speed
powershell -NoProfile -ExecutionPolicy Bypass -File tools\capture-game.ps1 -OutFile game.png
powershell -NoProfile -ExecutionPolicy Bypass -File tools\click-game.ps1 -X 512 -Y 430
powershell -NoProfile -ExecutionPolicy Bypass -File tools\hover-game.ps1 -X 320 -Y 445
powershell -NoProfile -ExecutionPolicy Bypass -File tools\send-game-key.ps1 -Vk 13
```

Pass `-GameDir` when the game is not in the default Steam folder. Click, hover, and key coordinates are desktop pixels.

## Notes

Skipping `ThreadingHelper.Initialize` means BepInEx APIs that depend on that helper are unavailable. The battle-speed plugin does not use them.

The game needs the usual 32-bit legacy runtimes, including `d3dx9_43`, `xinput1_3`, and the Visual C++ 2010/2013 x86 redistributables. The installer checks for those and installs them when they are missing.
