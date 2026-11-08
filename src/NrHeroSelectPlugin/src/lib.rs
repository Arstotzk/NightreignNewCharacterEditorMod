//! Nightreign hero-select runtime carrier.
//!
//! The game rejects selecting a custom hero with `CharaInitParam.heroId > 10`.
//! This plugin keeps the 11th (custom) menu row, but makes it resolve to the
//! vanilla carrier hero (Wylder, heroId 1) and swaps the carrier's param rows
//! with the custom hero's rows while that menu row is selected. The original
//! Wylder row remains intact and is restored when it is selected.
//!
//! This is a runtime workaround for the current game version. RVAs are for
//! Nightreign 1.03.3 and must be re-checked after game updates.

use std::fs::OpenOptions;
use std::io::Write;
use std::ptr::{copy_nonoverlapping, read, write};
use std::sync::atomic::{AtomicI32, Ordering};
use std::sync::{Mutex, OnceLock};
use std::time::{SystemTime, UNIX_EPOCH};

use retour::GenericDetour;
use windows_sys::Win32::System::LibraryLoader::GetModuleHandleA;

const MODULE_NAME: &[u8] = b"nightreign.exe\0";

// RVAs in nightreign.exe 1.03.3
const RVA_GET_PARAM: usize = 0x0e9e680;
const RVA_HERO_MENU_ENTRY: usize = 0x0e77ae0;
const RVA_HERO_SELECT_UPDATE: usize = 0x09d8190;
const RVA_PARAM_MANAGER_GLOBAL: usize = 0x3c28880;

// Param type IDs from the game's param-name table.
const PARAM_CHARA_INIT: u32 = 0x18;
const PARAM_HERO_STATUS: u32 = 0x19;
const PARAM_HERO_MENU: u32 = 0xd1;
const PARAM_HERO: u32 = 0xda;

// IDs for the current Cuervo pack (slot 11) and its vanilla carrier (Wylder).
const HERO_MENU_ROW: i32 = 2010;
const CARRIER_HERO: i32 = 1;
const CUSTOM_HERO: i32 = 11;
const CARRIER_CHARA_INIT: i32 = 50000;
const CUSTOM_CHARA_INIT: i32 = 51000;
const CARRIER_CHARA_INIT_MENU: i32 = 30000;
const CUSTOM_CHARA_INIT_MENU: i32 = 31000;
const CARRIER_STATUS_BASE: i32 = 10000;
const CUSTOM_STATUS_BASE: i32 = 110000;

// Row layouts (paramdef sizes aligned to the game's table stride).
const HERO_PARAM_SIZE: usize = 0xb0;
const CHARA_INIT_SIZE: usize = 0x140;
const HERO_STATUS_SIZE: usize = 0x1c;

// Field offsets inside a row.
const HERO_PARAM_UNKNOWN_2: usize = 0x07;
const HERO_PARAM_UNLOCK_FLAG: usize = 0x13;
const HERO_PARAM_STATUS_ID: usize = 0x44;
const CHARA_INIT_HERO_ID: usize = 0xde;

static MODE: AtomicI32 = AtomicI32::new(0); // 0 = original carrier, 1 = custom swap
static LAST_IDX: AtomicI32 = AtomicI32::new(i32::MIN);
static STATE: Mutex<Option<State>> = Mutex::new(None);
static CUSTOM_UI_INDEX: OnceLock<i32> = OnceLock::new();
static ENTRY_DETOUR: OnceLock<GenericDetour<EntryFn>> = OnceLock::new();
static UPDATE_DETOUR: OnceLock<GenericDetour<UpdateFn>> = OnceLock::new();

type EntryFn = unsafe extern "C" fn(*mut u8, u32);
type UpdateFn = unsafe extern "C" fn(*mut u8, *mut u8, *mut u8, *mut u8);

struct State {
    hero_param_carrier: usize,
    hero_param_custom: usize,
    chara_carrier: usize,
    chara_custom: usize,
    chara_carrier_menu: usize,
    chara_custom_menu: usize,
    status_carrier: [usize; 4],
    status_custom: [usize; 4],
    orig_hero_param: Vec<u8>,
    orig_chara_carrier: Vec<u8>,
    orig_chara_carrier_menu: Vec<u8>,
    orig_status: Vec<Vec<u8>>,
    custom_index: i32,
}

