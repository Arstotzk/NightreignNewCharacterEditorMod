# Architecture — framework vs hero content

## 1. Разделение

### Framework (переиспользуемое)
Всё, что умеет добавлять героев:
- `NrCore` — библиотека: PARAM/FMG/BHD/regulation, paramdefs, клонирование, валидация.
- `NrHeroBuilder` — CLI: читает hero packs, собирает `dist/`.
- `framework/runtime` — me3-профиль, шаблон README, launcher.
- `framework/docs` — `ADDING_A_HERO.md`, схема конфига.
- `framework/vendor` — paramdefs, NR-словарь, supported game version.

### Hero pack (контент)
Одна папка — один герой:
```
heroes/cuervo/
  hero.json
  assets/
    portrait.png
    icon_passive.png
    icon_skill.png
    icon_ultimate.png
```
Никакого кода. Всё, что специфично для героя, — в `hero.json` и ассетах.

### Собранный мод (runtime)
```
dist/
  regulation.bin
  msg/
    enus/menu_dlc01.msgbnd.dcx
    rusru/menu_dlc01.msgbnd.dcx
    ...
  menu/
    02_600_heroselect.gfx              # 5×3 UI override
    02_810_trainingareaheroselect.gfx  # 5×3 UI override
  profile.me3
  README.md
```
Игрок ставит `dist/` как package для me3. Модеры добавляют свои папки в `heroes/` и пересобирают `dist/`.

### Модель распространения (важно)
`regulation.bin` — один общий файл. Нельзя просто положить два независимых мода с разными `regulation.bin`: один перезапишет другой.

Правильная схема:
- модеры распространяют **hero packs** (`heroes/<id>/`), а не готовый `regulation.bin`;
- игрок/сборщик объединяет все нужные паки и собирает **один** `dist/`;
- framework гарантирует отсутствие конфликтов ID через `registry.json`.

Отдельные готовые сборки допустимы, но они несовместимы между собой без пересборки.

---

## 2. Поток сборки

```
game install / vanilla regulation
        │
        ▼
[NrHeroBuilder]
  1. читает heroes/*/hero.json
  2. проверяет registry.json (слоты, ID)
  3. читает vanilla regulation.bin
  4. для каждого героя:
       - клонирует строки HeroParam / HeroMenuParam /
         CharaInitParam / HeroStatusParam / HeroOperationExplanationParam
       - применяет статы, тексты, скиллы, броню, оружие
  5. собирает FMG для каждого языка
  6. пишет regulation.bin (SFUtil: AES + DCX_ZSTD)
  7. пакует msg-биндеры (BND4 + DCX)
        │
        ▼
dist/ + build/registry.json + build/report.json
```

### Источник ванильных данных
Не храним `regulation.bin` в репозитории. Builder принимает:
- `--game "C:\...\ELDEN RING NIGHTREIGN\Game"` — берёт `regulation.bin` и архивы оттуда;
- либо `--vanilla-regulation <path>` + `--game` для msg-ассетов.

Для msg-файлов нужен доступ к `data0.bhd/.bdt` (через `NrArchiveTool`/`NrArchiveTool`-логику).

### Версии
`framework/vendor/versions.json`:
```json
{
  "supportedGameVersions": ["1.03.3"],
  "calibrationVersion": "1.03.5",
  "paramdefGame": "NR"
}
```
Builder предупреждает, если версия не совпадает, и предлагает обновить paramdefs.

---

## 3. Схема `hero.json` (MVP)

```json
{
  "schemaVersion": 1,
  "guid": "f942e376-be20-4538-b32e-26c0e13f6164",
  "internalName": "Cuervo",
  "cloneFrom": "wylder",

  "locales": {
    "en": {
      "name": "Cuervo",
      "skillTitle": "Mist Raven",
      "skillSummary": "...",
      "ultimateTitle": "Meteor Drop",
      "ultimateSummary": "...",
      "passiveTitle": "Double Jump",
      "passiveSummary": "...",
      "background": "..."
    },
    "ru": {
      "name": "Куэрво",
      "skillTitle": "Прыжок ворона",
      "skillSummary": "...",
      "ultimateTitle": "Метеоритный удар",
      "ultimateSummary": "...",
      "passiveTitle": "Легконогий",
      "passiveSummary": "...",
      "background": "..."
    }
  },

  "stats": {
    "levels": [
      { "level": 1,  "vigor": 8,  "mind": 6,  "endurance": 12, "strength": 7,  "dexterity": 14, "intelligence": 4, "faith": 4, "arcane": 4 },
      { "level": 2,  "vigor": 10, "mind": 8,  "endurance": 16, "strength": 8,  "dexterity": 18, "intelligence": 5, "faith": 5, "arcane": 5 },
      { "level": 12, "vigor": 24, "mind": 16, "endurance": 34, "strength": 14, "dexterity": 34, "intelligence": 8, "faith": 8, "arcane": 8 },
      { "level": 15, "vigor": 30, "mind": 20, "endurance": 42, "strength": 18, "dexterity": 42, "intelligence": 10, "faith": 10, "arcane": 10 }
    ]
  },

  "appearance": {
    "scale": 1.0,
    "armor": { "head": 0, "body": 0, "arms": 0, "legs": 0 }
  },

  "skills": {
    "passive": "double_jump",
    "character": "mist_raven",
    "ultimate": "meteor_drop"
  },

  "weapon": {
    "rightHand": 0,
    "leftHand": -1,
    "art": 0
  },

  "assets": {
    "portrait": "assets/portrait.png",
    "iconPassive": "assets/icon_passive.png",
    "iconSkill": "assets/icon_skill.png",
    "iconUltimate": "assets/icon_ultimate.png"
  }
}
```

