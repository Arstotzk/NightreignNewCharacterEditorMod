# HOOKS_REFERENCE — технический справочник по нативным хукам

**Игра:** ELDEN RING NIGHTREIGN 1.03.3 (calibration 1.03.5)
**Платформа:** Windows x64, офлайн, me3 native DLL
**Дата:** 2026-11-09
**Связанные документы:** `ADD_NEW_HERO_PLAN.md`, `HERO_SELECT_PLUGIN_PLAN.md`,
`HERO_SELECT_PLUGIN.md`, `RE_TOOLS.md`.

> Все RVA ниже — для `nightreign.exe` 1.03.3. После обновления игры
> перепроверять. Адрес в памяти = `module_base + RVA`.

---

## 1. Как загружается плагин

- me3 грузит `dist_plugin/natives/hero_select.dll` (исходник:
  `src/NrHeroSelectPlugin`).
- Точка входа: `#[no_mangle] pub extern "C" fn me3_init() -> bool`.
- База модуля:
  ```rust
  let h = GetModuleHandleA(b"nightreign.exe\0".as_ptr());
  let base = h as usize;
  let addr = base + RVA;
  ```
- Конфиг рядом с DLL:
  `dist_plugin/natives/nr_hero_select_plugin.cfg`.
- Лог: `%TEMP%\nr_hero_select_plugin.log`
  (`C:\Users\<user>\AppData\Local\Temp\nr_hero_select_plugin.log`).
- Плагин работает на главном потоке игры; хуки ставятся в `me3_init`.

### 1.1 Windows x64 ABI

- `extern "C"` на Windows x64 = Microsoft x64 calling convention.
- Аргументы: `rcx`, `rdx`, `r8`, `r9`, далее стек.
- Возврат: `rax` (целые/указатели), `xmm0` (float/double).
- `this` для методов — первый аргумент (`rcx`).
- `unsafe extern "C" fn` в Rust соответствует этому ABI.

### 1.2 retour / GenericDetour

```rust
type EntryFn = unsafe extern "C" fn(*mut u8, u32);

let target: EntryFn = std::mem::transmute(base + RVA_HERO_MENU_ENTRY);
let detour = GenericDetour::new(target, entry_hook as EntryFn)?;
detour.enable()?;
ENTRY_DETOUR.set(detour);
```

- `detour.call(args...)` вызывает **оригинальную** функцию.
- Детур можно ставить только на **начало функции** (нужен пролог ≥5 байт).
- Для середины функции (например, `cmp` внутри switch) используйте
  патч байтов через `VirtualProtect` или хук на функцию-владелец.
- `OnceLock<GenericDetour<T>>` — чтобы хранить детур глобально.
- В горячем пути не делать тяжёлых аллокаций; логировать только изменения.

### 1.3 Патч кода

```rust
use windows_sys::Win32::System::Memory::{VirtualProtect, PAGE_EXECUTE_READWRITE};

let mut old = 0u32;
VirtualProtect(addr as *const _, 1, PAGE_EXECUTE_READWRITE, &mut old);
write(addr as *mut u8, value);
VirtualProtect(addr as *const _, 1, old, &mut old);
```

- Нужен feature `Win32_System_Memory` в `windows-sys`.
- Писать только 1–4 байта, затем вернуть старую защиту.
- ASLR: никогда не писать по абсолютному VA, только `base+RVA`.

---

## 2. Сигнатуры найденных функций

### 2.1 Параметры

| RVA | Сигнатура (предполагаемая) | Комментарий |
|---|---|---|
| `0x0e9e680` | `GetParam(mgr: *mut u8, paramId: u32, unk: u32) -> *mut u8` | глобальный менеджер параметров |
| `0x0e77ae0` | `HeroMenuEntry(out: *mut u8, tableIndex: u32)` | out+0 = row ID (i32), out+8 = row ptr; row+4 = `charaInitParamId` |
| `0x0e778e0` | `HeroMenuCount() -> u32` | возвращает u16 count в eax |
| `0x0e88090` | `CharaInitById(out: *mut u8, charaInitParamId: i32)` | out+0 = id, out+8 = row ptr; row+0xde = heroId |
| `0x0e87df0` | `CharaHeroId(out: *mut u8) -> u8` | читает `[out+8]+0xde` |
| `0x0e785b0` | `HeroParamByHeroId(out: *mut u8, heroId: i32)` | бинарный поиск |
| `0x0e782f0` | `HeroField14(out: *mut u8, dst: *mut i32) -> *mut i32` | читает `[out+8]+0x14` |
| `0x0e782e0` | `Noop()` | |
| `0x0e777b0` | `Noop()` | |

