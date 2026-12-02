# Zapret Manager v1.0.0

Независимая современная графическая оболочка (WinForms / .NET 8) для [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).

> **Важно:** Репозиторий и релиз **не содержат** бинарных файлов `zapret` (`winws.exe`, `WinDivert`, списков и `.bat`-стратегий). При первом запуске вы можете скачать актуальный релиз Flowseal в 1 клик через встроенное **Автообновление с GitHub** либо импортировать заранее скачанный архив `.zip` / `.rar` / `.7z` или папку.

---

## Возможности

- **Полная независимость от папки Zapret** — хранение версий, настроек и логов в `%LocalAppData%\ZapretManager`, поддержка нескольких версий и автоперенос пользовательских списков доменов при обновлении.
- **Автообновление с GitHub** — загрузка и установка последнего релиза [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) и [Beastiesss/ZapretManager](https://github.com/Beastiesss/ZapretManager).
- **Изолированный подбор лучшей стратегии (Smart Auto-Select)** — тестирует стратегии через отдельный `winws.exe` на выделенных портах (`58200–58299`), не разрывая текущие подключения.
- **Быстрая смена стратегии из трея** — «Стратегия» с автоматической сортировкой и краткой сводкой (`Y:4/4 D:4/4 P:42ms`).
- **Мониторинг пинга в реальном времени** — живые индикаторы Discord / YouTube в шапке и трее + **живой график Sparkline** (последние 30 замеров и процент потерь).
- **Умный мониторинг (Watchdog)** — отличает общий сбой интернета от сбоя обхода, анализирует свежие логи клиента Discord и при сбое предлагает рабочую стратегию через уведомление Windows (отключается в настройках).
- **Редактор списков доменов + пресеты с RU/EN поиском** — `list-general-user.txt` и `list-exclude-user.txt`, 22 популярных сервиса с русским и английским поиском (`твиттер`, `инста`, `чатгпт`, `твич` и др.).
- **Инструменты и профиль** — управление службой Windows, «Перезапустить Discord», очистка кэша Discord, диагностика, обновление `hosts`, экспорт/импорт профиля настроек (`.json`).

---

## Быстрый старт

1. Скачайте `ZapretManager-v1.0.0-win-x64.zip` со страницы **Releases** и распакуйте в любую папку.
2. Убедитесь, что установлен [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
3. Запустите `ZapretManager.exe` (от имени администратора для запуска `winws.exe` и управления службой Windows).
4. В разделе **«Версии Zapret»** нажмите **«Автообновление с GitHub»** или скачайте архив с [релизов Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) и нажмите **«Добавить версию»**.

> **Важно:** Скачивайте ТОЛЬКО релизы [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) во избежание кражи личных данных.

---
## Сборка из исходников

Требуется [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) (Windows):

## Благодарности
- Оригинальные стратегии и сборка обхода: [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube)
- Ядро DPI-обхода `zapret` / `winws`: [bol-van/zapret](https://github.com/bol-van/zapret)