### MVP-поля
На первом этапе builder использует:
- `schemaVersion`, `guid`, `internalName`, `cloneFrom`;
- `locales.*.name` (остальные тексты пока клонируются);
- `stats.levels` (если заданы);
- `appearance.armor` / `weapon` (если заданы).

Остальные поля валидируются, но могут быть проигнорированы с предупреждением.

### Несколько героев
Builder обрабатывает все папки `heroes/*/hero.json` и одиночные файлы `heroes/*.hero.json`, назначает слоты через `registry.json`, собирает один общий `regulation.bin` и общие FMG-биндеры. Конфликты — ошибка сборки.

---

## 3.1 GUID и автоматическая генерация ID

В конфиге **нет** `id` и `slot`. Есть только `guid`.

Почему так:
- GUID — стабильная идентичность героя;
- слот и все производные ID зависят от конкретной сборки/установки;
- один и тот же hero pack можно добавить в разные сборки, и он получит свободный слот автоматически.

Алгоритм builder:
1. Прочитать `registry.json` (реестр установки).
2. Для каждого `guid`:
   - если GUID уже есть в реестре — использовать его `slot`;
   - если нет — выдать следующий свободный слот (`nextSlot`, начиная с 11), записать в реестр.
3. Слоты не переиспользуются, чтобы не ломать сохранения при удалении паков.
4. Все ID вычисляются из слота (см. раздел 4).
5. Реестр пишется атомарно; при ошибке сборка отменяется.

`registry.json`:
```json
{
  "schemaVersion": 1,
  "nextSlot": 13,
  "heroes": {
    "f942e376-be20-4538-b32e-26c0e13f6164": { "slot": 11, "pack": "cuervo" },
    "7ba41775-4caf-481a-9d90-b26f0f122ff2": { "slot": 12, "pack": "example" }
  }
}
```

### Реализация Stage 1

- `NrHeroBuilder build` без `--config` сканирует `heroes/` и собирает все паки
  в один `dist/`; `--config` собирает один пак.
- Реестр по умолчанию — `build/registry.json`; путь переопределяется
  `--registry`.
- Слоты стабильны: GUID сохраняет слот, удалённые слоты не переиспользуются.
- Тексты пишутся для всех 15 языков, отсутствующие переводы падают в `en`.
- `dist/profile.me3` и `dist/README.md` генерируются автоматически.
- `scripts/build-dist.ps1` собирает и сразу проверяет пакет.

### UI-оверрайд 5×3 (Stage 1.5)

- `scripts/build-ui-overrides.ps1` берёт ванильные
  `menu/02_600_heroselect.gfx` и `02_810_trainingareaheroselect.gfx` из `data0`,
  добавляет третий ряд `Item_2_0..Item_2_4` и кладёт результат в `dist/menu/`.
- Для конвертации используется FFDec (`tools/FFDec/ffdec.jar`) + JRE;
  XML правит `scripts/gfx_add_row.py`.
- `scripts/build-dist.ps1` вызывает UI-оверрайд автоматически; при отсутствии
  инструментов выводит предупреждение и продолжает сборку (или падает с
  `-RequireUi`).
- Движок сам заполняет третий ряд героями 11–15; ванильные 10 остаются на
  первых двух рядах.

### Статы (Stage 2)

- `stats.levels` применяется по умолчанию: `HeroStatusParam` (уровни 1/2/12/15),
  `CharaInitParam` (player = уровень 1, menu = уровень 15) и грейды
  `HeroMenuParam` (`0=S` … `4=D`).
- Бюджет: сумма 8 статов на каждом уровне сравнивается с ванильным диапазоном
  (10 героев). Превышение максимума — ошибка с `--strict-stats`, иначе
  предупреждение; выход за ванильный диапазон по отдельному стату — предупреждение.
- `NrHeroBuilder stats --config <hero.json>` печатает ванильную таблицу,
  диапазоны, проверку пака и может сохранить JSON.
