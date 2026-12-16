<p align="center"><img src="native-winui/Assets/logo.png" width="120" alt="Логотип Vitan-Cut"></p>
<h1 align="center">Vitan-Cut</h1>

Нативное Windows-приложение для расчёта мебели: проекты, изделия, деталировка, материалы, раскрой листовых материалов и расчёт стоимости.

<p align="center">
  <a href="docs/winter-demo.png"><img src="docs/winter-demo.png" width="49%" alt="Демо-проект: зимнее оформление"></a>
  <a href="docs/blue-demo.png"><img src="docs/blue-demo.png" width="49%" alt="Каталог демо-материалов: синяя тема"></a>
</p>

[Скачать для Windows x64](https://github.com/gmmbcrimea/VitanCut/releases/latest) · [Что нового в 1.3.23](release-notes/v1.3.23.md)

## Скриншоты

Все скриншоты сделаны на вымышленных данных проекта «Библиотека „Маяк“».

**Карточка проекта** — список изделий, работы и итоговая стоимость.

[![Карточка демонстрационного проекта](docs/project-demo.png)](docs/project-demo.png)

**Карточка изделия** — размеры, материалы и деталировка книжного стеллажа.

[![Карточка демонстрационного изделия](docs/product-demo.png)](docs/product-demo.png)

**Карта раскроя** — размещение деталей на листах ЛДСП, заполнение и линии реза.

[![Раскрой деталей демонстрационного проекта](docs/cut-demo.png)](docs/cut-demo.png)

## Локальная сборка

Повторная сборка: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1`.
Core checks требуют отдельный `VITANCUT_TEST_ROOT`, например `.test-runtime/checks`.
Для изолированной проверки задайте `VITANCUT_ENVIRONMENT=Development` и `VITANCUT_DATA_ROOT` вне папки executable.
Миграция `supabase/migrations/2026101201_secure_and_seed_delta_workspaces.sql` сохранена в исходниках; автоматически на сервер не применялась.
Для синхронизации пустых групп изделий требуется миграция `supabase/migrations/2026102701_product_groups.sql`. Проверена локально на изолированной базе; перед публикацией поддержки пустых групп её необходимо применить к Supabase. Автоматически к рабочему облаку не применялась.
Фоновая проверка доступности Supabase через Планировщик Windows описана в `docs/CLOUD_BACKGROUND_CHECK.md`; миграция `2026102702_cloud_health.sql` применена к рабочему проекту 27.10.2026 по запросу пользователя. Публичная проверка отвечает HTTP 200 / true. Очистка задачи подключена в отдельной ветке `codex/installer`, начиная с установщика 1.1.4.

## Возможности

- проекты с изделиями, контрагентами, адресами и зарплатой;
- деталировка с формулами размеров, понятным отображением выражений и блокировкой поворота деталей;
- каталог материалов, расчёт себестоимости и общей стоимости проекта;
- интерактивная карта кроя ЛДСП с четырьмя вариантами оптимизации, ручным редактированием, групповой работой с деталями и полезными остатками;
- линии реальных резов, подсчёт их количества и длины с учётом подрезки;
- отдельный дополнительный раскрой для стекла, ДВП и других не-ЛДСП материалов;
- экспорт деталировки и раскроя в PDF или XLSX;
- тёмная, светлая и системная темы, палитры акцентов и настройки оформления;
- облачная синхронизация рабочей базы через Supabase;
- автоматическая проверка обновлений, переключение между Release и Preview и получение хотфиксов для установленной версии.

## Portable-версия

Скачайте архив из [Releases](https://github.com/gmmbcrimea/VitanCut/releases), распакуйте его в любую доступную для записи папку и запустите `VitanCut.WinUI.exe`.

Portable-версия хранит данные в своей папке `data`; при установке в Program Files используется `%LOCALAPPDATA%\VitanCut\data`. Перед заменой версии сохраняйте незавершённую работу и резервную копию базы. Приложение также умеет импортировать и экспортировать базу в JSON из раздела настроек.

Стабильные версии скачиваются из основного репозитория. Сборки Preview и хотфиксы распространяются через [VitanCut-updates](https://github.com/gmmbcrimea/VitanCut-updates) и предлагаются в приложении в зависимости от выбранного канала и установленной версии.

## Сборка из исходников

Требования:

- Windows 10/11;
- .NET SDK 8;
- Visual Studio с workload `Windows application development` или установленный Windows App SDK.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1
$env:VITANCUT_TEST_ROOT = Join-Path (Get-Location) '.test-runtime/checks'
dotnet run --project native-winui-tests/VitanCut.CoreChecks.csproj -c Release
```

Для локальной portable-упаковки:

```powershell
powershell -ExecutionPolicy Bypass -File native-winui/package-portable.ps1 -Version 1.3.23
```

## Публикация обновления

1. Обновите номер версии в `native-winui/VitanCut.WinUI.csproj`.
2. Создайте и отправьте тег вида `v1.0.2`.
3. GitHub Actions соберёт Windows portable-архив и создаст GitHub Release автоматически.

При запуске приложение сверяет свою версию с последним GitHub Release. Если опубликована более новая portable-версия, пользователь увидит уведомление и сможет установить её одной кнопкой.

## Структура

- `native-winui/` — основное приложение WinUI 3;
- `native-winui-tests/` — регрессионные проверки расчётов и раскроя;
- `supabase/migrations/` — миграции облачной синхронизации;
- `.github/workflows/release.yml` — автоматическая публикация portable-релизов.
