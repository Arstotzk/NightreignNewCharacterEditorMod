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
//!
//! Test switches can be set in `%TEMP%\nr_hero_select_plugin.cfg`:
//!
//! ```ini
//! custom_index=1
//! test_clear_perks=1
//! test_override_armor=1
//! test_override_weapon=1
//! test_patch_entry=1
//! test_swap_status=1
//! blank_text_id=0
//! armor_helm=5006000
//! armor_armer=5006100
//! armor_gaunt=5006200
//! armor_leg=5006300
//! weapon_right_1=33750000
//! ```

use std::alloc::{alloc_zeroed, Layout};
use std::fs::OpenOptions;
use std::io::Write;
use std::path::{Path, PathBuf};
use std::ptr::{copy_nonoverlapping, read, write};
use std::sync::atomic::{AtomicI32, AtomicU8, AtomicUsize, Ordering};
use std::sync::{Mutex, OnceLock};
use std::time::{SystemTime, UNIX_EPOCH};

use retour::GenericDetour;
use windows_sys::Win32::System::LibraryLoader::{
    GetModuleFileNameA, GetModuleHandleA, GetModuleHandleExA, GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,
    GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
};
use windows_sys::Win32::System::Memory::{VirtualProtect, PAGE_EXECUTE_READWRITE};

const MODULE_NAME: &[u8] = b"nightreign.exe\0";

// RVAs in nightreign.exe 1.03.3
const RVA_GET_PARAM: usize = 0x0e9e680;
const RVA_HERO_MENU_ENTRY: usize = 0x0e77ae0;
const RVA_HERO_SELECT_UPDATE: usize = 0x09d8190;
const RVA_PARAM_MANAGER_GLOBAL: usize = 0x3c28880;

// Character-slot manager (10-slot array: flags at +8, 0x2e0-byte entries at +0x18).
const RVA_SLOT_GET: usize = 0x20e780;
const RVA_SLOT_FLAG_GET: usize = 0x20e860;
const RVA_SLOT_FLAG_CLEAR: usize = 0x20ed90;
const RVA_SLOT_FLAG_SET: usize = 0x20edb0;
const RVA_SLOT_INIT: usize = 0x20edd0;
// `cmp ebx, 9` in the character-load path; immediate is at +2.
const RVA_SLOT_SELECT_LIMIT: usize = 0x6b1609;
const SLOT_ENTRY_SIZE: usize = 0x2e0;
const EXTRA_SLOT_INDEX: u32 = 10;

// Save manager (BND4) path. Slots 0..9 are the character records; the BND4
// layer stores them at logical index `slot + 7`. Slot 10 must never reach the
// real BND4 (index 17 is the slot mask record), so the plugin diverts it to a
// side file.
const RVA_SAVE_READ_CHAR_BUFFER: usize = 0xfa0610;
const RVA_SAVE_WRITE_ENTRY: usize = 0xfa0da0;
const RVA_SAVE_MANAGER_RESET: usize = 0xfa1370;
// `char save_character_slot(uint slot)`; slot -1 means "current slot".
const RVA_SAVE_CHARACTER_SLOT: usize = 0x6b20e0;
// `cmp esi, 9` inside save_character_slot; immediate is at +2.
const RVA_SAVE_CHAR_SLOT_LIMIT: usize = 0x6b211d;
// Save manager field holding the slot currently selected in the BND4 reader.
const SAVE_MGR_SLOT_OFFSET: usize = 0x20;
const CHAR_BUFFER_SIZE: usize = 0x100000;

// Param type IDs from the game's param-name table.
const PARAM_CHARA_INIT: u32 = 0x18;
const PARAM_HERO_STATUS: u32 = 0x19;
const PARAM_HERO_MENU: u32 = 0xd1;
const PARAM_HERO: u32 = 0xda;

// IDs for the current Cuervo pack (slot 11). The carrier IDs are configurable
// (default: Executor, hero 8).
const HERO_MENU_ROW: i32 = 2010;
const CUSTOM_HERO: i32 = 11;
const CUSTOM_CHARA_INIT: i32 = 51000;
const CUSTOM_CHARA_INIT_MENU: i32 = 31000;
const CUSTOM_STATUS_BASE: i32 = 110000;

// Row layouts (paramdef sizes aligned to the game's table stride).
const HERO_PARAM_SIZE: usize = 0xb0;
const CHARA_INIT_SIZE: usize = 0x140;
const HERO_STATUS_SIZE: usize = 0x1c;

// Field offsets inside a HeroParam row (verified against NR HeroParam.xml and
// the vanilla param binary; the 40-byte midPadding is included).
const HERO_PARAM_UNKNOWN_2: usize = 0x008;
const HERO_PARAM_PROPER_PORTRAIT: usize = 0x00c;
const HERO_PARAM_SIMPLE_PORTRAIT: usize = 0x010;
const HERO_PARAM_UNLOCK_FLAG: usize = 0x014;
const HERO_PARAM_NAME: usize = 0x018;
const HERO_PARAM_SKILL_TITLE: usize = 0x01c;
const HERO_PARAM_SKILL_SUMMARY: usize = 0x020;
const HERO_PARAM_SKILL_ICON: usize = 0x024;
const HERO_PARAM_ULT_TITLE: usize = 0x028;
const HERO_PARAM_ULT_SUMMARY: usize = 0x02c;
const HERO_PARAM_ULT_ICON: usize = 0x030;
const HERO_PARAM_BACKGROUND: usize = 0x034;
const HERO_PARAM_STATUS_ID: usize = 0x06c;
const HERO_PARAM_PASSIVE_TITLE: usize = 0x07c;
const HERO_PARAM_PASSIVE_SUMMARY: usize = 0x080;
const HERO_PARAM_PASSIVE_ICON: usize = 0x084;
const HERO_PARAM_HUD_ICON: usize = 0x088;
const HERO_PARAM_SKILL_DESCRIPTION: usize = 0x08c;
const HERO_PARAM_ULT_DESCRIPTION: usize = 0x090;
const HERO_PARAM_PASSIVE_DESCRIPTION: usize = 0x094;

// Field offsets inside a CharaInitParam row.
const CHARA_INIT_WEP_RIGHT_1: usize = 0x04;
const CHARA_INIT_WEP_RIGHT_2: usize = 0x08;
const CHARA_INIT_WEP_LEFT_1: usize = 0x0c;
const CHARA_INIT_WEP_LEFT_2: usize = 0x10;
const CHARA_INIT_WEP_RIGHT_3: usize = 0x14;
const CHARA_INIT_WEP_LEFT_3: usize = 0x18;
const CHARA_INIT_HELM: usize = 0x1c;
const CHARA_INIT_ARMER: usize = 0x20;
const CHARA_INIT_GAUNT: usize = 0x24;
const CHARA_INIT_LEG: usize = 0x28;
const CHARA_INIT_SKILL_WEAPON: usize = 0x4c;
const CHARA_INIT_ULT_WEAPON: usize = 0x50;
const CHARA_INIT_HERO_ID: usize = 0xde;

// HeroSelectDialog fields discovered with Frida.
const DIALOG_INDEX: usize = 0xebc;
const DIALOG_NAME_ID: usize = 0x1e04;

