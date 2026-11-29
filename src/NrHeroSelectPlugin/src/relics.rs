//! Relics for custom heroes (heroId >= 11), on top of a vanilla donor hero's
//! relic data (`relicsFrom` in hero.json).
//!
//! The relic data object (found 2026-11-15, Nightreign 1.03.3) keeps
//! `std::map<u32 chaliceId, {id, 6 relic handles}>` at +0x08 and
//! `std::map<u8 heroId, HeroRecord>` at +0x20 (10 heroes, from the save;
//! node: key u8 +0x20, preset i8 +0x29, equipped chalice u32 +0x2c). A custom
//! hero has no record, so every method that takes a heroId is hooked:
//! - the heroId is replaced by the donor's (the lookup hits the donor record);
//! - for the duration of the outermost call the donor record's chalice and
//!   preset are swapped with the custom hero's own values (kept here and in
//!   `NR_HERO_RELICS_STATE` or `%APPDATA%\Nightreign\hero_relics.state`), so the custom hero equips its own chalice and the
//!   save only ever sees the donor's values;
//! - the chalice list is filtered: a custom hero sees its own chalices
//!   (`chalice id=hero` lines) plus universal ones, vanilla heroes do not see
//!   custom heroes' chalices.
//! Relics live per chalice, so own chalices mean own relics. Universal
//! chalices' relics stay in the donor record (shared).
//!
//! A split installation gets `hero_relics.txt` from the active ME3 package.
//! Legacy packages keep it next to `natives/`.

use std::cell::Cell;
use std::path::PathBuf;
use std::sync::{Mutex, OnceLock};

use retour::GenericDetour;
use windows_sys::Win32::System::LibraryLoader::{
    GetModuleFileNameW, GetModuleHandleExW, GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,
    GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
};

use crate::log;

/// Methods are called as `f(obj, a1, a2, a3)` with at most 3 real args, so
/// passing 4 integer registers through is exact for all of them.
type Fn4 = unsafe extern "C" fn(usize, usize, usize, usize) -> usize;
/// `i32 DefaultChalice(u8 heroId)`: switch over heroes 1..10.
type DefaultChaliceFn = unsafe extern "C" fn(u8) -> i32;

/// `bool IsEffectAllowed(AttachEffectParam** row, u8 heroId)`: a switch over
/// heroes 1..10 on the allowWylder..allowUndertaker bits (u16 at row+0x25);
/// any other heroId gets `true`, so a custom hero would match every hero-only
/// effect (shown as active in Relic Rites). Bits 10..15 are unused in vanilla:
/// heroId h >= 11 uses bit h-1 (Cuervo = bit 10 = `unknown_9c3` bit 0).
const RVA_EFFECT_ALLOWED: usize = 0xe6e750;
const EFFECT_ALLOWED_PROLOGUE: [u8; 9] = [0x4c, 0x8b, 0x09, 0x41, 0xb0, 0x01, 0x4d, 0x85, 0xc9];
type EffectAllowedFn = unsafe extern "C" fn(*const *const u8, u8) -> u8;
static EFFECT_ALLOWED: OnceLock<GenericDetour<EffectAllowedFn>> = OnceLock::new();

/// Is an effect with allow word `allow` (u16 at row+0x25) active for custom
/// `hero`: either it is for every vanilla hero (all 10 bits, i.e. a generic
/// effect) or it has the hero's own bit hero-1.
fn effect_allowed(allow: u16, hero: u8) -> bool {
    allow & 0x3ff == 0x3ff || (allow >> (hero - 1)) & 1 != 0
}

unsafe extern "C" fn effect_allowed_hook(row: *const *const u8, hero: u8) -> u8 {
    if (11..=16).contains(&hero) && !row.is_null() && !(*row).is_null() {
        let allow = std::ptr::read_unaligned((*row).add(0x25) as *const u16);
        return effect_allowed(allow, hero) as u8;
    }
    EFFECT_ALLOWED.get().unwrap().call(row, hero)
}