`GetParamFn`:
```rust
type GetParamFn = unsafe extern "C" fn(*mut u8, u32, u32) -> *mut u8;
```

`HeroMenuEntry`:
```rust
type EntryFn = unsafe extern "C" fn(*mut u8, u32);
```

`CharaInitById`:
```rust
type CharaFn = unsafe extern "C" fn(*mut u8, i32);
```

### 2.2 Построение списка героев

| RVA | Роль |
|---|---|
| `0x9219c0` | старт функции построения списка героев |
| `0x921a16` | вызов `0xe778e0` (count) |
| `0x921a44` | вызов `0xe77ae0` (accessor) |
| `0x921a6f` | вызов `0xe88090` (CharaInit) |
| `0x921a7a` | вызов `0xe87df0` (heroId) |
| `0x921aa2` | вызов `0xe785b0` (HeroParam) |
| `0x921b4d` | вызов `0x8d4ec0` (append entry) |
| `0x921bc3` | `cmp [entry+8], currentHeroId` |

Логика:
1. `count = HeroMenuCount()`.
2. Для каждого `i`:
   - `HeroMenuEntry(out, i)`;
   - `charaInitParamId = *(out+8)+4`;
   - `CharaInitById(out2, charaInitParamId)`;
   - `heroId = CharaHeroId(out2)`;
   - `HeroParamByHeroId(out3, heroId)`;
   - append записи 0x38 байт (`0x8d4ec0`).
3. Выбор/поиск выбранного героя идёт по `entry+8` (heroId), а не по индексу.

`0x8d4ec0`:
- append в vector: `[list+0x10]` — конец, `[list+0x18]` — capacity.
- запись 0x38 байт; `heroId` в `+0x30`.

`0x8d4f50` — init/finish списка.

`0x9db9a0` — доступ к элементу UI-списка:
```text
this+0x960 -> list object
vtable+8  -> count
vtable+0x28 -> get_by_index
```

`0x9db9f0` — настройка/построение UI-списка (tentative).

### 2.3 Character object / UI

| RVA | Роль |
|---|---|
| `0x2027a0` | init character object из `CharaInitParam` |
| `0x8d07a0` | построение данных/иконки героя |
| `0x8d0804` | call-site `0xe87df0` |
| `0x8d0ad1` | call-site `0xe87df0` |
| `0x8d2305` | `cmp byte [obj+0xc7], al` (сравнение heroId) |
| `0x9d8190` | `HeroSelectDialog::Update` |

`0x2027a0` читает из `CharaInitParam`:
- `+0xbe`, `+0xb4`, `+0xd3`, `+0x100`, `+0xdf`, `+0xde` (heroId);
- пишет `heroId` в `object+0xc7`;
- инициализирует статы/поля character object.

`HeroSelectDialog`:
- `+0xebc` — выбранный индекс (UI);
- `+0x1e04` — ID текста имени (name ID).

### 2.4 Менеджер save-слотов

| RVA | Роль |
|---|---|
| `0x1fe9a0` | получить singleton менеджера |
| `0x20e760` | найти свободный слот |
| `0x20e780` | `get_slot(mgr, index)` |
| `0x20e860` | `get_slot_flag(mgr, index)` |
| `0x20ed90` | clear slot flag |
| `0x20edb0` | set slot flag |
| `0x20edd0` | init slot |
| `0x20eac0` | цикл по 10 слотам |
| `0x20ed48` | цикл по 10 слотам |
| `0x20e7e1` | цикл сбора используемых слотов |
| `0x20e7f3` | цикл по слотам (`cmp rbx,0xa` на `0x20e834`) |
| `0x20e770` | цикл флагов (`cmp rdx,0xa`) |
| `0x6b1607` | `cmp ebx,9` (лимит выбора) |
| `0x6b15c0` | функция выбора/загрузки слота (кандидат) |
| `0x9032c0` | загрузка слота в UI |
| `0x903990` | заполнение UI-данных |
| `0x1fe760` | текущий/свободный слот (tentative) |
| `0x20be00` | данные для init слота (tentative) |
| `0x6b1646` | `load_character_buffer(slot)`: alloc `0x100000`, `0x6b1260`, `slot_get`, `0x6b24a0` | verified |
| `0x6b24a0` | разбор/применение character-буфера | verified |
| `0x6b1260` | проверка/чтение буфера; требует `[global+0xaf8] == 3`, вызывает `0xfa0610` | verified |
| `0xfa03e0` | getter singleton save-менеджера (глобал `0x14442f788`) | verified |
| `0xfa0c40` | загрузка файла слота; `slot < 0xe`, `fileTable[slot+7]` | verified |
| `0xfa0610` | **чтение записи в буфер**: `read_character_buffer(mgr, buf, size)` | verified |
| `0xfa0da0` | **запись записи из буфера**: `write_entry(mgr, buf, index) -> char` | verified |
| `0xfa1370` | reset/release загруженной записи save-менеджера | verified |
| `0x6b20e0` | **`save_character_slot(slot) -> char`**: сериализует 1 МиБ и вызывает `0xfa0da0`; `slot == -1` = текущий | verified |
| `0x6b211b` | `cmp esi,9` внутри `save_character_slot`; immediate `0x6b211d` | verified |
| `0x14442f788` | глобал save-менеджера (singleton) | verified |
| `0x143c13258` | глобал состояния загрузки (`+0xaf8` state, `+0xe90`, `+0xa70` slot) | verified |