unsafe extern "C" fn entry_hook(out: *mut u8, idx: u32) {
    let Some(detour) = ENTRY_DETOUR.get() else { return };
    detour.call(out, idx);

    // Patch the runtime HeroMenuParam row used by the 11th row: resolve it as
    // the vanilla carrier (heroId 1) while keeping the row's camera/pose/grades.
    let val = read(out as *const i32);
    if val == HERO_MENU_ROW {
        let entry = read((out as usize + 8) as *const usize);
        if entry != 0 {
            write((entry + 4) as *mut i32, CARRIER_CHARA_INIT);
            log(&format!("entry: idx={idx} charaInitParamId -> 50000"));
        }
        // Apply the carrier swap immediately so the detail panel builds with
        // the custom data. The update hook below restores it when another row
        // is selected.
        if let Some(base) = module_base() {
            set_mode(base, 1);
        }
    }
}

unsafe extern "C" fn update_hook(this: *mut u8, a: *mut u8, b: *mut u8, c: *mut u8) {
    let Some(base) = module_base() else { return };
    let idx = read((this as usize + 0xebc) as *const i32);
    if LAST_IDX.swap(idx, Ordering::Relaxed) != idx {
        log(&format!("update: this={this:p} idx={idx}"));
    }
    let custom_index = custom_ui_index();
    let mode = if idx == custom_index { 1 } else { 0 };
    set_mode(base, mode);
    if let Some(detour) = UPDATE_DETOUR.get() {
        detour.call(this, a, b, c);
    }
}

fn log(msg: &str) {
    let mut path = std::env::temp_dir();
    path.push("nr_hero_select_plugin.log");
    if let Ok(mut f) = OpenOptions::new().create(true).append(true).open(path) {
        let _ = writeln!(f, "[{}] {}", now_ms(), msg);
    }
}

fn now_ms() -> u128 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_millis())
        .unwrap_or(0)
}

/// UI index of the custom row. After the entry patch resolves it to heroId 1,
/// it is sorted right after Wylder (index 1). Override with
/// `%TEMP%\nr_hero_select_plugin.cfg` containing `custom_index=<n>` if the
/// UI order changes.
fn custom_ui_index() -> i32 {
    *CUSTOM_UI_INDEX.get_or_init(|| {
        let mut path = std::env::temp_dir();
        path.push("nr_hero_select_plugin.cfg");
        if let Ok(text) = std::fs::read_to_string(path) {
            for line in text.lines() {
                if let Some(value) = line.trim().strip_prefix("custom_index=") {
                    if let Ok(n) = value.trim().parse::<i32>() {
                        return n;
                    }
                }
            }
        }
        1
    })
}

unsafe fn module_base() -> Option<usize> {
    let h = GetModuleHandleA(MODULE_NAME.as_ptr());
    if h.is_null() {
        None
    } else {
        Some(h as usize)
    }
}

type GetParamFn = unsafe extern "C" fn(*mut u8, u32, u32) -> *mut u8;

unsafe fn param_manager(base: usize) -> Option<*mut u8> {
    let slot = (base + RVA_PARAM_MANAGER_GLOBAL) as *const *mut u8;
    let mgr = read(slot);
    if mgr.is_null() {
        None
    } else {
        Some(mgr)
    }
}

unsafe fn get_param(base: usize, mgr: *mut u8, id: u32) -> *mut u8 {
    let f: GetParamFn = std::mem::transmute(base + RVA_GET_PARAM);
    f(mgr, id, 0)
}

unsafe fn table_desc(base: usize, mgr: *mut u8, id: u32) -> Option<(usize, usize, u16)> {
    let p = get_param(base, mgr, id);
    if p.is_null() {
        return None;
    }
    let a = read((p as usize + 0x80) as *const usize);
    if a == 0 {
        return None;
    }
    let b = read((a + 0x80) as *const usize);
    if b == 0 {
        return None;
    }
    let count = read((b + 0x0a) as *const u16);
    Some((p as usize, b, count))
}

