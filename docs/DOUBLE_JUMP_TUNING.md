# Двойной прыжок: состояние и находки (2026-11-12)

Рабочие заметки по пассивке Куэрво «Двойной прыжок» (`docs/SKILLS_WEAPON_PLAN.md`,
этап 1). Код: `framework/hks/cuervo_double_jump.lua` (HKS) и
`ApplyPassiveMarker` в `src/NrCore/HeroBuildPipeline.cs` (параметры).
Коммиты: `9047c312` (толчок от стены, инерция, цепочка у стены),
`addfde5e` (неуязвимость и перья).

## Ветка `test/cuervo-duskbloods-airjump`

`play-mod.bat` на этой ветке запускает отдельную офлайн-сборку
`build/duskbloods-airjump` с сейвом `NR0000_cuervo_airjump.sl2`.
Для проверки выберите Куэрво, отпустите захват цели, удерживайте движение
вперёд и нажмите прыжок повторно в воздухе, вдали от стены. Прыжок без
движения, взлёт с захватом цели и реальный отскок от стены оставлены в
качестве контроля (старые анимации).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-cuervo-airjump-test.ps1 `
  -DuskbloodsNup 'D:\Games\The Duskbloods Network Test Ver. [0400D1D02399A000][v131072].nup'
```

Вход Nightreign: `research/nr/chr/c0000_a00_hi.anibnd.dcx` (другой путь
можно указать через `-NightreignHiBinder`). Донор: Duskbloods `JumpAirFirstFront`,
`a000_022001.hkx`. Тестовый ID Nightreign — `a000_202499` (слот 5 у
`WallJumpStart_B Selector_InputDir`), исходные слоты 0–4 не меняются.
В первом тесте модель поворачивалась на 90°, а ноги пропадали из виду.
Теперь `Master` и `RootPos` используют компенсирующие повороты из скелета
Nightreign (+90° и −90°). Шесть управляющих дорожек стоп и две дорожки
щита не переносятся; дорожки бедра, голени, стопы и носка сохранены.

Тайминг и 40 событий TAE по-прежнему взяты из `a000_202410`. Траектория
теперь отдельная: 65 отсчётов за 1,067 с, вершина через 0,533 с. Стартовые
значения `-Height 16.8 -Distance 12` — в единицах root motion, а не замер в
игре. Точная траектория Duskbloods не записана в донорском HKX: его дорожка
`Master` сдвигается по высоте лишь на 0,036. Автоматический срез старого
отскока на 25-м кадре для нового клипа отключён. Сборщик перечитывает
архивы и проверяет ссылки графа. Проверка визуала и реальной дальности
остаётся ручной.

После теста с удвоенными значениями обнаружилось, что у слоя
`WallJumpStartSelector_WallDir` вес связан с `JumpMotion_Override` (ваниль:
`0,01`). Для слота 5 HKS ставит вес `1,0` и отключает root motion слоя
обычного прыжка через `JumpUseMotion_Bool`, затем восстанавливает обе
переменные при выходе. Разница в игре пока не подтверждена.

## 1. Коротко

| Вопрос | Статус |
|---|---|
| Высота второго прыжка | ✅ Как у прыжка от стены (`W_WallJumpReady` → `W_WallJumpStart`), подстраивается множителем. |
| Сохранение инерции при беге | ✅ Персонаж летит туда, куда направлен стик, без рывка и без видимого разворота. |
| Тройной прыжок у стены | ✅ Прыжок → прыжок от стены → двойной (в любом порядке). |
| Неуязвимость на втором взлёте | 1 с защиты от урона и сбивания по коду; требуется проверка в походе. |
| Эффект перьев | ✅ Вспышка перьев Raptor of the Mists при взлёте. |
| Регресс: Уайлдер/Страж | ⏳ Проверялся на ранней версии; после обёрток `act`/`ExecEventAllBody` не перепроверялся. |

Всё, кроме регресса, подтверждено владельцем в игре 2026-11-12.

