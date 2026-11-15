# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

*(Русская версия — ниже.)*

## What is signed

- Only `PlitkaWidgets.exe` is signed with this certificate.
- It is built by GitHub Actions ([`release.yml`](../.github/workflows/release.yml)) from a tagged commit of this
  repository, on GitHub-hosted runners. Nothing built on a personal machine is ever signed.
- Every signing request is approved manually by an approver (see team roles).
- The portable build of `PlitkaWidgets.exe` is a .NET single-file bundle. Besides the project's own code it contains the
  unmodified .NET runtime and WPF assemblies (MIT license, published and signed by Microsoft).
- The native runtime files shipped next to the exe in the portable archive (`D3DCompiler_47_cor3.dll`,
  `PenImc_cor3.dll`, `PresentationNative_cor3.dll`, `vcruntime140_cor3.dll`, `wpfgfx_cor3.dll`) are redistributed
  unmodified, already carry Microsoft signatures, and are **not** signed with this certificate.
- Product name is `Plitka Widgets`, product version equals the release tag (e.g. `2.0.0`).

## Team roles

The project is maintained by a single person.

- Committers and reviewers: [codercat9-cyber](https://github.com/codercat9-cyber)
- Approvers: [codercat9-cyber](https://github.com/codercat9-cyber)

Pull requests from anyone else are reviewed by the maintainer before merge. Build scripts and CI configuration
(`build/`, `.github/workflows/`) get the same review as source code.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user
or the person installing or operating it.

Plitka Widgets has no network code at all. It stores data only locally:

- tile settings and contents in `Profiles\` next to the exe;
- a small error/startup log `plitka.log` next to the exe (max 256 KB);
- an icon cache in `%LOCALAPPDATA%\PlitkaWidgets` (safe to delete).

## System changes

- The only change outside its own folders is an optional autostart value
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\PlitkaWidgets`. It is created only when the user turns on
  “Start with Windows” in the manager and removed by the same switch. It is also visible in Task Manager → Startup apps.
- When version 2 starts for the first time and finds the autostart entry of version 1 (`wscript … delayed_start.vbs`)
  from the same folder, it replaces it with the equivalent direct entry, keeping the user's on/off choice.
- No administrator rights are requested (`asInvoker`), no services, scheduled tasks, drivers or shell extensions are installed.

## Uninstallation

1. Open the manager (run `PlitkaWidgets.exe` again) and turn off “Start with Windows”.
2. Click “Exit”.
3. Delete the program folder and, optionally, `%LOCALAPPDATA%\PlitkaWidgets`.

## Verifying a download

- Compare the archive's SHA-256 with `SHA256SUMS.txt` attached to the release.
- Verify the build provenance: `gh attestation verify <archive>.zip --repo codercat9-cyber/PlitkaWidgets`.
- For signed releases: file properties → Digital Signatures, or `signtool verify /pa PlitkaWidgets.exe`.

---

## Политика подписи кода (по-русски)

Бесплатная подпись кода предоставлена SignPath.io, сертификат — SignPath Foundation.

- Подписывается только `PlitkaWidgets.exe`, собранный GitHub Actions из тега этого репозитория. Каждую подпись
  вручную одобряет мейнтейнер. Сборки с личных компьютеров не подписываются.
- DLL рантайма Microsoft рядом с exe распространяются без изменений, они уже подписаны Microsoft.
- Роли: автор, ревьюер и одобряющий — [codercat9-cyber](https://github.com/codercat9-cyber).
- Конфиденциальность: программа не передаёт никакой информации в другие сетевые системы, если этого явно не попросил
  пользователь. Сетевого кода в ней нет, все данные хранятся локально.
- Изменения в системе: только необязательная запись автозапуска в `HKCU\…\Run`, по тумблеру пользователя.
- Удаление: выключить автозапуск в менеджере → «Выход» → удалить папку программы и `%LOCALAPPDATA%\PlitkaWidgets`.
