//! Cuervo character skill "Mist Raven": warp behind the locked-on target.
//!
//! HKS (framework/hks/cuervo_mist_raven.lua) adds the marker SpEffect
//! WARP_SPEFFECT and starts a jump; this thread sees the marker appear on the
//! player and moves the player's physics position behind and above the target
//! (behind = on the far side of the target as seen from the player). HKS then
//! turns to the target and plays the jump attack.
//!
//! Layout found with Frida on Nightreign 1.03.3 (2026-11-14):
//! - static WorldChrManImp* at RVA 0x3c0f0a8, main PlayerIns* at +0x174e8
//! - PlayerIns vftable RVA 0x2c307f8 (checked before every read)
//! - ChrIns +0xD1 u8 lock-on flag, +0xE0 vec3 lock-on target position
//! - ChrIns +0x190 SpecialEffect*, its +0x8 first entry; entry +0x8 i32 param
//!   id, +0x38 next entry
//! - ChrIns +0x1B8 module container, +0x68 CSChrPhysicsModule, +0x70 vec3
//!   position (y up); +0x148 CSChrSkillModule: +0x20 u8 skill ready (1),
//!   +0x24 f32 cooldown elapsed, +0x28 f32 cooldown (vanilla use: ready 1 -> 0,
//!   elapsed -> 0)
//! - ChrIns +0x1F3 bit 0x10: invincible (ER ChrInsFlags1c5.is_invincible; no
//!   damage, no stagger, checked in game 2026-11-14)
//!
//! While ACTIVE_SPEFFECT is on the player: spend the skill charge once, keep
//! the invincible bit set, except while DODGE_SPEFFECT is on (the crouch:
//! that SpEffect cuts damage to 0 and HKS sees the hit, see
//! cuervo_mist_raven.lua ExecDamage). While ULT_SPEFFECT is on (ultimate, its TAE spends
//! the gauge): keep the invincible bit set.

use std::time::{Duration, Instant};

const RVA_WORLD_CHR_MAN: usize = 0x3c0f0a8;
const RVA_PLAYER_INS_VFTABLE: usize = 0x2c307f8;
const WARP_SPEFFECT: i32 = 710002;
/// Skill crouch dodge (clone of Raptor of the Mists protection 1570, 0.6 s).
const DODGE_SPEFFECT: i32 = 710001;
const DOUBLE_JUMP_DODGE_SPEFFECT: i32 = 710049;
// Neutral markers only present in the offline Duskbloods test package.
const AIR_JUMP_REQUEST_PROBE: i32 = 710090;
const AIR_JUMP_CLIP_PROBE: i32 = 710091;
const AIR_JUMP_READY_PROBE: i32 = 710092;
const AIR_JUMP_CAPTURE_PROBE: i32 = 710093;
const AIR_DASH_CLIP_PROBE: i32 = 710096;
const AIR_DASH_ANGLES: [i32; 8] = [0, 45, 90, 135, 180, -135, -90, -45];
const WALL_KICK_PROBE: i32 = 710104;
const AIR_DASH_PROBES: [(i32, &str); 3] = [
    (710094, "air dash probe: airborne dodge captured"),
    (710095, "air dash probe: HKS requested dash slot"),
    (WALL_KICK_PROBE, "wall kick probe: boosted TAE clip confirmed"),
];
/// Character skill in progress (HKS adds it on the skill press).
const ACTIVE_SPEFFECT: i32 = 710004;
/// Ultimate in progress (HKS framework/hks/cuervo_dryleaf_ult.lua).
const ULT_SPEFFECT: i32 = 710005;

/// Calibration knobs: metres behind the target, metres above its lock-on point.
const BEHIND: f32 = 0.1;
const ABOVE: f32 = 1.5;

unsafe fn rd<T: Copy>(addr: usize) -> Option<T> {
    // ReadProcessMemory on our own process: a bad pointer (loading screens,
    // freed player) fails the call instead of crashing the game.
    use windows_sys::Win32::System::{Diagnostics::Debug::ReadProcessMemory, Threading::GetCurrentProcess};
    let mut v = std::mem::MaybeUninit::<T>::uninit();
    let mut n = 0usize;
    let ok = ReadProcessMemory(GetCurrentProcess(), addr as _, v.as_mut_ptr() as _, std::mem::size_of::<T>(), &mut n);
    (ok != 0 && n == std::mem::size_of::<T>()).then(|| v.assume_init())
}

