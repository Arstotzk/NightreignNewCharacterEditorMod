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

use std::time::Duration;

const RVA_WORLD_CHR_MAN: usize = 0x3c0f0a8;
const RVA_PLAYER_INS_VFTABLE: usize = 0x2c307f8;
const WARP_SPEFFECT: i32 = 710002;
/// Skill crouch dodge (clone of Raptor of the Mists protection 1570, 0.6 s).
const DODGE_SPEFFECT: i32 = 710001;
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
    active_on: bool,
    invincible_on: bool,
    marker_tick: u32,
    marker_last: String,
}

unsafe fn tick(base: usize, st: &mut State) -> Option<()> {
    let p = player(base)?;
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
    }
    st.active_on = active;
    // The 0.6 s dodge marker has two sources. During the skill crouch a hit
    // must reach ExecDamage (relic 1990); on a double jump it must not cause
    // a hit reaction, even if the attack would knock the player down at 0 HP damage.
    let dodge_window = has_speffect(p, DODGE_SPEFFECT)?;
    let invincible = match (active, dodge_window) {
        (true, false) | (false, true) => true, // post-crouch skill or second takeoff
        _ => has_speffect(p, ULT_SPEFFECT)?,
    };
    if invincible || invincible != st.invincible_on {
        let flags = rd::<u8>(p + 0x1F3)?;
        wr(p + 0x1F3, if invincible { flags | 0x10 } else { flags & !0x10 });
        st.invincible_on = invincible;
    }
    let was_on = &mut st.warp_on;
    let on = has_speffect(p, WARP_SPEFFECT)?;
    let rising = on && !*was_on;
    *was_on = on;
    if !rising || rd::<u8>(p + 0xD1)? == 0 {
        return Some(());
    }
    let target: [f32; 3] = rd(p + 0xE0)?;
    let phys: usize = rd(rd::<usize>(p + 0x1B8)? + 0x68)?;
    let pos: [f32; 3] = rd(phys + 0x70)?;
    let to = behind(pos, target);
    wr(phys + 0x70, to);
    crate::log(&format!("mist raven: warp {pos:?} -> {to:?} (target {target:?})"));
    Some(())
}

pub fn spawn(base: usize) {
    std::thread::spawn(move || {
        let mut st = State::default();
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