## 2. Как устроено

### 2.1 Запуск

- Маркер пассивки — SpEffect `710000` (`env(1116, 710000)`), билдер кладёт его
  на копию шлема Куэрво.
- Обёртка над глобальной `ExecWallJump`: сначала ванильный прыжок от стены,
  если он не сработал — `CuervoExecDoubleJump()`. Один раз за полёт
  (`CUERVO_DOUBLE_JUMP_USED`, сброс на земле в обёртке `Update()`).
- Взлёт: −10 выносливости (`STAMINA_REDUCE_RIDE_JUMP`, как у прыжка от стены),
  `act(2002, 710049)` (неуязвимость и перья, §2.4),
  `ExecEventAllBody("W_WallJumpReady")`.

### 2.2 Направление и инерция

- Ванильная `WallJumpReady_onUpdate` при зажатом стике заново выбирает
  `Selector_WallContactType` по `ContactWallAngle`. В воздухе без стены этот
  угол устаревший, поэтому раньше толчок шёл в случайную сторону.
- Для нашего прыжка (`CUERVO_DOUBLE_JUMP_ACTIVE`) `WallJumpReady_onUpdate`
  подменена: поворот к стику `act(2029, TurnAngle)`, вариант «стена сзади,
  толчок вперёд» (`Selector_WallContactType 1`, `Selector_WallJumpType 1`,
  узел `WallJumpStart_B_F_CMSG`), множитель `act(2001, TRAVEL)`.
- `WallJumpStart_onUpdate` каждый кадр сбрасывает `act(2001)` примерно на 1,
  обёртка ставит наш множитель заново.
- Глобальная `act` обёрнута: `act(2018)` (`LockonFixedAngleCancel`, каждый кадр в
  `WallJumpStart_onUpdate`) пропускается во время нашего прыжка.
- Без стика — ванильный вертикальный толчок.

Перебранные варианты:

| Вариант | Результат |
|---|---|
| `W_Jump_N/F` | обычная высота, отвергнут |
| `W_SuperJump` + `IsAttackWhileTorchGuard` | высота от переменной не меняется, слишком высоко |
| `act(2001)` 4–1000 на варианте «стена спереди, толчок вперёд» | рывок, похожий на телепорт |
| Разворот спиной + «стена спереди, толчок назад» (контакт 0, тип 2, `FLIP`) | инерция есть, но виден разворот назад-вперёд |
| «Стена сзади, толчок вперёд» (контакт 1, тип 1) | **выбран** |

`act(2001)` растягивает весь root motion толчка: вынос и высоту вместе.

### 2.3 Цепочка у стены (тройной прыжок)

Две причины, почему у стены было только два подъёма:

1. В графе поведения нет перехода `WallJumpStart → WallJumpReady` (ваниль
   разрешает один отскок за полёт), поэтому `W_WallJumpReady`, вызванный во
   время толчка, игра пропускает. Обёртка `ExecEventAllBody` в этом случае
   посылает `W_Jump_Loop` (переход `WallJumpStart_to_Jump_Loop` есть) и
   запускает отложенный толчок на следующем `Jump_Loop_onUpdate`.
2. TAE толчка принимает кнопку прыжка только в конце анимации. Через
   `CUERVO_WALL_KICK_CANCEL_FRAMES` кадров толчок Куэрво прерывается в
   `W_Jump_Loop`, если в запасе ещё есть толчок (двойной прыжок или отскок от
   стены). Последний толчок не прерывается.

Кроме того, во время ванильного `WallJumpReady_onUpdate` двойной прыжок
заблокирован (`CUERVO_IN_VANILLA_WALL_READY`), чтобы одно нажатие не запускало
сразу два толчка.

### 2.4 Неуязвимость и перья

- Источник — Raptor of the Mists: анимация `a757_040000` (`c0000.anibnd`,
  `tae/a757.tae`) вешает SpEffect `1570` (весь урон ×0) и `100500` (HKS-окно
  уворота) на 0–0,667 с и запускает FFX `440705` на точке `220` (событие 96).