Сигнатуры:
```rust
type SlotGetFn  = unsafe extern "C" fn(*mut u8, u32) -> *mut u8;
type SlotFlagFn = unsafe extern "C" fn(*mut u8, u32) -> u8;
type SlotInitFn = unsafe extern "C" fn(*mut u8, u32);
type ReadCharFn = unsafe extern "C" fn(*mut u8, *mut u8, usize) -> u8;
type WriteEntryFn = unsafe extern "C" fn(*mut u8, *mut u8, u32) -> u8;
type SaveCharSlotFn = unsafe extern "C" fn(u32) -> u8;
```

Save-менеджер (декомпиляция 1.03.3):

```text
mgr+0x00  путь к файлу сейва (BND4)
mgr+0x08  путь записи (writer)
mgr+0x10  BND4 writer (создаётся 0xfa0da0)
mgr+0x18  BND4 reader (создаётся 0xfa0c40)
mgr+0x20  индекс текущей выбранной записи (= slot)
mgr+0x28  handle загруженной записи (создаётся 0xfa0c40)
```

Записи BND4: логический индекс = `slot + 7`.
- `slot 0..9` → `USERDATA_0..9` (1 МиБ буферы персонажей);
- `slot 10..13` → `USERDATA_10..13` (маска/служебные).
Поэтому **slot 10 нельзя отдавать в реальный BND4**: `slot+7 = 17` — это
`USERDATA_10` (маска слотов).

Важное:
- `0xfa0610` вызывается и для буферов персонажей (`size = 0x100000`), и для
  записи маски (`size = 0x60000`). Перехват обязан проверять **размер**, иначе
  загрузчик сейва получит мусор в маске и покажет «Не удалось загрузить
  сохранение».
- `0xfa0da0` для character-slot 10 и для маски вызывается с одинаковым
  `index = 10`; различать по буферу/размеру или по контексту
  (`save_character_slot`).
- `save_character_slot` имеет `cmp esi,9` (`0x6b211b`, immediate
  `0x6b211d`), это отдельный лимит от `0x6b1607`.

Менеджер:
```text
global_ptr = *(0x3c078d0)      // singleton
mgr        = *(global_ptr + 0xb8)
flags      = mgr + 0x08        // 10 байт, 0/1
slots[i]   = mgr + 0x18 + i*0x2e0
10 слотов  = 0x1cc0
```

Важно:
- `get_slot`/`get_flag`/`set/clear`/`init` имеют `cmp edx,9`;
- `0x6b1607` — `cmp ebx,9`, immediate в `0x6b1609`;
- байты патча: `83 FB 09` → `83 FB 0A`;
- массив summary — только 0x2e0; полный персонаж — отдельный буфер `0x100000`.

### 2.5 BND4 / save

| RVA | Роль |
|---|---|
| `0x25ab800` | разбор/сборка BND4 (итерация записей) |
| `0x25abcd0` | код с магией `BND4` |
| `0x2160424` | ссылка на строку `BND4`/`BHF4` |
| `0x1f8161` | `cmp edx,9` в save-slot switch |
| `0x1f818f` | проверка `FACE` |
| `0x1f80c0` | регион парсера save-структуры |
| `0x1f7200` | поиск по таблице (граница 0x12) |
| `0x1f7230` | get-by-index с `cmp eax,0x11` |

### 2.6 Ещё не найдено

| Функция | Статус |
|---|---|
| резолвер 3D-модели по `heroId`/`CharaInitParam` | **unknown** |
| активация character skill/ultimate (behavior/SpEffect) | **unknown** |
| commit выбора слота после UI `F` | **unknown** |