unsafe fn player(base: usize) -> Option<usize> {
    let wcm: usize = rd(base + RVA_WORLD_CHR_MAN)?;
    let p: usize = rd(wcm.checked_add(0x174e8)?)?;
    (rd::<usize>(p)? == base + RVA_PLAYER_INS_VFTABLE).then_some(p)
}

unsafe fn has_speffect(p: usize, id: i32) -> Option<bool> {
    let se: usize = rd(p + 0x190)?;
    let mut e: usize = rd(se + 8)?;
    for _ in 0..128 {
        if e < 0x10000 {
            return Some(false);
        }
        if rd::<i32>(e + 8)? == id {
            return Some(true);
        }
        e = rd(e + 0x38)?;
    }
    Some(false)
}

/// Point behind `target` on the line player -> target, `ABOVE` over it.
pub fn behind(player: [f32; 3], target: [f32; 3]) -> [f32; 3] {
    let (dx, dz) = (target[0] - player[0], target[2] - player[2]);
    let len = (dx * dx + dz * dz).sqrt().max(0.001);
    [target[0] + dx / len * BEHIND, target[1] + ABOVE, target[2] + dz / len * BEHIND]
}

unsafe fn wr<T: Copy>(addr: usize, v: T) {
    (addr as *mut T).write_unaligned(v)
}

/// Diagnostic: which Cuervo relic/passive/temporary effects the game actually
/// put on the player. Logged only when the set changes.
const RELIC_MARKERS: [i32; 20] = [
    710000, 710004, 710005, 710006, 710010, 710020, 710021, 710023, 710024,
    710026, 710027, 710028, 710029, 710030, 710031, 710032, 710033, 710035, 710036, 710041,
];

#[derive(Default)]
pub struct State {
    warp_on: bool,
    cast_saw_warp: bool,
    warp_id: u64,
    warp_probe: Option<WarpProbe>,
    active_on: bool,
    invincible_on: bool,
    marker_tick: u32,
    marker_last: String,
    air_jump_diagnostics: bool,
    air_jump_dodge: bool,
    air_jump_capture_seen: bool,
    air_jump_input_time: Option<Instant>,
    air_jump_ready_seen: bool,
    air_jump_request: bool,
    air_jump_probe: Option<AirJumpProbe>,
    air_dash_markers: [bool; AIR_DASH_PROBES.len()],
    air_dash_sector: Option<usize>,
    air_dash_height: Option<MotionProbe>,
    wall_kick_height: Option<MotionProbe>,
}

struct MotionProbe {
    physics: usize,
    start: Instant,
    origin: [f32; 3],
    min_delta: f32,
    max_delta: f32,
    horizontal: f32,
    target_direction: Option<[f32; 2]>,
    target_relative: [f32; 2],
}

unsafe fn start_motion_probe(p: usize) -> Option<MotionProbe> {
    let module = physics(p)?;
    let position = rd::<[f32; 3]>(module + 0x70)?;
    let target_direction = if rd::<u8>(p + 0xD1) == Some(1) {
        rd::<[f32; 3]>(p + 0xE0).and_then(|target| {
            let [dx, _, dz] = delta(target, position);
            let length = dx.hypot(dz);
            (length.is_finite() && length > 0.01).then(|| [dx / length, dz / length])
        })
    } else {
        None
    };
    position.iter().all(|v| v.is_finite()).then(|| MotionProbe {
        physics: module, start: Instant::now(), origin: position,
        min_delta: 0.0, max_delta: 0.0, horizontal: 0.0,
        target_direction, target_relative: [0.0, 0.0],
    })
}

