# Combat walk window

This is the shared gate for plugins that should run only while a unit is walking in combat. The debug logger proved the window in a live battle. The walk-speed plugin uses the same gate.

A live combat walk used `BattleController` and `MobileObject.isWalking`. `MobileObject.WalkSection` advances with `Time.deltaTime * _speed * _speedScale`. Turns use `_turnSpeed * _speedScale`, and the end-of-section turn uses `_turnSpeed` alone. `ObjectAnimator.MultiplySpeedScales` changes the playing clip speed. While the battle is live the speed plugin multiplies `_speed`, `_turnSpeed`, animator scales, camera pan speed, and projectile speed. `_speed` stays raised for the whole fight because walks, knockback, trip-back, scripted `ExternalMove`, and `MovementSequence` all read it. It does not write `Time.timeScale`. The full list is in [COMBAT_SPEED.md](COMBAT_SPEED.md).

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
| Pause | `BattleManager.IsPaused()`, or `Time.timeScale == 0` |
| Walk | `MobileObject.isWalking`, with `BattleXAITScript` position deltas as a fallback |

`MobileObject.isWalking` is the walk probe. Position deltas remain only if that property cannot be read.

`Tick` ignores a second call in the same frame. The walk-speed plugin compiles its own copy of this gate, so it can run with or without the debug plugin.

## Debug plugin

`Mablackguards.CombatWalkDebug` loads with BepInEx and calls `CombatWalkWindow.Tick()` every frame.

It logs:

- plugin load, including whether the expected game types were found
- battle enter and exit
- walk-window open and close, with walker name, duration, and the signals that fired
- a music snapshot on window open and close: playing `AudioSource` clip, pitch, volume, and time

It never writes `Time.timeScale`, `AudioSource.pitch`, or `AudioListener.pause`. F9 toggles a small overlay with the current snapshot.

## Walk-speed plugin

`Mablackguards.CombatWalkSpeed` reads `CombatWalkWindow.Current.IsOpen`.

While the window is open it:

1. Leaves `_speed`, turn speed, and animator scales to the battle-wide playback layer.
2. Logs the walk window. It does not multiply `_speed` a second time.

A live 2x test that only wrote `speedScale` left the walk at the same duration as the 1x baseline, even though the property read back as 2.00. `_speed` and `_turnSpeed` are the fields `WalkSection` and `TurnTo` read while the unit is moving. `get_speed` returns `_speed` alone, so raising `_speed` also covers callers that use the property.

Battle-wide walk speed, turn speed, animator, camera, and projectile values stay raised until the battle ends or pause starts. Options > Game has a Combat speed slider cloned from the Sound panel. The slider is logarithmic: `speed = 15^((t - 0.25) / 0.75)`, so normal 1x sits at about 25% of the track and the right end is 15x. Saving that panel writes the setting. Restore defaults sets 2x. The plugin never writes `Time.timeScale`, `AudioSource.pitch`, or `AudioListener.pause`. `ObjectAnimator.Play` divides `currentHotSpot` and `currentLength` by clip speed, so attack and cast `WaitForSeconds` calls shorten when the animator scale rises.

A one-hex combat walk still includes turn-in-place and other setup that is not pure translation, so a 2x multiplier shortens the window without always cutting it in half.

## Music check

Unity 4 does not change `AudioSource.pitch` or `AudioSettings.dspTime` with `Time.timeScale`. The risk is timed music logic. `BattleMusicSet.PlayQueued` is a coroutine. Unity 4.6 has no `WaitForSecondsRealtime`, so a queue that waits with `WaitForSeconds` would finish early if the world clock were raised.

The debug plugin's music snapshot is the first check: during a logged walk window, clip name, pitch, and playback time should keep moving at normal rate, and the next clip should not start just because a unit walked.

## Combat test

1. Install the debug plugin, the walk-speed plugin, or both.
2. Enter a battle and let one unit walk.
3. Read `BepInEx\LogOutput.log` for `Walk window open` and `Walk window closed`.
4. With the speed plugin loaded, confirm `Walk speed applied` during the walk and `Walk speed restored` after it.
5. Confirm the overlay matches what the unit is doing.
6. Confirm the music snapshot pitch stays 1 and the clip does not restart.
7. Confirm `Time.timeScale` stays 1 during the walk.

If battle enter never logs, the battle probe is wrong. If battle logs but the walk window never opens, the walk probe is wrong. Those two failures tell the next edit where to look.
