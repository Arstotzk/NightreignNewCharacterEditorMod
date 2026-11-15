//! Shared relics: a custom hero (heroId >= 11) uses a vanilla donor hero's
//! chalices and relics (set by `relicsFrom` in hero.json).
//!
//! The relic data object (found 2026-11-15, Nightreign 1.03.3) keeps
//! `std::map<u32 chaliceId, {id, 6 relic handles}>` at +0x08 (70 own chalices)
//! and `std::map<u8 heroId, HeroRecord>` at +0x20 (10 heroes, built from the
//! save). A custom hero has no record, so every lookup misses and the Relic
//! Rites menu crashes on an empty item. All methods that take a heroId go
//! through the entries below; for an aliased heroId we pass the donor's id
//! instead, so the custom hero reads and writes the donor's record. The save
//! format is untouched.
//!
//! The builder writes `hero_relics.txt` (`11=2` per line) next to `natives/`.

use std::sync::OnceLock;

use retour::GenericDetour;
use windows_sys::Win32::System::LibraryLoader::{
    GetModuleFileNameW, GetModuleHandleExW, GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,
    GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
};

use crate::log;

/// Methods are called as `f(obj, a1, a2, a3)`; at most 3 real args, so
/// passing 4 integer registers through is exact for all of them.
type Fn4 = unsafe extern "C" fn(usize, usize, usize, usize) -> usize;

/// Which register holds the u8 heroId.
#[derive(Clone, Copy)]
enum Arg {
    Rdx,
    R8,
}

struct Target {
    rva: usize,
    arg: Arg,
    prologue: &'static [u8],
    what: &'static str,
}

const TARGETS: [Target; 8] = [
    Target { rva: 0x1def10, arg: Arg::Rdx, prologue: &[0x40, 0x53, 0x48, 0x83, 0xec, 0x20, 0x4c, 0x8b], what: "refresh preset" },
    Target { rva: 0x1df9f0, arg: Arg::Rdx, prologue: &[0x4c, 0x8b, 0x41, 0x20, 0x49, 0x8b, 0xc8, 0x49], what: "get preset" },
    Target { rva: 0x1dfac0, arg: Arg::Rdx, prologue: &[0x4c, 0x8b, 0x41, 0x20, 0x49, 0x8b, 0xc8, 0x49], what: "get chalice" },
    Target { rva: 0x1dfe00, arg: Arg::Rdx, prologue: &[0x40, 0x53, 0x48, 0x83, 0xec, 0x20, 0x4c, 0x8b], what: "set chalice" },
    Target { rva: 0x1dfe60, arg: Arg::Rdx, prologue: &[0x4c, 0x8b, 0x49, 0x20, 0x49, 0x8b, 0xc9, 0x49], what: "set preset" },
    Target { rva: 0x1e01b0, arg: Arg::R8, prologue: &[0x48, 0x89, 0x5c, 0x24, 0x18, 0x55, 0x56, 0x57], what: "chalice list" },
    Target { rva: 0x1e0400, arg: Arg::R8, prologue: &[0xe9, 0xc0, 0x0c, 0x6d, 0x01], what: "chalice loadout" },
    Target { rva: 0x1e1b10, arg: Arg::Rdx, prologue: &[0xe9, 0x8e, 0x0e, 0xe9, 0x06], what: "hero loadout" },
];

/// alias[heroId] = donor heroId, 0 = none.
static ALIAS: OnceLock<[u8; 32]> = OnceLock::new();
static DETOURS: [OnceLock<GenericDetour<Fn4>>; 8] = [const { OnceLock::new() }; 8];

/// Parse `hero_relics.txt`: `custom=donor` per line, `#` comments.
fn parse(text: &str) -> [u8; 32] {
    let mut map = [0u8; 32];
    for line in text.lines() {
        let line = line.split('#').next().unwrap().trim();
        let Some((a, b)) = line.split_once('=') else { continue };
        let (Ok(hero), Ok(donor)) = (a.trim().parse::<usize>(), b.trim().parse::<u8>()) else { continue };
        if (11..32).contains(&hero) && (1..=10).contains(&donor) {
            map[hero] = donor;
        }
    }
    map
}

