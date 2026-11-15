# Подпись кода / Code signing

## Коротко

**Релизы Plitka Widgets не подписаны сертификатом подписи кода.** Это осознанное решение, а не недосмотр.

Сертификат подписи кода выдаётся только юридическому или проверенному физическому лицу и стоит денег каждый год.
Бесплатные программы для open source (например, SignPath Foundation) ставят на сертификат своё имя и поэтому
требуют, чтобы у проекта уже была заметная репутация. Ждать этого ради бесплатной утилиты мы не стали.

Подпись доказывает только, *кто* выпустил файл и что его не изменили после подписи. Это же доказывается иначе:

| Что даёт подпись | Чем это заменено у нас |
|---|---|
| Файл не подменили после выпуска | `SHA256SUMS.txt` в каждом релизе |
| Файл собран тем, кто заявлен | [Аттестация происхождения GitHub](https://github.com/codercat9-cyber/PlitkaWidgets/attestations): криптографическое подтверждение, что архив собран GitHub Actions из этого репозитория и из конкретного коммита |
| Издателю можно доверять | Открытый код (~3000 строк C#), публичный лог каждой сборки во вкладке Actions, автоматические проверки в CI |

Как проверить всё это самому — на [главной странице](../README.md#safety).

## Что увидит пользователь

- **SmartScreen** при первом запуске скачанного exe: «Windows защитила ваш компьютер» → «Подробнее» → «Выполнить в любом случае».
- В свойствах файла: «Издатель: неизвестен».
- Изредка эвристические срабатывания антивирусов (ML/Generic) на новый неподписанный exe. Что с этим делать —
  в разделе [«Если антивирус всё-таки удалил файл»](../README.md#safety).

## Для форков: как подписать свою сборку

Лицензия MIT разрешает распространять форк под своим именем и со своей подписью. Всё для этого уже есть:

- **SignPath (бесплатно для OSS с репутацией).** Шаг подписи в [`release.yml`](../.github/workflows/release.yml)
  включается сам, если в репозитории заданы переменные `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`,
  `SIGNPATH_POLICY_SLUG` и секрет `SIGNPATH_API_TOKEN`. Их условия: <https://signpath.org/terms>
  (понадобится раздел «Code signing policy» на главной и в релизах).
- **Свой сертификат** (Certum Open Source, OV/EV любого центра сертификации): [`build/sign.ps1`](../build/sign.ps1)
  подписывает exe через signtool с меткой времени RFC 3161.
- **Самоподписанный сертификат не поможет**: ему доверяет только компьютер, куда его вручную поставили.

Что подписывать: только `PlitkaWidgets.exe`. DLL рантайма Microsoft рядом с ним (`*_cor3.dll`) уже подписаны Microsoft.

---

## English

**Plitka Widgets releases are not code-signed** — a deliberate choice for a free utility: certificates cost money every
year, and free OSS programs require an established reputation first. Instead, every release ships with SHA-256 checksums
and a [GitHub build provenance attestation](https://github.com/codercat9-cyber/PlitkaWidgets/attestations) that
cryptographically proves the archive was built by GitHub Actions from this repository. The source is small and the build
log is public. Windows SmartScreen may show a warning on first run: “More info” → “Run anyway”.

Forks are welcome to sign their builds: the SignPath step in `release.yml` activates when the SignPath variables and
secret are configured, and `build/sign.ps1` signs with your own certificate.

**Privacy:** this program will not transfer any information to other networked systems unless specifically requested
by the user or the person installing or operating it. It contains no network code.
