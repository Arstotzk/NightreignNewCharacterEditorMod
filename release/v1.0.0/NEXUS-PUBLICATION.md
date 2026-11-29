# Публикация на Nexus Mods и GitHub — 1.0.0

## Порядок публикации

1. Создайте два пустых репозитория GitHub. В каждой подготовленной копии из `release/public-repositories` укажите URL нового репозитория и отправьте ветку и тег. Используйте именно подготовленные копии. В истории рабочих репозиториев есть сохранения, извлечённые игровые данные и сторонние инструменты.

   ```powershell
   $repoUrl = 'https://github.com/YOUR-ACCOUNT/YOUR-REPOSITORY.git'
   git remote add origin $repoUrl
   git push -u origin main
   git push origin v1.0.0
   ```

2. Создайте GitHub Release для каждого тега `v1.0.0`. Перед публикацией исходников Куэрво проверьте происхождение иллюстраций. Выберите лицензию GitHub и разрешения Nexus для материалов, права на которые принадлежат вам.
3. Перед загрузкой ZIP Куэрво на Nexus или GitHub подтвердите разрешение TerraMag на включённые ресурсы MoreWeapons и разрешение правообладателей на производные анимации из The Duskbloods Network Test. MoreWeapons требует разрешения на использование и изменение ассетов и запрещает начисление Donation Points за моды с ними. Если разрешения получить не удастся, замените спорные ресурсы или предоставьте локальную сборку из разрешённых входных файлов пользователя. [Условия MoreWeapons](https://www.nexusmods.com/eldenringnightreign/mods/554) · [Правила Nexus Mods](https://help.nexusmods.com/article/28-file-submission-guidelines)
4. Проверьте чистую офлайн-установку Куэрво из обоих ZIP. Проверьте выбор персонажа и повторную загрузку сохранения, двойной прыжок, воздушный рывок, обе активные способности, реликвии и Battle Record. Проверьте приватную сессию Seamless перед тем, как указывать, что кооп протестирован. Добавьте скриншоты из релизной сборки и применимые теги раскрытия использования ИИ. [Правила Nexus Mods](https://help.nexusmods.com/article/28-file-submission-guidelines)
5. На Nexus Mods выберите игру **Elden Ring Nightreign** и создайте страницу для каждого мода. Опубликуйте фреймворк первым. На обеих страницах укажите `1.0.0` в полях версии страницы и основного файла, выберите ручную загрузку и добавьте ссылку на соответствующий GitHub-репозиторий.
6. На странице фреймворка добавьте Mod Engine 3 в **Off-site requirements**. На странице Куэрво добавьте ссылку на опубликованный фреймворк в **Nexus requirements** как обязательную зависимость, а ME3 — в **Off-site requirements**. Укажите Seamless Co-op как дополнительную зависимость для приватного коопа. MoreWeapons и The Duskbloods нужны для локальной сборки из исходников. Для готового архива отдельных загрузок этих ресурсов не требуется.
7. В разделе Credits укажите Gary Tierney и участников ME3, Yui для интеграции Seamless и авторов сторонних ассетов в соответствии с полученными разрешениями. Скопируйте английские тексты из соответствующих блоков ниже.

## Тексты для Nexus Mods


### Nightreign Character Framework

- **Title** — Nightreign Character Framework
- **Category** — Utilities
- **Main file** — `NightreignCharacterMod-1.0.0.zip`
- **File description** — Shared ME3 runtime for custom Nightfarer packages. Includes Russian and English installation instructions. Requires a separately installed character package.
- **Requirements** — Windows Steam Nightreign 1.03.3 (executable 1.3.3.0 and calibration 1.03.5) and [Mod Engine 3 v0.13.0](https://github.com/garyttierney/me3/releases/tag/v0.13.0).
- **Changelog** — 1.0.0 — Initial public release of the shared character runtime and source builder.

**Short description**

Build and play custom Nightfarers in additional character slots. The ME3 runtime keeps all ten original Nightfarers available, and the source includes a builder and a sample hero.

**Long description**

Nightreign Character Framework lets character mods add a new Nightfarer to the Roundtable Hold selection menu. The shared runtime makes custom slots selectable and supports garb previews and relic rites for new characters. Install it once, then follow the instructions for the character you want to play.

For mod authors, the linked GitHub repository contains the builder, a sample hero configuration, a JSON schema, and a step-by-step guide. You can start from a vanilla donor and customize stats, equipment, text, artwork, and relics. The builder can assemble several source packs into a single ME3 package with shared parameters, menus, and localization.

Use the Steam Windows version of Nightreign 1.03.3 with calibration 1.03.5 and Mod Engine 3 v0.13.0. Follow INSTALL.txt for the runtime and your character mod's instructions for its package. Use an offline profile and a dedicated mod save for solo play.

### Cuervo — A New Nightfarer

- **Title** — Cuervo — A New Nightfarer
- **Category** — Gameplay
- **Main file** — `CuervoCharacter-1.0.0.zip`
- **File description** — Cuervo's character package and native plugin. Includes ME3 profiles and English and Russian installation instructions. Requires the Character Framework 1.0.0.
- **Nexus requirement** — Nightreign Character Framework 1.0.0 (required).
- **Off-site requirement** — [Mod Engine 3 v0.13.0](https://github.com/garyttierney/me3/releases/tag/v0.13.0).
- **Optional requirement** — [Seamless Co-op (Nightreign) 1.13](https://www.nexusmods.com/eldenringnightreign/mods/3) for the optional private co-op profile. Solo play requires no Seamless setup.
- **Changelog** — 1.0.0 — Initial public release with a separate slot, Windstep, Mist Raven, Dryleaf Whirlwind, custom relics and vessels, and a Battle Record entry.

**Short description**

Play as Cuervo, a fast Nightfarer with a double jump, air dash, Mist Raven counter and a spinning aerial Ultimate Art. Includes a dedicated slot, relics and vessels.

**Long description**

Cuervo joins the Roundtable Hold roster as a new Nightfarer. His high dexterity and stamina support an aerial playstyle built around closing distance and following up from above.

- **Windstep** — Jump again or dash in midair, once each before touching down. Jump attacks are stronger.
- **Mist Raven** — Slip past an incoming attack, reappear behind a locked-on target and strike from above.
- **Dryleaf Whirlwind** — Rise in a flurry of spinning strikes and crash down to stagger nearby enemies.
- **Relics and vessels** — Use Cuervo's own relics and vessels to customize his kit.

Install Mod Engine 3 v0.13.0 and Nightreign Character Framework 1.0.0, then follow INSTALL.txt in the Cuervo download. Select him at Roundtable Hold. The supplied solo profile uses a separate save. The optional Seamless profile is for private groups running matching versions of the game and every mod.

Cuervo targets Nightreign 1.03.3 with calibration 1.03.5. Mods that edit the same regulation, player scripts, animation binders, menus or text need a combined build. For support, include your game version, ME3 version, active packages, and whether the issue occurs offline or in Seamless.
