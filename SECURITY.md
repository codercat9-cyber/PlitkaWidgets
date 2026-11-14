# Безопасность

## Что программа делает и чего не делает

- Работает с правами текущего пользователя (`asInvoker`), UAC не запрашивает.
- Не ходит в сеть, ничего не отправляет, не обновляется сама.
- Читает и пишет только свою папку `Profiles\` рядом с exe, свой лог и кэш значков в `%LOCALAPPDATA%\PlitkaWidgets`.
- В реестр пишет только одно значение — `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\PlitkaWidgets`,
  и только когда пользователь включает автозапуск.
- Не перехватывает клавиатуру и мышь, не внедряется в другие процессы, не завершает их.

## Проверка подлинности

Сверь SHA-256 архива с `SHA256SUMS.txt` из релиза и проверь аттестацию сборки:

```powershell
Get-FileHash .\PlitkaWidgets-2.0.0-portable-win-x64.zip -Algorithm SHA256
gh attestation verify .\PlitkaWidgets-2.0.0-portable-win-x64.zip --repo <owner>/<repo>
```

## Сообщить об уязвимости

Через приватное сообщение о уязвимости в GitHub (вкладка Security → Report a vulnerability),
а не через публичный issue.
