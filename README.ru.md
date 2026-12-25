[English](README.md) · **Русский**

# Instant Actions for Unreal Engine

Плагин для Logi Options+ и плагин для Unreal Editor, которые выводят действия редактора на **Actions Ring** Logitech —
на любом устройстве Logitech, где Logi Options+ поддерживает Actions Ring: Play/Stop, Save All, Live Coding,
консольные команды, Python, Editor Utility и любые колбэки, зарегистрированные из C++ или Blueprint.

Поддерживаются **UE 4.27** и **UE 5.6+** (один исходный код). Нужны **Windows** или **macOS**, **Logi Options+** с Logi Plugin Service 6.4+
и **.NET 10 SDK** (только для сборки Logi-плагина).

> Статус: в разработке. Версия для macOS собирается, но на Mac ещё не проверена.

**Гибридный режим.** Logi-плагин работает и сам по себе: стандартные действия нажимают горячие клавиши Unreal Editor по
умолчанию (с учётом различий UE 4.27, 5.0–5.7 и 5.8+; окно редактора должно быть активным). Если установлен плагин
редактора InstantActions, те же кнопки работают через API редактора (в том числе в фоне), показывают состояние,
дают вибрацию MX Master 4, папки уровней, ассетов, раскладок и закладок камеры и ваши собственные действия.

## Как это устроено

```
Мышь → Actions Ring (Options+) → Logi Plugin Service
                                    └─ «Instant Actions for Unreal Engine» (LogiPlugin/, C#)
                                          │ TCP 127.0.0.1, токен сессии
                                          ▼
                               плагин редактора InstantActions (UnrealPlugin/, C++)
                                          └─ выполняет действие в редакторе
```

1. **Плагин редактора `InstantActions`** (только редактор) собирает список действий: встроенные, из настроек проекта
   и зарегистрированные из C++/Blueprint. Слушает `127.0.0.1` (порт выбирает ОС, у каждого запроса случайный токен)
   и пишет файл обнаружения `%LOCALAPPDATA%\InstantActionsUnreal\instances\<pid>.json`
   (macOS: `~/Library/Application Support/Epic/InstantActionsUnreal/instances/`).