unsafe fn sample_air_dash(st: &mut State, p: usize) {
    for (previous, (id, message)) in st.air_dash_markers.iter_mut().zip(AIR_DASH_PROBES) {
        if let Some(present) = has_speffect(p, id) {
            if present && !*previous {
                crate::log(message);
                if id == WALL_KICK_PROBE {
                    st.wall_kick_height = start_motion_probe(p);
                }
            }
            *previous = present;
        }
    }
    let sector = if st.air_dash_markers[1] || st.air_dash_sector.is_some() {
        (0..AIR_DASH_ANGLES.len()).find(|&i| has_speffect(p, AIR_DASH_CLIP_PROBE + i as i32) == Some(true))
    } else {
        None
    };
    if let Some(i) = sector.filter(|_| sector != st.air_dash_sector) {
        crate::log(&format!("air dash probe: TAE clip confirmed, input sector {} degrees", AIR_DASH_ANGLES[i]));
        st.air_dash_height = start_motion_probe(p);
        // A subsequent dash can change the wall trajectory before its peak.
        st.wall_kick_height = None;
    }
    st.air_dash_sector = sector;
    sample_motion(&mut st.air_dash_height, p, 450, "air dash");
    sample_motion(&mut st.wall_kick_height, p, 800, "wall kick");
}

unsafe fn sample_motion(active: &mut Option<MotionProbe>, p: usize, duration_ms: u64, label: &str) {
    let Some(probe) = active.as_mut() else { return };
    if physics(p) != Some(probe.physics) {
        *active = None;
        return;
    }
    if probe.start.elapsed() < Duration::from_millis(duration_ms) {
        if let Some(pos) = rd::<[f32; 3]>(probe.physics + 0x70) {
            let [dx, dy, dz] = delta(pos, probe.origin);
            let horizontal = dx.hypot(dz);
            if dy.is_finite() && horizontal.is_finite() {
                probe.min_delta = probe.min_delta.min(dy);
                probe.max_delta = probe.max_delta.max(dy);
                probe.horizontal = probe.horizontal.max(horizontal);
                if let Some([fx, fz]) = probe.target_direction {
                    probe.target_relative = [dx * fx + dz * fz, dz * fx - dx * fz];
                }
            }
        }
    } else {
        crate::log(&format!("{label} probe: first {duration_ms} ms horizontal {:.3}, vertical delta {:.3}..{:.3}",
            probe.horizontal, probe.min_delta, probe.max_delta));
        if probe.target_direction.is_some() {
            crate::log(&format!("{label} probe: toward target {:.3}, right of target {:.3}",
                probe.target_relative[0], probe.target_relative[1]));
        }
        *active = None;
    }
}

struct AirJumpProbe {
    player: usize,
    physics: usize,
    start: Instant,
    from: [f32; 3],
    clip_seen: bool,
    peak_up: f32,
    peak_horizontal: f32,
    slots: Vec<(u128, f32, f32)>,
}

