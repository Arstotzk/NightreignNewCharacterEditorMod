# Mist Raven: intermittent warp rollback

## Implemented mitigation and test result (2026-11-21)

Writing only to the native getter's buffer did not move the character in the training test. The shipped test build instead writes the local player's physics position and checks the result in five 10 ms slots starting at +10 ms. Missed slots are not replayed. A correction requires an axis to have travelled more than 0.9 m in the requested warp and to be within 0.22 m of its starting value at the check. Only those axes are rewritten, using the current lock point, after rechecking the local caster, module and skill markers. This mitigates the observed rollback without disabling the game's position update.

The tester could not reproduce the rollback in training with this build. Expedition and co-op validation are pending. In the plugin log, `rollback correction` records the check number, elapsed microseconds and corrected axes.

## Symptom and evidence

Cuervo crouches, then jumps and attacks in place, or moves upward without reaching the locked-on target horizontally. HKS (`framework/hks/cuervo_mist_raven.lua`) adds `710002` and starts `W_Jump_N` at crouch frame 36. The follow-up runs eight script frames later if airborne, independently of the native warp result.

The plugin (`src/NrHeroSelectPlugin/src/warp.rs`) polls for `710002` on a separate thread and directly writes XYZ to `CSChrPhysicsModule + 0x70`. It uses the lock flag at `ChrIns + 0xD1` and the lock point at `+0xE0`. It consumes the marker edge even if lock is missing; this is a separate possible failure path, not observed in the confirmed rollback cases.

- Expedition: 58 completed position samples, six casts still within 3 cm horizontally of their starting point at roughly 100 ms, with no missed-marker or skipped-warp messages. Fifteen other casts had >30 m horizontal discrepancy, including near-exact 32/40 m axis shifts. A local map origin change is plausible for those cases, but unverified; do not count them as confirmed failures.
- Training zone, diagnostic v2 cast #40: write read back at the destination, then at +4.4 ms the player was within about 3 mm of the start. Lock stayed set, target moved only millimetres, physics pointer unchanged.
- Training zone, Frida session cast #21 (`0x15`): plugin reads back `[-3.6545603, 11.942455, 4.3394203]` at +4 µs, then reads `[-4.5065904, 9.124209, 12.511734]` at +4.5 ms, effectively the original position. Lock remains set. Casts #6, #17, #19 also demonstrate a partial rollback: Z returned close to its starting value while the higher Y was preserved.

## Identified native writer (Nightreign 1.03.3)

`scripts/trace-raven-writer.js` arms an opt-in hardware write watchpoint on the player's Y field using the DLL's `nr_raven_trace_begin` export. Frida reported `nightreign.exe+0x47093d`, the instruction **after** the Y store, for successful and failed casts on the same game thread. The Z store has not yet run at that trap, so cross-check snapshots with the plugin log rather than treating the trapped XYZ as a completed update.

Static disassembly (all addresses are module-relative):

| RVA | Observation |
| --- | --- |
| `0x4707b0` | Entry of the position update; `RCX` is saved in `RBX`. |
| `0x4707df`–`0x47081c` | Reads source pointer from module `+0xa0`, falls back to `+0x98`; calls `0xd965f0` with the non-null source, then copies the returned vector. Both-null path uses a constant. |
| `0x470829`–`0x47086b` | Per axis computes `current + (source - current) * [module + 0x1d4]`, with separate reads of `current`. |
| `0x470933`, `0x470938`, `0x47093d` | Separate scalar X, Y, Z writes to `+0x70/+0x74/+0x78`; `0x470943` writes W=1. |

The confirmed failure is the game's native position update replacing the mod's direct write. A timing race with its separate reads/writes fits the full and partial rollbacks; the precise interleaving and authoritative physics representation have not yet been validated. The writer itself is normal game code and should not be suppressed globally.

## Fix direction and validation