Для поиска использовать call-stack’и:
- `0xe87df0` (heroId): `0x200d2e`, `0x202837`, `0x202b12`, `0x202cb7`,
  `0x48b9c6`, `0x4d2387`, `0x4e2aee`, `0x4fd8bb`, `0x53c46a`, `0x6bc578`,
  `0x6bc7b7`, `0x8d0804`, `0x8d0ad1`;
- `0x20e780`/`0x20e860`: `0x6b1694`, `0x8858f2`, `0x9032dc`, `0xaa551f`,
  `0xaa97b8`, `0xaab67b`, `0xc384ef`, `0x6b15fe`, `0x9032ca`, `0x903613`,
  `0x903733`, `0x903963`, `0xc384de`;
- `0x8d4ec0`: `0x921b4d`, `0x94a39d`.

---

## 3. Структуры и смещения

### 3.1 `HeroParam` (размер `0xb0`)

| Поле | Смещение |
|---|---:|
| `unknown_2` | `0x08` |
| `properPortraitId` | `0x0c` |
| `simplePortraitId` | `0x10` |
| `characterUnlockFlag` | `0x14` |
| `characterNameId` | `0x18` |
| `characterSkillTitleId` | `0x1c` |
| `characterSkillSummaryId` | `0x20` |
| `characterSkillIconId` | `0x24` |
| `ultimateArtTitleId` | `0x28` |
| `ultimateArtSummaryId` | `0x2c` |
| `ultimateArtIconId` | `0x30` |
| `backgroundDescriptionId` | `0x34` |
| `heroStatusParamId` | `0x6c` |
| `passiveAbilityTitleId` | `0x7c` |
| `passiveAbilitySummaryId` | `0x80` |
| `passiveAbilityIconId` | `0x84` |
| `smallHudIconId` | `0x88` |
| `characterSkillDescriptionId` | `0x8c` |
| `ultimateArtDescriptionId` | `0x90` |
| `passiveAbilityDescriptionId` | `0x94` |

### 3.2 `CharaInitParam` (размер `0x140`)

| Поле | Смещение |
|---|---:|
| `equip_Wep_Right_1` | `0x04` |
| `equip_Wep_Right_2` | `0x08` |
| `equip_Wep_Left_1` | `0x0c` |
| `equip_Wep_Left_2` | `0x10` |
| `equip_Wep_Right_3` | `0x14` |
| `equip_Wep_Left_3` | `0x18` |
| `equip_Helm` | `0x1c` |
| `equip_Armer` | `0x20` |
| `equip_Gaunt` | `0x24` |
| `equip_Leg` | `0x28` |
| `characterSkillWeapon` | `0x4c` |
| `ultimateArtWeapon` | `0x50` |
| `heroId` | `0xde` |

### 3.3 `HeroStatusParam`

- размер `0x1c`;
- строки `heroId*10000 + 0..3`.

### 3.4 Менеджер слотов

| Поле | Смещение |
|---|---:|
| флаги (10 байт) | `+0x08` |
| записи слотов (10 × `0x2e0`) | `+0x18` |
| размер 10 записей | `0x1cc0` |
| полный character-буфер | `0x100000` |

### 3.5 Character object

| Поле | Смещение |
|---|---:|
| `heroId` | `+0xc7` |
| selected hero id (dialog) | `+0x9d70` |
| flag (dialog) | `+0x9d6c` |
| hero list (dialog) | `+0xa6d8` |
| UI list | `+0x960` |

### 3.6 HeroSelectDialog

| Поле | Смещение |
|---|---:|
| selected index | `+0xebc` |
| name text ID | `+0x1e04` |

### 3.7 Запись списка героев (0x38 байт)

Список героев для диалога выбора строится из `HeroMenuParam` и хранится
записями по `0x38` байт (см. `0x8d4ec0`, `0x8d4de0`/`0x8d4df0` — доступ по
индексу, `0x8d5190` — количество).

| Поле | Смещение |
|---|---:|
| vtable | `0x00` |
| данные `HeroParam`/`CharaInit` (2 qword) | `0x08`..`0x17` |
| dword-поля | `0x18`..`0x2c` |
| **`heroId` (u8)** | **`0x30`** |

Важно:
- `heroId` копируется из `CharaInitParam.heroId` **при построении списка**
  (список строится при открытии меню и сортируется по `heroId`);
- коммит выбора в хабе использует именно `heroId` из записи;
- подмена `CharaInitParam`/`HeroParam` во время наведения (после
  построения списка) на коммит **не влияет**;
