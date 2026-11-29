//! The game already creates and increments records by hero ID on expeditions.
//! Add the first custom hero to the Codex using the game's own display format.

use std::sync::OnceLock;

use retour::GenericDetour;

use crate::log;

const HERO: u8 = 11;
const NAME_PROPERTY: i32 = 22320;
const COUNT_PROPERTY: i32 = 22321;
const RVA_GET_PROPERTY: usize = 0x89ebd0;
const RVA_GAME_DATA_MAN: usize = 0x3c078d0;
const RVA_GET_EXPEDITION_COUNT: usize = 0x1e4940;

type GetProperty = unsafe extern "C" fn(*const u8, *mut i32, i32) -> *mut i32;
type GetCount = unsafe extern "C" fn(*const u8, u8) -> u32;

struct Hooks {
    get_property: GenericDetour<GetProperty>,
    game_data_man: usize,
    get_count: GetCount,
}

static HOOKS: OnceLock<Hooks> = OnceLock::new();

#[repr(C)]
struct HeroEntry {
    hero: u8,
    padding: [u8; 3],
    expeditions: u32,
}

/// GetProperty reads the entries' begin/end at 0xb0/0xb8 for hero names and
/// counts. Supply a local one-entry view so the stock formatting and text
/// lookup run without editing the live menu data or the saved statistics.
#[repr(C)]
struct HeroView {
    unused: [u8; 0xb0],
    begin: *const HeroEntry,
    end: *const HeroEntry,
}

unsafe extern "C" fn get_property(data: *const u8, out: *mut i32, id: i32) -> *mut i32 {
    let hooks = HOOKS.get().unwrap();
    let original_id = match id {
        NAME_PROPERTY => 22300,
        COUNT_PROPERTY => 22310,
        _ => return hooks.get_property.call(data, out, id),
    };
    let mut expeditions = 0;
    if id == COUNT_PROPERTY {
        let manager = *(hooks.game_data_man as *const *const u8);
        if !manager.is_null() {
            let statistics = *manager.add(0x50).cast::<*const u8>();
            if !statistics.is_null() {
                expeditions = (hooks.get_count)(statistics, HERO);
            }
        }
    }
    let entry = HeroEntry { hero: HERO, padding: [0; 3], expeditions };
    let begin = &entry as *const HeroEntry;
    let view = HeroView { unused: [0; 0xb0], begin, end: begin.add(1) };
    let result = hooks.get_property.call((&view as *const HeroView).cast(), out, original_id);
    *out = id;
    result
}

pub unsafe fn install(base: usize) {
    let signatures: &[(usize, &[u8])] = &[
        (RVA_GET_PROPERTY, &[0x48, 0x89, 0x54, 0x24, 0x10, 0x55, 0x53, 0x56, 0x57]),
        (0x89f06e, &[0x48, 0x8b, 0x96, 0xb0, 0, 0, 0, 0x48, 0x8b, 0x86, 0xb8, 0, 0, 0]),
        (0x89f5eb, &[0x48, 0x8b, 0x05, 0xde, 0x82, 0x36, 0x03, 0x4c, 0x8b, 0x60, 0x50]),
        (RVA_GET_EXPEDITION_COUNT, &[0x48, 0x89, 0x5c, 0x24, 0x08, 0x4c, 0x8b, 0x59, 0x18]),
    ];
    if signatures.iter().any(|&(rva, expected)| {
        std::slice::from_raw_parts((base + rva) as *const u8, expected.len()) != expected
    }) {
        log("battle record: unsupported game layout");
        return;
    }
    let target = std::mem::transmute::<usize, GetProperty>(base + RVA_GET_PROPERTY);
    let detour = match GenericDetour::new(target, get_property as GetProperty) {
        Ok(detour) => detour,
        Err(e) => return log(&format!("battle record: detour init failed: {e:?}")),
    };
    let hooks = Hooks {
        get_property: detour,
        game_data_man: base + RVA_GAME_DATA_MAN,
        get_count: std::mem::transmute::<usize, GetCount>(base + RVA_GET_EXPEDITION_COUNT),
    };
    if HOOKS.set(hooks).is_ok() {
        match HOOKS.get().unwrap().get_property.enable() {
            Ok(()) => log("battle record: custom hero row enabled"),
            Err(e) => log(&format!("battle record: detour enable failed: {e:?}")),
        }
    }
}
