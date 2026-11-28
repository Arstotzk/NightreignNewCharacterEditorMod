# NightreignNewCharacterEditorMod

Инструментарий для добавления нового героя в Elden Ring Nightreign: сборщик пакетов, схема, общий ME3-плагин `hero_select.dll` и минимальный герой `heroes/example`.

Куэрво развивается в отдельном репозитории `NightreignCuervoCharacter`. Сборка персонажа использует библиотеку. Совместимый локальный лаунчер находится в репозитории Куэрво. Корневой `play-mod.bat` перенаправляет запуск туда.

- [Сборка своего героя и подключение DLL](framework/install/ADDING-A-CHARACTER-RU.txt)
- [Формат пакета героя](docs/hero.schema.json)
- [Зависимости сборки](framework/vendor/README.md)

Версия `hero_select.dll` берётся из `src/NrHeroSelectPlugin/Cargo.toml` и встраивается в свойства файла. После публикации обновляй версию отдельным коммитом для следующего релизного цикла.