/// Observes the local position only. It does not move the character.
unsafe fn sample_air_jump(st: &mut State, p: usize, double_jump: bool) {
    let captured = has_speffect(p, AIR_JUMP_CAPTURE_PROBE) == Some(true);
    if captured && !st.air_jump_capture_seen {
        st.air_jump_input_time = Some(Instant::now());
        st.air_jump_ready_seen = false;
        crate::log("air jump probe: accepted jump input");
    }
    st.air_jump_capture_seen = captured;
    if double_jump && !st.air_jump_dodge {
        crate::log("air jump probe: Cuervo double-jump takeoff");
    }
    st.air_jump_dodge = double_jump;
    if !captured && !double_jump && st.air_jump_probe.is_none() {
        st.air_jump_request = false;
        return;
    }
    if !st.air_jump_ready_seen && has_speffect(p, AIR_JUMP_READY_PROBE) == Some(true) {
        st.air_jump_ready_seen = true;
        crate::log("air jump probe: test wall-jump ready handler confirmed");
    }
    let requested = has_speffect(p, AIR_JUMP_REQUEST_PROBE) == Some(true);
    let rising = requested && !st.air_jump_request;
    st.air_jump_request = requested;
    if rising {
        let Some(module) = physics(p) else { return };
        let Some(from) = rd::<[f32; 3]>(module + 0x70) else { return };
        crate::log("air jump probe: HKS requested takeoff");
        st.air_jump_probe = Some(AirJumpProbe {
            player: p, physics: module, start: Instant::now(), from,
            clip_seen: false, peak_up: 0.0, peak_horizontal: 0.0, slots: Vec::with_capacity(4),
        });
    }
    let Some(probe) = st.air_jump_probe.as_mut() else { return };
    let elapsed = probe.start.elapsed().as_millis();
    let interrupted = probe.player != p || physics(p) != Some(probe.physics);
    if !interrupted && elapsed <= 1100 {
        if !probe.clip_seen && has_speffect(p, AIR_JUMP_CLIP_PROBE) == Some(true) {
            probe.clip_seen = true;
            let since_input = st.air_jump_input_time.take().map(|time| time.elapsed().as_millis());
            crate::log(&format!("air jump probe: takeoff TAE at {elapsed} ms after dispatch, input-to-TAE={since_input:?} ms"));
        }
        if let Some(pos) = rd::<[f32; 3]>(probe.physics + 0x70) {
            let [dx, dy, dz] = delta(pos, probe.from);
            let horizontal = dx.hypot(dz);
            if dy.is_finite() && horizontal.is_finite() {
                probe.peak_up = probe.peak_up.max(dy);
                probe.peak_horizontal = probe.peak_horizontal.max(horizontal);
                let times = [100, 250, 533, 1000];
                if times.get(probe.slots.len()).is_some_and(|&t| elapsed >= t) {
                    probe.slots.push((elapsed, dy, horizontal));
                }
            }
        }
    } else {
        crate::log(&format!(
            "air jump probe: clip_tae={} interrupted={interrupted} peak_up={:.3} peak_horizontal={:.3} samples_ms_up_horizontal={:?}",
            probe.clip_seen, probe.peak_up, probe.peak_horizontal, probe.slots
        ));
        st.air_jump_probe = None;
    }
}

struct WarpProbe {
    id: u64,
    player: usize,
    physics: usize,
    target: [f32; 3],
    corrections: u8,
    last_check_slot: u8,
    start: Instant,
    from: [f32; 3],
    to: [f32; 3],
    samples: Vec<WarpSample>,
}

#[derive(Debug)]
struct WarpSample {
    us: u128,
    physics: Option<usize>,
    pos: Option<[f32; 3]>,
    lock: Option<u8>,
    target: Option<[f32; 3]>,
}

unsafe fn physics(p: usize) -> Option<usize> {
    rd(rd::<usize>(p + 0x1B8)? + 0x68)
}


unsafe fn warp_sample(p: usize, start: Instant) -> WarpSample {
    let module = physics(p);
    WarpSample {
        us: start.elapsed().as_micros(),
        physics: module,
        pos: module.and_then(|phys| rd(phys + 0x70)),
        lock: rd(p + 0xD1),
        target: rd(p + 0xE0),
    }
}

fn delta(a: [f32; 3], b: [f32; 3]) -> [f32; 3] {
    [a[0] - b[0], a[1] - b[1], a[2] - b[2]]
}

fn distance(a: [f32; 3], b: [f32; 3]) -> f32 {
    let [x, y, z] = delta(a, b);
    x.hypot(y).hypot(z)
}

// Opt-in probe point for scripts/trace-raven-writer.js. The trace can arm a
// short-lived data watchpoint before our write without touching game code.
#[no_mangle]
#[inline(never)]
pub extern "C" fn nr_raven_trace_begin(position_y: usize, cast: u64) {
    std::hint::black_box((position_y, cast));
}

