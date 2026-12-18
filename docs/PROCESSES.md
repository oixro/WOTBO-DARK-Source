# Процессы

`IProcessService` (`Services/Processes`) заменяет локальные
`hcmd/scmd/powershell/OpenUrl` из `MainForm`, `Form2`, `Form4`.
Привилегированные операции TrustedInstaller выполняются нативно
(`Services/Privileges/TrustedInstaller.cs`) и внешний `su.exe` не используют.

## Методы

| Метод | Бывший | Семантика |
|---|---|---|
| `StartCaptured(command)` | `hcmd` | `cmd.exe /c chcp 65001 & command`, скрытое окно, stdout/stderr в лог, **без ожидания** |
| `StartCapturedAsync(command)` | `hcmdAsync` | то же через `Task.Run`; не ждёт завершения команды |
| `StartDetached(command, hidden)` | `scmd` | `cmd.exe /c command`; `hidden` — для `Form2/Form4` |
| `StartPowerShell(command)` | `powershell` | `powershell /command command`, скрытое окно |
| `OpenUrl(url)` | `OpenUrl` | открывает ссылку; `false`, если браузер не найден |

## TrustedInstaller

Операции с защищёнными ключами и файлами не запускают `su.exe`/`cmd.exe`:
`TrustedInstaller` получает и кэширует токен службы TrustedInstaller,
`TrustedInstallerScope` временно имперсонирует поток, а `NativeRegistry`,
`RegFileImporter` и `NativeFile` вызывают Win32 API напрямую. Обычные
операции идут от администратора; TI подключается только при отказе доступа
или для заведомо TI-путей.

## Совместимость

Локальные обёртки `hcmd/hcmdAsync/scmd/powershell` в `MainForm` удалены:
все вызовы идут напрямую в `AppServices.Processes`.

`OpenUrl` остался тонкой UI-обёрткой: при неудаче показывает прежний
`MessageBox`.

`Form2` и `Form4` уже делегируют в `StartDetached(line, true)`.

## Логи

- команда — `INFO [Process]`;
- stdout — `DEBUG [Process]`;
- stderr и неудачный запуск — `WARN/ERROR [Process]`;
- привилегированные операции — `INFO [категория] [TI] ...` и шаги токена в `INFO [Privileges] ...`.

`StartCaptured` держит ссылку на процесс до `Exited`, поэтому объект не
собирается GC и последние строки вывода не теряются. При этом вызывающий
поток не блокируется.
