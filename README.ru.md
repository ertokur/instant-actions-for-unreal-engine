[English](README.md) · **Русский**

# Instant Actions for Unreal Engine

Плагин для Logi Options+ и плагин для Unreal Editor, которые выводят действия редактора на **Actions Ring** мышей Logitech,
например MX Master 4: Play/Stop, Save All, Live Coding, консольные команды, Python, Editor Utility и любые колбэки,
зарегистрированные из C++ или Blueprint.

Поддерживаются **UE 4.27** и **UE 5.6+** (один исходный код). Нужны **Windows**, **Logi Options+** с Logi Plugin Service 6.4+
и **.NET 10 SDK** (только для сборки Logi-плагина).

> Статус: в разработке. Запланирован гибридный режим: без плагина в редакторе работают стандартные горячие клавиши Unreal,
> с ним — API редактора.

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
   и пишет файл обнаружения `%LOCALAPPDATA%\InstantActionsUnreal\instances\<pid>.json`.
2. **Logi-плагин** находит запущенные редакторы по этим файлам, забирает список и публикует каждое действие в Options+
   (одна команда с параметром на каждое действие, поле Group становится папкой). Нажатие на кольце уходит редактору,
   который сейчас на переднем плане. Последний список кэшируется (`actions-cache.json` в папке данных плагина в
   `%LOCALAPPDATA%\Logi\LogiPluginService\PluginData\`), поэтому назначенные действия не пропадают при закрытом Unreal,
   а встроенные видны сразу после установки.

### Нагрузка на систему
* Unreal: один фоновый поток ждёт соединения и просыпается раз в секунду только для проверки выключения. В тиках редактора
  ничего не выполняется. В сборку игры ничего не попадает (тип модуля `Editor`).
* Logi-плагин: пока Unreal не запущен, раз в 3 с проверяет папку `instances`, без сетевых запросов. Когда запущен —
  раз в 3 с маленький `ping`; полный список скачивается только при смене его ревизии.

## Установка

### 1. Плагин для Unreal Editor
Готовые сборки создаются скриптом:

```powershell
.\Scripts\BuildUnrealPlugin.ps1 -Engines 4.27,5.6
```

Результат: `Build\UE_<версия>\InstantActions`.

**Вариант А — в движок (для всех проектов этой версии):**

```powershell
.\Scripts\Install-UnrealPlugin.ps1 -Engine 4.27
.\Scripts\Install-UnrealPlugin.ps1 -Engine 4.27 -Uninstall   # удалить
```

Плагин ставится в `Engine\Plugins\Marketplace\InstantActions` и включается во всех проектах (`EnabledByDefault`).

**Вариант Б — в один проект:** скопируй эту папку в `<Проект>\Plugins\InstantActions` (папку `Intermediate` можно не
копировать) или скопируй `UnrealPlugin\InstantActions` в `Plugins` проекта с C++-кодом, и Unreal соберёт его сам.
Проверь в Edit → Plugins → «Instant Actions».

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

## Встроенные действия
Play / Stop · Simulate / Stop · Pause / Resume PIE · Save All · Undo · Redo · Focus Selection · Toggle Game View ·
Move / Rotate / Scale Tool · High-Res Screenshot · Live Coding Compile · Stat FPS · Stat Unit · Output Log ·
Content Browser · Instant Actions Settings. Отключаются галкой «Include Built In Actions».

## Отладка
* `InstantActions.List` — список действий и порт моста в Output Log; `InstantActions.Run <id>` — запустить действие.
* `.\Scripts\Test-Bridge.ps1` опрашивает запущенные редакторы так же, как Logi-плагин;
  `.\Scripts\Test-Bridge.ps1 -Run ue.edit.save_all` выполняет действие.
* Лог Logi-плагина: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsUnreal.log`.
* Категория лога Unreal: `LogInstantActions`.

## Безопасность
Мост слушает только `127.0.0.1`; каждый запрос должен содержать токен из файла обнаружения в профиле пользователя.
Отключается галкой «Enable Bridge».

## Структура репозитория
```
LogiPlugin/                    плагин для Logi Options+ (Logi Actions SDK, C#, .NET 10)
UnrealPlugin/InstantActions/   плагин для Unreal Editor (C++, UE 4.27 / 5.x)
Scripts/                       скрипты сборки, установки и проверки
assets/icon/                   исходники иконки плагина
```

## Товарные знаки
Это независимый проект, не связанный с Epic Games и Logitech и не одобренный ими.
Unreal® и Unreal Engine® — товарные знаки или зарегистрированные товарные знаки Epic Games, Inc. Logitech, Logi, MX,
Options+ и Actions Ring — товарные знаки Logitech.
