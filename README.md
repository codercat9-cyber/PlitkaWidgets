# Плитка Виджетс (Plitka Widgets)

Стеклянные плитки-папки для рабочего стола Windows: как папки на Android/iOS, только в винде.
Складываешь в плитку ярлыки, файлы и папки, клик раскрывает её, клик мимо сворачивает. Рабочий стол чистый.

- Стекло с настраиваемым размытием обоев (0–60), цветом и плотностью; скруглённые углы и системная тень Windows 11.
- Значки 48px, сетка рабочего стола с привязкой, раскрытие в любую сторону.
- Перетаскивание по правилам Проводника: папки и программы ярлыком, остальное копией (Ctrl — копия, Alt — ярлык).
- Удаление только в Корзину. Портабельно: данные лежат рядом с exe.
- Один лёгкий процесс: ~40 МБ в диспетчере задач на 10 плиток, старт ~1,3 с, автозапуск без пауз и скриптов.

> **English.** Plitka Widgets puts glassy folder tiles on the Windows 10/11 desktop, like app folders on Android/iOS.
> Drop shortcuts, files and folders onto a tile; click to expand, click elsewhere to collapse. Portable, no installer,
> no admin rights, no network access. Download: [Releases](https://github.com/codercat9-cyber/PlitkaWidgets/releases) ·
> [Code signing policy](docs/CODE_SIGNING.md) · License: MIT.

## Быстрый старт

1. Скачай архив из [Releases](../../releases):
   - `portable` — всё внутри, ставить ничего не надо;
   - `lite` — 1 МБ, нужен [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
2. Распакуй куда угодно, запусти `PlitkaWidgets.exe`.
3. В менеджере впиши название и нажми «Создать». Перетаскивай на плитку что хочешь.

| Действие | Как |
|---|---|
| Раскрыть / свернуть | клик по плитке / клик мимо, Esc |
| Добавить | перетащить файл, ярлык или папку на плитку |
| Убрать элемент | крестик при наведении (в Корзину) или вытащить мышкой |
| Настройки, переименование, направление раскрытия | правый клик по плитке |
| Менеджер плиток | повторный запуск exe или «Менеджер плиток…» в меню плитки |
| Автозапуск | тумблер в менеджере (запись в `HKCU\…\Run`, без прав администратора) |

Аргументы командной строки: `--manager` — сразу открыть менеджер, `--autostart` — тихий старт вместе с Windows.

## Автозапуск: рекомендация

Включать стоит. Плитки — часть рабочего стола, и без автозапуска их придётся поднимать руками после каждой
перезагрузки. Сделано так, чтобы автозапуск был мгновенным и не выглядел подозрительно:

- обычная запись `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` → `"…\PlitkaWidgets.exe" --autostart`;
  ни VBS, ни планировщика задач, ни службы, ни прав администратора;
- никаких фиксированных пауз: если панель задач ещё не появилась, программа ждёт её, проверяя каждые 200 мс;
- включается и выключается только тумблером в менеджере, без спроса программа себя не прописывает;
- запись видна и отключается в «Диспетчер задач → Автозагрузка», тумблер это учитывает.

Планировщик задач стартует чуть раньше Run-записей, но создание задач — ещё один повод для эвристик
антивирусов, поэтому выбран стандартный путь.

## Удаление

1. Открой менеджер (повторный запуск `PlitkaWidgets.exe`) и выключи «Запускать вместе с Windows».
2. Нажми «Выход».
3. Удали папку программы и, если хочешь, кэш значков `%LOCALAPPDATA%\PlitkaWidgets`.

Больше программа нигде ничего не оставляет.

## Code signing policy

Free code signing provided by SignPath.io, certificate by SignPath Foundation.

- Подписывается только `PlitkaWidgets.exe`, собранный GitHub Actions из тега этого репозитория; каждую подпись вручную
  одобряет мейнтейнер.
- Committers and reviewers: [codercat9-cyber](https://github.com/codercat9-cyber) ·
  Approvers: [codercat9-cyber](https://github.com/codercat9-cyber)
- Privacy: this program will not transfer any information to other networked systems unless specifically requested
  by the user or the person installing or operating it.

Подробно: [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md).

## Сборка

Нужен [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (версия зафиксирована в `global.json`).

```powershell
dotnet build PlitkaWidgets.sln -c Release
dotnet test PlitkaWidgets.sln -c Release
./build/publish.ps1                 # artifacts\: portable + lite, zip, SHA256SUMS.txt
./build/publish.ps1 -Rid win-arm64  # сборка под ARM
```

Открывать в Visual Studio 2022 17.14+ или Rider: `PlitkaWidgets.sln`.

## Документация

- [Архитектура](docs/ARCHITECTURE.md): структура решения, поток старта, решения и их причины.
- [Антивирусы и подпись](docs/ANTIVIRUS.md): почему 1.x ловила эвристики, что исправлено, как подписывать.
- [Производительность](docs/PERFORMANCE.md): замеры 1.x → 2.0 и откуда выигрыш.
- [История изменений](CHANGELOG.md).

## Переезд с 1.x (FolderWidget.exe + WidgetManager.exe)

Положи `PlitkaWidgets.exe` и DLL рядом со старой папкой `Profiles\` и запусти. Все плитки подхватятся как есть.
Старая запись автозапуска через `delayed_start.vbs` при первом запуске заменится прямой (если автозапуск был
отключён в диспетчере задач, он так и останется выключенным). `FolderWidget.exe`, `WidgetManager.exe` и
`delayed_start.vbs` после этого можно удалить.

## Благодарности

- **Настя** — идея, дизайн, вкус и жёсткий QA
- **Кибер Кот** — моральная поддержка и надзор
- **Жмини (Gemini)** — первая версия, заложил фундамент
- **Клод (Claude)** — главный допиливатель всех косяков

И селёдке с обоев, которая честно отработала фоном на всех тестах стекла. 🐟

## Лицензия

[MIT](LICENSE)