const RVA_DEFAULT_CHALICE: usize = 0xe6cee0;
const DEFAULT_CHALICE_PROLOGUE: [u8; 8] = [0x0f, 0xb6, 0xc1, 0xff, 0xc8, 0x83, 0xf8, 0x09];
/// Universal chalices (heroType 11 rows 19000..19010) are shown to everyone.
const FIRST_UNIVERSAL_CHALICE: u32 = 19000;

/// Which register holds the u8 heroId.
#[derive(Clone, Copy, PartialEq)]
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

const LIST: usize = 5;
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

struct Config {
    /// alias[heroId] = donor heroId, 0 = none.
    alias: [u8; 32],
    /// (chalice id, owning custom heroId).
    chalices: Vec<(u32, u8)>,
    /// (vanilla chalice id, custom heroId that must not see it).
    hidden: Vec<(u32, u8)>,
    state_path: PathBuf,
}

/// Own chalice and preset of each custom hero; -1 / 0xff = not chosen yet.
#[derive(Clone, Copy, PartialEq)]
struct Own {
    chalice: i32,
    preset: u8,
}
const UNSET: Own = Own { chalice: -1, preset: 0xff };

static CONFIG: OnceLock<Config> = OnceLock::new();
static OWN: Mutex<[Own; 32]> = Mutex::new([UNSET; 32]);
static DEFAULT_CHALICE: OnceLock<DefaultChaliceFn> = OnceLock::new();
static DETOURS: [OnceLock<GenericDetour<Fn4>>; 8] = [const { OnceLock::new() }; 8];

thread_local! {
    /// Hook nesting on this thread (the methods call each other).
    static DEPTH: Cell<u32> = const { Cell::new(0) };
}

/// Parse `hero_relics.txt`: `custom=donor`, `chalice id=custom` and
/// `hide id=custom` lines.
fn parse(text: &str) -> ([u8; 32], Vec<(u32, u8)>, Vec<(u32, u8)>) {
    let mut alias = [0u8; 32];
    let mut chalices = Vec::new();
    let mut hidden = Vec::new();
    for line in text.lines() {
        let line = line.split('#').next().unwrap().trim();
        let (kind, line) = if let Some(rest) = line.strip_prefix("chalice ") {
            (1, rest)
        } else if let Some(rest) = line.strip_prefix("hide ") {
            (2, rest)
        } else {
            (0, line)
        };
        let Some((a, b)) = line.split_once('=') else { continue };
        let (Ok(a), Ok(b)) = (a.trim().parse::<u32>(), b.trim().parse::<u8>()) else { continue };
        match kind {
            1 if (11..32).contains(&b) => chalices.push((a, b)),
            2 if (11..32).contains(&b) => hidden.push((a, b)),
            0 if (11..32).contains(&a) && (1..=10).contains(&b) => alias[a as usize] = b,
            _ => {}
        }
    }
    (alias, chalices, hidden)
}

/// `hero_relics.state`: `hero=chalice,preset` per line.
fn parse_state(text: &str) -> [Own; 32] {
    let mut own = [UNSET; 32];
    for line in text.lines() {
        let Some((h, v)) = line.split_once('=') else { continue };
        let Some((c, p)) = v.split_once(',') else { continue };
        if let (Ok(h), Ok(c), Ok(p)) = (h.trim().parse::<usize>(), c.trim().parse(), p.trim().parse()) {
            if h < 32 {
                own[h] = Own { chalice: c, preset: p };
            }
        }
    }
    own
}

fn format_state(own: &[Own; 32]) -> String {
    own.iter()
        .enumerate()
        .filter(|(_, o)| **o != UNSET)
        .map(|(h, o)| format!("{h}={},{}\n", o.chalice, o.preset))
        .collect()
}

pub(crate) fn owner(chalice: u32) -> Option<u8> {
    CONFIG.get()?.chalices.iter().find(|(c, _)| *c == chalice).map(|(_, h)| *h)
}

/// Should `chalice` appear in `hero`'s vessel list?
fn visible(chalice: u32, hero: u8) -> bool {
    if CONFIG
        .get()
        .is_some_and(|c| c.hidden.iter().any(|(id, h)| *id == chalice && *h == hero))
    {
        return false;
    }
    match owner(chalice) {
        Some(h) => h == hero,
        // A custom hero sees only its own and universal chalices.
        None => hero <= 10 || chalice >= FIRST_UNIVERSAL_CHALICE,
    }
}