unsafe fn find_row(base: usize, mgr: *mut u8, param_id: u32, row_id: i32) -> Option<usize> {
    let (_p, b, count) = table_desc(base, mgr, param_id)?;
    for i in 0..count as usize {
        let entry = b + 0x40 + i * 0x18;
        let id = read(entry as *const i32);
        if id == row_id {
            let off = read((entry + 8) as *const i32);
            return Some((b as isize + off as isize) as usize);
        }
    }
    None
}

unsafe fn find_menu_index(base: usize, mgr: *mut u8, row_id: i32) -> Option<i32> {
    let (_p, b, count) = table_desc(base, mgr, PARAM_HERO_MENU)?;
    for i in 0..count as usize {
        let entry = b + 0x40 + i * 0x18;
        let id = read(entry as *const i32);
        if id == row_id {
            return Some(i as i32);
        }
    }
    None
}

unsafe fn copy_row(dst: usize, src: usize, len: usize) {
    copy_nonoverlapping(src as *const u8, dst as *mut u8, len);
}

unsafe fn snapshot(src: usize, len: usize) -> Vec<u8> {
    let mut v = vec![0u8; len];
    copy_nonoverlapping(src as *const u8, v.as_mut_ptr(), len);
    v
}

unsafe fn restore(dst: usize, data: &[u8]) {
    copy_nonoverlapping(data.as_ptr(), dst as *mut u8, data.len());
}

unsafe fn init_state(base: usize) -> bool {
    let Some(mgr) = param_manager(base) else {
        log("init: param manager is null");
        return false;
    };
    log(&format!("init: param manager {mgr:p}"));
    let Some(hero_param_carrier) = find_row(base, mgr, PARAM_HERO, CARRIER_HERO) else {
        log("init: HeroParam carrier row not found");
        return false;
    };
    let Some(hero_param_custom) = find_row(base, mgr, PARAM_HERO, CUSTOM_HERO) else {
        log("init: HeroParam custom row not found");
        return false;
    };
    let Some(chara_carrier) = find_row(base, mgr, PARAM_CHARA_INIT, CARRIER_CHARA_INIT) else {
        log("init: CharaInit carrier row not found");
        return false;
    };
    let Some(chara_custom) = find_row(base, mgr, PARAM_CHARA_INIT, CUSTOM_CHARA_INIT) else {
        log("init: CharaInit custom row not found");
        return false;
    };
    let Some(chara_carrier_menu) = find_row(base, mgr, PARAM_CHARA_INIT, CARRIER_CHARA_INIT_MENU) else {
        log("init: CharaInit menu carrier row not found");
        return false;
    };
    let Some(chara_custom_menu) = find_row(base, mgr, PARAM_CHARA_INIT, CUSTOM_CHARA_INIT_MENU) else {
        log("init: CharaInit menu custom row not found");
        return false;
    };
    let Some(custom_index) = find_menu_index(base, mgr, HERO_MENU_ROW) else {
        log("init: HeroMenuParam custom row not found");
        return false;
    };

    let mut status_carrier = [0usize; 4];
    let mut status_custom = [0usize; 4];
    for i in 0..4 {
        let Some(c) = find_row(base, mgr, PARAM_HERO_STATUS, CARRIER_STATUS_BASE + i as i32) else {
            log("init: HeroStatus carrier row not found");
            return false;
        };
        let Some(s) = find_row(base, mgr, PARAM_HERO_STATUS, CUSTOM_STATUS_BASE + i as i32) else {
            log("init: HeroStatus custom row not found");
            return false;
        };
        status_carrier[i] = c;
        status_custom[i] = s;
    }

    let mut orig_status = Vec::with_capacity(4);
    for &addr in &status_carrier {
        orig_status.push(snapshot(addr, HERO_STATUS_SIZE));
    }

    let state = State {
        hero_param_carrier,
        hero_param_custom,
        chara_carrier,
        chara_custom,
        chara_carrier_menu,
        chara_custom_menu,
        status_carrier,
        status_custom,
        orig_hero_param: snapshot(hero_param_carrier, HERO_PARAM_SIZE),
        orig_chara_carrier: snapshot(chara_carrier, CHARA_INIT_SIZE),
        orig_chara_carrier_menu: snapshot(chara_carrier_menu, CHARA_INIT_SIZE),
        orig_status,
        custom_index,
    };

    log(&format!(
        "init: hero_param {:x}/{:x}, chara {:x}/{:x}, menu_index {}",
        state.hero_param_carrier,
        state.hero_param_custom,
        state.chara_carrier,
        state.chara_custom,
        state.custom_index
    ));

    *STATE.lock().unwrap() = Some(state);
    true
}

