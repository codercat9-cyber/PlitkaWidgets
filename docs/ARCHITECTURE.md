# Архитектура

```
PlitkaWidgets/
├─ PlitkaWidgets.sln
├─ Directory.Build.props        общие версия, метаданные, анализаторы, детерминированная сборка
├─ global.json                  .NET SDK 10.0.1xx
├─ src/
│  ├─ PlitkaWidgets.Core/       без WPF, покрыто тестами
│  │  ├─ TileConfig.cs          модель config.json (совместима с 1.x) + JSON source generator
│  │  ├─ ProfileStore.cs        Profiles\<id>\: перечисление, создание, атомарная запись, удаление в Корзину
│  │  ├─ GridLayout.cs          сетка рабочего стола, привязка, ближайшая свободная ячейка
│  │  ├─ DropPlanner.cs         что делать с брошенным файлом: копия / ярлык / пропустить
│  │  ├─ AutoStart.cs           HKCU\...\Run + переезд с VBS-автозапуска 1.x
│  │  ├─ ColorText.cs, AppPaths.cs, Log.cs
│  │  └─ Native/                ShellLink (IShellLinkW), RecycleBin (SHFileOperationW)
│  └─ PlitkaWidgets/            WPF-приложение
│     ├─ App.xaml(.cs)          один процесс: плитки + менеджер, аргументы, жизненный цикл
│     ├─ Theme.xaml             тёмная тема: меню, кнопки, слайдеры, тумблер, скроллбар
│     ├─ Tiles/                 TileWindow (плитка), TileItem (элемент внутри)
│     ├─ Windows/               ManagerWindow, SettingsWindow, WindowChrome (Mica), ColorDialog
│     ├─ Services/              IconService, WallpaperBackdrop + BoxBlur, ProfileWatcher,
│     │                         SingleInstance, MemoryTrim
│     └─ Interop/Win32.cs       все P/Invoke в одном файле, только документированный API, только System32
├─ tests/PlitkaWidgets.Core.Tests/   xUnit: конфиги 1.x, сетка, правила drop, автозапуск
├─ build/publish.ps1            portable/lite архивы + SHA256SUMS.txt
├─ build/sign.ps1               подпись signtool с меткой времени
├─ dist/ЧИТАЙ МЕНЯ.txt          readme, который кладётся в архив
└─ .github/workflows/           ci.yml (сборка+тесты), release.yml (тег → релиз, подпись, аттестация)
```

## Поток старта

```mermaid
flowchart TD
    A[PlitkaWidgets.exe] --> B{Мьютекс Local\PlitkaWidgets.Host свободен?}
    B -- нет --> C[Сигнал ShowManager работающей копии] --> X[выход]
    B -- да --> D{--autostart?}
    D -- да --> E[Ждать Shell_TrayWnd, обычно 0 мс]
    D -- нет --> F
    E --> F[Переезд автозапуска 1.x, если есть]
    F --> G[ProfileStore.LoadAll]
    G --> H[TileWindow на каждый профиль]
    H --> I[Сетка, мини-превью, значки из кэша в фоне]
    I --> J[ProfileWatcher на Profiles\]
    J --> K[Простой 4 с → подрезка памяти]
```

## Плитка

```mermaid
stateDiagram-v2
    [*] --> Свёрнута
    Свёрнута --> Свёрнута: перетаскивание → привязка к сетке
    Свёрнута --> Раскрыта: клик
    Раскрыта --> Свёрнута: фокус ушёл (Deactivated) / Esc / клик по пустому / запуск элемента
    Раскрыта --> Раскрыта: drop файлов, переименование, меню, настройки
```

Слои окна плитки снизу вверх: размытый кусок обоев (общая картинка, `ImageBrush.Viewbox` под позицию окна) →
цветная заливка (`BgColor`, альфа = плотность) → светлый кант по краю → содержимое. Скруглённые углы и тень даёт DWM.

## Данные

```
<папка exe>\Profiles\<id>\config.json    настройки плитки (формат 1.x + читаемая кириллица)
<папка exe>\Profiles\<id>\Files\         содержимое плитки
<папка exe>\plitka.log                   ошибки и время старта, ≤ 256 КБ с ротацией
%LOCALAPPDATA%\PlitkaWidgets\IconCache\  PNG-кэш значков, записи старше 90 дней удаляются
```

Если папка exe недоступна для записи (например, Program Files), профили и лог уходят в `%LOCALAPPDATA%\PlitkaWidgets`.

## Решения и причины

- **Один процесс.** Плитки — окна одного процесса: общий рантайм, общие кэши, прямые вызовы между плитками.
  Менеджер — окно того же процесса, а не второй exe со своим рантаймом на 68 МБ.
- **Свой блюр, а не системный акрил.** У Mica/Acrylic фиксированный радиус и они гаснут на неактивных окнах,
  а плитка всегда неактивна. Поэтому размытые обои рисуются самостоятельно.
- **Deactivated вместо хука мыши.** Тот же UX («клик мимо — свернуть») без глобального перехвата ввода.
- **Перетаскивание по правилам Проводника.** Папки и exe — ярлыком (копия exe без его DLL не запустится),
  остальное — копией, Ctrl/Alt меняют поведение. Ничего не перезаписывается.