- Подробные числа и обоснование — в `docs/STATS.md`.

### «Добавил файл и запустил»

Для игрока:
1. Положить `my_hero.hero.json` (или папку `heroes/my_hero/`) в `heroes/`.
2. Запустить `CuervoLauncher.exe` / `launch.bat`.
3. Launcher:
   - проверяет, изменились ли hero packs;
   - при необходимости запускает builder;
   - запускает me3.

Ручная правка ID не требуется. GUID генерируется один раз при создании пака (команда в `ADDING_A_HERO.md`).

### Портативность пака
Hero pack не содержит ID. При переносе в другую установку он получит свободный слот в тамошнем `registry.json`. Это нормально для офлайн-мода.

---

## 4. Производные ID

Builder назначает герою слот `s` (s ≥ 11) и вычисляет:

| Сущность | ID |
|---|---|
| `HeroParam` | `s` |
| `HeroMenuParam` | `1000 * ceil(s/8) + (s-1)` |
| `CharaInitParam` player | `50000 + 100*(s-1)` |
| `CharaInitParam` menu | `30000 + 100*(s-1)` |
| `HeroStatusParam` | `s*10000 + {0,1,2,3}` |
| `HeroOperationExplanationParam` | `s*100 + {0,1,2}` |
| текст имени | `textBase + 0` |
| skill title/summary | `textBase + 1`, `+2` |
| ultimate title/summary | `textBase + 3`, `+4` |
| passive title/summary | `textBase + 5`, `+6` |
| background | `textBase + 7` |

`textBase = 900000 + s*100` (зарезервированный диапазон; проверить отсутствие конфликтов с ванилью).

Текущий MVP использует `288100` для имени, но в framework перейдём на `textBase`.

---

## 5. FMG и локализация

- Источник: `msg/<lang>/menu_dlc01.msgbnd.dcx` → `CL_MenuText.fmg` / `CL_MenuText_dlc01.fmg`.
- Builder добавляет/обновляет записи по ID для каждого языка из `locales`.
- Если перевода нет — fallback на `en`.
- Собранные биндеры кладутся в `dist/msg/<lang>/menu_dlc01.msgbnd.dcx`.
- me3 оверрайдит их loose-файлами (подтверждено).

Список языков:
`araae, deude, engus, frafr, itait, jpnjp, korkr, polpl, porbr, rusru, spaar, spaes, thath, zhocn, zhotw`.

---

## 6. Runtime (me3)

`framework/runtime/profile.me3`:
```toml
profileVersion = "v1"

[[supports]]
game = "nightreign"

[[package]]
id = "nightreign-new-heroes"
path = "dist"
```

Запуск:
```
me3.exe launch -p profile.me3
```
или:
```
me3.exe launch -g nightreign --package dist
```

Только офлайн. Онлайн с модами = риск бана.

### Объединение параметров модов

`NrRegTool merge-params` сравнивает параметры модов с ванильным
`regulation.bin` той же калибровки. Изменения в разных полях одной строки
совмещаются. Для таблиц выпадения реликвий чистые добавления можно
дописать к пулу другого мода, если новые ID эффектов в нём свободны.
При несовместимых изменениях команда печатает таблицу, ID и поле,
где применимо, и завершает работу с кодом 3. Выходной файл создаётся
по новому пути после успешного объединения.

```powershell
dotnet run --project src/NrRegTool -c Release -- merge-params `
    "<путь Nightreign>/Game/regulation.bin" `
    "build/compatibility/regulation.bin" `
    "<папка FIA>/regulation.bin" `
    "<папка Cuervo>/regulation.bin"
```

Локальные файлы Cuervo и FIA v31_U02 калибровки 1.03.5 прошли
объединение параметров. Совместимость полного пакета требует отдельной
проверки общих HKS, анимаций, меню и текстов. Для Cuervo и MoreWeapons
остаются пересечения новых ID, включая оружие и навык.

---

## 7. Ошибки и валидация

Builder обязан проверять:
- `slot >= 11` и уникален;
- все производные ID свободны в ванильном regulation;
- `textBase` не пересекается с другими hero packs;
- обязательные поля `locales.en.name`, `id`, `cloneFrom`;
- `stats.levels` — 4 записи, уровни 1/2/12/15, значения в допустимых границах;
- ассеты существуют (если указаны);
- версия игры/paramdef совместима.

Ошибки — понятные, с указанием файла/поля.

---

## 8. Что НЕ входит в MVP

- DLL-хуки (двойной прыжок на уровне движка).
- Импорт кастомных FLVER/анимаций.
- Визуальный редактор.
- Автоматический импорт портретов/иконок в TPF.
- Онлайн-совместимость.

Эти пункты — отдельные этапы roadmap.