- ряд с `heroId > 10` молча отклоняется; entry-patch, дающий записи
  валидный `heroId`, делает ряд выбираемым.

Семантика хаба: «Выбор персонажа» меняет **текущего** персонажа и пишет в
текущий save-слот (проверено: после выбора Executor изменилась
`USERDATA_0`, маска слотов не изменилась, side-file не создан). Это не
загрузка слота по `heroId`.

---

## 4. ID и формулы

Param type IDs:

| Param | ID |
|---|---:|
| `CharaInitParam` | `0x18` |
| `HeroStatusParam` | `0x19` |
| `HeroMenuParam` | `0xd1` |
| `HeroParam` | `0xda` |

Формулы:

```text
HeroParam row          = slot (1..)
HeroMenuParam row      = 1000*((slot+7)/8) + (slot-1)
CharaInit player row   = 50000 + 100*(slot-1)
CharaInit menu row     = 30000 + 100*(slot-1)
HeroStatus base        = slot*10000
HeroOperation base     = slot*100
TextBase               = 900000 + slot*100
```

Важно:
- `Slot` — это 1-based hero id (1..10 ванильные, 11+ кастомные).
- `CharaInitParam` ID `51000` игра мапит на индекс 10 → **Могильщица**.
- Свободного валидного ID для 11-го героя в диапазоне `50000..50900` нет.

---

## 5. Сейв `NR0000*.sl2`

BND4, 14 записей:

| Индекс | Размер | Назначение |
|---:|---:|---|
| `USERDATA_0..9` | 1 048 624 | character-слоты |
| `USERDATA_10` | 393 264 | маска 10 бит + Steam ID |
| `USERDATA_11..13` | 2.36 / 4.19 / 2.10 МБ | служебные |

Маска:
- паттерн `'\x00\x00FACE` (`0x27 00 00 46 41 43 45`);
- маска — 10 байт на `-61` от паттерна;
- в тестовом сейве маска на `0x1958`: `[1,0,0,0,0,0,0,0,0,0]`.

Шифрование/формат (по коду Save Editor):
- BND4 header 64 байта;
- entry header 32 байта;
- AES-CBC, ключ `DS2_KEY`:
  `18 f6 32 66 05 bd 17 8a 55 24 52 3a c0 a0 c6 09`;
- IV — первые 16 байт зашифрованных данных;
- MD5-checksum в конце decrypted payload;
- Steam ID в `USERDATA_10`.

Проверка/распаковка:
- `tools/NightreignSaveEditor`;
- `research/save_inspect.py` (использует packer из Save Editor).

---

## 6. Что уже захукано в плагине

| RVA | Hook/patch | Флаг |
|---|---|---|
| `0xe77ae0` | `entry_hook` | always |
| `0x9d8190` | `update_hook` | always |
| `0x20e780` | `slot_get_hook` | `test_slot10` |
| `0x20e860` | `slot_flag_get_hook` | `test_slot10` |
| `0x20ed90` | `slot_flag_clear_hook` | `test_slot10` |
| `0x20edb0` | `slot_flag_set_hook` | `test_slot10` |
| `0x20edd0` | `slot_init_hook` | `test_slot10` |
| `0x6b1609` | patch `09 → 0a` | `test_slot10` |
| `0xfa0610` | `read_char_buffer_hook` | `test_slot10` |
| `0xfa0da0` | `write_entry_hook` | `test_slot10` |
| `0x6b20e0` | `save_char_slot_hook` | `test_slot10` |
| `0x6b211d` | patch `09 → 0a` | `test_slot10` |

Логика entry/update:
- `entry_hook(out, idx)`:
  - вызывает оригинал;
  - если `*(out) == 2010` — при `test_patch_entry=1` патчит
    `*(out+8)+4` на `preview_chara_init`;
  - `set_mode(1)` вызывается **только если** `CUSTOM_SELECTED == 1`.
- `update_hook(this, ...)`:
  - читает `idx` из `this+0xebc`;
  - **не инициализирует параметры** на ванильных строках: `init_state`
    вызывается только когда выбрана кастомная строка;
  - `set_mode(1/0)` только по факту выбора кстомной строки.

Slot 10 (side-file):
- `read_char_buffer_hook(mgr, buf, size)`: при `slot == 10 && size >= 0x100000`
  читает `nr_hero_slot10.sav`; если файла нет — копирует буфер из
  `slot10_seed_slot` (по умолчанию 0) и возвращает успех;
