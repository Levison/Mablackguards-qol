# Combat walk window

This is a sketch for plugins that should run only while a unit is walking in combat. The first plugin that uses it is a debug logger. It does not change speed, camera, or audio.

Combat has not been reached with BepInEx on this project yet. Type names below come from an earlier `Assembly-CSharp.dll` scan. Method bodies, including `BattleXAITScript.MoveTo` and `BattleMusicSet.PlayQueued`, still need a live battle or a decompile.

## Window

A walk window is open when all of these are true:

1. A battle is running.
2. At least one combat unit is moving.
3. The battle is not paused.

The window closes when the last walker stops, the battle ends, or pause starts. Later plugins should treat enter and exit as the only times they apply or restore their effect.

Player thinking time, menus, dialogue, and exploration stay outside the window.

## Detector API

`CombatWalkWindow` is the shared gate. Other plugins should read it instead of guessing battle state themselves.

```csharp
CombatWalkWindow.Tick();
CombatWalkSnapshot state = CombatWalkWindow.Current;

state.InBattle
state.Paused
state.Walking
state.IsOpen          // InBattle && Walking && !Paused
state.WalkerName
state.MovingUnitCount
state.BattleSignal    // which probe decided a battle is live
state.WalkSignal      // which probe decided a unit is walking
```

`IsOpen` is the flag a speed plugin should use. `BattleSignal` and `WalkSignal` exist so the first combat test can show which probes are trustworthy.

Current probes, all by reflection so the plugin can compile against Unity and BepInEx alone:

| Signal | Probe |
| --- | --- |
| Battle | Live `BattleController` or `BattleManager`, plus `BattleObject.startedBattle` when that member can be read |
| Pause | `Time.timeScale == 0`, or a readable pause flag on `BattleManager` |
| Walk | `BattleXAITScript` transform moved more than a small epsilon since the last sample |

Position deltas are the first walk probe because `MoveTo` has not been decompiled. If a later pass finds a reliable moving flag or coroutine, that should replace the epsilon check.

## Debug plugin

`Mablackguards.CombatWalkDebug` loads with BepInEx and calls `CombatWalkWindow.Tick()` every frame.

It logs:

- plugin load, including whether the expected game types were found
- battle enter and exit
- walk-window open and close, with walker name, duration, and the signals that fired
- a music snapshot on window open and close: playing `AudioSource` clip, pitch, volume, and time

It never writes `Time.timeScale`, `AudioSource.pitch`, or `AudioListener.pause`. F9 toggles a small overlay with the current snapshot.

## Later speed plugin

A walk-speed plugin should:

1. Depend on this detector.
2. Apply speed only while `CombatWalkWindow.Current.IsOpen` is true.
3. Restore the previous speed as soon as the window closes.
4. Leave music pitch at 1.

Prefer raising the walker's move and animation speed. Use gated `Time.timeScale` only if those hooks stay closed. If `timeScale` is used, restore the game's previous value and do not copy that scale onto music sources.

## Music check

Unity 4 does not change `AudioSource.pitch` or `AudioSettings.dspTime` with `Time.timeScale`. The risk is timed music logic. `BattleMusicSet.PlayQueued` is a coroutine. Unity 4.6 has no `WaitForSecondsRealtime`, so a queue that waits with `WaitForSeconds` would finish early if the world clock were raised.

The debug plugin's music snapshot is the first check: during a logged walk window, clip name, pitch, and playback time should keep moving at normal rate, and the next clip should not start just because a unit walked.

## First combat test

1. Install this debug plugin beside the existing battle-speed plugin, or by itself.
2. Enter a battle and let one unit walk.
3. Read `BepInEx\LogOutput.log` for `Walk window open` and `Walk window closed`.
4. Confirm the overlay matches what the unit is doing.
5. Confirm the music snapshot pitch stays 1 and the clip does not restart.

If battle enter never logs, the battle probe is wrong. If battle logs but the walk window never opens, the walk probe is wrong. Those two failures tell the next edit where to look.
