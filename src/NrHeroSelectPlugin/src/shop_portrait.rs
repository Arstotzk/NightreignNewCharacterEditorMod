//! The goods-detail card looks up a vessel by goods ID, then resolves the
//! stand's heroType to a HeroParam portrait. For a custom vessel use the
//! configured owner for that one display lookup, not the relic donor.

use std::arch::global_asm;
use std::cell::Cell;
use std::sync::OnceLock;

use retour::GenericDetour;

use crate::{log, relics};

const RVA_STAND_AT_INDEX: usize = 0xe6cd30;
const RVA_HERO_BY_ID: usize = 0xe785b0;
const RVA_CARD_STAND_CALL: usize = 0x8f5139;
const RVA_CARD_HERO_CALL: usize = 0x8f51eb;
const CALL_SIZE: usize = 5;

#[repr(C)]
struct StandRef {
    row: *const u8,
    id: u32,
}

type StandFn = unsafe extern "C" fn(*mut StandRef, u32) -> usize;
type HeroFn = unsafe extern "C" fn(*mut u8, i32) -> usize;

struct Hooks {
    stand: GenericDetour<StandFn>,
    hero: GenericDetour<HeroFn>,
    stand_return: usize,
    hero_return: usize,
}

static HOOKS: OnceLock<Hooks> = OnceLock::new();
thread_local! {
    // (original heroType, actual owner), consumed by the card's next portrait lookup.
    static CARD_OWNER: Cell<Option<(u8, u8)>> = const { Cell::new(None) };
}

// Preserve RCX, RDX, shadow space and the game's return address. Pass that
// return address as the third Win64 argument so other callers remain untouched.
global_asm!(
    ".text",
    ".globl nr_shop_stand_entry",
    "nr_shop_stand_entry:",
    "mov r8, [rsp]",
    "jmp {stand}",
    ".globl nr_shop_hero_entry",
    "nr_shop_hero_entry:",
    "mov r8, [rsp]",
    "jmp {hero}",
    stand = sym stand_at_index,
    hero = sym hero_by_id,
);

extern "C" {
    fn nr_shop_stand_entry(out: *mut StandRef, index: u32) -> usize;
    fn nr_shop_hero_entry(out: *mut u8, hero_id: i32) -> usize;
}

unsafe extern "C" fn stand_at_index(out: *mut StandRef, index: u32, caller: usize) -> usize {
    let hooks = HOOKS.get().unwrap();
    let result = hooks.stand.call(out, index);
    if caller == hooks.stand_return {
        let owner = out.as_ref().and_then(|stand| {
            if stand.row.is_null() {
                return None;
            }
            relics::owner(stand.id).map(|owner| (*stand.row.add(8), owner))
        });
        CARD_OWNER.with(|value| value.set(owner));
    }
    result
}

unsafe extern "C" fn hero_by_id(out: *mut u8, hero_id: i32, caller: usize) -> usize {
    let hooks = HOOKS.get().unwrap();
    let hero_id = if caller == hooks.hero_return {
        portrait_hero(hero_id, CARD_OWNER.with(Cell::take))
    } else {
        hero_id
    };
    hooks.hero.call(out, hero_id)
}

fn portrait_hero(original: i32, owner: Option<(u8, u8)>) -> i32 {
    match owner {
        Some((donor, custom)) if i32::from(donor) == original => i32::from(custom),
        _ => original,
    }
}

unsafe fn matches(base: usize, rva: usize, bytes: &[u8]) -> bool {
    std::slice::from_raw_parts((base + rva) as *const u8, bytes.len()) == bytes
}

pub unsafe fn install(base: usize) {
    if !matches(base, RVA_STAND_AT_INDEX, &[0xe9, 0x2a, 0xc9, 0x96, 0x01])
        || !matches(base, RVA_HERO_BY_ID, &[0x48, 0x89, 0x5c, 0x24, 0x08, 0x48, 0x89, 0x6c, 0x24, 0x10])
        || !matches(base, RVA_CARD_STAND_CALL, &[0xe8, 0xf2, 0x7b, 0x57, 0x00])
        || !matches(base, RVA_CARD_HERO_CALL, &[0xe8, 0xc0, 0x33, 0x58, 0x00])
    {
        log("shop portrait: unsupported goods-detail layout");
        return;
    }

    let result = (|| {
        let stand = GenericDetour::new(
            std::mem::transmute::<usize, StandFn>(base + RVA_STAND_AT_INDEX),
            nr_shop_stand_entry as StandFn,
        )?;
        let hero = GenericDetour::new(
            std::mem::transmute::<usize, HeroFn>(base + RVA_HERO_BY_ID),
            nr_shop_hero_entry as HeroFn,
        )?;
        if HOOKS.set(Hooks {
            stand,
            hero,
            stand_return: base + RVA_CARD_STAND_CALL + CALL_SIZE,
            hero_return: base + RVA_CARD_HERO_CALL + CALL_SIZE,
        }).is_ok() {
            let hooks = HOOKS.get().unwrap();
            hooks.stand.enable()?;
            hooks.hero.enable()?;
        }
        Ok::<(), retour::Error>(())
    })();
    match result {
        Ok(()) => log("shop portrait: custom vessel owner lookup installed"),
        Err(e) => log(&format!("shop portrait: hook install failed: {e:?}")),
    }
}

#[cfg(test)]
mod tests {
    use super::portrait_hero;

    #[test]
    fn keeps_vanilla_and_unrelated_lookups() {
        assert_eq!(portrait_hero(2, Some((2, 11))), 11);
        assert_eq!(portrait_hero(2, None), 2);
        assert_eq!(portrait_hero(1, Some((2, 11))), 1);
    }
}
