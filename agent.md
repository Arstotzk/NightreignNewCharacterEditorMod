# agent.md — Nightreign New Character Editor

## Разделение репозиториев

NightreignNewCharacterEditorMod и NightreignCuervoCharacter теперь отдельные Git-репозитории. Здесь остаются общий сборщик, схема пакетов, hero_select.dll и heroes/example. Рабочие исходники Куэрво, его Lua, cuervo.dll, упаковка и профиль play-mod находятся в D:\OtherProjects\NightreignCuervoCharacter.

Зависимость идёт от персонажа к библиотеке. Сборка общего примера должна работать без файлов Куэрво. Изменения в общих API и инструментах вносятся здесь, изменения конкретных способностей — в репозитории персонажа. Исторические записи ниже описывают состояние проекта до разделения.

Версию DLL бери из Cargo.toml и встраивай в Windows VERSIONINFO. Поднимай её отдельным коммитом только после публикации релиза. Сейвы, извлечённые игровые ресурсы и результаты автотестов остаются локальными.

Живой документ проекта. Обновляется по мере исследования и разработки.

## 0. ГЛАВНОЕ ТРЕБОВАНИЕ (не менять!)

**Нужен отдельный 11-й играбельный персонаж. Без замены кого-либо из 10
оригинальных героев.** Все 10 ванильных героев должны оставаться
выбираемыми и неизменными, а новый персонаж должен быть 11-м отдельным
слотом/строкой.

Запрещены как финальный результат:

- `replaceHero` / замена Уайлдера, Палача или любого другого героя;
- carrier-подмена, при которой новый герой живёт в save-слоте ванильного
  героя;
- «работает, но оригинальный герой больше недоступен».

Разрешается:

- изменять `regulation.bin`, msg/FMG, UI/GFX;
- патчить/хукать `nightreign.exe` и save-формат;
- добавлять новые save-слоты/BND4-записи;
- делать нативные DLL-хуки и расширять лимит 10 персонажей.

Критерий готовности: в меню выбора 10 оригинальных героев + 11-й отдельный
герой; выбор 11-го не меняет и не перезаписывает сейвы оригиналов.

**Подробный пошаговый план:** `docs/ADD_NEW_HERO_PLAN.md`.
**Технический справочник по хукам (RVA, сигнатуры, структуры, гочи):**
`docs/HOOKS_REFERENCE.md`.

## 1. Цель проекта

Создать мод и утилиту, которые позволяют **добавлять новых играбельных персонажей (Nightfarers) в Elden Ring: Nightreign**, а не заменять существующих. Новый персонаж должен появляться в меню выбора персонажа отдельным слотом.

Конечная цель — утилита, которая:
1. принимает описание нового персонажа (имя, статы, скиллы, внешность/модель, иконки, тексты);
2. генерирует все необходимые строки параметров и файлы;
3. собирает валидный мод-пакет для me3;
4. не требует ручного редактирования десятков параметров.

### 1.1 Архитектура: framework vs hero content

Проект разделён на две части:
- **Framework** — переиспользуемые инструменты и мод-каркас (`NrCore`, `NrHeroBuilder`, runtime, docs).
- **Hero packs** — папки `heroes/<guid>/hero.json` + ассеты; наш герой — `heroes/cuervo`.

Модер скачивает framework, добавляет свой hero pack, запускает builder и получает `dist/`.

Подробно:
- `docs/ROADMAP.md` — поэтапный план.
- `docs/ARCHITECTURE.md` — устройство framework, ID, пайплайн.
- `docs/ADDING_A_HERO.md` — инструкция для модеров (English).
- `docs/hero.schema.json` — JSON-схема конфига.
- `docs/STATS.md` — ванильные статы, бюджет и итоговые числа Cuervo.
- `docs/NEW_CHARACTER_RESEARCH.md` — почему 11-й слот не выбирается и план глубокого модинга (DLL/save edit/замена героя).
- `docs/SKILLS_WEAPON_PLAN.md` — план: двойной прыжок, навык Mist Raven, ульта, оружие Smithscript Cirque из DLC ER (поэтапные проверки).
- `docs/BACKLOG.md` — задачи на доработку (включая скроллбар для >15 героев).
- `heroes/cuervo/hero.json` — конфиг нашего героя (черновой).

## 2. Текущее состояние (2026-11-08)

