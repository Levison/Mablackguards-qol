# Combat speed inventory

Options > Game has one logarithmic **Combat speed** slider. Default is 2x. The right end is 15x. The current build applies that same multiplier to every item marked **sped up**. `Time.timeScale` stays 1, and battle music stays on its own `WaitForSeconds` queue.

This list is the working map for [#11](https://github.com/Levison/Mablackguards-qol/issues/11). Walks can usefully go higher than camera pans, arrows, and attacks. That split is [#17](https://github.com/Levison/Mablackguards-qol/issues/17).

## Sped up

| Item | What the game does | How the plugin speeds it |
| --- | --- | --- |
| Walk translation | `MobileObject.WalkSection` advances with `_speed * _speedScale` | Multiply `_speed` for every combat mobile while the battle is live |
| Turn step | `TurnTo` can `Move` the unit with `_speed * _speedScale / 1.5` | Same battle-wide `_speed` |
| Knockback | `CreatureWrapper.KnockBack` calls `ExternalMove` with `MobileObject.speed` | Same battle-wide `_speed` |
| Trip-back | `CreatureWrapper.TripBack` calls `ExternalMove` with `MobileObject.speed` | Same battle-wide `_speed` |
| Scripted combat move | `XaitObject.DoTheMove` calls `ExternalMove` with `MobileObject.speed` | Same battle-wide `_speed` |
| Movement sequence | `MovementSequence.PerformSequence` advances with `get_speed * speedScale` | Same battle-wide `_speed` |
| Combat turns | `TurnTo` rotates with `_turnSpeed * _speedScale` | Multiply `_turnSpeed` for every combat mobile while the battle is live |
| Walk, attack, cast, turn, hurt, dodge, parry, death, spawn clips | `ObjectAnimator.Play` multiplies clip speed by `_speedScales` | `MultiplySpeedScales` on every combat animator while the battle is live |
| Melee hit and recovery waits | `MeleeAttack` waits `WaitForSeconds(currentHotSpot)` and leftover clip time | `Play` divides `currentHotSpot` and `currentLength` by clip speed |
| Multi-hit combo delays | `MeleeAttack` passes `GetExtensionFrames` into `ManeuverEffectFX.FireImpactEffects` | `GetExtensionFrames` divides each delay by `_speedScales` |
| Ranged draw wait | `RangedAttack` waits `WaitForSeconds(currentHotSpot)` | Same hotspot scaling |
| Extra shots | `RangedAttack` waits `0.5 / GetSpeedScale(ATTACK)` | Animator scale raises `GetSpeedScale` |
| Thrown weapon waits | `ThrowWeapon` waits on `currentHotSpot1` and the gap to `currentHotSpot2` | Same hotspot scaling |
| Passing blow hit and recovery | After the wind-up, `PassingBlow` waits `currentHotSpot` and leftover `currentLength` | Those two waits follow clip speed |
| Spell cast waits | `SpellCaster.Cast` waits on `currentHotSpot1` and `toFireDelay` | Same hotspot scaling |
| Queued action clips | `PlayToHotSpot` / `PlayWhole` call `BlockBattle(currentHotSpot or currentLength)` | Those times are already divided by clip speed |
| Fall-down animation wait | `FallDown` waits `WaitForSeconds(currentLength)` after playing the fall clip | `currentLength` follows animator scale |
| Melee and ranged weapon trails | `MeleeAttack` and `RangedAttack` call `WeaponTrail.Activate(0, currentHotSpot)` | Trail duration is the scaled hotspot |
| Camera pans | `BattleCameraController.MoveTo` sets pan duration to `Min(dist / _minMoveSpeed, _maxMoveTime)` | Multiply min move speed, divide max move time |
| Projectile flight | `Projectile.DoFire` advances with `_speed * Time.deltaTime` | Multiply live `Projectile._speed` |

## To be sped up

These still run at the authored timing, or only partly follow the slider.

| Item | Why it is still open |
| --- | --- |
| Passing blow wind-up | `PassingBlow` reads `ObjectAnimator.GetHotSpot`, and `GetHotSpots` returns the authored frame time `hotFrame / 30`. It does not divide by `_speedScales`. The later hit and recovery waits do follow the slider. |
| Camera follow smoothing | `UpdateFollow` uses `Vector3.SmoothDamp` with smooth time `Min(..., 0.2)`. A faster projectile can outrun the follow camera. |
| Camera zoom smoothing | Battle camera zoom uses `Mathf.SmoothDamp` with `_zoomTime`. |
| Fall-down physics | After the fall clip, `FallDown` sets rigidbody velocity from the explicit `speed` argument and waits up to 5 seconds of `Time.deltaTime` for the body to sleep. |
| Spell hit delay | `SpellEffectFX.Fire` calls `AddHitTargetWithDelay` with the authored `_statusEffectDelay`. |
| Spell and maneuver particles | `WaitForHit` waits until the effect flags clear. `ParticleUtility.WaitForParticlesToFinish` waits while `ParticleSystem.IsAlive`. Particle simulation stays on the normal clock because `Time.timeScale` stays 1. |
| Projectile and impact cleanup | `Projectile.WaitAndDestroy` and `ImpactEffect.WaitAndDestroy` wait for particles, and impacts also wait for sounds. `HandleEmission` waits `GetEmissionHandlingMaximunDelay`. |
| Bound spell effect lifetime | `BoundSpellEffect.UpdateEffect` counts `_lifeTime` down with `Time.deltaTime`. |
| Projectile and spell fade | `Projectile._fadeParticlesDuration`, `_fadeLightsDuration`, and `_delayedEmissionHandling` are authored seconds. |
| Camera shake | `CameraShaker.LateUpdate` decays `_power` by `_damping * Time.deltaTime`. Walk steps also carry `camShakeOnStep`. |
| Xft camera shake | `Xft.XftCameraShakeComp` is a separate shake path used by effect events. |
| Damage and heal numbers | `BattleDamageVisualizer.Update` adds 1 to `Cache.counter` each frame, up to `MAX_FRAMES_TO_WAIT`. |
| Weapon trail mesh lifetime | `WeaponTrail._timeToLive` ages trail sections on the normal clock. Activation duration already follows the attack hotspot. |
| Battle cutscenes | `BattleCutscene` and `CutscenePlayer` are a separate playback path from turn combat. |
| Placement, loot, and end-of-battle screens | These are battle states around the fight, not turn playback. |

## Left at normal speed on purpose

| Item | Why |
| --- | --- |
| Player thinking, targeting, and menus | The player still needs normal input time |
| Exploration movement and dialogue | Outside combat |
| Battle music queue | `BattleMusicSet.PlayQueued` waits `WaitForSeconds(clip.length - fades)`. Raising `Time.timeScale` or scaling every wait would start the next track early |
| Attack and impact sounds | `ImpactEffect.WaitAndDestroy` waits for `SoundEffect` playback. Shortening that wait would cut the sound off |
| Pause | `BattleManager.IsPaused()` closes the playback window and restores the saved values |

## One slider

The current build uses one multiplier for every **sped up** row. At the default 2x, walks, attacks, pans, and arrows stay in proportion, which is what the battle-pace complaints asked for.

The same slider also goes to 15x, because a long combat walk is dead time. That ceiling is a poor fit for every other row:

- A camera pan lasts `Min(distance / minMoveSpeed, maxMoveTime)`. At 15x a one-second pan finishes in about one or two frames, so the view snaps across the map.
- Camera follow still eases with a 0.2 second smooth time. An arrow that used to fly for two seconds arrives in about 0.13 seconds at 15x, faster than the follow camera can settle.
- A one-second melee swing finishes in about 0.07 seconds at 15x. Damage numbers still wait a frame count, so the hit and the number stop lining up.
- Walks are different. Extra hexes add travel and no new information, so a high walk ceiling stays useful after attacks and pans should stop climbing.

Recommended defaults for [#17](https://github.com/Levison/Mablackguards-qol/issues/17), still driven from the one Options slider:

| Channel | Default | Ceiling | Why |
| --- | --- | --- | --- |
| Walk, knockback, scripted move | 2x | 15x | Long paths are the slowest part of a turn, and the current slider already goes here |
| Turn in place | 2x | 8x | Turns are short. Past about 8x the facing change is a snap, but it is less disorienting than a camera cut |
| Attack, cast, hit reaction, weapon trail | 2x | 4x | The player still needs to see who swung and who was hit |
| Camera pan | 2x | 4x | Keeps a cross-map pan readable instead of a cut |
| Projectile flight | 2x | 4x | Stays inside the camera's 0.2 second follow lag |
| Camera follow smooth time | 0.2s / projectile multiplier, floor 0.05s | Follow the projectile cap | The follow camera has to keep up with the arrow it is chasing |
| Damage numbers, particles, music, player input | 1x | 1x | These are readability and audio, not turn travel |

Until those caps exist, leave the shared slider at 2x for ordinary play. Use the high end only when the fight is mostly walking.
