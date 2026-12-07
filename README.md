# Zapret Manager v2.3.0

### Независимая графическая оболочка ([.NET Desktop Runtime 8](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)) для [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).

[![Release](https://img.shields.io/github/v/release/Beastiesss/ZapretManager?style=flat-square&label=Версия&color=6366F1)](https://github.com/Beastiesss/ZapretManager/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Beastiesss/ZapretManager/total?style=flat-square&label=Скачиваний&color=22C55E)](https://github.com/Beastiesss/ZapretManager/releases)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square)

> [!IMPORTANT]
> Репозиторий и релиз **не содержат** бинарных файлов `zapret` (`winws.exe`, `WinDivert`, списков и `.bat`-стратегий). При первом запуске вы можете скачать актуальный релиз [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) в 1 клик через встроенное **Автообновление с GitHub** либо импортировать заранее скачанный архив `.zip` / `.rar` / `.7z` или папку.

> [!NOTE]
> Разработано с помощью ИИ-ассистента, дизайн и логика определены мной, код проверяется и тестируется вручную, исходники открыты.

> [!CAUTION]
> Скачивайте ТОЛЬКО релизы [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) во избежание кражи личных данных. При поиске через Яндекс большой шанс перейти на фишинговую версию, а сам репозиторий [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) скрыт.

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
    <source media="(prefers-color-scheme: dark)" srcset="https://github.com/user-attachments/assets/44f90d37-26db-4569-a0a6-b5b7f1bb7d5b">
    <source media="(prefers-color-scheme: light)" srcset="https://github.com/user-attachments/assets/948b1d39-382e-47d4-b532-afef2c53aa08">
    <img src="https://github.com/user-attachments/assets/948b1d39-382e-47d4-b532-afef2c53aa08" alt="Главная страница — Обход" width="100%">
  </picture>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://github.com/user-attachments/assets/8e5f9618-d9c9-4c08-8427-e123491acf92">
    <source media="(prefers-color-scheme: light)" srcset="https://github.com/user-attachments/assets/330ee68e-c9e4-4b74-a5e7-cf5291bf4995">
    <img src="https://github.com/user-attachments/assets/330ee68e-c9e4-4b74-a5e7-cf5291bf4995" alt="Тестирование стратегий и график пинга" width="100%">
  </picture>
</p>

---
## Возможности

- **Независимость** — файлы, настройки и логи в `%LocalAppData%\ZapretManager`
- **Автообновление** — [Beastiesss/ZapretManager](https://github.com/Beastiesss/ZapretManager) при запуске, встроенный загрузчик [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube).
- **Подбор стратегий** — проверка стратегий на выделенных портах (`58200–58299`), не прерывая текущее подключение.
- **График пинга** — индикаторы Discord / YouTube.
- **Детектор падений** — анализирует свежие логи клиента Discord и при сбое предлагает другую стратегию (отличает общее падение сети от сбоя Discord).
- **Детектор конфликтов** — проверка сторонних сервисов при запуске (`⚠`) в боковом меню и кнопка выгрузки.
- **Редактор доменов** — `list-general-user.txt` и `list-exclude-user.txt` внутри интерфейса.
- **Инструменты** — управление службой Windows, Discord, диагностика, экспорт/импорт профиля настроек (`.json`).

---
## v2.3.0 — Масштабное обновление

- На главное меню с основными настройками добавлена информация по каждой конфигурации после тестирования.
- Обновлен интерфейс: переработано окно тестов, выделилось больше пространства под полезную информацию проверенных конфигов.
- Базовые DNS: уменьшены и добавлено цветовое обозначение работоспособности (по-прежнему можно развернуть чтобы посмотреть состояние отдельного сервиса).
- Доработан "Автоподбор лучшей стратегии" и реализован тест с подбором параметров Fake-пакетов, IPSet-фильтров и YouTube WS.
- Добавлен параметр стабильности: проверяет подключение в несколько прогонов (2 раунда в автоподборе / 6 в ручном тесте + 4 UDP-пакета голоса на потерю пакетов) среди лучших конфигураций обхода, добавлена возможность тестировать вручную выбранный конфиг.
- Исправлен баг с выгрузкой ядра Winws и Winws2, из-за которого не применялись некоторые параметры ZapretManager.
- Улучшена сортировка после тестирования.
- Раздел обновлений переехал в верхнюю часть интерфейса.
- Улучшен детектор падений: теперь различает когда у Discord плохое соединение и сам прогоняет активную конфигурацию на стабильность.
- В тестирование добавлены новые сервера DiscordMedia, DiscordVoiceUDP, DiscordUpdates.

## v2.2.1

- **Безопасное обновление с откатом** — автообновление сохраняет резервную копию текущей версии, проверяет результат копирования и автоматически откатывается при ошибке.
- **Сохранение стабильности** — быстрые проверки больше не затирают сохранённые показатели стабильности и джиттера.
- **Подтверждение выгрузки конфликтов** — после остановки служб и процессов проверяется их фактическое завершение.
- **Точность джиттера и DNS** — классический расчёт джиттера между раундами, проверка резервного DNS и сводка по нескольким адаптерам.

## v2.2.0

- **Проверка стабильности стратегий** — подбор с проверкой стабильности 3-х лучших стратегий.
- **Настройка DNS** — блок «DNS-сервер» в разделе «Обход» с выбором популярных провайдеров.
- **Детектор конфликтов** — выборочная выгрузка отдельных сервисов/процессов.
- **Надёжность и оптимизация** — права администратора теперь запрашиваются сразу при старте, проверка `SHA-256` / целостности архивов с GitHub.
- **Трей** — статус и пинг в трее, настройки DNS.

---

## Начало работы

1. Скачайте **[ZapretManager](https://github.com/Beastiesss/ZapretManager/releases)** и распакуйте в любую папку.
2. Для работы нужен [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
   Прямая ссылка на скачивание: [.NET Desktop Runtime 8.0.34 Win x64](https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-desktop-8.0.34-windows-x64-installer).
3. Запустите `ZapretManager.exe` (от имени администратора для запуска `winws.exe` и управления службой Windows).
4. В разделе «Версии Zapret» нажмите **«Автообновление с GitHub»** или скачайте вручную с [релизов Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) и нажмите **«Добавить версию»**.

---
> [!TIP]
> ## Благодарности
>
> - Оригинальные стратегии и сборка обхода: [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube)
> - Ядро DPI-обхода `zapret` / `winws`: [bol-van/zapret](https://github.com/bol-van/zapret)
