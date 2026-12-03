<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/banner-dark.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/banner.png">
    <img src="assets/banner.png" alt="ZapretManager" width="100%">
  </picture>
</p>

# Zapret Manager v2.0.0

Независимая современная графическая оболочка (WinForms / .NET 8) для [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).

> [!IMPORTANT]
> Репозиторий и релиз **не содержат** бинарных файлов `zapret` (`winws2.exe` / `winws.exe`, `WinDivert`, списков и `.bat`-стратегий). При первом запуске вы можете скачать актуальный релиз Flowseal в 1 клик через встроенное **Автообновление с GitHub** либо импортировать заранее скачанный архив `.zip` / `.rar` / `.7z` или папку.

---

## Возможности

- **Полная независимость от папки Zapret** — хранение версий, настроек и логов в `%LocalAppData%\ZapretManager`, поддержка нескольких версий и автоперенос пользовательских списков доменов при обновлении.
- **Автообновление с GitHub** — автоматическое обновление [Beastiesss/ZapretManager](https://github.com/Beastiesss/ZapretManager) при запуске (с уведомлением и автоперезапуском; при отключении приходит уведомление с кнопкой «Обновить сейчас» и прыгающим значком в «Настройках»), а также загрузка последних релизов [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).
- **Изолированный подбор лучшей стратегии (Smart Auto-Select)** — тестирует стратегии через отдельный `winws.exe` на выделенных портах (`58200–58299`), не разрывая текущие подключения.
- **Быстрая смена стратегии из трея** — меню «Стратегия» с автоматической сортировкой и краткой сводкой (`Y:4/4 D:4/4 P:42ms`).
- **Мониторинг пинга в реальном времени** — живые индикаторы Discord / YouTube в шапке и трее + **живой график Sparkline** (последние 30 замеров и процент потерь).
- **Умный мониторинг (Watchdog)** — отличает общий сбой интернета от сбоя обхода, анализирует свежие логи клиента Discord и при сбое предлагает рабочую стратегию через уведомление Windows (отключается в настройках).
- **Детектор конфликтов** — автоматическая проверка сторонних конфликтующих сервисов при запуске и во вкладке «Служба и система», индикатор предупреждения (`⚠`) в боковом меню и выгрузка сторонних сервисов в 1 клик.
- **Плавные встроенные уведомления** — всплывающие уведомления в правом нижнем углу окна вместо стандартных окон Windows.
- **Редактор списков доменов + пресеты с RU/EN поиском** — `list-general-user.txt` и `list-exclude-user.txt`, 22 популярных сервиса с русским и английским поиском (`твиттер`, `инста`, `чатгпт`, `твич` и др.).
- **Инструменты, служба и профиль** — умное управление службой Windows, «Перезапустить Discord», очистка кэша Discord, диагностика, обновление `hosts`, экспорт/импорт профиля настроек (`.json`), вкладка «О программе» с обратной связью.

---

## Что нового в v2.0.0

- **Полная поддержка `zapret-discord-youtube 2.0.0` (`zapret2`)** — работа с новым ядром `bin\winws2.exe`, директорией `lua\`, режимом `Youtube WS` (`%YoutubeWSOptions%`, `%YoutubeWSProfile%`), многострочными `.bat`-скриптами и установкой службы Windows с флагом `--chdir` при полном сохранении обратной совместимости с версиями `1.x` (`winws.exe`).
- **Изолированный автоподбор для `2.0.0`** — корректная фильтрация новых ключей `--wf-tcp-out` / `--wf-udp-out` / `--wf-tcp-empty` при тестировании стратегий без разрыва текущих соединений.
- **Чёткий ClearType-текст в уведомлениях** — рендеринг шрифта во всплывающих 120 FPS уведомлениях переведён на нативный GDI ClearType без потери плавности анимации.
- **Интерактивная пасхалка в интерфейсе** — небольшая секретная коробка на темах оформления «Сеть».

---

## Быстрый старт

1. Скачайте `ZapretManager-v2.0.0-win-x64.zip` со страницы **[Releases](https://github.com/Beastiesss/ZapretManager/releases)** и распакуйте в любую папку.
2. Убедитесь, что установлен [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
3. Запустите `ZapretManager.exe` (от имени администратора для запуска `winws2.exe` / `winws.exe` и управления службой Windows).
4. В разделе **«Версии Zapret»** нажмите **«Автообновление с GitHub»** или скачайте архив с [релизов Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) и нажмите **«Добавить версию»**.

> [!CAUTION]
> Скачивайте ТОЛЬКО релизы [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) во избежание кражи личных данных.

---

## Сборка из исходников

Требуется [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) (Windows):

```bat
build.cmd
```

---

## Благодарности

- Оригинальные стратегии и сборка обхода: [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube)
- Ядро DPI-обхода `zapret` / `winws`: [bol-van/zapret](https://github.com/bol-van/zapret)