- `save_char_slot_hook(slot)`: помечает контекст сохранения;
- `write_entry_hook(mgr, buf, idx)`: при `idx == 10` внутри
  `save_character_slot` пишет 1 МиБ в side-file и **не трогает** BND4
  (реальная `USERDATA_10` остаётся целой).

Swap:
- `HeroParam 11 → carrier`;
- `CharaInit 51000 → carrier` (heroId = carrier);
- `HeroStatus 110000..110003 → carrier base`;
- restore при выборе оригинала.

---

## 7. Конфиг плагина

Файл: `dist_plugin/natives/nr_hero_select_plugin.cfg`.

| Ключ | Смысл |
|---|---|
| `custom_index` | fallback UI-индекс кастомной строки |
| `test_patch_entry` | `1` — entry-патч; `0` — вариант B |
| `preview_chara_init` | ID, на который патчится `HeroMenuParam 2010` |
| `test_clear_perks` | обнулить тексты/иконки перков |
| `test_override_armor` | подменить броню |
| `test_override_weapon` | подменить оружие |
| `test_swap_status` | копировать `HeroStatusParam` |
| `blank_text_id` | значение для очищенных полей |
| `carrier_hero` | heroId носителя (1..10) |
| `carrier_hero_id` | heroId, который пишется в CharaInit |
| `carrier_chara_init` | player CharaInit row носителя |
| `carrier_chara_init_menu` | menu CharaInit row носителя |
| `carrier_status_base` | база HeroStatus носителя |
| `icon_proper` / `icon_simple` | портреты иконки |
| `armor_helm/armer/gaunt/leg` | броня |
| `weapon_right_1` | правое оружие |
| `disable_skills` | `-1` в ability weapons |
| `clear_descriptions` | обнулить длинные описания |
| `test_slot10` | включить экспериментальные хуки слота 10 |
| `slot10_file` | путь к side-file 11-го героя (пусто = рядом с DLL) |
| `slot10_seed_slot` | слот-донор для первого чтения буфера (0..9) |
| `enable_swap` | ставить ли хуки подмены строк (0 = отключить) |
| `swap_writes` | 0 = хуки только пробрасывают вызов (debug) |
| `enable_entry_hook` / `enable_update_hook` | раздельное включение детуров |
| `update_level` | 0..3, глубина логики в `0x9d8190` (debug) |

---

## 8. Инструменты и трассировка

### 8.1 Пути

| Инструмент | Путь |
|---|---|
| Ghidra | `tools/Ghidra/run-ghidra.cmd`, `tools/Ghidra/analyzeHeadless.cmd` |
| JDK 25 | `tools/JDK25/jdk-25.0.5+8` |
| x64dbg | `tools/x64dbg/release/x64/x64dbg.exe` |
| ReClass.NET | `tools/ReClass.NET/ReClass.NET_Launcher.exe` |
| Frida | `tools/frida/frida.cmd`, `tools/frida/frida-trace.cmd` |
| Save Editor | `tools/NightreignSaveEditor/.../Nightreign_Relic_Editor.exe` |
| Cheat Engine | `C:\Program Files\Cheat Engine` |
| innounp | `tools/downloads/innounp2/innounp.exe` |

### 8.2 Frida

Frida 17: `Module.findBaseAddress` удалён. Использовать:
```js
const base = Process.getModuleByName('nightreign.exe').base;
```

Хук:
```js
Interceptor.attach(base.add(0x20e780), {
  onEnter(args) {
    console.log('idx=' + this.context.rdx);
  },
  onLeave(retval) {
    console.log('ret=' + retval);
    console.log(Thread.backtrace(this.context, Backtracer.ACCURATE)
      .map(a => a + ' rva=0x' + a.sub(base).toString(16)));
  }
});
```

Полезно:
- `this.context.rcx/rdx/r8/r9` — аргументы;
- `this.returnAddress` — адрес возврата (в `onLeave`);
- `hexdump(ptr, {length: 0x40})`;
- `Memory.scan` для поиска паттернов.

Запуск:
```powershell
tools\frida\frida.cmd -p <pid> -l research\script.js
```

### 8.3 Ghidra

Полный автоанализ 118 МБ **падает** на `AddressTableAnalyzer`
(`AddressSet.intersect` / `removeNonSearchableMemory`). Это не OOM.

Рабочий обход — импорт **без анализа** и точечный disassemble/decompile:

```powershell
$env:GHIDRA_HEADLESS_MAXMEM='8G'
tools\Ghidra\analyzeHeadless.cmd research\ghidra_project NightreignTargets `
  -import research\nightreign.exe `
  -noanalysis `
  -postScript DecompileTargets.java `
  -scriptPath research\ghidra_scripts `
  -deleteProject