#[inline]
fn remap(reg: usize) -> usize {
    let hero = reg & 0xff;
    match ALIAS.get().and_then(|m| m.get(hero).copied()) {
        Some(d) if d != 0 => (reg & !0xff) | d as usize,
        _ => reg,
    }
}

macro_rules! hook_fn {
    ($name:ident, $i:expr) => {
        unsafe extern "C" fn $name(a0: usize, a1: usize, a2: usize, a3: usize) -> usize {
            let d = DETOURS[$i].get().unwrap();
            match TARGETS[$i].arg {
                Arg::Rdx => d.call(a0, remap(a1), a2, a3),
                Arg::R8 => d.call(a0, a1, remap(a2), a3),
            }
        }
    };
}
hook_fn!(h0, 0);
hook_fn!(h1, 1);
hook_fn!(h2, 2);
hook_fn!(h3, 3);
hook_fn!(h4, 4);
hook_fn!(h5, 5);
hook_fn!(h6, 6);
hook_fn!(h7, 7);
const HOOKS: [Fn4; 8] = [h0, h1, h2, h3, h4, h5, h6, h7];

/// `<package>/hero_relics.txt`, the package being the parent of `natives/`.
fn config_path() -> Option<std::path::PathBuf> {
    unsafe {
        let mut module = std::ptr::null_mut();
        let flags = GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT;
        if GetModuleHandleExW(flags, config_path as *const u16, &mut module) == 0 {
            return None;
        }
        let mut buf = [0u16; 1024];
        let n = GetModuleFileNameW(module, buf.as_mut_ptr(), buf.len() as u32) as usize;
        let dll = std::path::PathBuf::from(String::from_utf16_lossy(&buf[..n]));
        Some(dll.parent()?.parent()?.join("hero_relics.txt"))
    }
}

/// Install the relic hooks. Called from `install()` (not from a hook).
pub unsafe fn install(base: usize) {
    let Some(path) = config_path() else { return log("relics: plugin path unknown") };
    let Ok(text) = std::fs::read_to_string(&path) else {
        return log(&format!("relics: no {} (no shared relics)", path.display()));
    };
    let map = parse(&text);
    if map.iter().all(|&d| d == 0) {
        return log("relics: hero_relics.txt has no aliases");
    }
    // Check every target first: hook all or nothing (a partial alias would
    // mix the donor's and the missing record and crash anyway).
    for t in &TARGETS {
        let actual = std::slice::from_raw_parts((base + t.rva) as *const u8, t.prologue.len());
        if actual != t.prologue {
            return log(&format!("relics: not installed, unexpected bytes at 0x{:x} ({}): {actual:02x?}", t.rva, t.what));
        }
    }
    let _ = ALIAS.set(map);
    for (i, t) in TARGETS.iter().enumerate() {
        let target = std::mem::transmute::<usize, Fn4>(base + t.rva);
        match GenericDetour::new(target, HOOKS[i]).and_then(|d| d.enable().map(|_| d)) {
            Ok(d) => {
                let _ = DETOURS[i].set(d);
            }
            Err(e) => return log(&format!("relics: detour 0x{:x} ({}) failed: {e:?}", t.rva, t.what)),
        }
    }
    let pairs: Vec<String> = map.iter().enumerate().filter(|(_, &d)| d != 0).map(|(h, d)| format!("{h}->{d}")).collect();
    log(&format!("relics: hooks installed, aliases {}", pairs.join(", ")));
}

#[cfg(test)]
mod tests {
    use super::parse;

    #[test]
    fn parses_aliases() {
        let m = parse("# comment\n11=2\n12 = 1 # x\n5=3\n13=11\nbad\n");
        assert_eq!(m[11], 2);
        assert_eq!(m[12], 1);
        assert_eq!(m[5], 0, "vanilla heroes are never aliased");
        assert_eq!(m[13], 0, "donor must be vanilla");
    }
}