- Билдер для паков с `skills.passive` добавляет `HeroIds.PassiveDodgeSpEffect`
  (маркер + 1, Куэрво `710001`): копия `1570` с
  `effectEndurance = PassiveDodgeSeconds` (0,6) и `vfxId 710001`, плюс строку
  `SpEffectVfxParam 710001` (шаблон — строка `50`, `initSfxId 440705`,
  `initDmyId 220`, без `midst`).
- `710001` остаётся окном приседа «Туманного ворона». Второй прыжок выдаёт
  отдельную копию `710049` на 1 с с тем же VFX. Пока она активна,
  `hero_select.dll` выставляет флаг неуязвимости, чтобы блокировать также
  реакцию на попадание и сбивание. Прозрачность модели этот код не задаёт.
- Анимацию нашли разовым сканером TAE (Andre.SoulsFormats `TAE.Read`, поиск
  событий с параметром `1540`/`100500` по всем `*.tae`); в репозитории не хранится.

## 3. Ручки настройки

| Где | Значение | Что делает |
|---|---|---|
| `CUERVO_DOUBLE_JUMP_TRAVEL` | 2 | множитель root motion толчка — вынос и высота |
| `CUERVO_WALL_KICK_CANCEL_FRAMES` | 25 | через сколько кадров толчок прерывается в падение, если есть ещё толчок; 0 — выкл |
| `CUERVO_DOUBLE_JUMP_WALL_CONTACT` / `_TYPE` / `_FLIP` | 1 / 1 / FALSE | вариант анимации толчка (§2.2) |
| `CUERVO_DOUBLE_JUMP_MODE` | `"wall"` | `"super"` — экспериментальный `W_SuperJump` |
| `jumpDodge.effectEndurance` (C#) | 1 с | защита второго прыжка |
| `PassiveDodgeSeconds` (C#) | 0,6 с | окно приседа «Туманного ворона» |

Правка Lua — `scripts\build-hks.ps1 -Out dist_plugin` и перезапуск игры: игра
читает собранный `dist_plugin/action/script/c0000.hks`, не исходник. Правка
C# — полная сборка (§5).

## 4. Не сделано / идеи

- Высота независимо от выноса — только правкой root motion `.hkx` анимации
  толчка (DSAnimStudio его, по-видимому, не сохраняет; нужен инструмент для HKX).
- Регресс Уайлдера и Стража на текущей версии: обёртки `act`,
  `ExecEventAllBody`, `Jump_Loop_onUpdate` срабатывают только при флагах
  Куэрво, но в игре не перепроверено.

## 5. Инфраструктура тестов (важные грабли)

### Сборка

```powershell
# только HKS (быстро, не трогает нативы и regulation)
powershell -ExecutionPolicy Bypass -File scripts\build-hks.ps1 -Out dist_plugin

# полная сборка пака — ВНИМАНИЕ: NrHeroBuilder удаляет OutDir целиком
powershell -ExecutionPolicy Bypass -File scripts\build-dist.ps1 -Out dist_plugin -NoBuild
# после полной сборки обязательно вернуть плагин выбора героя:
powershell -ExecutionPolicy Bypass -File scripts\build-hero-plugin.ps1 -NoBuild
```

`HeroBuildPipeline` делает `Directory.Delete(OutDir, true)`
(`src/NrCore/HeroBuildPipeline.cs:208`), поэтому `dist_plugin/natives/hero_select.dll`
и секция `[[natives]]` в `profile.me3` пропадают. Без плагина выбор Куэрво не
применяется: в хабе грузится герой из сейва (наблюдалось 2026-11-12 — «выбор
сломан», лечится `build-hero-plugin.ps1 -NoBuild`).

### Запуск и выбор героя

```powershell
powershell -ExecutionPolicy Bypass -File scripts\select-hero.ps1 `
  -Profile dist_plugin\profile.me3 -Screenshot research\stage2\cs.png
# в меню выбора: курсор обычно уже на Куэрво (3-й ряд, 1-я клетка);
# из 2-го ряда: Left*4, Down. F — подтвердить.
```

- Профиль `dist_plugin/profile.me3` → `savefile = "NR0000_hero_test.sl2"`,
  основной `NR0000.sl2` не трогается.
- Пассивка «Двойной прыжок» видна в статусе (`F2`) и в меню выбора; маркер
  `710000` живёт в сейве, после пересборки брони нужно заново выбрать Куэрво.

### Локации

- **«Сад»** — открытая площадка, точка спавна детерминированная. Из хаба:
  `M, Wait:800, Down*8, Wait:400, F, Wait:5000` (`-GapMs 120`).
  Впереди каменный столб (~8 м), за ним обрыв — при сильном рывке вперёд
  персонаж улетает с обрыва и умирает (проверено).
- **«Арена для поединков»** — из хаба `M, Wait:800, Down*13, ...`.
  Там `M` открывает «Настройки поединков», а не карту; выйти можно только
  перезапуском/смертью. Для замеров направления камера следует за игроком,
  поэтому по кадрам направление плохо читается — нужен детерминированный
  спавн и сравнение скриншотов «до/после».

### Съёмка

```powershell
# серия кадров в один контактный лист (запускать в фоне, затем ввод)
python scripts\burst.py research\stage2\shot.png 18 150
powershell -ExecutionPolicy Bypass -File scripts\game-input.ps1 -Sequence 'Space,Wait:450,Space' -HoldMs 80 -SettleMs 0 -NoFocus
```

- `screenshot.ps1` падает, если папки для `-Out` нет.
- Если игра не в фокусе, скриншот снимает рабочий стол; перед съёмкой —
  `game-input.ps1 -FocusOnly`.
- `game_state.py` определяет экран; в меню выбора может путаться
  (`dialog/hub`), ориентироваться на скриншот.

## 6. Ссылки на код HKS

`research/hks/c0000.lua` (декомпиляция ванили):

| Строка | Что |
|---|---|
| 21581 | `Update()`: сброс `ISENABLE_WALLJUMP` на земле |
| 25876 | `Jump_Loop_onUpdate`: вызов `ExecWallJump()` |
| 26858 | `JumpCommonFunction`: вызов `ExecWallJump()` |
| 27353 | `ExecWallJump`: выбор `Selector_WallContactType` + `W_WallJumpReady` |
| 27669 | `JumpCommonFunction` (начало) |
| 28228 | `WallJumpReady_onUpdate`: `Selector_WallJumpType`, `act(2001)`, `W_WallJumpStart` |
| 28300 | `WallJumpStart_onUpdate`: лазание (`W_Climb_*`), `JumpCommonFunction` |
| 28612 | `SuperJumpLoop_onUpdate`: вызов `ExecWallJump()` |

Ключевые `env()`: `1116, id` — есть SpEffect; `1106, 6` — прыжок
(`ACTION_ARM_CHANGE_STYLE`); `201` — на земле; `2012` — контакт со стеной;
`1001` — выносливость; `371` — heroId. `STAMINA_REDUCE_RIDE_JUMP = -10`
(`research/hks/common_define.lua:18`).

## 7. Скриншоты/кадры

`research/` в `.gitignore`, поэтому кадры не в репозитории:

- `research/stage1/dj2/v1.png` — высокая версия (wall jump), эталон высоты;
- `research/stage1/dj2/v3.png` — обычная высота (`W_Jump_N`);
- `research/stage2/g_A.png`, `g_B_fwd.png` — спавн в «Саду» и полёт вперёд
  с контакт-типом 0;
- `research/stage2/n_t0..n_t3.png` — нейтральные прыжки со всеми типами;
- `research/stage2/c_single/c_double/c_triple.png` — высота на Куэрво;
- `research/stage2/arena*.png`, `d_w/d_s/d_a/d_d.png` — тесты в арене
  (направление по кадрам не читается).