/// Hero record node for `hero` in the map at `obj+0x20`, or None.
unsafe fn hero_node(obj: usize, hero: u8) -> Option<usize> {
    let head = *((obj + 0x20) as *const usize);
    let mut x = *((head + 8) as *const usize);
    let mut found = head;
    while *((x + 0x19) as *const u8) == 0 {
        if *((x + 0x20) as *const u8) < hero {
            x = *((x + 0x10) as *const usize);
        } else {
            found = x;
            x = *(x as *const usize);
        }
    }
    (found != head && *((found + 0x20) as *const u8) == hero).then_some(found)
}

unsafe fn save_state(own: &[Own; 32]) {
    if let Some(cfg) = CONFIG.get() {
        if let Err(e) = std::fs::write(&cfg.state_path, format_state(own)) {
            log(&format!("relics: cannot write {}: {e}", cfg.state_path.display()));
        }
    }
}

/// A vanilla donor must not wear a custom hero's chalice (e.g. a save made
/// before the split): hand it over to its owner, give the donor its default.
unsafe fn fix_donor(node: usize, donor: u8, own: &mut [Own; 32]) -> bool {
    let chalice = *((node + 0x2c) as *const i32);
    let Some(h) = owner(chalice as u32) else { return false };
    if own[h as usize].chalice == -1 {
        own[h as usize].chalice = chalice;
    }
    let default = DEFAULT_CHALICE.get().map_or(-1, |f| f(donor));
    *((node + 0x2c) as *mut i32) = default;
    log(&format!("relics: donor {donor} wore chalice {chalice} of hero {h}; donor -> {default}"));
    true
}

/// First own chalice of a custom hero, used until it picks one.
fn default_own(hero: u8) -> i32 {
    CONFIG.get().and_then(|c| c.chalices.iter().filter(|(_, h)| *h == hero).map(|(c, _)| *c as i32).min()).unwrap_or(-1)
}

/// Run the original with the heroId remapped and, at the outermost level,
/// the donor record's chalice/preset swapped for the custom hero's own.
unsafe fn call(i: usize, a: [usize; 4]) -> usize {
    let d = DETOURS[i].get().unwrap();
    let t = &TARGETS[i];
    let slot = if t.arg == Arg::Rdx { 1 } else { 2 };
    let hero = (a[slot] & 0xff) as u8;
    let cfg = CONFIG.get().unwrap();
    let donor = cfg.alias.get(hero as usize).copied().unwrap_or(0);
    let outer = DEPTH.with(|c| {
        c.set(c.get() + 1);
        c.get() == 1
    });

    let mut args = a;
    if donor != 0 {
        args[slot] = (a[slot] & !0xff) | donor as usize;
    }
    let ret = if !outer {
        d.call(args[0], args[1], args[2], args[3])
    } else {
        let mut own = OWN.lock().unwrap_or_else(|e| e.into_inner());
        let node = hero_node(a[0], if donor != 0 { donor } else { hero });
        let mut dirty = false;
        if let Some(node) = node {
            let donor_id = if donor != 0 { donor } else { hero };
            if cfg.alias.contains(&donor_id) {
                dirty |= fix_donor(node, donor_id, &mut own);
            }
        }
        match (donor, node) {
            (0, _) | (_, None) => {
                if dirty {
                    save_state(&own);
                }
                drop(own);
                d.call(args[0], args[1], args[2], args[3])
            }
            (_, Some(node)) => {
                let pc = (node + 0x2c) as *mut i32;
                let pp = (node + 0x29) as *mut u8;
                let saved = (*pc, *pp);
                let mut mine = own[hero as usize];
                if mine.chalice == -1 {
                    mine.chalice = default_own(hero);
                }
                if mine.chalice != -1 {
                    *pc = mine.chalice;
                }
                *pp = mine.preset;
                let r = d.call(args[0], args[1], args[2], args[3]);
                let now = Own { chalice: *pc, preset: *pp };
                *pc = saved.0;
                *pp = saved.1;
                if now != own[hero as usize] {
                    own[hero as usize] = now;
                    dirty = true;
                }
                if dirty {
                    save_state(&own);
                }
                r
            }
        }
    };
    DEPTH.with(|c| c.set(c.get() - 1));

    if i == LIST {
        filter_list(a[1], hero);
    }
    ret
}

