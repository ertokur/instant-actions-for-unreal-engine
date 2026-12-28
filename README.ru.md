[English](README.md) · **Русский**

# Instant Actions for Unreal Engine

Управление Unreal Editor с мыши или консоли Logitech. Плагин для Logi Options+ добавляет **158 действий редактора**, каждое
со своей иконкой, **9 колёсиков** и **готовые пресеты** для Actions Ring, MX Creative Keypad и MX Creative Dialpad.

Работает сразу после установки: нажимает горячие клавиши Unreal, в том числе изменённые вами в редакторе. Если добавить бесплатный
[плагин редактора](#2-плагин-редактора-по-желанию), кнопки обращаются к редактору напрямую: показывают текущее состояние,
работают, когда Unreal в фоне, выводят уровни и ассеты проекта, а MX Master 4 вибрирует в конце сборки или при ошибке.

**Unreal Engine 4.27 и 5.6 или новее** · Windows · macOS (экспериментально, на Mac ещё не проверено) · 9 языков

## Возможности

| | Только Logi-плагин | С плагином редактора |
|---|:---:|:---:|
| Play, сохранение, трансформации, режимы вида, камеры, Blueprint и другие стандартные действия | ✓ | ✓ |
| Пресеты, иконки, колёсики | ✓ | ✓ |
| Действия, у которых в Unreal нет горячей клавиши (группы с пометкой *UE plugin*) | – | ✓ |
| Работа, когда активно другое окно | – | ✓ |
| Состояние на кнопках: Play становится Stop, активные инструменты и режимы подсвечены | – | ✓ |
| *Compile Status* и счётчик *Log Errors* | – | ✓ |
| Уровни, недавние ассеты, избранное, раскладки окон, закладки камеры | – | ✓ |
| Свои действия: консольные команды, Python, Editor Utility, C++, Blueprint | – | ✓ |
| Вибрация MX Master 4 | – | ✓ |

## Установка

### 1. Logi-плагин
Скачай `InstantActionsUnreal_1_0_0.lplug4` из [Releases](../../releases/latest) и открой двойным щелчком. Нужен
**Logi Options+** с Logi Plugin Service 6.4 или новее. Пресет добавится вместе с профилем *Unreal Editor* и включается,
когда Unreal на переднем плане.

Изменить его можно так: Options+ → твоё устройство → **Actions Ring** → профиль Unreal → **All Actions → Instant Actions
for Unreal Engine**, затем перетащи действия на кольцо.

### 2. Плагин редактора (по желанию)
1. Скачай архив для своей версии движка из [Releases](../../releases/latest), например `InstantActions_UE5.6_Win64.zip`.
2. Распакуй его в `<Проект>\Plugins\`, чтобы получился файл `<Проект>\Plugins\InstantActions\InstantActions.uplugin`.
3. Перезапусти редактор и проверь **Edit → Plugins → Instant Actions**.

Архивы есть для **UE 4.27, 5.6 и 5.8** под Windows и подходят даже проектам только на Blueprint. Для UE 5.7 скопируй
`UnrealPlugin\InstantActions` в папку `Plugins` проекта с C++, и Unreal соберёт плагин сам (там ещё не проверено). Плагин работает лишь в редакторе и в
сборку игры не попадает.

## Пресеты

| Устройство | Раскладка |
|---|---|
| Actions Ring | Play/Stop, Save All, Compile Status и пять папок по 8 кнопок: *Actors*, *Viewport*, *Blueprint*, *Levels*, *Tools* |
| MX Creative Keypad | 5 страниц: Play, Level, Viewport, Project, Blueprint |
| MX Creative Dialpad | Play/Stop, Save All, Focus Selected, Compile Status и 3 страницы колёсиков |

Пресеты Keypad и Dialpad ещё не проверены на самих устройствах, отзывы можно оставить в [Issues](../../issues).

**Колёсики:** Undo / Redo, Gizmo Tool, Grid Size, Rotation Grid, Gizmo Size, Camera Speed, Camera Bookmarks, View Mode, View Angle.

## Списки проекта

*Levels*, *Recent Assets*, *Favorites*, *Window Layouts* и *Camera Bookmarks* заполняются из открытого проекта. На Actions
Ring это нумерованные кнопки (*Level 1–8* и т. д.) с настоящими названиями, на кейпаде — папки.

* **Levels** — открытый уровень подсвечен. Уровни, которые всегда идут первыми, выбираются в *Project Settings → Plugins →
  Instant Actions → Pinned Levels*; за ними следуют последние открытые.
* **Favorites** — ассеты, добавленные действием *Add to Favorites*, и избранные папки Content Browser.
* **Camera Bookmarks** — *Save View* сохраняет текущую камеру в свободную закладку.

## Свои действия

### Через настройки (без кода)
**Edit → Project Settings → Plugins → Instant Actions** (или консольная команда `InstantActions.Settings`).
Хранятся для пользователя и проекта (`Saved/Config/.../EditorPerProjectUserSettings.ini`).

| Поле | Значение |
|---|---|
| Id | Стабильный id (пусто — берётся из названия). Options+ хранит id в кольце, не меняй его после назначения. В Options+ получает префикс `user.` |
| Display Name | Подпись на кольце |
| Group | Папка в Options+; `###` — подпапки (`Lighting###Bake`) |
| Type | `Console Command` (по строке на команду), `Python Code`, `Python Script File`, `Editor Utility` |
| Command | Команды / Python-код / аргументы для .py |
| Script File | `.py`-файл (для Python Script File) |
| Editor Utility Asset | Editor Utility Blueprint (запускается `Run`) или Widget (открывается вкладкой) |
| Icon File | Необязательная PNG/SVG-иконка для пузыря кольца |

Для Python нужен включённый Python Editor Script Plugin. Многострочный код сохраняется в `Saved/InstantActions/<id>.py`
и запускается через `py "<файл>"`.

### Из C++

```cpp
#include "InstantActionsSubsystem.h"

if (UInstantActionsSubsystem* Ring = GEditor->GetEditorSubsystem<UInstantActionsSubsystem>())
{
    FInstantActionInfo Info;
    Info.Id = TEXT("mygame.rebuild_nav");
    Info.DisplayName = TEXT("Rebuild Navigation");
    Info.Group = TEXT("My Game");
    Ring->RegisterAction(Info, [] { /* ... */ });
}
```

Добавь `"InstantActions"` в зависимости своего editor-модуля.

### Из Blueprint
В Editor Utility Blueprint (например, при старте редактора): **Get InstantActionsSubsystem → Register Blueprint Action**,
в Callback подключи Custom Event. Также доступны `Unregister Action`, `Execute Action`, `Get All Actions`
и событие `On Action Executed`.

## Как это устроено

```
Мышь → Actions Ring (Options+) → Logi Plugin Service
                                    └─ «Instant Actions for Unreal Engine» (LogiPlugin/, C#)
                                          │ TCP 127.0.0.1, токен сессии
                                          ▼
                               плагин редактора InstantActions (UnrealPlugin/, C++)
                                          └─ выполняет действие в редакторе
```

Плагин редактора слушает только `127.0.0.1`. Каждый запрос должен содержать случайный токен: он хранится в файле в профиле
пользователя и меняется при каждом запуске редактора. В интернет ничего не отправляется, данные об использовании не
собираются. Мост отключается галкой *Enable Bridge* в настройках.

### Нагрузка на систему
* Unreal: один фоновый поток ждёт соединения и просыпается раз в секунду только для проверки выключения. Состояние
  редактора читается, только пока его запрашивает Logi-плагин. В сборку игры ничего не попадает (тип модуля `Editor`).
* Logi-плагин: пока Unreal не запущен, раз в 3 с проверяет папку `instances`, без сетевых запросов. Когда запущен —
  раз в 3 с маленький `ping` и до трёх раз в секунду небольшой запрос состояния (раз в секунду, если редактор в фоне); полный список скачивается только при смене его ревизии.

## Если что-то не работает
* `InstantActions.List` — список действий и порт моста в Output Log; `InstantActions.Run <id>` — запустить действие.
* Лог Logi-плагина: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsUnreal.log`.
* Категория лога Unreal: `LogInstantActions`.

## Сборка из исходников

В репозитории обе части: `LogiPlugin/` (C#, .NET 10 SDK, Logi Actions SDK) и `UnrealPlugin/InstantActions/` (C++).

```powershell
# Logi-плагин: Debug подключает сборку к Options+, Release нужен для пакета
dotnet build -c Release LogiPlugin\src
logiplugintool pack LogiPlugin\bin\Release InstantActionsUnreal.lplug4

# Плагин редактора для одной версии движка
& "C:\Program Files\Epic Games\UE_5.6\Engine\Build\BatchFiles\RunUAT.bat" BuildPlugin -Plugin="<репозиторий>\UnrealPlugin\InstantActions\InstantActions.uplugin" -Package="<папка>\InstantActions" -TargetPlatforms=Win64 -Rocket
```

`logiplugintool` ставится командой `dotnet tool install --global LogiPluginTool`. В проекте с C++ достаточно скопировать
`UnrealPlugin\InstantActions` в `Plugins\`, и Unreal соберёт плагин сам. На Mac нужен `-TargetPlatforms=Mac`.

## Лицензия

Исходный код — под [лицензией MIT](LICENSE), для готовых плагинов действует короткое [соглашение (EULA)](EULA.md).
Иконки действий: [Tabler Icons](https://tabler.io/icons), MIT.

Unreal®, Unreal Engine® и логотип Unreal Engine® — товарные знаки или зарегистрированные товарные знаки Epic Games, Inc. в
США и других странах. Logitech, Logi, MX, Options+ и Actions Ring — товарные знаки Logitech. Остальные названия принадлежат
их владельцам. Это независимый проект, не связанный с Epic Games и Logitech и не одобренный ими.