unsafe fn apply_custom(state: &State) {
    copy_row(state.hero_param_carrier, state.hero_param_custom, HERO_PARAM_SIZE);
    write((state.hero_param_carrier + HERO_PARAM_UNKNOWN_2) as *mut i32, 1);
    write((state.hero_param_carrier + HERO_PARAM_UNLOCK_FLAG) as *mut i32, 0);
    write((state.hero_param_carrier + HERO_PARAM_STATUS_ID) as *mut i32, 10000);

    copy_row(state.chara_carrier, state.chara_custom, CHARA_INIT_SIZE);
    write((state.chara_carrier + CHARA_INIT_HERO_ID) as *mut u8, 1);

    copy_row(state.chara_carrier_menu, state.chara_custom_menu, CHARA_INIT_SIZE);
    write((state.chara_carrier_menu + CHARA_INIT_HERO_ID) as *mut u8, 1);

    for i in 0..4 {
        copy_row(state.status_carrier[i], state.status_custom[i], HERO_STATUS_SIZE);
    }
}

unsafe fn restore_original(state: &State) {
    restore(state.hero_param_carrier, &state.orig_hero_param);
    restore(state.chara_carrier, &state.orig_chara_carrier);
    restore(state.chara_carrier_menu, &state.orig_chara_carrier_menu);
    for i in 0..4 {
        restore(state.status_carrier[i], &state.orig_status[i]);
    }
}

unsafe fn set_mode(base: usize, mode: i32) {
    if MODE.load(Ordering::Relaxed) == mode {
        return;
    }
    if STATE.lock().unwrap().is_none() {
        if !init_state(base) {
            return;
        }
    }
    let guard = STATE.lock().unwrap();
    let Some(state) = guard.as_ref() else { return };
    if mode == 1 {
        apply_custom(state);
        log("mode -> custom swap");
    } else {
        restore_original(state);
        log("mode -> original");
    }
    MODE.store(mode, Ordering::Relaxed);
}

unsafe fn install(base: usize) -> Result<(), String> {
    let entry_target: EntryFn = std::mem::transmute(base + RVA_HERO_MENU_ENTRY);
    let entry = GenericDetour::new(entry_target, entry_hook as EntryFn)
        .map_err(|e| format!("entry hook init: {e:?}"))?;
    entry
        .enable()
        .map_err(|e| format!("entry hook enable: {e:?}"))?;
    let _ = ENTRY_DETOUR.set(entry);

    let update_target: UpdateFn = std::mem::transmute(base + RVA_HERO_SELECT_UPDATE);
    let update = GenericDetour::new(update_target, update_hook as UpdateFn)
        .map_err(|e| format!("update hook init: {e:?}"))?;
    update
        .enable()
        .map_err(|e| format!("update hook enable: {e:?}"))?;
    let _ = UPDATE_DETOUR.set(update);

    Ok(())
}

#[no_mangle]
pub extern "C" fn me3_init() -> bool {
    unsafe {
        let Some(base) = module_base() else {
            log("me3_init: nightreign.exe not found");
            return false;
        };
        log(&format!("me3_init: base {base:x}"));
        log(&format!("me3_init: custom UI index = {}", custom_ui_index()));
        match install(base) {
            Ok(()) => {
                log("hooks installed");
                true
            }
            Err(e) => {
                log(&format!("install failed: {e}"));
                false
            }
        }
    }
}