static MODE: AtomicI32 = AtomicI32::new(0); // 0 = original carrier, 1 = custom swap
static LAST_IDX: AtomicI32 = AtomicI32::new(i32::MIN);
static LAST_THIS: AtomicUsize = AtomicUsize::new(0);
static CUSTOM_SELECTED: AtomicI32 = AtomicI32::new(-1); // -1 unknown, 0 no, 1 yes
static MENU_ROW_COUNT: AtomicI32 = AtomicI32::new(0);
static STATE: Mutex<Option<State>> = Mutex::new(None);
static CONFIG: OnceLock<Config> = OnceLock::new();
static CONFIG_PATH: OnceLock<PathBuf> = OnceLock::new();

const DEFAULT_CONFIG: &str = "\
# Nightreign hero-select plugin test config.
# Edit this file and relaunch the game; values are read at startup.

# 1 = entry patch (current working mode): redirect HeroMenuParam 2010 to a
#     valid alternate Wylder row (`preview_chara_init`).
# 0 = variant B: keep charaInitParamId 51000 and set heroId=1. The game maps
#     51000 to hero index 10 (Undertaker), so the preview is invalid.
test_patch_entry=1

# Clear Wylder skill/ultimate/passive text and icon IDs on the carrier.
test_clear_perks=1

# Override equipment on the carrier rows (test only; an existing save may keep
# its own gear).
test_override_armor=1
test_override_weapon=1

# Copy HeroStatusParam 110000..110003 -> 10000..10003.
test_swap_status=1

# Value used for cleared text/icon fields (0 = blank).
blank_text_id=0

# Fallback UI index; normally the plugin detects the HeroMenuParam row itself.
custom_index=1

# Carrier hero: 8 = Executor (model). The custom row resolves as this hero.
carrier_hero=8
carrier_hero_id=8
carrier_chara_init=50700
carrier_chara_init_menu=30700
carrier_status_base=80000
preview_chara_init=50700

# Icon: Guardian's portraits (hero 2).
icon_proper=41010
icon_simple=41610

# Executor armor + Scholar weapon (CharaInitParam 50800).
armor_helm=5007000
armor_armer=5007100
armor_gaunt=5007200
armor_leg=5007300
weapon_right_1=5750000

# Empty skills: set characterSkillWeapon/ultimateArtWeapon to -1.
disable_skills=1
clear_descriptions=1

# Extend the save manager with a side-file slot 10 (11th hero). The plugin
# never touches USERDATA_10; the 1 MiB character buffer is stored in this file.
# Empty = nr_hero_slot10.sav next to the DLL.
slot10_file=
# On the very first load (no side file yet) copy this character slot's buffer
# so the hub can start; later that copy is saved into the side file.
slot10_seed_slot=0

# 1 = install HeroParam/CharaInit row-swap hooks (carrier trick).
# 0 = disable them (debug isolation).
enable_swap=1
# 0 = keep the hooks but never modify param rows (debug isolation).
swap_writes=1
enable_entry_hook=1
enable_update_hook=1
# 0 = pass-through only, 1 = also read dialog index, 2 = full logic.
update_level=2
";
static ENTRY_DETOUR: OnceLock<GenericDetour<EntryFn>> = OnceLock::new();
static UPDATE_DETOUR: OnceLock<GenericDetour<UpdateFn>> = OnceLock::new();
static SLOT_GET_DETOUR: OnceLock<GenericDetour<SlotGetFn>> = OnceLock::new();
static SLOT_FLAG_GET_DETOUR: OnceLock<GenericDetour<SlotFlagFn>> = OnceLock::new();
static SLOT_FLAG_CLEAR_DETOUR: OnceLock<GenericDetour<SlotFlagFn>> = OnceLock::new();
static SLOT_FLAG_SET_DETOUR: OnceLock<GenericDetour<SlotFlagFn>> = OnceLock::new();
static SLOT_INIT_DETOUR: OnceLock<GenericDetour<SlotInitFn>> = OnceLock::new();
static SLOT10_PTR: OnceLock<usize> = OnceLock::new();
static SLOT10_FLAG: AtomicU8 = AtomicU8::new(1);
static READ_CHAR_DETOUR: OnceLock<GenericDetour<ReadCharFn>> = OnceLock::new();
static WRITE_ENTRY_DETOUR: OnceLock<GenericDetour<WriteEntryFn>> = OnceLock::new();
static SAVE_CHAR_SLOT_DETOUR: OnceLock<GenericDetour<SaveCharSlotFn>> = OnceLock::new();
static SLOT10_FILE: OnceLock<PathBuf> = OnceLock::new();
// Cached module base. `GetModuleHandleA` takes the loader lock; calling it
// from a per-frame hook can deadlock while the game is loading assets.
static MODULE_BASE_CACHED: AtomicUsize = AtomicUsize::new(0);
// >0 while `save_character_slot` is running, so the write hook can tell the
// character-slot save (index 10 = the 11th hero) apart from the slot-mask save
// (which also uses index 10).
static IN_SAVE_CHAR_SLOT: AtomicI32 = AtomicI32::new(0);

type EntryFn = unsafe extern "C" fn(*mut u8, u32);
type UpdateFn = unsafe extern "C" fn(*mut u8, *mut u8, *mut u8, *mut u8);
type SlotGetFn = unsafe extern "C" fn(*mut u8, u32) -> *mut u8;
type SlotFlagFn = unsafe extern "C" fn(*mut u8, u32) -> u8;
type SlotInitFn = unsafe extern "C" fn(*mut u8, u32);
type ReadCharFn = unsafe extern "C" fn(*mut u8, *mut u8, usize) -> u8;
type WriteEntryFn = unsafe extern "C" fn(*mut u8, *mut u8, u32, u32) -> u8;
type SaveCharSlotFn = unsafe extern "C" fn(u32) -> u8;

#[derive(Clone)]
struct Config {
    custom_index: i32,
    test_clear_perks: bool,
    test_override_armor: bool,
    test_override_weapon: bool,
    test_patch_entry: bool,
    test_swap_status: bool,
    blank_text_id: i32,
    armor: [i32; 4], // helm, armer, gaunt, leg
    weapon_right_1: i32,
    preview_chara_init: i32,
    carrier_hero: i32,
    carrier_hero_id: i32,
    carrier_chara_init: i32,
    carrier_chara_init_menu: i32,
    carrier_status_base: i32,
    icon_proper: i32,
    icon_simple: i32,
    disable_skills: bool,
    clear_descriptions: bool,
    test_slot10: bool,
    slot10_file: Option<String>,
    slot10_seed_slot: i32,
    enable_swap: bool,
    swap_writes: bool,
    enable_entry_hook: bool,
    enable_update_hook: bool,
    update_level: i32,
}

impl Default for Config {
    fn default() -> Self {
        Self {
            custom_index: 1,
            test_clear_perks: true,
            test_override_armor: true,
            test_override_weapon: true,
            test_patch_entry: true,
            test_swap_status: true,
            blank_text_id: 0,
            // Executor's armor set (carrier hero 8) so the preview model
            // visibly belongs to the Executor.
            armor: [5007000, 5007100, 5007200, 5007300],
            // Scholar's weapon (CharaInitParam 50800).
            weapon_right_1: 5750000,
            // Executor's primary player row: valid model and background.
            preview_chara_init: 50700,
            carrier_hero: 8,
            carrier_hero_id: 8,
            carrier_chara_init: 50700,
            carrier_chara_init_menu: 30700,
            carrier_status_base: 80000,
            // Guardian's portraits (hero 2) for the grid icon.
            icon_proper: 41010,
            icon_simple: 41610,
            disable_skills: true,
            clear_descriptions: true,
            test_slot10: false,
            slot10_file: None,
            slot10_seed_slot: 0,
            enable_swap: true,
            swap_writes: true,
            enable_entry_hook: true,
            enable_update_hook: true,
            update_level: 3,
        }
    }
}