/// Drop chalices `hero` must not see from the `std::vector<u32>` at `vec`
/// (+0x08 begin, +0x10 end).
unsafe fn filter_list(vec: usize, hero: u8) {
    let begin = *((vec + 8) as *const *mut u32);
    let end = *((vec + 0x10) as *const *mut u32);
    if begin.is_null() || end < begin {
        return;
    }
    let ids = std::slice::from_raw_parts_mut(begin, end.offset_from(begin) as usize);
    let mut n = 0;
    for k in 0..ids.len() {
        if visible(ids[k], hero) {
            ids[n] = ids[k];
            n += 1;
        }
    }
    *((vec + 0x10) as *mut *mut u32) = begin.add(n);
}

macro_rules! hook_fn {
    ($name:ident, $i:expr) => {
        unsafe extern "C" fn $name(a0: usize, a1: usize, a2: usize, a3: usize) -> usize {
            call($i, [a0, a1, a2, a3])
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

/// The package folder: parent of `natives/` holding this DLL.
fn package_dir() -> Option<PathBuf> {
    unsafe {
        let mut module = std::ptr::null_mut();
        let flags = GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT;
        if GetModuleHandleExW(flags, package_dir as *const u16, &mut module) == 0 {
            return None;
        }
        let mut buf = [0u16; 1024];
        let n = GetModuleFileNameW(module, buf.as_mut_ptr(), buf.len() as u32) as usize;
        let dll = PathBuf::from(String::from_utf16_lossy(&buf[..n]));
        Some(dll.parent()?.parent()?.to_path_buf())
    }
}

/// Install the relic hooks. Called from `install()` (not from a hook).
pub unsafe fn install(base: usize) {
    let Some(dir) = package_dir() else { return log("relics: plugin path unknown") };
    let path = if dir.join("characters").is_dir() {
        // ME3 maps reads under the game directory to the active resource package.
        let Ok(game_exe) = std::env::current_exe() else {
            return log("relics: game path unknown");
        };
        game_exe.with_file_name("hero_relics.txt")
    } else {
        dir.join("hero_relics.txt")
    };
    let Ok(text) = std::fs::read_to_string(&path) else {
        return log(&format!("relics: no {} (no relic hooks)", path.display()));
    };
    if text.lines().any(|line| line.trim() == "battle-record=11") {
        crate::battle_record::install(base);
    }
    let (alias, chalices, hidden) = parse(&text);
    if alias.iter().all(|&d| d == 0) {
        return log("relics: hero_relics.txt has no aliases");
    }
    // The co-op launcher supplies a separate path; keep the offline default.
    let state_path = std::env::var_os("NR_HERO_RELICS_STATE")
        .map(PathBuf::from)
        .filter(|path| path.is_absolute())
        .unwrap_or_else(|| {
            std::env::var_os("APPDATA")
                .map(|a| PathBuf::from(a).join("Nightreign"))
                .filter(|d| d.is_dir())
                .unwrap_or(dir)
                .join("hero_relics.state")
        });
    *OWN.lock().unwrap() = parse_state(&std::fs::read_to_string(&state_path).unwrap_or_default());

    // Check every target first: hook all or nothing (a partial alias would
    // mix the donor's and the missing record and crash anyway).
    for t in &TARGETS {
        let actual = std::slice::from_raw_parts((base + t.rva) as *const u8, t.prologue.len());
        if actual != t.prologue {
            return log(&format!("relics: not installed, unexpected bytes at 0x{:x} ({}): {actual:02x?}", t.rva, t.what));
        }
    }
    let dc = std::slice::from_raw_parts((base + RVA_DEFAULT_CHALICE) as *const u8, DEFAULT_CHALICE_PROLOGUE.len());
    if dc == DEFAULT_CHALICE_PROLOGUE {
        let _ = DEFAULT_CHALICE.set(std::mem::transmute::<usize, DefaultChaliceFn>(base + RVA_DEFAULT_CHALICE));
    } else {
        log("relics: default-chalice function not found; donor reset disabled");
    }
    let pairs: Vec<String> = alias.iter().enumerate().filter(|(_, &d)| d != 0).map(|(h, d)| format!("{h}->{d}")).collect();
    let own: Vec<String> = chalices.iter().map(|(c, h)| format!("{c}:{h}")).collect();
    let hidden_log: Vec<String> = hidden.iter().map(|(c, h)| format!("{c}:{h}")).collect();
    let _ = CONFIG.set(Config { alias, chalices, hidden, state_path });

    for (i, t) in TARGETS.iter().enumerate() {
        let target = std::mem::transmute::<usize, Fn4>(base + t.rva);
        match GenericDetour::new(target, HOOKS[i]).and_then(|d| d.enable().map(|_| d)) {
            Ok(d) => {
                let _ = DETOURS[i].set(d);
            }
            Err(e) => return log(&format!("relics: detour 0x{:x} ({}) failed: {e:?}", t.rva, t.what)),
        }
    }
    let ea = std::slice::from_raw_parts((base + RVA_EFFECT_ALLOWED) as *const u8, EFFECT_ALLOWED_PROLOGUE.len());
    if ea != EFFECT_ALLOWED_PROLOGUE {
        log(&format!("relics: effect-allowed check not hooked, unexpected bytes {ea:02x?}"));
    } else {
        let target = std::mem::transmute::<usize, EffectAllowedFn>(base + RVA_EFFECT_ALLOWED);
        match GenericDetour::new(target, effect_allowed_hook as EffectAllowedFn).and_then(|d| d.enable().map(|_| d)) {
            Ok(d) => {
                let _ = EFFECT_ALLOWED.set(d);
            }
            Err(e) => log(&format!("relics: effect-allowed detour failed: {e:?}")),
        }
    }
    log(&format!(
        "relics: hooks installed, aliases {}, own chalices {}, hidden {}",
        pairs.join(", "),
        own.join(", "),
        hidden_log.join(", ")
    ));
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_aliases_and_chalices() {
        let (m, c, h) = parse(
            "# comment\n11=2\n12 = 1 # x\n5=3\n13=11\nchalice 2007=11\nchalice 9=4\nhide 19000=11\nhide 19001=2\nbad\n",
        );
        assert_eq!(m[11], 2);
        assert_eq!(m[12], 1);
        assert_eq!(m[5], 0, "vanilla heroes are never aliased");
        assert_eq!(m[13], 0, "donor must be vanilla");
        assert_eq!(c, vec![(2007, 11)], "chalice owner must be a custom hero");
        assert_eq!(h, vec![(19000, 11)], "hide directives apply only to custom heroes");
    }

    #[test]
    fn state_roundtrip() {
        let mut own = [UNSET; 32];
        own[11] = Own { chalice: 2007, preset: 0xff };
        assert_eq!(parse_state(&format_state(&own))[11].chalice, 2007);
        assert!(parse_state("junk\n12=x,1\n")[12] == UNSET);
    }

    #[test]
    fn custom_hero_allow_bits() {
        let guardian_only: u16 = 1 << 1;
        let cuervo_only: u16 = 1 << 10;
        assert!(!effect_allowed(guardian_only, 11), "Guardian effect is grey for Cuervo");
        assert!(effect_allowed(cuervo_only, 11));
        assert!(!effect_allowed(cuervo_only, 2), "Cuervo effect does not apply to Guardian");
        assert!(!effect_allowed(cuervo_only, 12));
        assert!(effect_allowed(0x3ff, 11), "generic effects stay active");
    }

    #[test]
    fn list_visibility() {
        let _ = CONFIG.set(Config {
            alias: [0; 32],
            chalices: vec![(2007, 11)],
            hidden: vec![(19000, 11)],
            state_path: PathBuf::new(),
        });
        assert!(visible(2007, 11) && !visible(2007, 2), "own chalice only for its hero");
        assert!(visible(2000, 2) && !visible(2000, 11), "donor chalices hidden from the custom hero");
        assert!(visible(19001, 11) && visible(19001, 2), "universal chalices for everyone");
        assert!(!visible(19000, 11) && visible(19000, 2), "configured universal chalice hidden from its owner");
    }
}
