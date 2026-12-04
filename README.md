# Zapret Manager v2.0.0

### Независимая графическая оболочка ([.NET 8](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)) для [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).

> [!IMPORTANT]
> Репозиторий и релиз **не содержат** бинарных файлов `zapret` (`winws.exe`, `WinDivert`, списков и `.bat`-стратегий). При первом запуске вы можете скачать актуальный релиз [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) в 1 клик через встроенное **Автообновление с GitHub** либо импортировать заранее скачанный архив `.zip` / `.rar` / `.7z` или папку.

> [!NOTE]
> Разработано с помощью ИИ-ассистента, дизайн и логика определены мной, код проверяется и тестируется вручную, исходники открыты.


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

- **Независимость** — файлы, настройки и логи в `%LocalAppData%\ZapretManager`
- **Автообновление** — [Beastiesss/ZapretManager](https://github.com/Beastiesss/ZapretManager) при запуске, встроенный загрузчик [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).
- **Автоподбор стратегий** — проверка стратегий на выделенных портах (`58200–58299`), не прерывая текущее подключение.
- **График пинга** — индикаторы Discord / YouTube.
- **Детектор падений** — анализирует свежие логи клиента Discord и при сбое предлагает другую стратегию (Отличает общее падение сети от сбоя Discord).
- **Детектор конфликтов** — проверка сторонних сервисов при запуске (`⚠`) в боковом меню и кнопка выгрузки.
- **Редактор доменов** — `list-general-user.txt` и `list-exclude-user.txt` внутри интерфейса.
- **Инструменты** — управление службой Windows, Discord, диагностика, экспорт/импорт профиля настроек (`.json`).

---
## v2.0.0

- **Поддержка `zapret-discord-youtube 2.0.0` (`zapret2`)** — работа с новым ядром `bin\winws2.exe`. Обратная совместимость с предыдущими версиями.
---

## Начало работы

1. Скачайте **[ZapretManager](https://github.com/Beastiesss/ZapretManager/releases)** и распакуйте в любую папку.
2. Для работы нужен [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
3. Запустите `ZapretManager.exe` (от имени администратора для запуска `winws.exe` и управления службой Windows).
4. В разделе «Версии Zapret» нажмите **«Автообновление с GitHub»** или скачайте вручную с [релизов Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) и нажмите **«Добавить версию»**.


---
> [!TIP]
> ## Благодарности
>
> - Оригинальные стратегии и сборка обхода: [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube)
> -  Ядро DPI-обхода `zapret` / `winws`: [bol-van/zapret](https://github.com/bol-van/zapret)