struct State {
    hero_param_carrier: usize,
    hero_param_custom: usize,
    chara_carrier: usize,
    chara_custom: usize,
    chara_carrier_menu: usize,
    chara_custom_menu: usize,
    chara_preview: Option<usize>,
    status_carrier: [usize; 4],
    status_custom: [usize; 4],
    orig_hero_param: Vec<u8>,
    orig_chara_carrier: Vec<u8>,
    orig_chara_carrier_menu: Vec<u8>,
    orig_chara_preview: Option<Vec<u8>>,
    orig_chara_custom_hero_id: [u8; 2],
    orig_status: Vec<Vec<u8>>,
    custom_index: i32,
}

unsafe fn slot10_ptr() -> *mut u8 {
    *SLOT10_PTR.get_or_init(|| {
        let layout = Layout::from_size_align(SLOT_ENTRY_SIZE, 0x10).unwrap();
        alloc_zeroed(layout) as usize
    }) as *mut u8
}

unsafe extern "C" fn slot_get_hook(mgr: *mut u8, idx: u32) -> *mut u8 {
    if idx == EXTRA_SLOT_INDEX {
        log("slot: get extra slot 10");
        return slot10_ptr();
    }
    match SLOT_GET_DETOUR.get() {
        Some(detour) => detour.call(mgr, idx),
        None => std::ptr::null_mut(),
    }
}

unsafe extern "C" fn slot_flag_get_hook(mgr: *mut u8, idx: u32) -> u8 {
    if idx == EXTRA_SLOT_INDEX {
        return SLOT10_FLAG.load(Ordering::Relaxed);
    }
    match SLOT_FLAG_GET_DETOUR.get() {
        Some(detour) => detour.call(mgr, idx),
        None => 0,
    }
}

unsafe extern "C" fn slot_flag_clear_hook(mgr: *mut u8, idx: u32) -> u8 {
    if idx == EXTRA_SLOT_INDEX {
        SLOT10_FLAG.store(0, Ordering::Relaxed);
        log("slot: clear extra slot 10");
        return 1;
    }
    match SLOT_FLAG_CLEAR_DETOUR.get() {
        Some(detour) => detour.call(mgr, idx),
        None => 0,
    }
}

unsafe extern "C" fn slot_flag_set_hook(mgr: *mut u8, idx: u32) -> u8 {
    if idx == EXTRA_SLOT_INDEX {
        SLOT10_FLAG.store(1, Ordering::Relaxed);
        log("slot: set extra slot 10");
        return 1;
    }
    match SLOT_FLAG_SET_DETOUR.get() {
        Some(detour) => detour.call(mgr, idx),
        None => 0,
    }
}

unsafe extern "C" fn slot_init_hook(mgr: *mut u8, idx: u32) {
    if idx == EXTRA_SLOT_INDEX {
        let ptr = slot10_ptr();
        std::ptr::write_bytes(ptr, 0, SLOT_ENTRY_SIZE);
        SLOT10_FLAG.store(1, Ordering::Relaxed);
        log("slot: init extra slot 10");
        return;
    }
    if let Some(detour) = SLOT_INIT_DETOUR.get() {
        detour.call(mgr, idx);
    }
}

/// Path of the 11th hero's side-file save. Defaults to `nr_hero_slot10.sav`
/// next to the DLL; `slot10_file` in the config overrides it.
fn slot10_file() -> PathBuf {
    SLOT10_FILE
        .get_or_init(|| {
            if let Some(path) = config().slot10_file.as_deref() {
                if !path.trim().is_empty() {
                    return PathBuf::from(path.trim());
                }
            }
            if let Some(dir) = unsafe { module_dir() } {
                return dir.join("nr_hero_slot10.sav");
            }
            std::env::temp_dir().join("nr_hero_slot10.sav")
        })
        .clone()
}

/// Copy the side-file into the game's 1 MiB character buffer.
/// Returns the number of bytes copied, or `None` if there is no usable file.
unsafe fn read_slot10_file(dst: *mut u8, size: usize) -> Option<usize> {
    if dst.is_null() {
        return None;
    }
    let data = std::fs::read(slot10_file()).ok()?;
    if data.is_empty() {
        return None;
    }
    let n = data.len().min(size);
    copy_nonoverlapping(data.as_ptr(), dst, n);
    if n < size {
        std::ptr::write_bytes(dst.add(n), 0, size - n);
    }
    Some(n)
}

/// Persist the game's 1 MiB character buffer to the side file (atomic rename).
fn write_slot10_file(src: *const u8, size: usize) -> std::io::Result<()> {
    if src.is_null() {
        return Err(std::io::Error::new(
            std::io::ErrorKind::InvalidInput,
            "null character buffer",
        ));
    }
    let data = unsafe { std::slice::from_raw_parts(src, size) };
    let path = slot10_file();
    if let Some(dir) = path.parent() {
        let _ = std::fs::create_dir_all(dir);
    }
    let tmp = path.with_extension("sav.tmp");
    std::fs::write(&tmp, data)?;
    std::fs::rename(&tmp, &path)?;
    Ok(())
}

unsafe fn reset_save_manager(mgr: *mut u8) {
    if let Some(base) = module_base() {
        let f: unsafe extern "C" fn(*mut u8) =
            std::mem::transmute(base + RVA_SAVE_MANAGER_RESET);
        f(mgr);
    }
}

/// `save_manager::read_character_buffer(mgr, buf, size)`: copies the selected
/// slot's 1 MiB record into `buf`. For slot 10 we serve the side file instead;
/// on the first run (no side file) the buffer is seeded from `slot10_seed_slot`.
unsafe extern "C" fn read_char_buffer_hook(mgr: *mut u8, buf: *mut u8, size: usize) -> u8 {
    let Some(detour) = READ_CHAR_DETOUR.get() else {
        return 0;
    };
    let slot = if mgr.is_null() {
        -1
    } else {
        read((mgr as usize + SAVE_MGR_SLOT_OFFSET) as *const i32)
    };
    // `0xfa0610` is also used by the save-file loader for record 10 (the
    // 393 KiB slot mask) and by other record sizes. Only the 1 MiB character
    // buffer is ours; everything else must go to the original.
    if slot != EXTRA_SLOT_INDEX as i32 || size < CHAR_BUFFER_SIZE || !config().test_slot10 {
        return detour.call(mgr, buf, size);
    }

    if let Some(n) = read_slot10_file(buf, size) {
        log(&format!(
            "slot10: loaded {n} bytes from {}",
            slot10_file().display()
        ));
        reset_save_manager(mgr);
        return 1;
    }

    // First load: seed the side file from a vanilla character slot so the hub
    // can start. The result is written back by the save hook.
    let seed = config().slot10_seed_slot.clamp(0, 9) as i32;
    log(&format!(
        "slot10: no side file, seeding from slot {seed}"
    ));
    write((mgr as usize + SAVE_MGR_SLOT_OFFSET) as *mut i32, seed);
    let result = detour.call(mgr, buf, size);
    write(
        (mgr as usize + SAVE_MGR_SLOT_OFFSET) as *mut i32,
        EXTRA_SLOT_INDEX as i32,
    );
    log(&format!("slot10: seeded buffer result={result}"));
    result
}