```

Скрипты:
- `research/ghidra_scripts/DecompileTargets.java` — слот-менеджер, list builder,
  character init, select/load, BND4;
- `research/ghidra_scripts/DecompileSavePath.java` — save/load path,
  0x6b1646/0x6b1260/0xfa03e0/0xfa0c40/0x6b24a0.

Логи:
- `research/ghidra_targets.log`;
- `research/ghidra_savepath.log`.

Важно:
- путь с пробелами ломает `.cmd` — копировать exe в `research/nightreign.exe`;
- скрипт сам вызывает `disassemble(addr)` и `createFunction(addr, name)`;
- для mid-function адресов (внутри switch) нужен отдельный диапазон/патч;
- capstone-скрипты `research/re_*.py` остаются для быстрых проверок.

### 8.4 Что дала декомпиляция save-path

- `0x6b15c0` (`slot_select_candidate(uint slot)`):
  - проверяет `slot_flag_get(mgr, slot)`;
  - проверяет `slot < 10`;
  - вызывает `0xfa03e0()` (save manager) и `0xfa0c40(mgr, slot)`;
  - при успехе ставит `[global+0xaf8] = 2`.
- `0xfa03e0` — getter singleton save-менеджера (глобал `0x14442f788`).
- `0xfa0c40` — загрузка файла слота:
  - проверяет `slot < 0xe` (14!);
  - вызывает `FUN_1425a3bc0(fileTable, slot + 7)`;
  - загружает запись, ставит `[mgr+4] = slot`.
- `0x6b1646` (`load_character_buffer(slot)`):
  - alloc `0x100000`;
  - `0x6b1260(buffer, 0x100000)` — проверка/чтение;
  - `0x1fe9a0` + `0x20e780` — summary слота;
  - `0x6b24a0(obj, buffer, 0x100000)` — разбор буфера.
- `0x6b1260`:
  - требует `[global+0xaf8] == 3`, иначе возвращает 0;
  - вызывает `0xfa0610(saveMgr, buffer, size)`.
- Вывод (уточнён в §8.5): `0xfa0610` действительно читает character-буфер, но
  чёрный экран при выборе героя в хабе возникал **до** этого вызова — из-за
  loader lock в хуке `0x9d8190`, а не из-за save-слота.

### 8.5 Что дала эта сессия (2026-11-09, вторая половина)

**Главная причина «чёрного экрана» и поломки выбора — не save-слот, а
`GetModuleHandleA` в горячем хуке.**
`GetModuleHandleA`/`GetModuleHandleExA` берут loader lock. Во время коммита
выбора игра грузит ассеты и держит этот lock; вызов из per-frame хука
(`0x9d8190`) блокирует главный поток → диалог/переход зависает, экран
чёрный, `Esc` возвращает в хаб. Симптом воспроизводился даже при выборе
**ванильного** героя, если в хуке вызывался `GetModuleHandleA`.

Решение: кэшировать базу модуля один раз в `me3_init`
(`AtomicUsize`), из хуков вызывать только кэш. После этого:
- ванильный выбор с полной логикой подмены работает;
- кастомный ряд больше не даёт чёрного экрана.

**Коммит выбора в хабе не идёт через save-функции.**
При `F` на ванильном/кастомном ряду `0x6b15c0`, `0xfa0c40`, `0x6b1646`,
`0xfa0610`, `0x6b20e0`, `0xfa0da0` не вызываются (проверено Frida).
Выбор ванильного героя применяется без загрузки slot-файла; выбор ряда 10
(heroId 11) **молча игнорируется** даже при `heroId=1/8` в его
`CharaInitParam`. Т.е. блокер коммита — не save-слот, а валидация/модель
героя (`HeroParam`/`CharaInitParam`/`CSHeroData`), вероятно резолвер модели.

Следствия для плана:
- side-file для slot 10 реализован и безопасен, но пока не задействован;
- следующий поиск — резолвер модели/валидация героя, а не save-менеджер.

### 8.7 Сборка списка героев (диалог выбора)

Два билдера:

- `0x9219c0` — вызывается из `0x91a4d9` (объект `r12`), строит список
  через `0x8d4ec0` (`0x921b4d`) и `0x9db9f0` (`0x921b91`);
- `0x94a210` — строит список **диалога выбора**:
  - `HeroMenuCount` (`0xe778e0`), для каждого индекса `i`:
    `HeroMenuEntry(out, i)` (`0xe77ae0`) → `charaInitParamId` `[out+8]+4`
    → `CharaInitById` (`0xe88090`) → `heroId` (`0xe87df0`) →
    `HeroParamByHeroId` (`0xe785b0`);
  - проверка `HeroParam+0x14` (unlock flag) и глобального условия;
  - `FUN_1408d4ec0(list, heroId, out)` — добавить запись 0x38;
  - `0x9db9f0` — настройка UI-списка;
  - выбор текущего героя по сравнению `item+8 == currentHeroId`.

`0x8d4ec0` принимает **heroId аргументом** (`rdx`). Для безопасной
подмены лучше патчить аргумент в хуке `0x8d4ec0`, а не память записей.

Важно: объект `param_1` в `0x94a210` может не совпадать с `this` из
`0x9d8190`; не писать в «список» по непроверенным смещениям (см.
`research/EXPERIMENTS.md`, E-10 — падение игры).



### 8.6 x64dbg / Cheat Engine

- Breakpoint на `0x20e780`, `0x20e860`, `0x6b15c0`, `0x9032c0`;
- смотреть `rcx/rdx` и call stack при `F` на 11-й строке;
- искать полный character-буфер `0x100000` и запись `USERDATA_*`;
- `VirtualProtect`/патчи — только на копии сейва.

---

## 9. Тестовые команды

```powershell
# запуск плагина
tools\me3\bin\me3.exe launch -p dist_plugin\profile.me3

