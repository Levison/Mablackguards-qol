# Mablackguards QoL

BepInEx plugins for Blackguards 2 (Steam app 314830).

The game is 32-bit Unity 4.6.2f1. Stock BepInEx 5.4.23.6 loads, then crashes in `ThreadingHelper.Initialize` because that helper creates a Unity `GameObject` too early on Unity 4. This repo includes a small Cecil patch that skips that call so the chainloader can start.

BepInEx 6.0.0-pre.2 does not work here. HarmonyX fails during preload on this Mono 2.0 runtime.

The full replication notes, including runtime installs, crash symptoms, and the checks that proved the setup, are in [SETUP.md](SETUP.md).

## Install

1. Install 32-bit BepInEx 5.4.23.6 into the game folder next to `Blackguards 2.exe`.
2. Build and run the patcher:

```bat
tools\build-patcher.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
bin\PatchBepInExThreading.exe "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\core\BepInEx.dll"
```

Keep the unpatched assembly as `BepInEx\core\BepInEx.dll.original` if you want a backup.

3. In `BepInEx\config\BepInEx.cfg`, set the chainloader entry point after the first launch creates the file:

```ini
[Preloader.Entrypoint]
Type = MonoBehaviour
```

The default `Application` entry point starts plugins while `Application.cctor` is still running, and `AddComponent` crashes on this Unity 4 build.

4. Build and copy the plugin:

```bat
tools\build-plugin.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
copy bin\Mablackguards.BattleSpeed.dll "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\plugins\"
```

5. Launch the game through Steam.

In game, press **F8** to cycle time scale through 1x, 2x, and 3x. Speeds above 1x are intended to show a small on-screen label. That label has not been rechecked in game since it was added.

## Combat walk debug sketch

[DESIGN.md](DESIGN.md) describes the shared walk-window gate. `Mablackguards.CombatWalkDebug` is the first plugin on that gate. It logs battle enter/exit, walk-window open/close, and a music snapshot. It does not change speed or audio.

```bat
tools\build-combat-walk-debug.bat "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2"
copy bin\Mablackguards.CombatWalkDebug.dll "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\BepInEx\plugins\"
```

In a battle, `BepInEx\LogOutput.log` should show `Walk window open` while a unit is moving. **F9** toggles the overlay. This sketch has not been run in combat yet.

## Notes

Skipping `ThreadingHelper.Initialize` means BepInEx APIs that depend on that helper are unavailable. The battle-speed plugin does not use them.

This machine's test setup used software DirectX 9. The game also needs the usual 32-bit legacy runtimes, including `d3dx9_43`, `xinput1_3`, and the Visual C++ 2010/2013 x86 redistributables.