/// `save_manager::write_entry(mgr, buf, index, unk)`. The character-slot save
/// of slot 10 is diverted to the side file so the real `USERDATA_10` mask is
/// never overwritten.
unsafe extern "C" fn write_entry_hook(mgr: *mut u8, buf: *mut u8, idx: u32, unk: u32) -> u8 {
    let Some(detour) = WRITE_ENTRY_DETOUR.get() else {
        return 0;
    };
    if idx == EXTRA_SLOT_INDEX
        && IN_SAVE_CHAR_SLOT.load(Ordering::Relaxed) > 0
        && config().test_slot10
    {
        match write_slot10_file(buf, CHAR_BUFFER_SIZE) {
            Ok(()) => {
                log(&format!(
                    "slot10: saved buffer to {}",
                    slot10_file().display()
                ));
                return 1;
            }
            Err(e) => {
                log(&format!("slot10: side-file save failed: {e}"));
                return 0;
            }
        }
    }
    detour.call(mgr, buf, idx, unk)
}

/// Marks the character-slot save so nested `write_entry` calls can be routed.
unsafe extern "C" fn save_char_slot_hook(slot: u32) -> u8 {
    let Some(detour) = SAVE_CHAR_SLOT_DETOUR.get() else {
        return 0;
    };
    IN_SAVE_CHAR_SLOT.fetch_add(1, Ordering::Relaxed);
    let result = detour.call(slot);
    IN_SAVE_CHAR_SLOT.fetch_sub(1, Ordering::Relaxed);
    result
}

unsafe fn patch_code_u8(addr: usize, value: u8, label: &str) {
    let mut old = 0u32;
    let ok = VirtualProtect(
        addr as *const core::ffi::c_void,
        1,
        PAGE_EXECUTE_READWRITE,
        &mut old,
    );
    if ok == 0 {
        log(&format!("patch {label}: VirtualProtect failed"));
        return;
    }
    let prev = read(addr as *const u8);
    write(addr as *mut u8, value);
    let mut old2 = 0u32;
    VirtualProtect(
        addr as *const core::ffi::c_void,
        1,
        old,
        &mut old2,
    );
    log(&format!(
        "patch {label}: 0x{prev:02x} -> 0x{value:02x} at {addr:x}"
    ));
}

unsafe extern "C" fn entry_hook(out: *mut u8, idx: u32) {
    let Some(detour) = ENTRY_DETOUR.get() else { return };
    detour.call(out, idx);

    // The entry accessor is called before the game reads charaInitParamId and
    // builds the preview. Apply the swap here so the model/stats are already
    // correct on the first frame the row is hovered. This is important for
    // variant B: patching heroId only in update_hook is too late and leaves an
    // empty preview until another hero is selected.
    let val = read(out as *const i32);
    if val == HERO_MENU_ROW {
        if config().test_patch_entry {
            // Legacy entry patch: redirect HeroMenuParam 2010 to the carrier
            // CharaInit row. Keep the row's camera/pose/grades.
            let entry = read((out as usize + 8) as *const usize);
            if entry != 0 {
                let target = config().preview_chara_init;
                let prev = read((entry + 4) as *const i32);
                if prev != target {
                    write((entry + 4) as *mut i32, target);
                    log(&format!(
                        "entry: idx={idx} charaInitParamId {prev} -> {target}"
                    ));
                }
            }
        }
        if let Some(base) = module_base() {
            // Only swap the carrier rows when the custom row is the one the
            // user currently has selected. Swapping during list construction
            // (this accessor is called for every row) leaves the carrier in a
            // modified state while the game commits a vanilla selection.
            if CUSTOM_SELECTED.load(Ordering::Relaxed) == 1 {
                set_mode(base, 1);
            }
        }
    }
}

/// Resolve the `HeroMenuParam` row ID behind a dialog list index.
///
/// The dialog index is not stable: with the entry patch the custom row is
/// sorted next to Wylder (index 1), without it the row keeps its original
/// table position (index 10). Asking the game's own accessor avoids having to
/// guess or configure the index.
unsafe fn selected_menu_row_id(idx: i32) -> Option<i32> {
    let detour = ENTRY_DETOUR.get()?;
    let mut buf = [0u8; 0x80];
    detour.call(buf.as_mut_ptr(), idx as u32);
    Some(read(buf.as_ptr() as *const i32))
}

