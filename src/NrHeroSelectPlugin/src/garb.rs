//! Initialize the Change Garb preview when a custom hero has no selectable garb.

use retour::GenericDetour;
use std::sync::OnceLock;

use crate::{custom_chara_init, log};

const DIALOG_CREATE: usize = 0x949210;
const SELECTED_GARB: usize = 0x949340;
const SELECTED_HERO_INDEX: usize = 0x9db990;
const HERO_ENTRY_AT: usize = 0x9db9a0;
const PREVIEW_INIT: usize = 0x9da810;

const HERO_LIST: usize = 0xdf0;
const PREVIEW: usize = 0x2bb8;
const ENTRY_HERO_ID: usize = 0x08;
const ENTRY_HERO_MENU: usize = 0x18;

type CreateFn = unsafe extern "C" fn(*mut u8, u8, *mut u8, *mut u8, u32) -> *mut u8;
type SelectedGarbFn = unsafe extern "C" fn(*mut u8) -> *const u8;
type SelectedHeroIndexFn = unsafe extern "C" fn(*mut u8) -> i32;
type HeroEntryAtFn = unsafe extern "C" fn(*mut u8, i32) -> *const u8;
type PreviewInitFn = unsafe extern "C" fn(*mut u8, *const u8);

struct GarbHook {
    create: GenericDetour<CreateFn>,
    selected_garb: SelectedGarbFn,
    selected_hero_index: SelectedHeroIndexFn,
    hero_entry_at: HeroEntryAtFn,
    init_preview: PreviewInitFn,
}

static HOOK: OnceLock<GarbHook> = OnceLock::new();

unsafe extern "C" fn create_hook(
    owner: *mut u8,
    mode: u8,
    arg3: *mut u8,
    arg4: *mut u8,
    arg5: u32,
) -> *mut u8 {
    let hook = HOOK.get().unwrap();
    let dialog = hook.create.call(owner, mode, arg3, arg4, arg5);
    if dialog.is_null() {
        return dialog;
    }

    let hero_list = dialog.add(HERO_LIST);
    let entry = (hook.hero_entry_at)(hero_list, (hook.selected_hero_index)(hero_list));
    if entry.is_null() {
        return dialog;
    }
    let hero_id = *entry.add(ENTRY_HERO_ID);
    if custom_chara_init(hero_id).is_some() && (hook.selected_garb)(dialog).is_null() {
        // The factory skips PreviewInit when there is no selected outfit, but
        // still ticks the preview. Use its normal initializer with the hero's
        // menu/camera data and currently equipped model, just like the factory.
        // This only initializes UI state; it does not create or equip an outfit.
        (hook.init_preview)(dialog.add(PREVIEW), entry.add(ENTRY_HERO_MENU));
        log(&format!("garb: initialized preview for heroId {hero_id} without an outfit row"));
    }
    dialog
}

pub unsafe fn install(base: usize) {
    let signatures: &[(usize, &[u8])] = &[
        (
            DIALOG_CREATE,
            &[0x48, 0x89, 0x5c, 0x24, 0x08, 0x48, 0x89, 0x6c, 0x24, 0x10, 0x48, 0x89, 0x74, 0x24, 0x18],
        ),
        (
            SELECTED_GARB,
            &[0x48, 0x89, 0x5c, 0x24, 0x08, 0x57, 0x48, 0x83, 0xec, 0x20, 0x48, 0x8b, 0xf9],
        ),
        (
            SELECTED_HERO_INDEX,
            &[0x48, 0x83, 0xc1, 0x10, 0xe9, 0xb7, 0x60, 0xda, 0xff],
        ),
        (
            HERO_ENTRY_AT,
            &[0x48, 0x89, 0x5c, 0x24, 0x08, 0x57, 0x48, 0x83, 0xec, 0x20, 0x8b, 0xda, 0x85, 0xd2],
        ),
        (
            PREVIEW_INIT,
            &[0x48, 0x89, 0x5c, 0x24, 0x10, 0x48, 0x89, 0x6c, 0x24, 0x18, 0x56, 0x57, 0x41, 0x56],
        ),
    ];
    for &(rva, expected) in signatures {
        if std::slice::from_raw_parts((base + rva) as *const u8, expected.len()) != expected {
            log(&format!("garb: not installed, unexpected bytes at 0x{rva:x}"));
            return;
        }
    }

    let create = match GenericDetour::new(
        std::mem::transmute::<usize, CreateFn>(base + DIALOG_CREATE),
        create_hook as CreateFn,
    ) {
        Ok(detour) => detour,
        Err(err) => {
            log(&format!("garb: detour init failed: {err:?}"));
            return;
        }
    };
    let hook = GarbHook {
        create,
        selected_garb: std::mem::transmute::<usize, SelectedGarbFn>(base + SELECTED_GARB),
        selected_hero_index: std::mem::transmute::<usize, SelectedHeroIndexFn>(base + SELECTED_HERO_INDEX),
        hero_entry_at: std::mem::transmute::<usize, HeroEntryAtFn>(base + HERO_ENTRY_AT),
        init_preview: std::mem::transmute::<usize, PreviewInitFn>(base + PREVIEW_INIT),
    };
    if HOOK.set(hook).is_err() {
        return;
    }
    match HOOK.get().unwrap().create.enable() {
        Ok(()) => log("garb: preview fallback installed"),
        Err(err) => log(&format!("garb: detour enable failed: {err:?}")),
    }
}