fn report_warp(probe: &WarpProbe, interrupted: bool) {
    let end = probe.samples.last().and_then(|s| s.pos);
    let near_start = end.is_some_and(|v| distance(v, probe.from) < 0.25)
        && distance(probe.from, probe.to) > 0.5;
    let jump = probe.samples.windows(2).any(|pair| {
        matches!((pair[0].pos, pair[1].pos), (Some(a), Some(b)) if distance(a, b) > 2.0)
    });
    let lost_sample = probe.samples.iter().any(|s| s.pos.is_none());
    let module_changed = probe.samples.windows(2).any(|pair| pair[0].physics != pair[1].physics);
    let end_error = end.map(|v| distance(v, probe.to));
    let suspect = interrupted || near_start || jump || lost_sample || module_changed
        || end_error.is_some_and(|error| error > 1.5);
    crate::log(&format!(
        "mist raven diagnostic v2 #{}: suspect={suspect} near_start={near_start} position_jump={jump} unreadable={lost_sample} module_changed={module_changed} interrupted={interrupted} end_error={end_error:?} samples={}",
        probe.id, probe.samples.len()
    ));
    if suspect {
        let mut previous: Option<&WarpSample> = None;
        for s in &probe.samples {
            let player_step = s.pos.zip(previous.and_then(|v| v.pos)).map(|(a, b)| delta(a, b));
            let target_step = s.target.zip(previous.and_then(|v| v.target)).map(|(a, b)| delta(a, b));
            crate::log(&format!(
                "mist raven diagnostic v2 #{}: +{}us phys={:x?} lock={:?} pos={:?} target={:?} player_step={player_step:?} target_step={target_step:?}",
                probe.id, s.us, s.physics, s.lock, s.pos, s.target
            ));
            previous = Some(s);
        }
    }
}

// Only repair axes that actually snapped back to their pre-cast value.
// Ordinary fall, root motion and a shift of the local map origin must pass through.
fn snapped_axes(from: [f32; 3], to: [f32; 3], now: [f32; 3]) -> [bool; 3] {
    std::array::from_fn(|i| (to[i] - from[i]).abs() > 0.9
        && (now[i] - from[i]).abs() < 0.22)
}

unsafe fn sample_warp(base: usize, st: &mut State, p: usize) {
    let Some(probe) = st.warp_probe.as_mut() else { return };
    let interrupted = probe.player != p;
    if !interrupted {
        let s = warp_sample(p, probe.start);
        // First poll in each 10 ms slot; never replay missed slots in a burst.
        let slot = s.us / 10_000;
        if (1..=5).contains(&slot) && slot > u128::from(probe.last_check_slot) {
            probe.last_check_slot = slot as u8;
            if let (Some(now), Some(target)) = (s.pos, s.target) {
                let axes = snapped_axes(probe.from, probe.to, now);
                if axes.contains(&true) && s.lock.is_some_and(|v| v != 0)
                    && s.physics == Some(probe.physics) && distance(target, probe.target) < 0.5
                    && has_speffect(p, ACTIVE_SPEFFECT) == Some(true)
                    && has_speffect(p, WARP_SPEFFECT) == Some(true)
                    && has_speffect(p, 710000) == Some(true)
                    && player(base) == Some(p) && physics(p) == Some(probe.physics) {
                    let fresh = behind(probe.from, target);
                    for i in 0..3 {
                        if axes[i] { wr(probe.physics + 0x70 + i * 4, fresh[i]); }
                    }
                    probe.corrections += 1;
                    crate::log(&format!("mist raven: warp #{} rollback correction {} check={slot}/5 +{}us axes={axes:?}", probe.id, probe.corrections, s.us));
                }
            }
        }
        probe.samples.push(s);
    }
    if interrupted || probe.start.elapsed() >= Duration::from_millis(150) {
        report_warp(probe, interrupted);
        st.warp_probe = None;
    }
}