unsafe extern "C" fn update_hook(this: *mut u8, a: *mut u8, b: *mut u8, c: *mut u8) {
    // Debug isolation: pure pass-through without touching any game state.
    if !config().swap_writes || config().update_level == 0 {
        if let Some(detour) = UPDATE_DETOUR.get() {
            detour.call(this, a, b, c);
        }
        return;
    }
    let Some(base) = module_base() else { return };
    if config().update_level == 1 {
        if let Some(detour) = UPDATE_DETOUR.get() {
            detour.call(this, a, b, c);
        }
        return;
    }
    let this_addr = this as usize;
    let idx = read((this as usize + DIALOG_INDEX) as *const i32);
    if config().update_level == 2 {
        if let Some(detour) = UPDATE_DETOUR.get() {
            detour.call(this, a, b, c);
        }
        return;
    }

    // A new dialog object can open on the same index as the previous one, so
    // also reset when the dialog pointer changes.
    let new_dialog = LAST_THIS.swap(this_addr, Ordering::Relaxed) != this_addr;
    if new_dialog {
        LAST_IDX.store(i32::MIN, Ordering::Relaxed);
    }
    let idx_changed = LAST_IDX.swap(idx, Ordering::Relaxed) != idx;
    if new_dialog || idx_changed || CUSTOM_SELECTED.load(Ordering::Relaxed) < 0 {
        let cfg = config();
        // Resolve the dialog row first (cheap, read-only). Only when the
        // custom row is actually selected do we touch param rows: writing a
        // param row from inside the dialog update breaks the vanilla commit
        // path (black screen), so initialization is deferred until here.
        let count = MENU_ROW_COUNT.load(Ordering::Relaxed);
        let row_id = if count > 0 && idx >= 0 && idx < count {
            selected_menu_row_id(idx)
        } else {
            None
        };
        let by_row = row_id == Some(HERO_MENU_ROW);
        let by_index = idx == cfg.custom_index;
        // The accessor takes a *param table* index, while the dialog index
        // is the sorted UI position. They coincide only in variant B.
        // With the entry patch the row is sorted next to its carrier, so
        // the configured dialog index is the reliable signal.
        let is_custom = if cfg.test_patch_entry {
            by_index
        } else {
            by_row || (row_id.is_none() && by_index)
        };
        if is_custom && STATE.lock().unwrap().is_none() {
            init_state(base);
        }
        CUSTOM_SELECTED.store(if is_custom { 1 } else { 0 }, Ordering::Relaxed);
        // Log only the custom row; per-frame logging on vanilla rows slows the
        // dialog update down enough to disturb the commit path.
        if is_custom {
            let name_id = read((this as usize + DIALOG_NAME_ID) as *const i32);
            log(&format!(
                "update: this={this:p} idx={idx} row={row_id:?} custom={is_custom} name_id={name_id}"
            ));
        }
    }

    let mode = if CUSTOM_SELECTED.load(Ordering::Relaxed) == 1 { 1 } else { 0 };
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

unsafe fn module_dir() -> Option<PathBuf> {
    let mut hmod: *mut core::ffi::c_void = std::ptr::null_mut();
    let addr = me3_init as *const () as usize as *const u8;
    let ok = GetModuleHandleExA(
        GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        addr,
        &mut hmod,
    );
    if ok == 0 || hmod.is_null() {
        return None;
    }
    let mut buf = [0u8; 260];
    let len = GetModuleFileNameA(hmod, buf.as_mut_ptr(), buf.len() as u32);
    if len == 0 {
        return None;
    }
    let path = String::from_utf8_lossy(&buf[..len as usize]).to_string();
    Path::new(&path).parent().map(|p| p.to_path_buf())
}

/// Config lives next to the DLL so it is easy to find:
/// `dist_plugin\natives\nr_hero_select_plugin.cfg`.
/// `NR_HERO_SELECT_CFG` overrides the location.
fn config_path() -> PathBuf {
    CONFIG_PATH
        .get_or_init(|| {
            if let Ok(path) = std::env::var("NR_HERO_SELECT_CFG") {
                if !path.trim().is_empty() {
                    return PathBuf::from(path);
                }
            }
            if let Some(dir) = unsafe { module_dir() } {
                return dir.join("nr_hero_select_plugin.cfg");
            }
            std::env::temp_dir().join("nr_hero_select_plugin.cfg")
        })
        .clone()
}

fn config() -> &'static Config {
    CONFIG.get_or_init(|| {
        let mut cfg = Config::default();
        let path = config_path();
        if !path.exists() {
            let _ = std::fs::write(&path, DEFAULT_CONFIG);
        }
        let Ok(text) = std::fs::read_to_string(&path) else {
            return cfg;
        };
        for line in text.lines() {
            let line = line
                .split(['#', ';'])
                .next()
                .unwrap_or("")
                .trim();
            let Some((key, value)) = line.split_once('=') else {
                continue;
            };
            let key = key.trim();
            let value = value.trim();
            match key {
                "custom_index" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.custom_index = n;
                    }
                }
                "test_clear_perks" => cfg.test_clear_perks = parse_bool(value, cfg.test_clear_perks),
                "test_override_armor" => {
                    cfg.test_override_armor = parse_bool(value, cfg.test_override_armor)
                }
                "test_override_weapon" => {
                    cfg.test_override_weapon = parse_bool(value, cfg.test_override_weapon)
                }
                "test_patch_entry" => cfg.test_patch_entry = parse_bool(value, cfg.test_patch_entry),
                "test_swap_status" => cfg.test_swap_status = parse_bool(value, cfg.test_swap_status),
                "blank_text_id" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.blank_text_id = n;
                    }
                }
                "armor_helm" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.armor[0] = n;
                    }
                }
                "armor_armer" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.armor[1] = n;
                    }
                }
                "armor_gaunt" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.armor[2] = n;
                    }
                }
                "armor_leg" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.armor[3] = n;
                    }
                }
                "weapon_right_1" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.weapon_right_1 = n;
                    }
                }
                "preview_chara_init" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.preview_chara_init = n;
                    }
                }
                "carrier_hero" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.carrier_hero = n;
                    }
                }
                "carrier_hero_id" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.carrier_hero_id = n;
                    }
                }
                "carrier_chara_init" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.carrier_chara_init = n;
                    }
                }
                "carrier_chara_init_menu" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.carrier_chara_init_menu = n;
                    }
                }
                "carrier_status_base" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.carrier_status_base = n;
                    }
                }
                "icon_proper" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.icon_proper = n;
                    }
                }
                "icon_simple" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.icon_simple = n;
                    }
                }
                "disable_skills" => cfg.disable_skills = parse_bool(value, cfg.disable_skills),
                "clear_descriptions" => {
                    cfg.clear_descriptions = parse_bool(value, cfg.clear_descriptions)
                }
                "test_slot10" => cfg.test_slot10 = parse_bool(value, cfg.test_slot10),
                "slot10_file" => {
                    if !value.is_empty() {
                        cfg.slot10_file = Some(value.to_string());
                    }
                }
                "slot10_seed_slot" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.slot10_seed_slot = n;
                    }
                }
                "enable_swap" => cfg.enable_swap = parse_bool(value, cfg.enable_swap),
                "swap_writes" => cfg.swap_writes = parse_bool(value, cfg.swap_writes),
                "enable_entry_hook" => {
                    cfg.enable_entry_hook = parse_bool(value, cfg.enable_entry_hook)
                }
                "enable_update_hook" => {
                    cfg.enable_update_hook = parse_bool(value, cfg.enable_update_hook)
                }
                "update_level" => {
                    if let Ok(n) = value.parse::<i32>() {
                        cfg.update_level = n;
                    }
                }
                _ => {}
            }
        }
        cfg
    })
}

fn parse_bool(value: &str, default: bool) -> bool {
    match value.trim().to_ascii_lowercase().as_str() {
        "" => default,
        "1" | "true" | "yes" | "on" => true,
        "0" | "false" | "no" | "off" => false,
        _ => default,
    }
}

