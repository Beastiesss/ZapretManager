# Zapret Manager

### Графическая оболочка для [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) под Windows.

Управляет стратегиями обхода: тестирует конфиги на выделенных портах без прерывания соединения, проверяет доступность серверов Discord и загрузку видео YouTube, сама подбирает Fake-пакеты, IPSet и YouTube WS.

[![Release](https://img.shields.io/github/v/release/Beastiesss/ZapretManager?style=flat-square&label=Версия&color=6366F1)](https://github.com/Beastiesss/ZapretManager/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Beastiesss/ZapretManager/total?style=flat-square&label=Скачиваний&color=22C55E)](https://github.com/Beastiesss/ZapretManager/releases)
[![CI](https://img.shields.io/github/actions/workflow/status/Beastiesss/ZapretManager/ci.yml?branch=main&style=flat-square&label=Сборка%20и%20тесты)](https://github.com/Beastiesss/ZapretManager/actions/workflows/ci.yml)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square)

> [!IMPORTANT]
> Репозиторий и релиз не содержат бинарных файлов `zapret` (`winws.exe`, `WinDivert`, списков и `.bat`-стратегий). При первом запуске можно скачать актуальный релиз [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) прямо из программы либо импортировать заранее скачанный архив `.zip` / `.rar` / `.7z` или папку.
> Все релизы собираются публично через GitHub Actions напрямую из открытого кода с публикацией `SHA-256` и ссылок на VirusTotal.

> [!CAUTION]
> Скачивайте ТОЛЬКО релизы [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) во избежание кражи личных данных. При поиске через Яндекс большой шанс перейти на фишинговую версию, а сам репозиторий [Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) скрыт.

> [!NOTE]
> У `ZapretManager.exe` нет платной цифровой подписи, поэтому Windows SmartScreen может показать предупреждение при первом запуске — это обычная реакция на открытые утилиты, работающие с сетевым драйвером. Все исходники открыты, архивы собираются публично через GitHub Actions, а контрольные суммы `SHA-256` и ссылки на VirusTotal указаны на странице каждого релиза.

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
## Начало работы

1. Скачайте архив со страницы **[Releases](https://github.com/Beastiesss/ZapretManager/releases)** и распакуйте в любую папку:
   - **`...-portable.zip`** — автономная версия, работает сразу без установки `.NET 8` *(рекомендуется)*.
   - **`...-light.zip`** — облегчённая версия (~0.6 МБ), если [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) ([прямая ссылка на установщик 8.0.34](https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-desktop-8.0.34-windows-x64-installer)) уже установлен.
2. Запустите `ZapretManager.exe` от имени администратора (права нужны для драйвера `WinDivert` и управления службой Windows).
3. В разделе «Версии Zapret» нажмите **«Обновить с GitHub»** или скачайте архив вручную с [релизов Flowseal](https://github.com/Flowseal/zapret-discord-youtube/releases) и нажмите **«Добавить версию»**.

---

## Общая информация

- Запускает и переключает стратегии zapret (`winws` и `winws2`).
- Тестирует все конфиги на выделенных портах (`58200–58999`), не мешая уже работающему обходу и активному соединению.
- Проверяет реальную работу голоса Discord (UDP и Media WS) и загрузку видео YouTube, после чего сортирует стратегии по приоритету.
- Подбирает параметры под выбранную стратегию: режимы IPSet, YouTube WS и все UDP Fake-пакеты с контрольной проверкой итоговой комбинации.
- Следит за логами Discord: если голосовой канал начинает обрываться, отличает сбой Discord от падения интернета и предлагает переключиться на другой рабочий конфиг.
- Находит конфликтующие VPN и сервисы при запуске и позволяет выгрузить выбранные прямо из интерфейса.
- Скачивает свежие сборки Flowseal и обновления самой программы с GitHub (с проверкой SHA-256 и откатом при ошибке), переносит настроенные фильтры при обновлении Zapret.
- Встроены быстрая смена DNS, обновление файла `hosts` с резервной копией, редактор пользовательских списков доменов и экспорт/импорт настроек.
- Все файлы, версии Zapret и логи хранятся отдельно в выбранной при настройке папке (по умолчанию `%LocalAppData%\ZapretManager`).

---

> [!TIP]
> ## Благодарности
>
> - Оригинальные стратегии и сборка обхода: [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube)
> - Ядро DPI-обхода `zapret` / `winws`: [bol-van/zapret](https://github.com/bol-van/zapret)
