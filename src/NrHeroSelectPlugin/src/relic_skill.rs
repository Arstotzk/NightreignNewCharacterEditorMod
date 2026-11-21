//! Expedition equipment setup accepts a skill-swap SpEffect only if the
//! native SwordArtsParam weapon-type switch accepts the starting weapon.
//! The switch has no entry for the ported backhand blades (wepType 94).

use std::sync::OnceLock;

use retour::GenericDetour;

use crate::log;

const RVA_CAN_SWAP_SKILL: usize = 0xea2380;
const EXPECTED: &[u8] = &[0x4c, 0x8b, 0x41, 0x08, 0x4d, 0x85, 0xc0, 0x0f, 0x84, 0xce, 0x01, 0, 0];
const BACKHAND_BLADES: u16 = 94;

// Cuervo's backhand-blade table intersected with the enabled skill-swap relics.
// Keep in sync with the 712xxxx AttachEffectParam overrides in hero.json.
const BACKHAND_RELIC_SKILLS: &[i32] = &[119, 209, 214, 216, 224, 227, 501, 502, 600, 700, 800];

#[repr(C)]
struct SwordArtRef {
    id: i32,
    row: *const u8,
}

type CanSwapFn = unsafe extern "C" fn(*const SwordArtRef, u16) -> u8;
static CAN_SWAP: OnceLock<GenericDetour<CanSwapFn>> = OnceLock::new();

fn accepts_backhand_relic(weapon_type: u16, art: i32) -> bool {
    weapon_type == BACKHAND_BLADES && BACKHAND_RELIC_SKILLS.contains(&art)
}

unsafe extern "C" fn can_swap_hook(art: *const SwordArtRef, weapon_type: u16) -> u8 {
    if let Some(art) = art.as_ref() {
        if !art.row.is_null() && accepts_backhand_relic(weapon_type, art.id) {
            return 1;
        }
    }
    CAN_SWAP.get().unwrap().call(art, weapon_type)
}

pub unsafe fn install(base: usize) {
    let target = base + RVA_CAN_SWAP_SKILL;
    if std::slice::from_raw_parts(target as *const u8, EXPECTED.len()) != EXPECTED {
        log("relic skill: unsupported weapon compatibility function");
        return;
    }
    match GenericDetour::new(
        std::mem::transmute::<usize, CanSwapFn>(target),
        can_swap_hook as CanSwapFn,
    ) {
        Ok(detour) => {
            if CAN_SWAP.set(detour).is_ok() {
                match CAN_SWAP.get().unwrap().enable() {
                    Ok(()) => log("relic skill: backhand blade compatibility installed"),
                    Err(e) => log(&format!("relic skill: hook enable failed: {e:?}")),
                }
            }
        }
        Err(e) => log(&format!("relic skill: hook init failed: {e:?}")),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn extends_only_the_backhand_relic_skill_pairs() {
        assert!(accepts_backhand_relic(94, 224)); // Blood Blade
        assert!(accepts_backhand_relic(94, 227)); // Chilling Mist
        assert!(!accepts_backhand_relic(94, 406)); // Rain of Arrows
        assert!(!accepts_backhand_relic(94, 4090)); // Default art, not a relic
        assert!(!accepts_backhand_relic(9, 224)); // Vanilla decision is unchanged
    }
}