unsafe fn module_base() -> Option<usize> {
    let cached = MODULE_BASE_CACHED.load(Ordering::Relaxed);
    if cached != 0 {
        return Some(cached);
    }
    let h = GetModuleHandleA(MODULE_NAME.as_ptr());
    if h.is_null() {
        None
    } else {
        let base = h as usize;
        MODULE_BASE_CACHED.store(base, Ordering::Relaxed);
        Some(base)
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

unsafe fn r32(addr: usize, off: usize) -> i32 {
    read((addr + off) as *const i32)
}

unsafe fn r8(addr: usize, off: usize) -> u8 {
    read((addr + off) as *const u8)
}

unsafe fn log_hero_param(tag: &str, addr: usize) {
    log(&format!(
        "{tag}: HeroParam name={} background={} skill={}/{}/{} ult={}/{}/{} passive={}/{}/{} status={} unlock={} unknown2={}",
        r32(addr, HERO_PARAM_NAME),
        r32(addr, HERO_PARAM_BACKGROUND),
        r32(addr, HERO_PARAM_SKILL_TITLE),
        r32(addr, HERO_PARAM_SKILL_SUMMARY),
        r32(addr, HERO_PARAM_SKILL_ICON),
        r32(addr, HERO_PARAM_ULT_TITLE),
        r32(addr, HERO_PARAM_ULT_SUMMARY),
        r32(addr, HERO_PARAM_ULT_ICON),
        r32(addr, HERO_PARAM_PASSIVE_TITLE),
        r32(addr, HERO_PARAM_PASSIVE_SUMMARY),
        r32(addr, HERO_PARAM_PASSIVE_ICON),
        r32(addr, HERO_PARAM_STATUS_ID),
        r32(addr, HERO_PARAM_UNLOCK_FLAG),
        r32(addr, HERO_PARAM_UNKNOWN_2),
    ));
}

unsafe fn log_chara_init(tag: &str, addr: usize) {
    log(&format!(
        "{tag}: CharaInit heroId={} wep_r={}/{}/{} wep_l={}/{}/{} armor={}/{}/{}/{}",
        r8(addr, CHARA_INIT_HERO_ID),
        r32(addr, CHARA_INIT_WEP_RIGHT_1),
        r32(addr, CHARA_INIT_WEP_RIGHT_2),
        r32(addr, CHARA_INIT_WEP_RIGHT_3),
        r32(addr, CHARA_INIT_WEP_LEFT_1),
        r32(addr, CHARA_INIT_WEP_LEFT_2),
        r32(addr, CHARA_INIT_WEP_LEFT_3),
        r32(addr, CHARA_INIT_HELM),
        r32(addr, CHARA_INIT_ARMER),
        r32(addr, CHARA_INIT_GAUNT),
        r32(addr, CHARA_INIT_LEG),
    ));
}

unsafe fn init_state(base: usize) -> bool {
    let Some(mgr) = param_manager(base) else {
        log("init: param manager is null");
        return false;
    };
    log(&format!("init: param manager {mgr:p}"));
    let cfg = config();
    let Some(hero_param_carrier) = find_row(base, mgr, PARAM_HERO, cfg.carrier_hero) else {
        log(&format!(
            "init: HeroParam carrier row {} not found",
            cfg.carrier_hero
        ));
        return false;
    };
    let Some(hero_param_custom) = find_row(base, mgr, PARAM_HERO, CUSTOM_HERO) else {
        log("init: HeroParam custom row not found");
        return false;
    };
    let Some(chara_carrier) = find_row(base, mgr, PARAM_CHARA_INIT, cfg.carrier_chara_init) else {
        log(&format!(
            "init: CharaInit carrier row {} not found",
            cfg.carrier_chara_init
        ));
        return false;
    };
    let Some(chara_custom) = find_row(base, mgr, PARAM_CHARA_INIT, CUSTOM_CHARA_INIT) else {
        log("init: CharaInit custom row not found");
        return false;
    };
    let Some(chara_carrier_menu) =
        find_row(base, mgr, PARAM_CHARA_INIT, cfg.carrier_chara_init_menu)
    else {
        log(&format!(
            "init: CharaInit menu carrier row {} not found",
            cfg.carrier_chara_init_menu
        ));
        return false;
    };
    let Some(chara_custom_menu) = find_row(base, mgr, PARAM_CHARA_INIT, CUSTOM_CHARA_INIT_MENU) else {
        log("init: CharaInit menu custom row not found");
        return false;
    };
    let chara_preview = find_row(base, mgr, PARAM_CHARA_INIT, config().preview_chara_init);
    if chara_preview.is_none() {
        log(&format!(
            "init: preview CharaInit row {} not found (custom preview will use carrier)",
            config().preview_chara_init
        ));
    }

    let Some((_p, _b, menu_count)) = table_desc(base, mgr, PARAM_HERO_MENU) else {
        log("init: HeroMenuParam table not found");
        return false;
    };
    MENU_ROW_COUNT.store(menu_count as i32, Ordering::Relaxed);
    let Some(custom_index) = find_menu_index(base, mgr, HERO_MENU_ROW) else {
        log("init: HeroMenuParam custom row not found");
        return false;
    };

    let mut status_carrier = [0usize; 4];
    let mut status_custom = [0usize; 4];
    for i in 0..4 {
        let Some(c) =
            find_row(base, mgr, PARAM_HERO_STATUS, cfg.carrier_status_base + i as i32)
        else {
            log(&format!(
                "init: HeroStatus carrier row {} not found",
                cfg.carrier_status_base + i as i32
            ));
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
        chara_preview,
        status_carrier,
        status_custom,
        orig_hero_param: snapshot(hero_param_carrier, HERO_PARAM_SIZE),
        orig_chara_carrier: snapshot(chara_carrier, CHARA_INIT_SIZE),
        orig_chara_carrier_menu: snapshot(chara_carrier_menu, CHARA_INIT_SIZE),
        orig_chara_preview: chara_preview.map(|addr| snapshot(addr, CHARA_INIT_SIZE)),
        orig_chara_custom_hero_id: [r8(chara_custom, CHARA_INIT_HERO_ID), r8(chara_custom_menu, CHARA_INIT_HERO_ID)],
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
    log_hero_param("init carrier", state.hero_param_carrier);
    log_hero_param("init custom", state.hero_param_custom);
    log_chara_init("init carrier", state.chara_carrier);
    log_chara_init("init custom", state.chara_custom);

    prepare_custom_template(&state);
    *STATE.lock().unwrap() = Some(state);
    true
}

unsafe fn prepare_custom_template(state: &State) {
    let cfg = config();
    write(
        (state.hero_param_custom + HERO_PARAM_PROPER_PORTRAIT) as *mut i32,
        cfg.icon_proper,
    );
    write(
        (state.hero_param_custom + HERO_PARAM_SIMPLE_PORTRAIT) as *mut i32,
        cfg.icon_simple,
    );
    // Give the custom CharaInit rows the carrier's model/background fields
    // before the character-select list is built.
    restore(state.chara_custom, &state.orig_chara_carrier);
    write(
        (state.chara_custom + CHARA_INIT_HERO_ID) as *mut u8,
        CUSTOM_HERO as u8,
    );
    restore(state.chara_custom_menu, &state.orig_chara_carrier_menu);
    write(
        (state.chara_custom_menu + CHARA_INIT_HERO_ID) as *mut u8,
        CUSTOM_HERO as u8,
    );
    for row in [state.chara_custom, state.chara_custom_menu] {
        if cfg.test_override_weapon {
            write((row + CHARA_INIT_WEP_RIGHT_1) as *mut i32, cfg.weapon_right_1);
            for off in [
                CHARA_INIT_WEP_RIGHT_2,
                CHARA_INIT_WEP_RIGHT_3,
                CHARA_INIT_WEP_LEFT_1,
                CHARA_INIT_WEP_LEFT_2,
                CHARA_INIT_WEP_LEFT_3,
            ] {
                write((row + off) as *mut i32, -1);
            }
        }
        if cfg.test_override_armor {
            write((row + CHARA_INIT_HELM) as *mut i32, cfg.armor[0]);
            write((row + CHARA_INIT_ARMER) as *mut i32, cfg.armor[1]);
            write((row + CHARA_INIT_GAUNT) as *mut i32, cfg.armor[2]);
            write((row + CHARA_INIT_LEG) as *mut i32, cfg.armor[3]);
        }
        disable_chara_skills(row, cfg.disable_skills);
    }
    log("custom template: carrier model + custom loadout applied");
}

unsafe fn disable_chara_skills(row: usize, disable: bool) {
    if disable {
        write((row + CHARA_INIT_SKILL_WEAPON) as *mut i32, -1);
        write((row + CHARA_INIT_ULT_WEAPON) as *mut i32, -1);
    }
}

unsafe fn apply_custom(state: &State) {
    let cfg = config();

    copy_row(state.hero_param_carrier, state.hero_param_custom, HERO_PARAM_SIZE);
    write(
        (state.hero_param_carrier + HERO_PARAM_UNKNOWN_2) as *mut i32,
        cfg.carrier_hero_id,
    );
    write((state.hero_param_carrier + HERO_PARAM_UNLOCK_FLAG) as *mut i32, 0);
    // Guardian icon for the custom row.
    write(
        (state.hero_param_carrier + HERO_PARAM_PROPER_PORTRAIT) as *mut i32,
        cfg.icon_proper,
    );
    write(
        (state.hero_param_carrier + HERO_PARAM_SIMPLE_PORTRAIT) as *mut i32,
        cfg.icon_simple,
    );
    // The custom row can be read through HeroParam 11 in some UI paths.
    write(
        (state.hero_param_custom + HERO_PARAM_PROPER_PORTRAIT) as *mut i32,
        cfg.icon_proper,
    );
    write(
        (state.hero_param_custom + HERO_PARAM_SIMPLE_PORTRAIT) as *mut i32,
        cfg.icon_simple,
    );

    if cfg.test_swap_status {
        // Use the carrier's status rows, which we overwrite with the custom ones.
        write(
            (state.hero_param_carrier + HERO_PARAM_STATUS_ID) as *mut i32,
            cfg.carrier_status_base,
        );
        for i in 0..4 {
            copy_row(state.status_carrier[i], state.status_custom[i], HERO_STATUS_SIZE);
        }
    } else {
        // Keep the custom status id (110000) and leave the carrier rows alone.
        write((state.hero_param_carrier + HERO_PARAM_STATUS_ID) as *mut i32, CUSTOM_STATUS_BASE);
    }

    if cfg.test_clear_perks {
        let blank = cfg.blank_text_id;
        for off in [
            HERO_PARAM_SKILL_TITLE,
            HERO_PARAM_SKILL_SUMMARY,
            HERO_PARAM_SKILL_ICON,
            HERO_PARAM_ULT_TITLE,
            HERO_PARAM_ULT_SUMMARY,
            HERO_PARAM_ULT_ICON,
            HERO_PARAM_PASSIVE_TITLE,
            HERO_PARAM_PASSIVE_SUMMARY,
            HERO_PARAM_PASSIVE_ICON,
            HERO_PARAM_HUD_ICON,
            HERO_PARAM_SKILL_DESCRIPTION,
            HERO_PARAM_ULT_DESCRIPTION,
            HERO_PARAM_PASSIVE_DESCRIPTION,
        ] {
            write((state.hero_param_carrier + off) as *mut i32, blank);
        }
    } else if cfg.clear_descriptions {
        // Keep the pack's titles/summaries but hide the carrier's long
        // descriptions until the builder generates custom ones.
        for off in [
            HERO_PARAM_SKILL_DESCRIPTION,
            HERO_PARAM_ULT_DESCRIPTION,
            HERO_PARAM_PASSIVE_DESCRIPTION,
        ] {
            write((state.hero_param_carrier + off) as *mut i32, cfg.blank_text_id);
        }
    }

    let hero_id = cfg.carrier_hero_id as u8;
    // Some UI/model paths read the custom CharaInit rows directly (not the
    // carrier). Keep their heroId consistent so they resolve to a valid model.
    if cfg.test_patch_entry {
        write((state.chara_custom + CHARA_INIT_HERO_ID) as *mut u8, hero_id);
        write((state.chara_custom_menu + CHARA_INIT_HERO_ID) as *mut u8, hero_id);
    } else {
        // Variant B: the custom row keeps heroId 11 (so it is a distinct
        // slot), but its CharaInit row gets the carrier's model/background
        // fields. This is what lets the model resolve while the row remains
        // the 11th entry.
        restore(state.chara_custom, &state.orig_chara_carrier);
        write(
            (state.chara_custom + CHARA_INIT_HERO_ID) as *mut u8,
            CUSTOM_HERO as u8,
        );
        restore(state.chara_custom_menu, &state.orig_chara_carrier_menu);
        write(
            (state.chara_custom_menu + CHARA_INIT_HERO_ID) as *mut u8,
            CUSTOM_HERO as u8,
        );
    }

    copy_row(state.chara_carrier, state.chara_custom, CHARA_INIT_SIZE);
    write((state.chara_carrier + CHARA_INIT_HERO_ID) as *mut u8, hero_id);
    disable_chara_skills(state.chara_carrier, cfg.disable_skills);

    copy_row(state.chara_carrier_menu, state.chara_custom_menu, CHARA_INIT_SIZE);
    write((state.chara_carrier_menu + CHARA_INIT_HERO_ID) as *mut u8, hero_id);
    disable_chara_skills(state.chara_carrier_menu, cfg.disable_skills);

    if let Some(preview) = state.chara_preview {
        copy_row(preview, state.chara_custom, CHARA_INIT_SIZE);
        write((preview + CHARA_INIT_HERO_ID) as *mut u8, hero_id);
        disable_chara_skills(preview, cfg.disable_skills);
    }

    // Variant B: restore the custom rows from the carrier's original model
    // data *after* the carrier swap above, then apply the loadout overrides.
    if !cfg.test_patch_entry {
        restore(state.chara_custom, &state.orig_chara_carrier);
        write(
            (state.chara_custom + CHARA_INIT_HERO_ID) as *mut u8,
            CUSTOM_HERO as u8,
        );
        restore(state.chara_custom_menu, &state.orig_chara_carrier_menu);
        write(
            (state.chara_custom_menu + CHARA_INIT_HERO_ID) as *mut u8,
            CUSTOM_HERO as u8,
        );
    }

    let mut equipment_rows = vec![state.chara_carrier, state.chara_carrier_menu];
    if let Some(preview) = state.chara_preview {
        equipment_rows.push(preview);
    }
    if !cfg.test_patch_entry {
        equipment_rows.push(state.chara_custom);
        equipment_rows.push(state.chara_custom_menu);
    }
    for row in equipment_rows {
        if cfg.test_override_weapon {
            write((row + CHARA_INIT_WEP_RIGHT_1) as *mut i32, cfg.weapon_right_1);
            for off in [
                CHARA_INIT_WEP_RIGHT_2,
                CHARA_INIT_WEP_RIGHT_3,
                CHARA_INIT_WEP_LEFT_1,
                CHARA_INIT_WEP_LEFT_2,
                CHARA_INIT_WEP_LEFT_3,
            ] {
                write((row + off) as *mut i32, -1);
            }
        }
        if cfg.test_override_armor {
            write((row + CHARA_INIT_HELM) as *mut i32, cfg.armor[0]);
            write((row + CHARA_INIT_ARMER) as *mut i32, cfg.armor[1]);
            write((row + CHARA_INIT_GAUNT) as *mut i32, cfg.armor[2]);
            write((row + CHARA_INIT_LEG) as *mut i32, cfg.armor[3]);
        }
        disable_chara_skills(row, cfg.disable_skills);
    }

    log("apply: carrier after swap");
    log_hero_param("apply carrier", state.hero_param_carrier);
    log_chara_init("apply carrier", state.chara_carrier);
    log_chara_init("apply carrier menu", state.chara_carrier_menu);
}

unsafe fn restore_original(state: &State) {
    restore(state.hero_param_carrier, &state.orig_hero_param);
    restore(state.chara_carrier, &state.orig_chara_carrier);
    restore(state.chara_carrier_menu, &state.orig_chara_carrier_menu);
    if let (Some(preview), Some(orig)) = (state.chara_preview, state.orig_chara_preview.as_ref()) {
        restore(preview, orig);
    }
    for i in 0..4 {
        restore(state.status_carrier[i], &state.orig_status[i]);
    }
    log("restore: carrier restored");
    log_hero_param("restore carrier", state.hero_param_carrier);
    log_chara_init("restore carrier", state.chara_carrier);
}

unsafe fn set_custom_row_hero_id(state: &State, hero_id: [u8; 2]) {
    write(
        (state.chara_custom + CHARA_INIT_HERO_ID) as *mut u8,
        hero_id[0],
    );
    write(
        (state.chara_custom_menu + CHARA_INIT_HERO_ID) as *mut u8,
        hero_id[1],
    );
}

unsafe fn set_mode(base: usize, mode: i32) {
    if MODE.load(Ordering::Relaxed) == mode {
        return;
    }
    if !config().swap_writes {
        MODE.store(mode, Ordering::Relaxed);
        log("mode: writes disabled (swap_writes=0)");
        return;
    }
    if STATE.lock().unwrap().is_none() {
        if !init_state(base) {
            return;
        }
    }
    let guard = STATE.lock().unwrap();
    let Some(state) = guard.as_ref() else { return };
    let cfg = config();
    if mode == 1 {
        if !cfg.test_patch_entry {
            // Variant B: leave HeroMenuParam entry alone and resolve the
            // custom CharaInit rows themselves as the carrier.
            let carrier_id = cfg.carrier_hero_id as u8;
            set_custom_row_hero_id(state, [carrier_id, carrier_id]);
            log(&format!(
                "variant B: custom CharaInit heroId -> {carrier_id}/{carrier_id}"
            ));
        }
        apply_custom(state);
        log("mode -> custom swap");
    } else {
        restore_original(state);
        set_custom_row_hero_id(state, state.orig_chara_custom_hero_id);
        if !cfg.test_patch_entry {
            log(&format!(
                "variant B: custom CharaInit heroId -> {}/{}",
                state.orig_chara_custom_hero_id[0], state.orig_chara_custom_hero_id[1]
            ));
        }
        log("mode -> original");
    }
    MODE.store(mode, Ordering::Relaxed);
}

unsafe fn install(base: usize) -> Result<(), String> {
    if !config().enable_swap {
        log("install: enable_swap=0, param-swap hooks disabled");
    } else {
    if config().enable_entry_hook {
    let entry_target: EntryFn = std::mem::transmute(base + RVA_HERO_MENU_ENTRY);
    let entry = GenericDetour::new(entry_target, entry_hook as EntryFn)
        .map_err(|e| format!("entry hook init: {e:?}"))?;
    entry
        .enable()
        .map_err(|e| format!("entry hook enable: {e:?}"))?;
    let _ = ENTRY_DETOUR.set(entry);
    } // enable_entry_hook

    if config().enable_update_hook {
    let update_target: UpdateFn = std::mem::transmute(base + RVA_HERO_SELECT_UPDATE);
    let update = GenericDetour::new(update_target, update_hook as UpdateFn)
        .map_err(|e| format!("update hook init: {e:?}"))?;
    update
        .enable()
        .map_err(|e| format!("update hook enable: {e:?}"))?;
    let _ = UPDATE_DETOUR.set(update);
    } // enable_update_hook
    } // enable_swap

    // Extend the 10-slot character-save manager with a synthetic slot 10.
    if config().test_slot10 {
    let slot_get_target: SlotGetFn = std::mem::transmute(base + RVA_SLOT_GET);
    let slot_get = GenericDetour::new(slot_get_target, slot_get_hook as SlotGetFn)
        .map_err(|e| format!("slot get hook init: {e:?}"))?;
    slot_get
        .enable()
        .map_err(|e| format!("slot get hook enable: {e:?}"))?;
    let _ = SLOT_GET_DETOUR.set(slot_get);

    let flag_get_target: SlotFlagFn = std::mem::transmute(base + RVA_SLOT_FLAG_GET);
    let flag_get = GenericDetour::new(flag_get_target, slot_flag_get_hook as SlotFlagFn)
        .map_err(|e| format!("slot flag get hook init: {e:?}"))?;
    flag_get
        .enable()
        .map_err(|e| format!("slot flag get hook enable: {e:?}"))?;
    let _ = SLOT_FLAG_GET_DETOUR.set(flag_get);

    let flag_clear_target: SlotFlagFn = std::mem::transmute(base + RVA_SLOT_FLAG_CLEAR);
    let flag_clear = GenericDetour::new(flag_clear_target, slot_flag_clear_hook as SlotFlagFn)
        .map_err(|e| format!("slot flag clear hook init: {e:?}"))?;
    flag_clear
        .enable()
        .map_err(|e| format!("slot flag clear hook enable: {e:?}"))?;
    let _ = SLOT_FLAG_CLEAR_DETOUR.set(flag_clear);

    let flag_set_target: SlotFlagFn = std::mem::transmute(base + RVA_SLOT_FLAG_SET);
    let flag_set = GenericDetour::new(flag_set_target, slot_flag_set_hook as SlotFlagFn)
        .map_err(|e| format!("slot flag set hook init: {e:?}"))?;
    flag_set
        .enable()
        .map_err(|e| format!("slot flag set hook enable: {e:?}"))?;
    let _ = SLOT_FLAG_SET_DETOUR.set(flag_set);

    let slot_init_target: SlotInitFn = std::mem::transmute(base + RVA_SLOT_INIT);
    let slot_init = GenericDetour::new(slot_init_target, slot_init_hook as SlotInitFn)
        .map_err(|e| format!("slot init hook init: {e:?}"))?;
    slot_init
        .enable()
        .map_err(|e| format!("slot init hook enable: {e:?}"))?;
    let _ = SLOT_INIT_DETOUR.set(slot_init);

    // Allow the character-load path to accept index 10.
    patch_code_u8(base + RVA_SLOT_SELECT_LIMIT, 0x0a, "slot select limit");

    // Slot 10's full 1 MiB character buffer: load/save through a side file so
    // the real save (`USERDATA_10` mask record) is never touched.
    let read_target: ReadCharFn = std::mem::transmute(base + RVA_SAVE_READ_CHAR_BUFFER);
    let read = GenericDetour::new(read_target, read_char_buffer_hook as ReadCharFn)
        .map_err(|e| format!("read char buffer hook init: {e:?}"))?;
    read
        .enable()
        .map_err(|e| format!("read char buffer hook enable: {e:?}"))?;
    let _ = READ_CHAR_DETOUR.set(read);

    let write_target: WriteEntryFn = std::mem::transmute(base + RVA_SAVE_WRITE_ENTRY);
    let write = GenericDetour::new(write_target, write_entry_hook as WriteEntryFn)
        .map_err(|e| format!("write entry hook init: {e:?}"))?;
    write
        .enable()
        .map_err(|e| format!("write entry hook enable: {e:?}"))?;
    let _ = WRITE_ENTRY_DETOUR.set(write);

    let save_target: SaveCharSlotFn = std::mem::transmute(base + RVA_SAVE_CHARACTER_SLOT);
    let save = GenericDetour::new(save_target, save_char_slot_hook as SaveCharSlotFn)
        .map_err(|e| format!("save character slot hook init: {e:?}"))?;
    save
        .enable()
        .map_err(|e| format!("save character slot hook enable: {e:?}"))?;
    let _ = SAVE_CHAR_SLOT_DETOUR.set(save);

    // Allow save_character_slot(10).
    patch_code_u8(
        base + RVA_SAVE_CHAR_SLOT_LIMIT,
        0x0a,
        "save character slot limit",
    );
    } // test_slot10

    Ok(())
}

#[no_mangle]
pub extern "C" fn me3_init() -> bool {
    unsafe {
        let Some(base) = module_base() else {
            log("me3_init: nightreign.exe not found");
            return false;
        };
        let cfg = config();
        log(&format!("me3_init: base {base:x}"));
        log(&format!("me3_init: config={}", config_path().display()));
        log(&format!(
            "me3_init: custom_index={} clear_perks={} armor={} weapon={} patch_entry={} swap_status={} blank_text_id={} armor_ids={:?} weapon_right_1={}",
            cfg.custom_index,
            cfg.test_clear_perks,
            cfg.test_override_armor,
            cfg.test_override_weapon,
            cfg.test_patch_entry,
            cfg.test_swap_status,
            cfg.blank_text_id,
            cfg.armor,
            cfg.weapon_right_1,
        ));
        if cfg.test_slot10 {
            log(&format!(
                "me3_init: slot10 side file {}, seed slot {}",
                slot10_file().display(),
                cfg.slot10_seed_slot
            ));
        }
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
