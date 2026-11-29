//! Nightreign: make custom heroes (heroId >= 11) selectable in the hub.
//!
//! Root cause (found 2026-11-11, see docs/PROJECT_ANALYSIS.md):
//! the "change hero" task (0x7fb130) maps the selected heroId to a
//! CharaInitParam row through a `std::map<u8 heroId, i32 charaInitId>` lookup
//! (0x1e55c0). The map holds only the 10 vanilla heroes (value includes the
//! selected garb), so a custom heroId gets -1 and the change is silently
//! skipped. We hook the lookup and, for an unknown heroId >= 11, return the
//! builder's player row `50000 + 100 * (heroId - 1)`.
//!
//! Vanilla heroes are untouched: the hook only acts when the original lookup
//! fails. RVAs are for Nightreign 1.03.3; the hook is not installed if the
//! function bytes differ (game update).

use std::fs::OpenOptions;
use std::io::Write;
use std::sync::atomic::{AtomicU32, Ordering};
use std::sync::OnceLock;

mod battle_record;
mod garb;
mod relics;
mod shop_portrait;

use retour::GenericDetour;
use windows_sys::Win32::System::LibraryLoader::GetModuleHandleA;

/// `i32 HeroCharaInitMap::find(map*, u8 heroId)`; -1 when the key is missing.
const RVA_HERO_CHARA_INIT_FIND: usize = 0x1e55c0;
/// First bytes of that function in 1.03.3:
/// mov r8,[rcx+8]; mov rcx,r8; mov rax,[r8+8]; cmp byte [rax+0x19],0
const EXPECTED_PROLOGUE: [u8; 15] = [
    0x4c, 0x8b, 0x41, 0x08, 0x49, 0x8b, 0xc8, 0x49, 0x8b, 0x40, 0x08, 0x80, 0x78, 0x19, 0x00,
];

type FindFn = unsafe extern "C" fn(*mut u8, u8) -> i32;
static FIND_DETOUR: OnceLock<GenericDetour<FindFn>> = OnceLock::new();
/// Bit per heroId already logged, to keep the hot path quiet.
static LOGGED: AtomicU32 = AtomicU32::new(0);

/// CharaInitParam player row for a custom hero (same formula as NrHeroBuilder).
fn custom_chara_init(hero_id: u8) -> Option<i32> {
    (11..=31)
        .contains(&hero_id)
        .then(|| 50000 + 100 * (hero_id as i32 - 1))
}

unsafe extern "C" fn find_hook(map: *mut u8, hero_id: u8) -> i32 {
    let ret = FIND_DETOUR.get().unwrap().call(map, hero_id);
    if ret != -1 {
        return ret;
    }
    let Some(id) = custom_chara_init(hero_id) else {
        return ret;
    };
    let bit = 1u32 << (hero_id - 11);
    if LOGGED.fetch_or(bit, Ordering::Relaxed) & bit == 0 {
        log(&format!("heroId {hero_id}: map miss -> CharaInitParam {id}"));
    }
    id
}

fn log(msg: &str) {
    let path = std::env::temp_dir().join("nr_hero_select_plugin.log");
    if let Ok(mut f) = OpenOptions::new().create(true).append(true).open(path) {
        let _ = writeln!(f, "{msg}");
    }
}

unsafe fn install() -> Result<(), String> {
    // Only here, never inside hooks: GetModuleHandleA takes the loader lock.
    let base = GetModuleHandleA(b"nightreign.exe\0".as_ptr()) as usize;
    if base == 0 {
        return Err("nightreign.exe not found".into());
    }
    let target = base + RVA_HERO_CHARA_INIT_FIND;
    let actual = std::slice::from_raw_parts(target as *const u8, EXPECTED_PROLOGUE.len());
    if actual != EXPECTED_PROLOGUE {
        return Err(format!("unexpected bytes at 0x{RVA_HERO_CHARA_INIT_FIND:x}: {actual:02x?} (game version?)"));
    }
    let detour = GenericDetour::new(std::mem::transmute::<usize, FindFn>(target), find_hook as FindFn)
        .map_err(|e| format!("detour init: {e:?}"))?;
    detour.enable().map_err(|e| format!("detour enable: {e:?}"))?;
    let _ = FIND_DETOUR.set(detour);
    garb::install(base);
    relics::install(base);
    shop_portrait::install(base);
    Ok(())
}

#[no_mangle]
pub extern "C" fn me3_init() -> bool {
    log(concat!("hero-select ", env!("CARGO_PKG_VERSION"), ": initializing"));
    match unsafe { install() } {
        Ok(()) => {
            log("hero-select: hook installed");
            true
        }
        Err(e) => {
            log(&format!("hero-select: not installed: {e}"));
            false
        }
    }
}

#[cfg(test)]
mod tests {
    use super::custom_chara_init;

    #[test]
    fn maps_only_custom_heroes() {
        assert_eq!(custom_chara_init(10), None);
        assert_eq!(custom_chara_init(11), Some(51000));
        assert_eq!(custom_chara_init(12), Some(51100));
        assert_eq!(custom_chara_init(32), None);
    }
}
