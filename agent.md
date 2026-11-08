# agent.md — Nightreign New Character Editor

Живой документ проекта. Обновляется по мере исследования и разработки.

## 1. Цель проекта

Создать мод и утилиту, которые позволяют **добавлять новых играбельных персонажей (Nightfarers) в Elden Ring: Nightreign**, а не заменять существующих. Новый персонаж должен появляться в меню выбора персонажа отдельным слотом.

Конечная цель — утилита, которая:
1. принимает описание нового персонажа (имя, статы, скиллы, внешность/модель, иконки, тексты);
2. генерирует все необходимые строки параметров и файлы;
3. собирает валидный мод-пакет для me3;
4. не требует ручного редактирования десятков параметров.

## 2. Текущее состояние (2026-11-08)

- Игра установлена, версия **1.03.3.0 Worldwide** (калибровка 1.03.5).
- Исследована структура параметров персонажей.
- Собран прототип утилиты `NrParamTool` (C#): чтение/запись `.param`, дамп в JSON, клонирование героя.
- Собран `NrRegTool` (C#): decrypt/encrypt `regulation.bin` через `SFUtil`, extract/apply параметров.
- **Пайплайн сборки валиден:** `regulation.bin`, перепакованный через `SFUtil`, игра принимает; roundtrip без изменений доходит до меню выбора персонажа.
- **11-й герой успешно добавлен и отображается в меню выбора персонажа** отдельным слотом (клон Wylder). Замена существующих героев не требуется.
- Сетка выбора поддерживает больше 10 героев: при 11 героях появляется прокрутка/вторая страница; 11-й слот доступен стрелками (проверено: 9×Right от Стража).
- Следующий этап: сделать героя уникальным (имя, портрет, статы, скиллы, модель).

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
| .NET SDK | 10.0.301 | система | сборка утилиты |
| Python | 3.12.10 | система | вспомогательные скрипты |
| Node.js | установлен | система | вспомогательные скрипты |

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
tools\me3\bin\me3.exe launch -g nightreign --package mod\files
```
me3 по умолчанию:
- `start_online = false` (матчмейкинг выключен);
- EAC не загружается (запускается `nightreign.exe`, не `start_protected_game.exe`);
- файлы игры не меняются, `regulation.bin` подменяется виртуально.

### Вход в меню выбора персонажа
1. Загрузиться в Roundtable Hold.
2. Нажать `M` — открывается карта с быстрым доступом.
3. Нажать `↓` (Arrow Down) — выбрать пункт «Выбор персонажа» (в списке он второй).
4. Нажать `F` — открыть выбор персонажа.
5. В меню: стрелки — выбор героя, `F` — подтвердить, `Q` — закрыть.

**Важно для автоматизации:** игра принимает скан-коды клавиш. Для стрелок нужно отправлять `KEYEVENTF_EXTENDEDKEY` (флаг `0x0001`) вместе со скан-кодом, иначе `Down` интерпретируется как NumPad. WASD в меню карты двигает персонажа, а не курсор списка.

### Скриншоты и управление
- Скриншот: `scripts/screenshot.ps1` (запускать с `-ExecutionPolicy Bypass`).
- Управление: `SendKeys` + WinAPI `SetForegroundWindow`; работает, пока игра в фокусе.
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
Точные смещения для 9–10 и новых героев нужно проверить.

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

### Команды
```powershell
# распаковка параметров (SFUtil, без Witchy)
src\NrRegTool\bin\Release\net10.0\NrRegTool.exe extract `
  research\vanilla\regulation.bin research\sf\params

# клонирование героя 1 в героя 11
src\NrParamTool\bin\Release\net10.0\NrParamTool.exe clone-hero `
  research\sf\work `
  tools\Smithbox\Assets\PARAM\NR\Defs `
  --new-hero-id 11 --clone-from 1

# сборка regulation.bin
src\NrRegTool\bin\Release\net10.0\NrRegTool.exe apply `
  research\vanilla\regulation.bin research\sf\work mod\hero11\regulation.bin zstd

# запуск
tools\me3\bin\me3.exe launch -g nightreign --package mod\hero11
```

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
| Сетка выбора | 11 слотов, прокрутка работает |
| Мод с 11-м героем | ✅ отображается и выбирается |

### Поведение сетки (подтверждено)
- Базовая сетка — 5 колонок × 2 ряда.
- При 11 героях появляется вертикальная прокрутка: видны 6 слотов (5 верхних + 1 нижний), остальные доступны на предыдущей «странице».
- Навигация линейная по индексу героя; при выходе за пределы видимой области сетка прокручивается.
- 11-й герой (последний) достигается стрелками; его карточка показывает скопированные у Wylder имя и способности.

### Причина краша (решено)
WitchyBND 3.0.1.0 корректно распаковывает NR `regulation.bin`, но обратная сборка даёт файл ~1.88 МБ вместо ~1.97 МБ, который игра не принимает. Рабочий путь — `SFUtil.DecryptNightreignRegulation` / `EncryptNightreignRegulation` (`Keys.NR_REGULATION_KEY`, AES-CBC, DCX_ZSTD).

## 8. Главные неизвестные

1. **Максимум слотов UI.** 11 героев работают, сетка прокручивается. Верхний предел (12, 16, 20?) и точное поведение прокрутки ещё не проверены.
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

### Этап 1 — доказать возможность добавления (MVP)
- [x] Починить/валидировать перепаковку `regulation.bin`.
- [x] Добавить 11-го героя (клон Wylder) и увидеть его в меню.
- [x] Понять, что происходит при переполнении сетки 5×2.
- [x] Зафиксировать минимальный набор правок.
- [ ] Проверить выбор героя без порчи основного сейва (через `me3 --savefile`).

### Этап 2 — полноценный новый герой
- [ ] Новые тексты (имя, описания, подсказки) через FMG.
- [ ] Новые портреты/иконки.
- [ ] Уникальные статы и уровни.
- [ ] Уникальные скилл/ультимейт/пассивка.
- [ ] Камера и поза выбора.

### Этап 3 — внешность и модель
- [ ] Определить, как задаётся модель героя.
- [ ] Добавить кастомную модель/скины.
- [ ] Проверить анимации и оружие.

### Этап 4 — утилита
- [ ] CLI: `new-hero`, `build`, `validate`, `install`.
- [ ] GUI/мастер создания персонажа.
- [ ] Каталог героев, шаблоны, импорт/экспорт.
- [ ] Автоматическая проверка конфликтов ID.

### Этап 5 — упаковка
- [ ] Установщик/архив мода.
- [ ] Версионирование под обновления игры.
- [ ] Документация для пользователей.

## 10. Правила работы

- Тестировать только **офлайн**.
- Перед тестами — бэкап сохранений.
- Не менять файлы игры; мод грузить через me3.
- Не убивать игру, запущенную пользователем вручную.
- Каждое изменение параметров фиксировать в этом файле.
- После подтверждённой гипотезы обновлять разделы 5–7.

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
- Следующие шаги: уникальные имя/портрет/статы/скиллы; проверка выбора через отдельный сейв (`me3 --savefile`).
