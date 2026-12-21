# Instant Actions for Unreal Engine

Плагин для Logi Options+ и Unreal Editor: действия редактора на Actions Ring мыши Logitech MX Master 4: Play/Stop, Save All, Live Coding, консольные команды, Python, Editor Utility и любые колбэки из C++/Blueprint.

Поддерживаются **UE 4.27** и **UE 5.6+** (один исходный код). Нужна **Windows**, **Logi Options+** с Logi Plugin Service 6.4+ и **.NET 10 SDK** (только для сборки Logi-плагина).

## Как это устроено

```
MX Master 4 → Actions Ring (Options+) → Logi Plugin Service
                                           └─ плагин «Unreal Editor» (LogiPlugin/, C#)
                                                 │ TCP 127.0.0.1, токен
                                                 ▼
                                      UE-плагин InstantActions (UnrealPlugin/, C++)
                                                 └─ выполняет действие в редакторе
```

1. **UE-плагин `InstantActions`** (только редактор) собирает список действий:
   встроенные + из настроек проекта + зарегистрированные из C++/Blueprint.
   Поднимает сервер на `127.0.0.1` (порт выбирает ОС, у каждого запроса случайный токен) и пишет
   файл обнаружения `%LOCALAPPDATA%\InstantActionsUnreal\instances\<pid>.json`.
2. **Logi-плагин «Unreal Editor»** находит запущенные редакторы по этим файлам, забирает список и
   публикует каждое действие в Options+ (одна команда с параметрами — по параметру на действие,
   папки = поле Group). При нажатии на кольце команда уходит редактору, который сейчас на переднем плане.
   Последний список кэшируется (`actions-cache.json` в папке данных плагина, `%LOCALAPPDATA%\Logi\LogiPluginService\PluginData\`),
   поэтому назначенные действия не пропадают при закрытом UE; встроенные действия видны сразу после установки.

### Нагрузка на систему
* UE: один фоновый поток, ждёт соединения и просыпается раз в секунду только для проверки выключения.
  В тиках редактора ничего не выполняется. В игру/билд не попадает (модуль `Editor`).
* Logi-плагин: если UE не запущен — раз в 3 с проверяет папку `instances`, сетевых запросов нет.
  Если запущен — раз в 3 с маленький `ping`; полный список скачивается только при смене его ревизии.

## Установка

### 1. UE-плагин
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

**Вариант Б — в один проект:** скопируй эту папку в `<Проект>\Plugins\InstantActions`
(папку `Intermediate` можно не копировать) — или просто скопируй `UnrealPlugin\InstantActions` в `Plugins`
проекта с C++-кодом, и UE соберёт его сам. Плагин включается автоматически; проверь в Edit → Plugins → «Instant Actions».

### 2. Logi-плагин
Для разработки (подключение сборки через `.link`):

```powershell
cd LogiPlugin\src
dotnet build -c Debug
```

Затем в Options+: **Настройки → Restart Logi Plugin Service** (нужно один раз, при первой установке).

Пакет для установки на другой ПК:

```powershell
cd LogiPlugin\src
dotnet build -c Release
logiplugintool pack ..\bin\Release ..\InstantActionsUnreal.lplug4
logiplugintool install ..\InstantActionsUnreal.lplug4
```

(`logiplugintool`: `dotnet tool install --global LogiPluginTool`.)

### 3. Настройка кольца
1. Options+ → MX Master 4 → **Actions Ring**.
2. Добавь приложение **Unreal Editor** (UnrealEditor.exe / UE4Editor.exe) в список приложений, чтобы у UE было своё кольцо.
3. **All Actions → Installed Plugins → Unreal Editor** → перетащи нужные действия в ячейки кольца.

## Свои действия

### Через настройки (без кода)
**Edit → Project Settings → Plugins → Instant Actions** (или консольная команда `InstantActions.Settings`).
Хранятся для пользователя и проекта (`Saved/Config/.../EditorPerProjectUserSettings.ini`).

| Поле | Значение |
|---|---|
| Id | Стабильный id (пусто = из названия). Options+ хранит id в кольце — не меняй после назначения. В Options+ получает префикс `user.` |
| Display Name | Подпись на кольце |
| Group | Папка в Options+; `###` — подпапки (`Lighting###Bake`) |
| Type | `Console Command` (по строке на команду), `Python Code`, `Python Script File`, `Editor Utility` |
| Command | Команды / Python-код / аргументы для .py |
| Script File | `.py`-файл (для Python Script File) |
| Editor Utility Asset | Editor Utility Blueprint (запускается `Run`) или Widget (открывается вкладкой) |
| Icon File | PNG/SVG для пузыря кольца (необязательно) |

Python требует включённого Python Editor Script Plugin. Многострочный код сохраняется во временный
`Saved/InstantActions/<id>.py` и запускается через `py "<файл>"`.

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
* `.\Scripts\Test-Bridge.ps1` — опросить запущенные редакторы так же, как Logi-плагин;
  `.\Scripts\Test-Bridge.ps1 -Run ue.edit.save_all` — выполнить действие.
* Лог Logi-плагина: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsUnreal.log`.
* Лог UE: категория `LogInstantActions`.

## Безопасность
Сервер слушает только `127.0.0.1`; каждый запрос должен содержать токен из файла обнаружения,
который лежит в профиле пользователя. Отключается галкой «Enable Bridge».

## Структура
```
UnrealPlugin/InstantActions/   UE-плагин (C++)
LogiPlugin/src/                Logi Actions SDK плагин (C#, .NET 10)
Scripts/                       сборка UE-плагина и тестовый клиент
```