2. **Logi-плагин** находит запущенные редакторы по этим файлам, забирает список и публикует каждое действие в Options+
   (одна команда с параметром на каждое действие, поле Group становится папкой). Нажатие на кольце уходит редактору,
   который сейчас на переднем плане. Последний список кэшируется (`actions-cache.json` в папке данных плагина в
   `%LOCALAPPDATA%\Logi\LogiPluginService\PluginData\`), поэтому назначенные действия не пропадают при закрытом Unreal,
   а встроенные видны сразу после установки.

### Нагрузка на систему
* Unreal: один фоновый поток ждёт соединения и просыпается раз в секунду только для проверки выключения. Состояние
  редактора читается, только пока его запрашивает Logi-плагин. В сборку игры ничего не попадает (тип модуля `Editor`).
* Logi-плагин: пока Unreal не запущен, раз в 3 с проверяет папку `instances`, без сетевых запросов. Когда запущен —
  раз в 3 с маленький `ping` и до трёх раз в секунду небольшой запрос состояния (раз в секунду, если редактор в фоне); полный список скачивается только при смене его ревизии.

## Установка

### 1. Плагин для Unreal Editor
**Проект с C++-кодом:** скопируй `UnrealPlugin\InstantActions` в `<Проект>\Plugins\`, и Unreal соберёт его сам.

**Готовые бинарники** (для проектов только на Blueprint или установки в движок) собираются штатным инструментом Unreal:

```powershell
& "C:\Program Files\Epic Games\UE_5.6\Engine\Build\BatchFiles\RunUAT.bat" BuildPlugin -Plugin="<репозиторий>\UnrealPlugin\InstantActions\InstantActions.uplugin" -Package="<папка>\InstantActions" -TargetPlatforms=Win64 -Rocket
```

Скопируй полученную папку в `<Проект>\Plugins\InstantActions` (папку `Intermediate` можно не копировать) или в
`Engine\Plugins\Marketplace\InstantActions`, чтобы плагин был во всех проектах этой версии движка (тогда добавь
`"EnabledByDefault": true` в `.uplugin`). Проверь в Edit → Plugins → «Instant Actions».

### 2. Logi-плагин
Для разработки (сборка подключается через файл `.link`):

```powershell
cd LogiPlugin\src
dotnet build -c Debug
```

Затем в Options+: **Настройки → Restart Logi Plugin Service** (один раз, после первой установки).

Пакет для установки на другой ПК:

```powershell
cd LogiPlugin\src
dotnet build -c Release
logiplugintool pack ..\bin\Release ..\InstantActionsUnreal.lplug4
logiplugintool install ..\InstantActionsUnreal.lplug4
```

(`logiplugintool`: `dotnet tool install --global LogiPluginTool`.)

### 3. Настройка кольца
1. Options+ → твоя мышь → **Actions Ring**.
2. Выбери вверху профиль **Instant Actions for Unreal Engine** (создаётся автоматически для Unreal Editor).
3. **All Actions → Installed Plugins → Instant Actions for Unreal Engine** → перетащи действия в ячейки кольца.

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

## Стандартные действия
158 действий в 11 группах, среди них **Play** (Play/Stop, Simulate, Stop, Pause, Possess/Eject, Mouse Control, Play From Here),
**File** (Save, Save All, Save As, New/Open Level, Open Asset), **Edit** (Undo, Redo, Cut, Copy, Paste, Duplicate, Delete,
Rename, Select All/None), **Actors** (Group, Ungroup, Hide/Show, выбор по классу и потомкам, Snap to Floor, Attach,
Find in Content Browser, Details), **Viewport** (Focus, Game View, Immersive, Realtime, FPS, Stats, скриншоты),
**Camera** (Perspective/Front/Back/Top/Bottom/Left/Right), **View Modes** (Lit, Unlit, Wireframe, Lit Wireframe,
режимы освещения и сложности), **Transform** (Select/Move/Rotate/Scale, Local/World, размер сетки, привязка, размер гизмо),
**Tools** (Live Coding, Build Lighting/All, Recompile Shaders, Profile GPU, консоль, Content Browser/Drawer, Output Log,
Fullscreen, Stat FPS/Unit, настройки). Сочетания по умолчанию взяты из исходников движка; плагин выбирает их по версии
запущенного редактора. У каждого действия своя иконка ([Tabler Icons](https://tabler.io/icons), MIT).

### Стандартные пресеты
Все называются *Instant Actions For Unreal Engine*:
* **Actions Ring** — Play/Stop, Save All, Compile Status и пять вложенных папок по 8 кнопок: *Actors*,
  *Viewport*, *Blueprint*, *Levels* и *Tools*.
* **MX Creative Keypad** — пять страниц: Play, Level, Viewport, Project (папки, описанные ниже) и Blueprint.
* **MX Creative Dialpad** — Play/Stop, Save All, Focus Selected, Compile Status и три страницы колёсиков: скорость камеры и
  инструмент гизмо, сетка перемещения и поворота, отмена/повтор и закладки камеры.

### Колёсики
Undo / Redo, Gizmo Tool, Grid Size, Rotation Grid, Gizmo Size, Camera Speed, Camera Bookmarks, View Mode и View Angle.
Для Camera Speed и Camera Bookmarks нужен плагин редактора.

### macOS
Сочетания соответствуют стандартным для Unreal на Mac (Ctrl становится Cmd). Live Coding есть только в Windows. Плагин
редактора собирается на Mac с `-TargetPlatforms=Mac`.

Язык плагина следует за языком Options+: английский, немецкий, испанский, французский, португальский, русский,
корейский, упрощённый китайский и японский.

С плагином редактора:
* **Состояние на кнопках** — Play превращается в Stop, Pause и Live Coding подсвечиваются, пока активны, подсвечены
  текущий инструмент, режим отображения, ракурс камеры, Game View, Realtime и другие переключатели.
* **Вибрация (MX Master 4)** — старт и стоп Play, успешная и неудачная сборка Live Coding, новая ошибка в логе. Рисунки
  вибрации меняются в Logi Options+.
* **Счётчики** — *Log Errors* показывает число ошибок в логе (нажатие открывает Output Log и сбрасывает счётчик), *Compile
  Status* — успешна ли последняя компиляция Live Coding или Blueprint.
* **Папки** — *Levels* (открытый уровень подсвечен, нажатие открывает уровень с предложением сохранить изменения), *Recent
  Assets*, *Favorites* (ассеты, добавленные через *Add to Favorites*, и избранные папки Content Browser), *Window Layouts*
  и *Camera Bookmarks* (с кнопкой сохранения текущего вида). Options+ предлагает такие папки только для кейпадов, поэтому
  для Actions Ring каждый список есть и в виде нумерованных кнопок (*Level 1–8*, *Recent Asset 1–8* и т. д.), которые
  показывают настоящие названия. Первыми идут уровни, закреплённые в Project Settings →
  Plugins → Instant Actions → *Pinned Levels*, за ними последние открытые.

## Отладка
* `InstantActions.List` — список действий и порт моста в Output Log; `InstantActions.Run <id>` — запустить действие.
* Лог Logi-плагина: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsUnreal.log`.
* Категория лога Unreal: `LogInstantActions`.

## Безопасность
Мост слушает только `127.0.0.1`; каждый запрос должен содержать токен из файла обнаружения в профиле пользователя.
Отключается галкой «Enable Bridge».

## Структура репозитория
```
LogiPlugin/                    плагин для Logi Options+ (Logi Actions SDK, C#, .NET 10)
UnrealPlugin/InstantActions/   плагин для Unreal Editor (C++, UE 4.27 / 5.x)
```

## Товарные знаки
Это независимый проект, не связанный с Epic Games и Logitech и не одобренный ими.
Unreal® и Unreal Engine® — товарные знаки или зарегистрированные товарные знаки Epic Games, Inc. Logitech, Logi, MX,
Options+ и Actions Ring — товарные знаки Logitech.