unsafe fn tick(base: usize, st: &mut State) -> Option<()> {
    let p = player(base)?;
    sample_warp(base, st, p);
    let double_jump = has_speffect(p, DOUBLE_JUMP_DODGE_SPEFFECT);
    if st.air_jump_diagnostics {
        sample_air_jump(st, p, double_jump == Some(true));
        sample_air_dash(st, p);
    }
    st.marker_tick = st.marker_tick.wrapping_add(1);
    if st.marker_tick >= 125 {
        st.marker_tick = 0;
        let mut present = String::new();
        for id in RELIC_MARKERS {
            if matches!(has_speffect(p, id), Some(true)) {
                if !present.is_empty() {
                    present.push(',');
                }
                present.push_str(&id.to_string());
            }
        }
        if present != st.marker_last {
            crate::log(&format!("relic markers: [{present}]"));
            st.marker_last = present;
        }
    }
    let active = has_speffect(p, ACTIVE_SPEFFECT)?;
    if active && !st.active_on {
        let skill: usize = rd(rd::<usize>(p + 0x1B8)? + 0x148)?;
        wr::<u8>(skill + 0x20, 0);
        wr::<f32>(skill + 0x24, 0.0);
        crate::log("mist raven: skill charge spent");
        st.cast_saw_warp = false;
    } else if !active && st.active_on && !st.cast_saw_warp {
        crate::log("mist raven diagnostic: skill ended without a warp marker (expected for dodge-only)");
    }
    st.active_on = active;
    // A crouch hit must reach ExecDamage (relic 1990). Second takeoff
    // independently needs hit-reaction protection, not just zero HP damage.
    let invincible = double_jump?
        || (active && !has_speffect(p, DODGE_SPEFFECT)?)
        || has_speffect(p, ULT_SPEFFECT)?;
    if invincible || invincible != st.invincible_on {
        let flags = rd::<u8>(p + 0x1F3)?;
        wr(p + 0x1F3, if invincible { flags | 0x10 } else { flags & !0x10 });
        st.invincible_on = invincible;
    }
    let was_on = &mut st.warp_on;
    let on = has_speffect(p, WARP_SPEFFECT)?;
    let rising = on && !*was_on;
    *was_on = on;
    if !rising {
        return Some(());
    }
    st.cast_saw_warp = true;
    let lock = rd::<u8>(p + 0xD1);
    if matches!(lock, None | Some(0)) {
        crate::log(&format!("mist raven diagnostic: warp marker seen, skipped: native lock flag={lock:?}"));
        return Some(());
    }
    let Some(target) = rd::<[f32; 3]>(p + 0xE0) else {
        crate::log("mist raven diagnostic: warp marker seen, skipped: target position unreadable");
        return None;
    };
    let Some((phys, pos)) = physics(p).and_then(|phys| rd::<[f32; 3]>(phys + 0x70).map(|pos| (phys, pos))) else {
        crate::log("mist raven diagnostic: warp marker seen, skipped: player physics position unreadable");
        return None;
    };
    let to = behind(pos, target);
    st.warp_id += 1;
    let id = st.warp_id;
    let addr = phys.checked_add(0x70)?;
    if !active || !matches!(has_speffect(p, 710000), Some(true))
        || !to.iter().all(|v| v.is_finite())
        || player(base) != Some(p) || physics(p) != Some(phys) {
        crate::log(&format!("mist raven: warp #{id} skipped (invalid destination or local caster)"));
        return Some(());
    }
    nr_raven_trace_begin(addr + 4, id);
    let start = Instant::now();
    use windows_sys::Win32::System::{Diagnostics::Debug::WriteProcessMemory, Threading::GetCurrentProcess};
    let mut written = 0;
    let size = std::mem::size_of_val(&to);
    if WriteProcessMemory(GetCurrentProcess(), addr as _, to.as_ptr() as _, size, &mut written) == 0 || written != size {
        crate::log(&format!("mist raven: warp #{id} write failed"));
        return None;
    }
    let first = warp_sample(p, start);
    let mut samples = Vec::with_capacity(40);
    samples.push(first);
    st.warp_probe = Some(WarpProbe { id, player: p, physics: phys, target, corrections: 0, last_check_slot: 0, start, from: pos, to, samples });
    crate::log(&format!("mist raven: warp #{id} {pos:?} -> {to:?} (target {target:?})"));
    Some(())
}

pub fn spawn(base: usize) {
    std::thread::spawn(move || {
        crate::log("mist raven diagnostic v2: enabled");
        let air_jump_diagnostics = std::env::var_os("NR_CUERVO_AIRJUMP_PROBE").is_some();
        if air_jump_diagnostics {
            crate::log("air jump probe: enabled");
        }
        let mut st = State { air_jump_diagnostics, ..State::default() };
        loop {
            unsafe { tick(base, &mut st) };
            std::thread::sleep(Duration::from_millis(4));
        }
    });
}

#[cfg(test)]
mod tests {
    #[test]
    fn lands_behind_target() {
        let to = super::behind([0.0, 0.0, 0.0], [10.0, 1.0, 0.0]);
        assert!((to[0] - (10.0 + super::BEHIND)).abs() < 1e-4 && to[2].abs() < 1e-4);
        assert!((to[1] - (1.0 + super::ABOVE)).abs() < 1e-4);
    }
}