# запуск замены Executor (тестовая, не финал)
tools\me3\bin\me3.exe launch -p dist_executor\profile.me3

# быстрый тест/скриншот
powershell -ExecutionPolicy Bypass -File scripts\select-hero.ps1 `
  -Profile dist_plugin\profile.me3 -Navigate "Down,Down" `
  -Screenshot research\test.png
```

Профили:
- `dist_plugin/profile.me3` — плагин + `savefile = "NR0000_hero_test.sl2"`;
- `dist_executor/profile.me3` — замена Executor + тот же тестовый сейв.

---

## 10. Гочи и ограничения

- **Никогда не вызывать `GetModuleHandleA`/`GetModuleHandleExA` из хуков.**
  Они берут loader lock; во время загрузки ассетов/коммита это вешает
  главный поток (чёрный экран). Кэшировать базу в `me3_init`.
- **`0xfa0610` общий** для character-буфера (`0x100000`) и записи маски
  (`0x60000`). Фильтровать по размеру, иначе ломается загрузка сейва.
- **Не писать в «список героев» по недоказанным смещениям.** Запись в
  `dialog+0x1750` без проверки vtable/границ уронила игру. Безопаснее
  патчить аргумент `heroId` в хуке `0x8d4ec0(list, heroId, out)`.
- **RVA vs file offset.** В `pefile` использовать `get_offset_from_rva`;
  в файле и памяти адреса разные.
- **ASLR.** Только `module_base + RVA`.
- **Детур на середину функции** может упасть; для `cmp` — патч байтов.
- **`$PID` в PowerShell** — read-only; использовать `$gamePid`.
- **GitHub/curl**: `CRYPT_E_REVOCATION_OFFLINE` → `--ssl-no-revoke`.
- **Ghidra full analysis** падает; нужен точечный подход.
- **Param writes** в рантайме могут конфликтовать с чтением; всегда
  снимать snapshot и восстанавливать.
- **Сейв 10 слотов**: summary `0x2e0` ≠ полный character `0x100000`.
- **`Esc` после чёрного экрана** загружает хаб, но с **предыдущим** героем;
  это не успех выбора 11-го.
- **Навыки**: `spEffectId=-1`/ability weapon `-1` не убирают эффект;
  нужен хук активации.
- **Модель**: `heroId 11` не резолвится; копирование `CharaInit` не помогает.
- **Экипировка существующего персонажа** хранится в сейве; `CharaInit`
  влияет на нового персонажа/стартовый пресет.
- **Онлайн запрещён**; EAC не загружать; только офлайн и копия сейва.

---

## 11. Чек-лист нового хука

1. Определить RVA и сигнатуру (ABI, аргументы, возврат).
2. Проверить пролог функции (≥5 байт) для `GenericDetour`.
3. Снять snapshot изменяемых строк/полей.
4. Написать хук с `detour.call` и логированием только изменений.
5. Восстанавливать данные при выходе из режима.
6. Проверить на копии сейва; `NR0000.sl2` не трогать.
7. Записать RVA/сигнатуру/смещения в этот файл.
8. Добавить в план этап/проверку.
