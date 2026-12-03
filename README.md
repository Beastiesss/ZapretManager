# Zapret Manager v2.0.0

### Независимая графическая оболочка ([.NET 8](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)) для [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).

> [!IMPORTANT]
> Репозиторий и релиз **не содержат** бинарных файлов `zapret` (`winws.exe`, `WinDivert`, списков и `.bat`-стратегий). При первом запуске вы можете скачать актуальный релиз [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) в 1 клик через встроенное **Автообновление с GitHub** либо импортировать заранее скачанный архив `.zip` / `.rar` / `.7z` или папку.

> [!CAUTION]
>  Скачивайте ТОЛЬКО релизы [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) во избежание кражи личных данных. При поиске через Яндекс большой шанс перейти на фишинговую версию, а сам репозиторий [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) скрыт.


---
<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://github.com/user-attachments/assets/1a9f32a3-e54e-4c93-8feb-bcbb8d2ed2b2">
    <source media="(prefers-color-scheme: light)" srcset="https://github.com/user-attachments/assets/bc361c2e-4c77-48ef-a0cb-bc1deae3f56e">
    <img src="https://github.com/user-attachments/assets/bc361c2e-4c77-48ef-a0cb-bc1deae3f56e" alt="ZapretManager" width="100%">
  </picture>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://github.com/user-attachments/assets/6a22f4e1-5494-469a-ae44-89c92d213252">
    <source media="(prefers-color-scheme: light)" srcset="https://github.com/user-attachments/assets/a08cf824-c9ad-41c4-92be-5681efbf4c73">
    <img src="https://github.com/user-attachments/assets/a08cf824-c9ad-41c4-92be-5681efbf4c73" alt="ZapretManager UI" width="100%">
  </picture>
</p>

---
## Возможности

- **Полная независимость от папки Zapret** — хранение версий, настроек и логов в `%LocalAppData%\ZapretManager`, поддержка нескольких версий и автоперенос пользовательских списков доменов при обновлении.
- **Автообновление с GitHub** — автоматическое обновление [Beastiesss/ZapretManager](https://github.com/Beastiesss/ZapretManager) при запуске (с уведомлением и автоперезапуском; при отключении приходит уведомление с кнопкой «Обновить сейчас» и прыгающим значком в «Настройках»), а также загрузка последних релизов [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).
- **Изолированный подбор лучшей стратегии** — тестирует стратегии через отдельный `winws.exe` на выделенных портах (`58200–58299`), не разрывая текущие подключения.
- **Быстрая смена стратегии из трея** — меню «Стратегия» с автоматической сортировкой и краткой сводкой (`Y:4/4 D:4/4 P:42ms`).
- **Мониторинг пинга в реальном времени** — живые индикаторы Discord / YouTube в шапке и трее + **живой график Sparkline** (последние 30 замеров и процент потерь).
- **Умный мониторинг (Watchdog)** — отличает общий сбой интернета от сбоя обхода, анализирует свежие логи клиента Discord и при сбое предлагает рабочую стратегию через уведомление Windows (отключается в настройках).
- **Детектор конфликтов** — автоматическая проверка сторонних конфликтующих сервисов при запуске и во вкладке «Служба и система», индикатор предупреждения (`⚠`) в боковом меню и выгрузка сторонних сервисов в 1 клик.
- **Плавные встроенные уведомления** — всплывающие уведомления в правом нижнем углу окна вместо стандартных окон Windows.
- **Редактор списков доменов + пресеты с RU/EN поиском** — `list-general-user.txt` и `list-exclude-user.txt`, 22 популярных сервиса с русским и английским поиском (`твиттер`, `инста`, `чатгпт`, `твич` и др.).
- **Инструменты, служба и профиль** — умное управление службой Windows, «Перезапустить Discord», очистка кэша Discord, диагностика, обновление `hosts`, экспорт/импорт профиля настроек (`.json`), вкладка «О программе» с обратной связью.

---
## Что нового в v2.0.0

- **Полная поддержка `zapret-discord-youtube 2.0.0` (`zapret2`)** — нативная работа с новым ядром `bin\winws2.exe`, папкой `lua\`, режимом **Youtube WS** (`%YoutubeWSOptions%`, `%YoutubeWSProfile%`) и установкой службы Windows с флагом `--chdir`. Полная обратная совместимость с версиями `1.x` (`winws.exe`) сохранена.
- **Изолированный автоподбор для `2.0.0`** — обновлён перехват тестовых портов под новые ключи фильтрации `--wf-tcp-out` / `--wf-udp-out` / `--wf-tcp-empty` без разрыва текущих соединений.
- **Чёткий шрифт в уведомлениях** — рендеринг текста во всплывающих уведомлениях переведён на нативный GDI ClearType без потери плавности анимации.
- **Секретная пасхалка** — добавлена интерактивная коробка в боковом меню на темах «Сеть».
---

## Что нового в v1.0.1

- **Автообновление программы** — настройка автоматического обновления Zapret Manager с GitHub при запуске (сам скачивает, заменяет файлы и перезапускается); при отключённой опции показывает уведомление с кнопкой «Обновить сейчас» и прыгающий значок на вкладке «Настройки»; исправлена работа скрипта обновления в путях с кириллицей (UTF-8 / `chcp 65001`).
- **Плавные уведомления и диалоги** — стандартные окна уведомлений Windows заменены на всплывающие уведомления в правом нижнем углу окна.
- **Детектор конфликтов и служба** — автоматическая проверка сторонних сервисов при запуске и во вкладке «Служба и система», выгрузка в 1 клик, индикатор предупреждения (`⚠`) в меню; кнопки «Перезапустить», «Остановить» и «Удалить службу» автоматически становятся неактивными, если служба не установлена или не запущена.
- **Прочее** — добавлена вкладка «О программе» с описанием и контактами обратной связи; исправлена перерисовка верхней панели окна в Windows.

---

## Старт

1. Скачайте `ZapretManager` со страницы **[Releases](https://github.com/Beastiesss/ZapretManager/releases)** и распакуйте в любую папку.
2. Убедитесь, что установлен [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
3. Запустите `ZapretManager.exe` (от имени администратора для запуска `winws.exe` и управления службой Windows).
4. В разделе **«Версии Zapret»** нажмите **«Автообновление с GitHub»** или скачайте архив с [релизов Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) и нажмите **«Добавить версию»**.


---
> [!TIP]
> ## Благодарности
>
> - Оригинальные стратегии и сборка обхода: [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube)
> -  Ядро DPI-обхода `zapret` / `winws`: [bol-van/zapret](https://github.com/bol-van/zapret)