- Игра установлена, версия **1.03.3.0 Worldwide** (калибровка 1.03.5).
- Исследована структура параметров персонажей.
- Собран прототип утилиты `NrParamTool` (C#): чтение/запись `.param`, дамп в JSON, клонирование героя.
- Собран `NrRegTool` (C#): decrypt/encrypt `regulation.bin` через `SFUtil`, extract/apply параметров.
- **Пайплайн сборки валиден:** `regulation.bin`, перепакованный через `SFUtil`, игра принимает; roundtrip без изменений доходит до меню выбора персонажа.
- **11-й герой успешно добавлен и отображается в меню выбора персонажа** отдельным слотом (клон Wylder). Замена существующих героев не требуется.
- Герой назван **Cuervo** («ворон»); конфиг: `heroes/cuervo/hero.json`, идентичность — только `guid`, без `id`/`slot`.
- **Уникальное имя работает:** FMG `288100` и `HeroParam.characterNameId` подтверждены; в текущей тестовой сборке временно отображается «Новый герой». Целевое имя — **Cuervo** («ворон»), будет применено при пересборке через builder.
- Запланировано: слоты и все ID генерируются builder'ом через `registry.json`; игрок добавляет hero pack и запускает launcher.
- UI: выбрано направление — **визуальный скроллбар**, метку «NEW» не добавляем; новые герои остаются снизу. Fallback — сетка 5×3.
- Статы Cuervo: **Vig 46, Mind 16, End 42, Str 18, Dex 58, Int 8, Fai 8, Arc 16** (15 ур.).
- Скиллы: character skill по мотивам **Mist Raven (Sekiro)** — присед-уворот, телепорт за спину цели, прыжковый удар; пассивка — **двойной прыжок** (DLL); ultimate — **slam + добивание**.
- Внешность: **Raptor's Set** (шлем+броня, шлем показываем) + **Thiollier's Set** (руки+ноги), мужская модель; порт из ER.
- Оружие: **Smithscript Cirque** (ER DLC), порт модели + мувсета.
- Локализация MVP: **EN + RU**; портрет/иконки — художник позже (на MVP заглушки/реюз).
- Тест выбора/сейва: **копия сейва + safe-uninstall**.
- **Отдельный `CuervoLauncher.exe` не нужен:** на MVP тестируем офлайн через `me3` (EAC не загружается); Seamless Coop — отдельный этап после MVP.
- Найден и описан мод для будущих онлайн-тестов: **Seamless Co-op (Nightreign) 1.13** (Nexus mod 3), совместим с 1.03.3; не подключается к официальным серверам, отдельные сейвы, EAC не запускается. См. `docs/ONLINE.md`.
- Скачивание Seamless Coop требует аккаунта Nexus; архив нужно положить в `tools/downloads/`.
- Sekiro будет установлен для Mist Raven; ER + DLC — для брони и оружия. Двойной прыжок — DLL-плагин.
- **Этап 0 выполнен (2026-11-08):** общая логика вынесена в `src/NrCore`; `NrHeroBuilder` собирает пакет из `hero.json`; абсолютные пути убраны; версия зафиксирована в `framework/vendor/versions.json`; baseline воспроизводится `scripts/build-baseline.ps1` и проверяется `NrHeroBuilder verify`.
- **Проверка Stage 0:** параметры собранного `mod/baseline` побайтово совпадают с прежним ручным `mod/hero11name`; имена EN/RU присутствуют в `CL_MenuText.fmg` и `CL_MenuText_dlc01.fmg`.
- **Этап 1 выполнен (2026-11-08):** `NrHeroBuilder` сканирует `heroes/`, ведёт `build/registry.json` (GUID → слот, `nextSlot`), поддерживает папки и одиночные `*.hero.json`, собирает один `regulation.bin` + FMG для всех 15 языков, пишет `dist/profile.me3` и `dist/README.md`.
- **Проверка Stage 1:** в игре видны **Cuervo (слот 11)** и **Example Hero (слот 12)** с корректными RU-именами/описаниями; `NrHeroBuilder verify` — 526 проверок, 0 ошибок.
- **Этап 1.5 выполнен (2026-11-08):** сетка выбора расширена до **5×3 (15 слотов)**; все 10 ванильных героев остаются на первых двух рядах, новые — в третьем. UI-оверрайд генерируется `scripts/build-ui-overrides.ps1` и попадает в `dist/menu/`.
- **Проверка Stage 1.5:** в игре видны 11 героев (Cuervo один в третьем ряду) и 12 героев (Cuervo + Example во третьем ряду) без прокрутки.
- Для быстрых тестов добавлены `scripts/game_state.py` (определение экрана по скриншоту), `scripts/fast-test.ps1` (запуск → главное меню → выбор персонажа → скриншот), `scripts/select-hero.ps1` (выбор любого слота, подтверждение и повторное открытие) и `scripts/game-input.ps1` (SendInput, надёжный фокус).
- Подготовлен план развития и документация: `docs/ROADMAP.md`, `docs/ARCHITECTURE.md`, `docs/ADDING_A_HERO.md`, `docs/hero.schema.json`.
- Создан черновой конфиг героя: `heroes/cuervo/hero.json`.
- **Этап 2 в разработке (2026-11-08):** builder применяет `stats.levels` по умолчанию к `HeroStatusParam`, `CharaInitParam` и грейдам `HeroMenuParam`; добавлены `NrHeroBuilder stats`, бюджет статов и `docs/STATS.md`. Осталось подтвердить статы/грейды в новом походе.
- **Блокер (2026-11-08):** кастомный 11-й герой отображается, но **не выбирается** — после `F` игра оставляет прежнего героя (Recluse). Проверены 5×3 UI, ванильная 5×2, `HeroMenuParam` 1008, клон Recluse, `PersonalScenarioParam` — не помогло. Хаб использует `CharaInitParam`, выбор ванильных героев работает. Подробности и план — `docs/NEW_CHARACTER_RESEARCH.md`.
- **Путь A реализован и проверен (2026-11-08):** в `hero.json` добавлен режим `replaceHero`. Пак перезаписывает строки существующего ванильного героя, а не создаёт слот. `heroes/cuervo/replace.hero.json` + `dist_replace`: слот Wylder показывает «Куэрво», после `F` выбор применяется и сохраняется, в хабе HP 160 / FP 65 / Stamina 60 (уровень 1). **Это только диагностический обход и не цель мода:** ванильный Wylder заменяется.
- **Data-only алиас проверен (2026-11-08):** `CharaInitParam.heroId=1` делает 11-ю строку выбираемой, но игра подставляет данные Wylder (имя/навыки/статы HP 180/65/54) и пишет в его слот сейва (`USER_DATA000`). `heroId=0` строка исчезает. Вывод: без нативного хука нельзя сохранить 10 оригиналов и добавить отдельного 11-го. Детали — `docs/NEW_CHARACTER_RESEARCH.md` §0.2–0.3.
- **Frida-анализ (2026-11-08):** в объекте `HeroSelectDialog` выбранный индекс — `+0xebc` (10 для slot 11, 0 для Wylder), ID текста имени — `+0x1e04` (901100/288050). Vtable `HeroSelectDialog` = RVA `0x2c5c8d8`, `HeroSelectViewModel` = `0x2c484b8`, `CSHeroData` = `0x2be41f8`. Это отправная точка для me3-плагина.
- **Runtime-патч индекса (2026-11-08):** патч `+0xebc` через Frida (10→0/9) выбор **не меняет** — это только UI-индекс. Найден аксессор таблицы героев RVA `0xe77ae0`; entry — строка `HeroMenuParam`. Патч `entry+4` (`charaInitParamId`) 51000→50000 делает 11-ю строку Wylder и выбор применяется. Значит, плагин должен хукать `charaInitParamId → CharaInitParam.heroId`/загрузку данных, а не индекс.
- **Плагин hero-select, тестовая доработка (2026-11-09):** добавлены флаги в `dist_plugin/natives/nr_hero_select_plugin.cfg` (`test_clear_perks`, `test_override_armor`, `test_override_weapon`, `test_patch_entry`, `test_swap_status`), логирование полей до/после swap, очистка перков Wylder, подмена брони на Recluse и оружия на посох Recluse. Исправлены смещения `HeroParam` (`skillTitle 0x1c`, `statusId 0x6c`, `unlock 0x14`); старые значения писали в `midPadding`. Реализован вариант B без entry-патча (`test_patch_entry=0`) с подменой `CharaInitParam 51000/31000.heroId` в `update_hook`. Сейвы забэкаплены в `backup/saves_20261109_000849/`. Детали — `docs/HERO_SELECT_PLUGIN_PLAN.md`.
- **Рабочий результат replace-теста (2026-11-09):** собран `dist_executor` из `heroes-diagnostic/cuervo_executor/hero.json`: замена Executor на «Куэрво» с иконкой Guardian, моделью Executor, бронёй Executor, оружием Scholar, пустыми навыками (`characterSkillWeapon/ultimateArtWeapon=-1`, `spEffectId=-1`) и кастомными текстами. Builder научился применять `appearance.armor`, `appearance.iconHero`, `weapon.*`, `skills.disable` и тексты `HeroOperationExplanationParam`. Профиль: `dist_executor/profile.me3` (`savefile=NR0000_hero_test.sl2`). Это замена одного героя, не 11-й слот.
- **Глубокий RE-анализ (2026-11-09):** найдены функции построения списка героев (`0x9219c0`), `HeroParam` по `heroId` (`0xe785b0`), append записи (`0x8d4ec0`), UI-список (`0x9db9a0`), инициализация character object (`0x2027a0`). В них нет проверки `heroId <= 10`: список и `HeroParam` допускают 11-го героя. Жёсткий предел — save: BND4 содержит 10 character-слотов (`USERDATA_0..9`, 10-битная маска), `USERDATA_10` — маска/Steam ID, `11..13` — служебные. Frida-хук геттера текущего `heroId` на 11 не переключил UI. Вывод: настоящий 11-й герой требует патча save-менеджера + UI/модель-резолвера, data-only недостаточно. Инструменты: `tools/RE_TOOLS.md` (Ghidra 12.2, x64dbg, ReClass.NET, Frida, Save Editor; Cheat Engine поставлен пользователем в `C:\Program Files\Cheat Engine`).
- **Выбор 11-го героя решён (2026-11-11).** Вывод про save-лимит выше ошибочен: `USERDATA_0..9` — слоты сохранения (как в ER), не классы. Настоящий блокер — таблица `std::map<heroId, charaInitId>` (`0x1e55c0`), в которой есть только 10 ванильных героев; задача смены героя (`0x7fb130`) при `-1` молча выходит. Плагин переписан: один хук на `0x1e55c0`, для `heroId >= 11` возвращает `50000+100*(heroId-1)`. Проверено в игре: превью есть, `F` применяет Cuervo (`heroId 11`), статы из его `CharaInitParam`, Уайлдер не изменён, выбор переживает перезапуск, `NR0000.sl2` не тронут. Старые хуки (carrier-swap, slot 10, side-file, save-хуки, конфиг) удалены. Подробности — `docs/PROJECT_ANALYSIS.md` §8, `docs/HERO_SELECT_PLUGIN.md`.
- **Модель, оружие, тексты, иконки (2026-11-11).** Cuervo клонируется со Стража (`cloneFrom: guardian`: броня `5001000..`, `tUnknown_1=11` — вероятно тип тела, масштаб 1.15), оружие — Крюки-когти `22000000`. Builder пишет длинные описания способностей (текст `+8..+10`, видны в «Визуальном кодексе», вид `1`) и ID иконок `45000+10*(slot-11)+kind` (0 портрет, 1–4 малый портрет с тинтами, 5 навык, 6 ульта, 7 пассивка, 8 HUD, 9 эмблема); `scripts/build_hero_icons.py` собирает PNG пака в DXT5-атлас `SB_MenuIcon_Mod_0` в `menu/01_common_{h,l}`. Проверено в игре: портрет и иконки P/S/U в меню, статусе и кодексе, тело Стража, когти в хабе. Известно: превью в меню держит алебарду и щит Стража, картинка в кодексе — Могильщица, «Особый эффект» (пассивка) пуст. Диагностический пак `cuervo_executor` (замена Палача) вынесен в `heroes-diagnostic/`, чтобы не попадал в общую сборку.

- **Способности, этапы 0–1 (2026-11-11, `docs/SKILLS_WEAPON_PLAN.md`).** Этап 0: DSLuaDecompiler 1.1.5 (ElaDiDu) и DSAnimStudio V5 в `tools/` (`scripts/install-re-tools.ps1`); `NrArchiveTool --game nr|er|sdt` (ER Data0–3/DLC, Sekiro); игра принимает `c0000.hks` исходным текстом — `scripts/build-hks.ps1` собирает его из ванили + `framework/hks/*.lua`, `scripts/hks_fix.py` чинит ошибку декомпилятора (без неё герой не двигается). Roundtrip проверен на тренировочной площадке: Cuervo, Уайлдер, Страж, Example Hero ходят/прыгают/атакуют. Этап 1: пассивки NR — резидентные SpEffect брони (не по `heroId`; у Стража «Особый эффект» тоже пуст). Builder даёт паку с `skills.passive` маркер `SpEffect 700000+1000·(slot−1)` (Cuervo 710000) на копии шлема `5100000+1000·(slot−11)`; в статусе Cuervo — «Двойной прыжок». HKS-аддон `cuervo_double_jump.lua`: второй прыжок в воздухе один раз за полёт. Проверено в «Саду»: Cuervo — двойной, не тройной; Уайлдер/Страж — без изменений. **2026-11-12:** второй прыжок — толчок от стены без стены (вариант «стена сзади, толчок вперёд», инерция сохраняется), у стены цепляется с ванильным отскоком (три подъёма), на взлёте SpEffect `PassiveDodgeSpEffect` (маркер+1, Cuervo 710001: копия защиты Raptor of the Mists `1570` на 0,6 с + перья FFX `440705`). Игра читает собранный `dist_plugin/action/script/c0000.hks` — после правки Lua нужен `build-hks.ps1` и перезапуск. Детали и ручки — `docs/DOUBLE_JUMP_TUNING.md`. Тест-скрипты: `arena-test.ps1`, `move-test.ps1`, `burst.py`, `quit-game.ps1`. Прыжок — Space; атаки только на тренировочной площадке (карта → «Арена для поединков»).

## 3. Окружение и пути

### Игра
- Установка: `C:\Program Files (x86)\Steam\steamapps\common\ELDEN RING NIGHTREIGN\Game`
- `nightreign.exe` — 118 835 320 байт
- `regulation.bin` — 1 974 720 байт (оригинал)
- Архивы: `data0..3.bhd/.bdt`, `dlc01.bhd/.bdt`
- EAC: `easyanticheat`, запуск через `start_protected_game.exe` (в модах не используется)

### Инструменты (в проекте, не установлены в систему)
| Инструмент | Версия | Путь | Назначение |
|---|---|---|---|
| me3 | 0.13.0 | `tools/me3` | загрузчик модов, offline, обход EAC в памяти |
| Smithbox | 2.2.6 | `tools/Smithbox` | paramdefs NR, GUI-редактор, `Andre.SoulsFormats.dll` |
| WitchyBND | 3.0.1.0 | `tools/WitchyBND` | распаковка/перепаковка BND, PARAM (для `regulation.bin` NR перепаковка оказалась невалидной) |
| Nuxe | 1.2.1 | `tools/Nuxe` | распаковка BHD/BHDT (GUI) |
| NrRegTool | прототип | `src/NrRegTool` | decrypt/encrypt `regulation.bin` через `SFUtil`, extract/apply параметров |
| NrArchiveTool | прототип | `src/NrArchiveTool` | чтение/извлечение файлов из BHD/BHDT через `BinderArchive` + NR-словарь |
| FmgTool | прототип | `src/FmgTool` | чтение/правка/добавление записей FMG |
| NrCore | Stage 1 | `src/NrCore` | общая библиотека: params, regulation, FMG, msg-биндеры, BHD/BHDT, версии, ID, registry, конфиг, clone/build/verify |
| NrHeroBuilder | Stage 2 | `src/NrHeroBuilder` | CLI `build` / `verify` / `stats` / `version` / `list-packs` |
| FFDec | 26.4.0 | `tools/FFDec` | Scaleform GFX → XML → GFX (UI-оверрайд) |
| Temurin JRE | 21.0.13 | `tools/jre` | Java для FFDec |
| Ghidra | 12.2 | `tools/Ghidra` (`run-ghidra.cmd`) | декомпилятор, RTTI, поиск функций |
| Temurin JDK | 25.0.5 | `tools/JDK25` | JDK для Ghidra 12.2 |
| x64dbg | 2026.05.27 | `tools/x64dbg` | отладчик, брейкпоинты на аксессорах/heroId |
| ReClass.NET | 1.2 | `tools/ReClass.NET` | восстановление C++ структур |
| Frida | 17.26.2 | `tools/frida` (`frida.cmd`) | трассировка вызовов/аргументов |
| Nightreign Save Editor | 4.6.6 | `tools/NightreignSaveEditor` | разбор/редактирование слотов сейва |
| innounp | 2.71 | `tools/downloads/innounp2` | распаковка Inno Setup инсталляторов |
| build-dist.ps1 | Stage 1.5 | `scripts` | собрать все паки в один `dist/`, проверить и добавить UI-оверрайд |
| build-ui-overrides.ps1 | Stage 1.5 | `scripts` | добавить третий ряд в `02_600` / `02_810` |
| extract_character_art.py | утилита | `scripts` | выгрузить все картинки ванильных героев в `character_art/` |
| game-input.ps1 | тест | `scripts` | быстрый ввод клавиш (SendInput + надёжный фокус) |
| game_state.py | тест | `scripts` | определить экран по скриншоту (title/dialog/mainmenu/hub/charselect) |
| fast-test.ps1 | тест | `scripts` | запуск → главное меню → выбор персонажа → скриншот без фиксированных 30–45 с |
| .NET SDK | 10.0.301 | система | сборка утилиты |
| Python | 3.12.10 | система | вспомогательные скрипты |
| Node.js | установлен | система | вспомогательные скрипты |

Подробности по RE-инструментам и путям запуска: `tools/RE_TOOLS.md`.
Cheat Engine не установлен автоматически: официальный установщик — это
product-downloader с бандлами, ставить вручную с отказом от дополнений.

### Бэкапы
- Оригинальный `regulation.bin`: `research/vanilla/regulation.bin`
- Оригинальные параметры: `research/vanilla/params/` (253 `.param` + `_witchy-bnd4.xml`)
- Сохранения: `backup/saves_20261108_121243/`
  - источник: `C:\Users\Данил\AppData\Roaming\Nightreign\76561198057471168\`
- Правила безопасности: `docs/SAFETY.md`

### Рабочая структура
```
agent.md
backup/                 бэкапы сохранений
docs/                   документация
mod/
  files/                тестовый пакет: regulation.bin с 11-м героем
  empty/                пустой пакет для baseline-теста
research/
  vanilla/              оригинальный regulation + распакованные параметры
  work/                 рабочая копия параметров и собранный regulation.bin
  json/                 дампы параметров в JSON
scripts/                запуск, скриншоты
src/NrParamTool/        утилита работы с параметрами
tools/                  me3, Smithbox, WitchyBND, Nuxe
```

## 4. Как запускать и тестировать

### Запуск с модом (только офлайн)
```powershell
tools\me3\bin\me3.exe launch -g nightreign --package dist
```
me3 по умолчанию:
- `start_online = false` (матчмейкинг выключен);
- EAC не загружается (запускается `nightreign.exe`, не `start_protected_game.exe`);
- файлы игры не меняются, `regulation.bin` подменяется виртуально.

### Быстрый тест выбора персонажа
```powershell
# 12 героев (dist): Example Hero (слот 12) — Down; Cuervo (слот 11) — Down,Left
powershell -ExecutionPolicy Bypass -File scripts\fast-test.ps1 -Package dist -Slot 12

# 11 героев (только Cuervo): Left,Down
powershell -ExecutionPolicy Bypass -File scripts\fast-test.ps1 -Package dist_11 -Slot 11 -Navigate "Left,Down"

# -NoLaunch -FromHub — если игра уже в хабе; -Quit — закрыть после скриншота

# Плагин и отдельный сейв: запускать через profile.me3, не через -Package
powershell -ExecutionPolicy Bypass -File scripts\fast-test.ps1 -Profile dist_plugin\profile.me3 -Slot 11 -Quit
powershell -ExecutionPolicy Bypass -File scripts\select-hero.ps1 -Profile dist_plugin\profile.me3 -Navigate "Right" -Confirm -Quit
```
`fast-test.ps1` определяет экран по скриншоту (`game_state.py`) и не ждёт
фиксированные 30–45 с. Важно: перед захватом экрана игра должна быть в фокусе;
скрипт делает это сам. `-Profile` использует `profile.me3` целиком (включая
`savefile` и native-плагин), поэтому для тестов плагина не применяйте
`-Package` — иначе игра возьмёт обычный `NR0000.sl2`.

### Вход в меню выбора персонажа вручную
1. Загрузиться в Roundtable Hold.
2. Нажать `M` — открывается карта с быстрым доступом.
3. Нажать `↓` (Arrow Down) — выбрать пункт «Выбор персонажа» (в списке он второй).
4. Нажать `F` — открыть выбор персонажа.
5. В меню: стрелки — выбор героя, `F` — подтвердить, `Q` — закрыть.
6. Сетка 5×3: ванильные 10 героев — первые два ряда, новые — третий ряд.
   Текущий герой (Recluse) находится в ряду 2, колонке 2; `Down` ведёт к слоту 12.

**Важно для автоматизации:** игра принимает скан-коды; используем `SendInput`
с VK+scan и extended-флагом для стрелок. `SendInput`/фокус реализованы в
`scripts/game-input.ps1`. Первое нажатие после запуска иногда теряется —
`fast-test.ps1` повторяет Enter/F до смены экрана.

### Скриншоты и управление
- Скриншот: `scripts/screenshot.ps1` (запускать с `-ExecutionPolicy Bypass`).
- Управление: `scripts/game-input.ps1` (SendInput + AttachThreadInput/SetFocus).
- Не убивать процесс игры, если он запущен пользователем вручную.

## 5. Модель данных персонажа

Персонаж в Nightreign — это набор строк в нескольких параметрах. Все ID ниже подтверждены дампом ванильного `regulation.bin` (версия 1.03.3).

### 5.1 HeroParam — «сущность» героя
`heroId` = ID строки. Ванильные герои:

| heroId | Имя | unlock flag |
|---|---|---|
| 1 | Wylder | 0 |
| 2 | Guardian | 0 |
| 3 | Ironeye | 0 |
| 4 | Duchess | 6031 |
| 5 | Raider | 0 |
| 6 | Revenant | 6037 |
| 7 | Recluse | 0 |
| 8 | Executor | 0 |
| 9 | Scholar (DLC) | 6038 |
| 10 | Undertaker (DLC) | 6039 |

Ключевые поля:
- `unknown_1` — вероятно, версия/флаг (у всех 1);
- `unknown_2` — дублирует heroId;
- `properPortraitId`, `simplePortraitId` — портреты (41000+10·(id−1), 41600+10·(id−1));
- `characterUnlockFlag` — 0 = всегда открыт;
- `characterNameId`, `characterSkillTitleId/SummaryId/IconId`, `ultimateArtTitleId/SummaryId/IconId`, `backgroundDescriptionId`;
- `heroStatusParamId` — базовая строка статов (heroId·10000);
- `characterAbilityCooldown`, `characterAbilityUsageCount`;
- `passiveAbilityTitleId/SummaryId/IconId`, `smallHudIconId`.

### 5.2 HeroMenuParam — запись в меню выбора
ID строк: `1000..1007` для героев 1–8, `2008..2009` для героев 9–10.
Похоже на схему «страница/группа + сквозной индекс»: `1000·ceil(heroId/8) + (heroId−1)`.
Для 11-го героя предлагается `2010`.

Поля:
- `charaInitParamId` — ссылка на `CharaInitParam` (50000+100·(heroId−1));
- `characterSelectPoseAnim`, `characterSelectCameraId`;
- `changeGarbCameraId`, `changeGarbPoseAnim`;
- `hpGrade`, `fpGrade`, `staminaGrade`, `strengthGrade`, `dexterityGrade`, `intelligenceGrade`, `faithGrade`, `arcaneGrade`.

### 5.3 CharaInitParam — статы, экипировка, скиллы
Два набора строк:
- `50000 + 100·(heroId−1)` — «Player: …», используется меню (`HeroMenuParam.charaInitParamId`);
- `30000 + 100·(heroId−1)` — альтернативный/тренировочный набор.

Ключевые поля:
- `heroId`;
- `heroSelectionBackgroundId` (49000+100·(heroId−1));
- `characterSkillWeapon`, `ultimateArtWeapon`, `passiveAbilityWeapon` — ID оружия, реализующего способности (например, 60000000 / 60010000 у Wylder);
- `soulLv`, `baseVit/Wil/End/Str/Dex/Mag/Fai/Luc`, `soul`;
- `equip_Wep_*`, `equip_Helm/Armer/Gaunt/Leg`, `equip_Spell_*`, `item_*`;
- `CharacterScale`;
- **Правило:** выбор брони (`appearance.armor` в `hero.json` → `equip_Helm/Armer/Gaunt/Leg`) задаёт поглощение урона и сопротивления недугам героя (`EquipParamProtector.*DamageCutRate`, `resist*`). Сменил броню — сменились сопротивления. Таблица по героям: `docs/RESISTANCES.md`;
- `tetUnknown_*` — неизвестные, требуют исследования.

### 5.4 HeroStatusParam — статы по уровням
4 строки на героя: `heroId·10000 + 0..3` = уровни 1, 2, 12, 15.
Поля: `totalLevel`, `statVigor/Mind/Endurance/Strength/Dexterity/Intelligence/Faith/Arcane`, `unknown_4/5/6`.

### 5.5 HeroOperationExplanationParam — подсказки способностей
3 строки на героя: `heroId·100 + 0..2` = passive / character skill / ultimate art.
Поля: `heroId`, `displaySlot`, `hintTextId`, `spEffectId`, `shortcutTextId`.

### 5.6 Прочие связанные параметры
- `HeroMenuCameraParam` — 6 камер (1–3 выбор персонажа, 4–6 смена одежды).
- `SwordArtsParam` / `SwordArtsTableParam` — искусство оружия/способности.
- `SpEffectParam`, `EquipParamWeapon`, `AtkParam_Pc` — эффекты и оружие способностей.
- Тексты — FMG (нужна распаковка `msg`).
- Портреты/иконки — TPF/меню-ассеты (нужна распаковка архивов).

### 5.7 Текстовые ID (пример Wylder)
- имя: 288050 (+1 на героя);
- skill title: 411010, summary: 412000, icon: 41150;
- ultimate title: 413010, summary: 414000, icon: 41200;
- background: 138500.

Тексты меню лежат в `msg/<lang>/menu_dlc01.msgbnd.dcx` → `CL_MenuText.fmg` (базовые) и `CL_MenuText_dlc01.fmg` (DLC).
Для нового героя использован свободный ID **288100**:
- `CL_MenuText.fmg` и `CL_MenuText_dlc01.fmg` (rusru): «Новый герой»;
- те же файлы (engus): «New Hero»;
- `HeroParam.characterNameId = 288100`.

Другие языки (deude, frafr, itait, jpnjp, korkr, polpl, porbr, spaar, spaes, thath, zhocn, zhotw) пока не заполнены — при необходимости добавить тот же ID.

## 6. Пайплайн сборки мода

**Важно:** WitchyBND перепаковывает `regulation.bin` NR в файл, который игра не принимает (краш `c0000005`). Рабочий путь — через `Andre.SoulsFormats.SFUtil.DecryptNightreignRegulation` / `EncryptNightreignRegulation` (ключ `Keys.NR_REGULATION_KEY`, AES-CBC, DCX_ZSTD).

```
оригинальный regulation.bin
  → NrRegTool extract  → params/*.param (252 файла)
  → копия в work/
  → NrParamTool clone-hero (правка .param)
  → NrRegTool apply    → mod/hero11/regulation.bin (AES + DCX_ZSTD)
  → me3 launch (offline)
```

### Команды (Stage 1, основной путь)
```powershell
# все паки из heroes/ -> один dist/ + build/registry.json, затем verify
powershell -ExecutionPolicy Bypass -File scripts\build-dist.ps1

# один пак (registry-based, textBase)
powershell -ExecutionPolicy Bypass -File scripts\build-hero.ps1 `
  -Config heroes\cuervo\hero.json -Out mod\cuervo

# проверка всего dist/
src\NrHeroBuilder\bin\Release\net10.0\NrHeroBuilder.exe verify `
  --package dist --heroes heroes --registry build\registry.json

# анализ статов: ванильная таблица, бюджет и проверка пака
src\NrHeroBuilder\bin\Release\net10.0\NrHeroBuilder.exe stats `
  --config heroes\cuervo\hero.json --json build\stats-report.json

# воспроизвести Stage 0 baseline (legacy name-id 288100)
powershell -ExecutionPolicy Bypass -File scripts\build-baseline.ps1

# запуск (офлайн)
tools\me3\bin\me3.exe launch -g nightreign --package dist

# быстрый ввод для тестов (scan-коды; 20/50 мс надёжно, 10/15 может терять ввод)
powershell -ExecutionPolicy Bypass -File scripts\open-character-select.ps1 -Extra "Down,Right"
```

Ручной путь (`NrRegTool`/`NrParamTool`/`FmgTool`) сохранён для отладки:
```powershell
src\NrRegTool\bin\Release\net10.0\NrRegTool.exe extract `
  research\vanilla\regulation.bin research\sf\params
src\NrParamTool\bin\Release\net10.0\NrParamTool.exe clone-hero `
  research\sf\work tools\Smithbox\Assets\PARAM\NR\Defs --new-hero-id 11 --clone-from 1
src\NrRegTool\bin\Release\net10.0\NrRegTool.exe apply `
  research\vanilla\regulation.bin research\sf\work mod\hero11\regulation.bin zstd
```

### Тексты (FMG) и loose-override
```powershell
# 1. вытащить msg-биндеры из data0
src\NrArchiveTool\bin\Release\net10.0\NrArchiveTool.exe extract `
  "<Game>\data0.bhd" "<Game>\data0.bdt" research\msg_arch "/msg/"

# 2. распаковать нужный язык
tools\WitchyBND\WitchyBND.exe research\msg_arch\msg\rusru\menu_dlc01.msgbnd.dcx

# 3. добавить запись имени (UTF-8 файл)
src\FmgTool\bin\Release\net10.0\FmgTool.exe add-file `
  research\msg_unpack\menu_rusru-msgbnd-dcx\CL_MenuText.fmg 288100 research\name_ru.txt

# 4. собрать обратно
tools\WitchyBND\WitchyBND.exe research\msg_unpack\menu_rusru-msgbnd-dcx

# 5. положить в мод-пакет по игровому пути
copy research\msg_unpack\menu_rusru.msgbnd.dcx `
     mod\hero11name\msg\rusru\menu_dlc01.msgbnd.dcx
```
me3 подтверждает override в логе:
`assets:file_step:hook:device_manager: override=...\msg\rusru\menu_dlc01.msgbnd.dcx`.

Итог: `regulation.bin` + `msg/<lang>/menu_dlc01.msgbnd.dcx` в одном пакете.

### Почему Witchy не подходит для сборки
- WitchyBND 3.0.1.0 понимает NR и распаковывает корректно.
- Обратная сборка даёт файл ~1.88 МБ (оригинал ~1.97 МБ) и игра падает при загрузке.
- `SFUtil` даёт ~1.976 МБ, что совпадает с оригиналом с точностью до 1.5 КБ.
- Для распаковки/исследования Witchy остаётся удобным; для сборки используем `NrRegTool`.

## 7. Что уже проверено

| Проверка | Результат |
|---|---|
| me3 запускает игру без мода | ✅ работает, Roundtable Hold |
| `regulation.bin` после WitchyBND | ❌ краш `c0000005` |
| `regulation.bin` после `SFUtil` (roundtrip) | ✅ игра работает |
| Вход в выбор персонажа | ✅ `M` → `↓` → `F` |
| Сетка выбора | 5×2 ванильная; с UI-оверрайдом — 5×3 |
| Мод с 11-м героем | ✅ отображается и выбирается |
| Уникальное имя | ✅ «Новый герой» через FMG 288100 (Stage 0) |
| **Stage 1: 2 героя (11, 12)** | ✅ Cuervo и Example Hero видны в меню, RU-тексты корректны |
| **Stage 1: FMG 15 языков** | ✅ 526 проверок `verify`, 0 ошибок |
| **Stage 1: registry** | ✅ GUID → слот; удаление пака не сдвигает остальные |
| **Stage 1: одиночный `*.hero.json`** | ✅ сборка и verify проходят |
| **Stage 1: конфликты** | ✅ дубли GUID, `slot` в конфиге, пустой `name` — ошибки сборки |
| **Stage 1.5: 5×3 UI** | ✅ 10 ванильных + новые в третьем ряду, без прокрутки |
| **Stage 1.5: 11 героев** | ✅ Cuervo один в третьем ряду |
| **Stage 1.5: 12 героев** | ✅ Cuervo + Example во третьем ряду |
| **Stage 1.5: UI-оверрайд** | ✅ `build-ui-overrides.ps1` генерирует `02_600`/`02_810` |
| **Stage 1.5: fast-test** | ✅ запуск → меню → выбор героя → скриншот без 30–45 с пауз |

### Поведение сетки (подтверждено)
- Ванильная сетка — 5 колонок × 2 ряда (10 слотов).
- С UI-оверрайдом добавлен третий ряд `Item_2_0..Item_2_4`; движок сам заполняет его героями 11–15.
- Все 10 ванильных героев остаются на первых двух рядах; новые — в третьем.
- Текущий герой (Recluse) — ряд 2, колонка 2; `Down` ведёт к слоту 12, `Down,Left` — к слоту 11.
- Для 11 героев (только Cuervo): `Left,Down` (ряд 2, колонка 1 → ряд 3, колонка 1).
- Быстрый ввод: `scripts/game-input.ps1` (SendInput + фокус); `scripts/fast-test.ps1` сам определяет экраны и повторяет потерянные нажатия.

### Причина краша (решено)
WitchyBND 3.0.1.0 корректно распаковывает NR `regulation.bin`, но обратная сборка даёт файл ~1.88 МБ вместо ~1.97 МБ, который игра не принимает. Рабочий путь — `SFUtil.DecryptNightreignRegulation` / `EncryptNightreignRegulation` (`Keys.NR_REGULATION_KEY`, AES-CBC, DCX_ZSTD).

## 8. Главные неизвестные

1. **Максимум слотов UI.** 12 героев работают (11 и 12 на второй странице). Верхний предел (16, 20?) и точное поведение прокрутки ещё не проверены.
2. **Как игра сопоставляет heroId, HeroMenuParam и CharaInitParam.**
   - по ID строки, по индексу, по порядку?
   - важно ли ID `2010` или достаточно любого уникального?
3. **Как добавить тексты и портреты.**
   - какие FMG/TPF-файлы;
   - как игра выбирает иконки по ID.
4. **Модель/внешность.**
   - от чего зависит модель героя (heroId, CharaInitParam, armor IDs);
   - можно ли использовать кастомный FLVER/части.
5. **Скиллы.**
   - как `characterSkillWeapon`/`ultimateArtWeapon` связаны с `SwordArtsParam`, `SpEffectParam`, `AtkParam_PC`;
   - можно ли сделать полностью новую способность.
6. **Сохранения.**
   - не ломает ли новый heroId профиль/сейв;
   - как игра хранит выбранного героя.
7. **Онлайн.**
   - любые моды в онлайне = риск бана; тестируем только offline.

## 9. Roadmap

Полный поэтапный план — в **`docs/ROADMAP.md`**. Краткая версия:

| Этап | Суть | Статус |
|---|---|---|
| 0 | Стабилизация MVP, вынос логики в `NrCore` | ✅ выполнено 2026-11-08 |
| 1 | Config-driven builder, hero packs, мультигерой | ✅ выполнено 2026-11-08 |
| 1.5 | UI: третья строка / визуальный скроллбар / сортировка | ✅ выполнено 2026-11-08 (5×3) |
| 2 | Уникальные статы (Dex/End), баланс | 🔧 код готов; проверка в игре заблокирована выбором героя |
| 3 | Проверка выбора и сейва на копии | ✅ в хабе (2026-11-11, плагин `0x1e55c0`); поход не проверен |
| 4 | Прыжковые скиллы (пассивка/навык/ульта) | нужны ответы |
| 5 | Внешность (броня ER/NR) | нужны ответы |
| 6 | Стартовое оружие и мувсет | нужны ответы |
| 7 | Портреты, иконки, локализация | позже |
| 8 | Визуальная утилита `NrHeroStudio` | позже |
| 9 | Упаковка и распространение | позже |

Текущий MVP уже закрывает: добавление 11-го слота, уникальное имя, загрузку через me3.

## 10. Правила работы

- Тестировать только **офлайн**.
- Перед тестами — бэкап сохранений.
- Не менять файлы игры; мод грузить через me3.
- Не убивать игру, запущенную пользователем вручную.
- Каждое изменение параметров фиксировать в этом файле.
  Подсказки тренировочной зоны для кастомных героев: `HeroParam.unknown_39/fh_unknown_00/fh_unknown_01` указывают на названия P/S/U, `HeroOperationExplanationParam.hintTextId` — на их краткие описания, `shortcutTextId = -1` убирает вторичные подсказки клона. У Куэрво строки 1100–1102; значения оригинальных героев не меняются.
- При изменении свойств реликвий Куэрво обновлять `docs/RELIC_BALANCE.md` в том же коммите, включая условия срабатывания и дополнительные характеристики.
  Баланс от 19 ноября: у 1991 мгновенный возврат выносливости 20 → 10, регенерация прежняя; у новых экземпляров 1992 жизненная сила +2 вместо +1.
  «Туманный ворон»: базовый КД 15 с, перья в точке прибытия (`710042`). «Полное дыхание»: постоянный видимый бафф `710036` и отдельный невидимый таймер `710043` на 1 с после расхода выносливости.
  Перья при старте (`SpEffectVfxParam 710001`) и прибытии (`710042`) используют отдельные категории воспроизведения 6 и 7; визуал регенерации `5352` остаётся в категории 3. Сам маркер телепорта `710002` невидим.
  Реликвии Куэрво: `ShopLineupParam` — по 1 копии с прежними флагами покупки; `relicRolls` добавляет свойства Куэрво в штатные случайные пулы `AttachEffectTableParam` и в фильтр обрядов по отдельному герою. Подробнее — `docs/RELICS.md` §5.1.
  Иконки реликвий 1991/1992/1995/1996 приведены к числу свойств; у 1999/2002 на «Вывеске коллекционера» выставлена сортировка в конце группы реликвий, флаги покупок сохранены.
  «Крыло бури» (1997) и его свойство переведены в обычные, «Полное дыхание» (1993) и его свойство — в глубинные. Ванильные шаблоны иконок и случайных пулов заменены вместе с типом; цены, флаги и бонусы не менялись.
  После кооп-плейтеста: остатки и открытие чаш Куэрво разнесены с шагом 10 (`60800`–`60860`); добавлена чаша 20006 К/К/Ж — К/К/Ж. Усиленные стат-свопы 1999/2002 — глубинные, с прежними бонусами, ценами и флагами покупки.
  «Туманный приговор»: SpEffect 710022 использует отдельную копию VFX дротика (710049) с точкой крепления 905 и приоритетом 34, как у ванильного дебаффа Налётчика; длительность, замедление и урон прежние. Требуется визуальная проверка на боссах.
  Для стартовой смены навыка к таблице обратных клинков `323060000` добавлен «Льдистый туман» (227); в `AttachEffectParam` разрешены для Куэрво только совместимые свойства. Стандартным навыком остаётся «Слепая зона».
  Повторный тест показал, что маска исправляет только меню: функция `0xea2380`, вызываемая при выборе стартового навыка, не знает `wepType=94`. `relic_skill.rs` расширяет эту проверку для 11 разрешённых навыков. `shop_portrait.rs` меняет только запрос портрета на карточке покупки, не трогая `AntiqueStandParam.heroType`.
- После подтверждённой гипотезы обновлять разделы 5–7.

### 10.1 Git и атомарные коммиты

- Делать **атомарные коммиты**: один коммит = одно логическое изменение.
- Не смешивать в одном коммите код, документацию и ассеты, если это разные этапы.
- Перед коммитом проверять `git status`, `git diff`, `git diff --cached`.
- Не коммитить сгенерированное и стороннее:
  `tools/`, `research/`, `mod/`, `backup/`, `game_vanilla/`, `**/bin/`, `**/obj/`.
  Эти пути должны быть в `.gitignore`.
- Сообщения коммитов — в стиле Conventional Commits:
  `feat:`, `fix:`, `docs:`, `chore:`, `refactor:`, `test:`.
- После каждого завершённого логического блока (этап, фича, крупная правка) — отдельный коммит.
- **Коммиты делает сам агент**, не дожидаясь отдельной просьбы: как только
  логический блок готов и проверен, агент коммитит его в текущую ветку.
  Незавершённую или непроверенную работу не коммитить. `push` — только по
  явной просьбе владельца.
- Историю не переписывать без явного согласования с владельцем проекта.

## 11. Журнал

### 2026-11-08
- Установлены me3 0.13.0, Smithbox 2.2.6, WitchyBND 3.0.1.0, Nuxe 1.2.1.
- Сделан бэкап сохранений.
- Распакован `regulation.bin` → 253 параметра.
- Найден набор параметров героя; подтверждены ID 1–10 (включая DLC Scholar/Undertaker).
- Написан `NrParamTool`, собран 11-й герой (клон Wylder).
- Базовый запуск через me3 работает; мод с 11-м героем крашит игру.
- Установлена причина краша: WitchyBND даёт невалидный `regulation.bin`.
- Написан `NrRegTool` на `SFUtil`; roundtrip-сборка проходит, игра доходит до выбора персонажа.
- Подтверждена навигация: `M` → `↓` (extended) → `F`.
- Собран `mod/hero11/regulation.bin` (клон Wylder); идёт проверка 11-го слота.
- **Успех:** 11-й герой отображается в меню выбора отдельным слотом; сетка прокручивается, герой доступен стрелками. Подтверждено, что добавление без замены возможно.
- Добавлен `NrArchiveTool` (BHD/BHDT через `BinderArchive` + NR-словарь) и `FmgTool`.
- Найден текст имени: `msg/<lang>/menu_dlc01.msgbnd.dcx` → `CL_MenuText.fmg` / `CL_MenuText_dlc01.fmg`.
- Добавлен FMG ID `288100`, `HeroParam.characterNameId=288100`; в игре отображается «Новый герой». Loose-override через me3 работает.
- **Этап 0 завершён:** создан `src/NrCore` (params, regulation, FMG, msg-биндеры, BHD/BHDT, версии, ID, конфиг, clone/build/verify); все прототипы переведены на него.
- Создан `src/NrHeroBuilder` с командами `build`, `verify`, `version`, `list-packs`; `build` читает `hero.json` и собирает `regulation.bin` + имена EN/RU.
- Абсолютные пути удалены из кода; добавлены `framework/vendor/versions.json` (1.03.3 / 1.03.5, SHA-256 ванильного regulation) и авто-поиск игры через `--game`/`NIGHTREIGN_GAME_DIR`/Steam.
- Собран `mod/baseline`; `NrHeroBuilder verify` подтвердил все строки героя и имена. Параметры побайтово совпадают с `mod/hero11name`.
- Добавлены `scripts/build-hero.ps1`, `scripts/build-baseline.ps1`, `baseline/manifest.json`; решение `NrFramework.slnx`.
- **Этап 1 завершён:** добавлены `HeroRegistry` (`build/registry.json`, GUID → слот, `nextSlot`, атомарная запись), мультигеройная сборка, одиночные `*.hero.json`, проверка конфликтов ID/GUID, FMG для всех 15 языков с fallback EN, `dist/profile.me3` + `dist/README.md`.
- `NrHeroBuilder build` без `--config` сканирует `heroes/`; `verify` проверяет все паки и все языки. `scripts/build-dist.ps1` собирает и проверяет `dist/`.
- Проверено в игре: Cuervo (слот 11) и Example Hero (слот 12) видны в меню выбора; RU-имена и описания корректны.
- Проверено: 526 проверок verify (2 героя × 15 языков), 0 ошибок; registry сохраняет слоты после удаления пака; конфликты GUID/`slot`/`name` дают понятные ошибки.
- Добавлены `scripts/game-input.ps1` и `scripts/open-character-select.ps1` для быстрого тестирования меню (scan-коды, 20/50 мс).
- **Этап 1.5 завершён:** разобраны `02_600_heroselect.gfx` и `02_810_trainingareaheroselect.gfx`; список — 5×2, AS3 — заглушки, скроллбара нет. Добавлен третий ряд `Item_2_0..Item_2_4`; движок заполняет его сам. Получилась сетка **5×3 (15 слотов)**.
- `scripts/build-ui-overrides.ps1` генерирует 3-рядные GFX из игры через FFDec + `gfx_add_row.py`; `build-dist.ps1` кладёт их в `dist/menu/`.
- Проверено в игре: 11 героев (Cuervo один в третьем ряду) и 12 героев (Cuervo + Example) видны без прокрутки.
- Для ускорения тестов добавлены `game_state.py` (детект экрана по скриншоту) и `fast-test.ps1`; фиксированные паузы 30–45 с убраны, скрипт ждёт появления экрана и повторяет потерянные Enter/F.
- **Этап 2 (в разработке):** выгружены `HeroStatusParam` 10 героев (уровни 1/2/12/15) и грейды `HeroMenuParam`; в `docs/STATS.md` зафиксированы бюджет и числа Cuervo.
- Builder применяет `stats.levels` по умолчанию: `HeroStatusParam`, `CharaInitParam` (player = lv1, menu = lv15), грейды `HeroMenuParam` (`0=S`…`4=D`); `--no-stats` отключает, `--strict-stats` делает выход из бюджета ошибкой.
- Добавлена команда `NrHeroBuilder stats` (таблица, бюджет, проверка пака, `--json`); `verify` проверяет все статы и грейды, текущий `dist/` проходит.
- Выяснено: уже созданный персонаж в хубе сохраняет старые статы из сейва; экстремальный диагностический `HeroStatusParam` не изменил HP/FP/Stamina в хубе. Для проверки нужен новый поход/новый персонаж.
- **Блокер выбора:** кастомный слот виден, но не выбирается. Проверены 5×3 UI, ванильная 5×2, `HeroMenuParam` 1008, клон Recluse, `PersonalScenarioParam` heroId=11 — игра оставляет Recluse. Ванильные герои выбираются и меняют статы, значит, ограничение связано с heroId > 10 / сейвом / регистрацией героя.
- Создан `docs/NEW_CHARACTER_RESEARCH.md`: журнал экспериментов, гипотезы и план глубокого модинга (замена ванильного героя, алиас меню, save edit, DLL-хук me3, EMEVD/event flags).
- `scripts/game-input.ps1`: добавлены клавиши `1` (смена вида) и `I`.
- Следующий этап: отдельная сессия по разблокировке выбора героя; ближайший практичный путь — «Wylder-носитель + данные Cuervo».

### 2026-11-15
- Добавлен `scripts/extract_character_art.py`: выгружает **все картинки ванильных героев** в `character_art/` (по папке на героя, `garb/` + `icons/`, плюс `_heroes_overview.png`, `index.json`, `README.md`).
- Иллюстрации одежды: по 6 TPF на героя (`MENU_Character_<id>.tpf.dcx`) из `menu/00_solo_h.tpfbhd` (герои 1–8) и `20_solo_dlc01_h.tpfbhd` (DLC 9–10), внутри DDS 1000×1000 BC7 (DXGI 98), DCX_KRAK. ID = `49000 + 100·(heroId−1) + {0,10,20,30,50,60}`.
- Иконки: атласы `01_common_h` (+`21_common_dlc01_h`) → `SB_MenuIcon_*.dds` DXT5, координаты из `*.sblytbnd.dcx` → `SB_MenuIcon_*.layout`. Спрайты `MENU_MenuIcon_<id>`: портрет 514 (`41000+10·(heroId−1)`), simple-портрет 200 в 4 тинтах (`41600+10·…`), эмблема 286 (`41120+`), эмблема игрока 148/приглушённая (`41130+`/`41140+`), иконки навыка 160 (`41150+`), ульты 210 (`41200+`), пассивки 160 (`41850+`). Четыре набора 41800/41900 — это иконки Nightlord'ов, не героев.
- Проверено: 10 папок, 60 иллюстраций + 110 иконок, размеры совпадают с оригиналом, DLC-герои берутся из `20_solo_dlc01_h`/`21_common_dlc01_h`. `character_art/` — генерируемое, добавлено в `.gitignore`.
- Добавлен `scripts/prepare_hero_icons.py`: превращает сгенерированные листы (несколько иконок на белом фоне) в игровые спрайты — нарезка тайлов row-major, альфа из белого фона с сохранением свечения и un-premultiply (без белой каймы), мягкое затухание обрезанных краёв, масштаб под ванильные пропорции (`portrait` 0.82, эмблема 0.99, skill/ultimate/passive 0.94–0.96, HUD-глиф 0.64).
- Обработаны иконки Cuervo → `character_art/11_cuervo/icons/prepared/`: `portrait_45000` 514 (кадр как в исходной картинке, без сдвига; позже доработан вручную в Photoshop), `portrait_simple_45001_normal` 200 + 3 тинта (`disc` — жёсткий круглый край, окантовка не светится), `emblem_45009` 286 из той же картинки без нарисованной окантовки (`zoom` 5 % + `disc`), `icon_skill_45005` 160, `icon_ultimate_45006` 210, `icon_passive_45007` 160, `emblem_player_45008` 148 (из «dim»-глифа с осветлением ×1.22, т.к. светлый глиф оказался копией эмблемы Wylder), `emblem_player_dim` 148 (×0.78), запасной `extra/icon_alt` 160. Таблица соответствия — в `prepared/README.md`.
- Замечание: `build_hero_icons.py` использует один ассет `portrait` для трёх размеров (514/200/148) и пишет только один `simplePortraitId`; чтобы задействовать отдельные эмблему и HUD-глиф, нужны ключи `portraitSmall`/`hud` и (опционально) тинты.
- **Иконки Cuervo подключены к моду.** `HeroIds`: раскладка ID теперь как у ванильных блоков — 0 портрет (514), 1–4 малый портрет с 4 тинтами (`simplePortraitId + 0..3`, 200), 5 навык (160), 6 ульта (210), 7 пассивка (160), 8 HUD-глиф (148), 9 эмблема (286). `HeroAssets`/`hero.schema.json` получили ключи `portraitSmall`, `portraitTintBlue/Green/Red`, `emblem`, `hud`; `build_hero_icons.py` пакует все 10 спрайтов с фолбэками на `portrait`.
- В `heroes/cuervo/assets/` лежат обработанные PNG (`portrait`, `portrait_small(+3 тинта)`, `emblem`, `hud`, `icon_skill/ultimate/passive`); `hero.json` на них ссылается. `build-dist.ps1` → `icons: 10 sprite(s)`, verify OK.
- Проверено по собранному `dist/regulation.bin`: `HeroParam.11` = properPortrait 45000, simplePortrait 45001, skill 45005, ultimate 45006, passive 45007, smallHud 45008; все 10 спрайтов есть в `SB_MenuIcon_Mod_0` (атлас 1024×1024, DXT5). Эмблема `45009` в атласе есть, но поля в `HeroParam` под неё нет — пока не используется. В игре после пересборки не проверялось.
- **Важно:** `play-mod.bat` запускает `dist_plugin\profile.me3`, а не `dist`. Сборка `dist` иконки в игре не меняет. Пересборка рабочего пака: `scripts\build-dist.ps1 -Out dist_plugin` (сборщик полностью очищает выходную папку, поэтому затем `scripts\build-hero-plugin.ps1`, который вернёт `natives\hero_select.dll` и `profile.me3`). Проверено: в `dist_plugin` новый `regulation.bin` (ID 45000-45008), атласы `_h`/`_l` содержат 10 спрайтов, отличия от PNG — только DXT5-сжатие.
- **Арт в выборе персонажа (2026-11-15).** Справа на экране выбора показывается не 3D-модель, а `menu/MENU_Character_<CharaInitParam.heroSelectionBackgroundId>.tpf.dcx` (проверено по скриншоту: у Куэрво стояло `49100` — арт Стража, потому что строка клонирована). Добавлено `appearance.selectionBackground` (пишется в обе строки `CharaInitParam`) и `assets.garb`; `scripts/build_hero_garb.py` собирает TPF 1000×1000 (DXT5) из PNG и вставляет 6 записей (`id`, `+10/+20/+30/+50/+60`) в раздельные архивы `menu/20_solo_dlc01_{h,l}.tpfbhd/bdt` (BXF4), затем кладёт их в `menu/` пака. Для слота 11 → `50000`. Почему DLC-архив, а не базовый `00_solo_h`: он 13/6 МБ вместо 475 МБ, и игра явно ищет арт DLC-героев (49800/49900) в нём — то есть поиск идёт по имени по всем смонтированным solo-архивам. Проверено офлайн: в архивах есть `MENU_Character_50000…50060`, TPF распаковывается, `CharaInitParam.51000.heroSelectionBackgroundId = 50000`. **В игре не проверялось**; если арт не появится — значит игра ищет только в базовом архиве, и те же записи надо вставлять в `00_solo_h` (пересборка 475 МБ).
- **Иконки: прозрачность, виньетка, размер круга, приглушённый гребень (2026-11-16).** По замерам ванильных `41150/41200/41850`: альфа плашки зависит от яркости (тёмное ~215–233, светлое ~250–255) и падает к низу (255 → ~200), яркость к низу тоже (~×0.5). В `prepare_hero_icons.py` режим `solid`+`soft` повторяет это: `alpha = 215 + 0.16·luma`, множитель к низу 0.85 для альфы и 0.74 для цвета (ободок не затемняется). Цвет плашки берётся из исходного PNG (`raw`), иначе белые блики (альфа≈0 по белому фону) становились голубыми/чёрными. Радиус круга: у ванили плашка до 72.5/80, ободок 2 px до ~74.5/80 → `outer = 0.465·size` (было 0.45, из-за чего в HUD был тёмный зазор). Приглушённый гребень: игра просит `smallHudIconId + 10` (ваниль 41130 → 41140), поэтому блок ID расширен до **20 на героя** (`45000 + 20·(slot−11)`), добавлен kind `18` (`hudDim`, из `emblem_player_dim`), `HeroIds.IconHudDim = 18`, ключ `assets.hudDim`. В атласе теперь `45000…45009 + 45018`.
- **Тон глифов HUD (2026-11-16).** Ванильные глифы синие: `41130` ≈ (157,179,241) с усилением синего к низу, `41140` ≈ (66,76,98), плюс у них высокий контраст (белые линии, тёмные щели) и свечение. Подогнал наши: `tint`, `tint_gradient`, `alpha_scale` и `style_glyph` (unsharp + S-кривая + белое ядро + halo) в `prepare_hero_icons.py`; `hud` 45008 = светлый с свечением, `hudDim` 45018 = тот же светлый глиф с альфой ~0.42 (в игре — светло-серый; варианты с чёрной тенью и затемнением оказались слишком тёмными).

### 2026-11-16
- Исправлены свойства реликвий Куэрво. У `SpEffectParam 710025/710034` условие `invocationConditionsStateChange1` заменено с 0 на собственное состояние 2257; добавлен бессрочный пассив `710038` (`stateInfo 2257`), выдаваемый через `passiveSpEffectId_2` у `AttachEffectParam 7900004/7900008`. Это убирает зависимость от состояния ванильной брони-донора. **Позже выяснилось, что 2257 движок не распознаёт; актуальное решение — состояние Wylder 2248 (см. 2026-11-17).**
- Пользовательским временным эффектам `710021/710024/710027/710028/710030/710033/710036` задан `spCategory 0`, чтобы они не конфликтовали друг с другом и с пассивным маркером шлема. Окно `710024` увеличено до 1 с, `710033` — до 10 с; у `710030` задан `motionInterval 0.1`.
- Прыжковые эффекты переведены на общий вход `ExecEventAllBody("W_JumpAttack_Start_Falling")`, поэтому обрабатываются обычная прыжковая атака и follow-up навыка; старые обёртки `JumpAttack_Start_Falling*_onActivate` удалены. Дебафф навыка `710021` теперь выдаётся непосредственно перед follow-up атакой, а не в начале приседа.
- Сборка `dist_plugin` и копирование плагина прошли; `NrHeroBuilder verify`: 772 проверки OK, ошибок нет; синтаксис итогового HKS OK. Собранный `regulation.bin` распакован повторно: все перечисленные поля, строка 710038 и связи 7900004/7900008 подтверждены.
- В игре после этих исправлений эффекты не проверялись. Для проверки нужны свежекупленные экземпляры реликвий; глубинные свойства — в режиме Deep of Night.
- Повторная проверка владельца выявила, что 1991 «Второе дыхание» не восстанавливало выносливость. Причина: `710027/710028` выдавались в начале прыжковой атаки, поэтому мгновенные +20 применялись до списания стоимости и могли пропасть на полной шкале. HKS теперь ставит `CUERVO_RELIC_JUMP_STAMINA_PENDING` при старте атаки и выдаёт оба эффекта на первом кадре после приземления; регенерация по-прежнему +5 на 10 с, мгновенное восстановление +20.
- Для повторной проверки проданных реликвий сброшены покупки без редактирования сейва: `eventFlag_forStock` всех 11 товаров переведены с `67300..67400` на неиспользованный диапазон `69300..69400`. Лимит `sellQuantity = 1` и уникальные флаги сохранены; старые флаги, инвентарь и другой прогресс в сейве не затрагивались.
- Сборка `dist_plugin`, плагин и HKS успешны; `NrHeroBuilder verify`: 772 OK, ошибок нет. В собранном `ShopLineupParam` проверены все 11 соответствий товар → реликвия → новый флаг и лимит 1. Игра после этой правки не запускалась, боевое восстановление и повторная покупка ожидают проверки владельца.

### 2026-11-17
- Найдена сессия Kimi Code: `session_7bf7cffd-ca78-48dc-a235-a805da8b6320` (`kimi-code/k3.1-pro`), рабочая папка проекта; именно она пыталась чинить свойства до GLM.
- Пользователь уточнил: в первой сессии стат-свопы работали. Рабочая конфигурация: `710025/710034.invocationConditionsStateChange1 = 0`, `AttachEffectParam 7900004/7900008.isNumericEffect = 1`, `passiveSpEffectId_2 = -1`. Попытки Kimi (`2257`), GLM (`2249`) и текущей сессии (`2248` + `7999000`) были ошибочной диагностикой; рабочую конфигурацию вернули. `710038` оставлен неиспользуемым.
- JUMP-свойства 1991/1992/1997: найден третий ванильный вход `ExecEventNoReset` (варианты `_F`/`_D`) в `JumpAttack_Start_Falling_*_onUpdate`; обёрнуты все три (`ExecEventAllBody`, `hkbFireEvent`, `ExecEventNoReset`) через `CuervoIsJumpAttackStart`. Дебафф 1995 применяется перед follow-up, у временных эффектов `spCategory 0` — эти правки Kimi/GLM сохранены и пересобраны.
- `dist_plugin` пересобран (build-dist, plugin, HKS), `verify` OK; в собранном `regulation.bin` подтверждены: `710025/710034` inv 0, `isNumericEffect 1`, `passiveSpEffectId_2 = -1`, shop-флаги `69500..69600`.
- Игра не запускалась. Нужна проверка владельцем на свежих экземплярах (флаги магазина сброшены) в тренировочном зале/походе; если что-то останется — добавить в плагин лог маркеров 710020/710023/710026/710029/710031/710035.
- Для тестов запас в магазине сделан бесконечным: `sellQuantity = -1`, флаги `69780..69880` (вместо `69500..69600`). Флаг `0` не использовать — он ломал выбор героя. Проданные реликвии нужно купить заново: предметы не возвращаются, но новые копии получат текущие эффекты.
- По фидбеку владельца прыжковые 1991/1992 переведены на **on-hit**: carrier `710027` → `710028` и `710030` → `710041` с `effectTargetAttacker = 1`, поэтому эффект срабатывает только при попадании прыжковой атакой. `710036` обновляется раз в 2 с при длительности 5 с — иконка не мерцает, первый бафф сразу. `710032/710033` получили `iconId 20406` и текст `121102` (иконка баффа ульты). `710024` — 2 с, кадр 90; `710037.freezeAttackPower = 1000`. `710021` — 3 с, `spCategory 30`. Сборка `dist_plugin`, плагин и HKS успешны, `verify` OK. Игру закрыл; проверяет владелец.

### 2026-11-18
- Контроль владельца после отката предыдущего on-hit эксперимента: 1991/1992 срабатыют и при промахе; 1995 — урон 67 → 67; 1996 — визуал есть, обморожения нет на восприимчивом манекене. Новая тестовая сборка: `710026/710029` на основе ванильного `7036900` возвращают атакующему `710041` только при ударе категории `102`; `710021/710023` передают `710022/710037` противнику через ванильный `stateInfo 152`. Для мороза отдельный тег `131` только у финального удара `6401973`; `710024` оставлен визуальным. Условия проверены в перепакованном `regulation.bin`, игровой результат проверяет владелец. Подробности — `docs/RELIC_EFFECTS_DEBUG.md`, раздел от 18 ноября.