Offline disassembly narrows the search. On its non-null path `0xd965f0`
returns `[source + 0x88] + 0x80`; its null path returns the address of a
static vector. This is a getter, not a warp entry point. A nearby apparent
setter, `0xd977f0`, copies one aligned 16-byte vector through **a different
pointer**, `[source + 0xa0]`, when non-null. Its caller at `0x47029e`–`0x4702db`
conditionally adds `[module + 0x3f0]` to the input vector before passing it
to both sources. Neither the aliasing of these buffers nor the meaning of
that addition is established. Passing the lock-point XYZ to this routine
is therefore not justified.

Next offline capture: observe a stock local-player relocation. Compare the
setter candidate's input and the getter result against `module + 0x70`
before and after relocation, including a section crossing. Record the caller
and thread. If the candidate is also hit during stationary updates, compare
its argument with both absolute position and per-frame displacement before
classifying it as a position setter.

### Stock relocation capture

`scripts/trace-raven-native-position.js` captured stock relocations across the
hub, including large jumps already visible **on entry** to `0x4707b0`. Its
getter and final XYZ agreed after those jumps (`blend=1`). The same physics
module and source object persisted. The trace also caught exact local-origin
shifts, e.g. `(-32, 0, -16)` during traversal and `(+32, 0, -104)` after a
stock relocation. That is separate from the training rollback, in which the
player returned to its old position while the target stayed put.

The candidate `0xd977f0` is called from `0x4702cb` even while stationary. At
position `[7.7, 9.31, 2.8]` it repeatedly took `[0, -0.16333, 0]`, with
distinct read and write buffers. This caller is consistent with movement
input rather than absolute teleport destinations. The stock relocation writer
has not yet been identified. The tester suspects left-stick movement correlates
with rollback; the trace did not record stick input, so that remains unverified.

### Training cast #71: the native getter supplied the old position

The tester reported one reproduction while holding the left stick off-centre.
The plugin and Frida traces match by coordinates for cast #71. Plugin `+0 µs`
readback was ` [2.701506, 12.069397, -0.488951]`; at `+4446 µs` it had become
`[-2.491077, 9.063687, 5.421970]`, about 3.5 mm from the pre-warp position.
Lock stayed set; the module did not change. Frida saw the warp destination
on entry to `0x4707b0` (caller return RVA `0x469be0`) and the near-start
position coming directly from `0xd965f0`. With `blend=1`, the latter became
the final XYZ. This directly confirms that changing the derived XYZ alone can
leave the source untouched, even without any map-origin change.

The native candidate's horizontal argument components tracked ordinary
movement at roughly 60 times the displacement per update, and its vertical
component varied steadily while falling. This further supports a
velocity-like movement input, not an absolute position setter. Neither this
vector nor the self-reported stick position establishes whether stick input
changes the failure rate; the next comparison should log the actual input
or movement request alongside each cast ID and compare neutral vs held input.

Frida capture stopped on 2026-11-21 at 15:58 local time; the game was left
running. Raw capture: `%TEMP%\nr-raven-native-position.log`. No gameplay
fix or new DLL was deployed in this test.

Identify the native position setter/warp path and its coordinate-space contract. Prefer applying a one-shot request on the game thread through that path so both the authoritative position and the derived position stay consistent. Do not blindly retry cached local XYZ across section transitions or write to guessed source-object offsets. Keep the warp scoped to the local Cuervo cast and preserve the normal lock/no-lock behavior, cooldown, and other heroes.

Validate offline: normal cast, targetless dodge, repeated casts in training (including moving targets), and expedition transitions. Compare destination retention and partial rollback against diagnostic v2. Local logs: `%TEMP%\nr_hero_select_plugin.log` and `%TEMP%\nr-raven-writer.log`. Build with `scripts/build-hero-plugin.ps1`; prior debug unit-test linking failed in MinGW on the Unicode user-profile path, while release DLL builds succeeded.
