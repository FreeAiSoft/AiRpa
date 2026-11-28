# План правок: установка NuGet-пакетов в legacy-проект должна прописывать ссылки в .csproj

> Статус: реализовано. Код и регрессионные тесты добавлены (см. раздел 6 «Итог реализации»).
> Цель: после установки пакета через студию проект `RPA-1` (legacy, `packages.config`,
> WF-проект .NET Framework 4.7.2) открывался в Visual Studio без ошибок, связанных с установкой
> пакетов.

## 1. Контекст и причина дефекта

После установки пакета `Activities.ExternalActivitiyTest` через студию в `RPA-1` появляются
предупреждения вида:

- `XC1027: Could not find type 'Activities.ExternalActivitiyTest.TestLoadActivityAndRefs'
  in assembly 'Activities.ExternalActivitiyTest'.` (`Main.xaml`)
- ряд `XC1031/XC1030/XC1040`, если проект дополнительно не ссылается на дизайнерские сборки WF
  (`System.Activities.Presentation` и т.п.).

Причина первого (и главного для сценария «установил пакет») предупреждения:

1. `RPA-1` — legacy-проект: зависимости описываются в `packages.config`, а сами DLL лежат в
   локальной папке `packages\`.
2. `Main.xaml` использует внешнюю активность по `xmlns:ae="clr-namespace:Activities.ExternalActivitiyTest;
   assembly=Activities.ExternalActivitiyTest"`. Чтобы XAML-компилятор/дизайнер VS могли её разрешить,
   в `RPA-1.csproj` должна быть строка:
   `<Reference Include="Activities.ExternalActivitiyTest"><HintPath>packages\Activities.ExternalActivitiyTest.1.0.0\lib\net472\Activities.ExternalActivitiyTest.dll</HintPath></Reference>`.
3. Текущая установка в студии (`NuGetInstallService.InstallAsync`) для legacy-проекта делает только:
   - скачивает и распаковывает `.nupkg` в `packages\` (`NuGetPackageDownloader.Extract`);
   - добавляет запись в `packages.config` (`NuGetProjectConfig.Add` + `Save`).
   Ссылку `<Reference>` + `<HintPath>` в `.csproj` **никто не добавляет**.

Итог: `packages.config` и файлы пакета есть, но проект о них не знает, поэтому VS/XAML не может
разрешить внешние типы — `XC1027`.

> Дизайнерские сборки WF (`System.Activities.Presentation`, `System.Activities.Core.Presentation`,
> `PresentationCore`, `PresentationFramework`, `WindowsBase`) — отдельная, уже существующая
> проблема эталонного `RPA-1.csproj` (он их не содержал). В рамках этой задачи её чинить не нужно:
> регрессионный тест фиксирует именно связку «установка пакета → ссылка в `.csproj`».

## 2. Требуемое поведение

После установки/обновления пакета в legacy-проект:

- `packages.config` обновляется (как сейчас);
- `.csproj` получает для каждой сборки пакета ссылку `<Reference>` с `<HintPath>`
  на `packages\<id>.<version>\lib\<tfm>\<assembly>.dll`;
- при удалении пакета эти ссылки удаляются;
- уже существующие ручные/системные `<Reference>` в `.csproj` не затираются.

Для SDK-style (`PackageReference`) проектов поведение не меняется — там ссылки разрешает restore.

## 3. План изменений кода

### 3.1. `RPA.NuGet/Services/NuGetProjectConfig.cs` (основное изменение)

Добавить синхронизацию ссылок legacy-проекта с содержимым `packages.config`.

Рекомендуемая точка: в конце `SavePackagesConfig(NuGetProjectPackages project)` вызывать новый
приватный/публичный метод `SyncLegacyProjectReferences(project)` (после сохранения
`packages.config`). Это автоматически покрывает и установку, и удаление, потому что оба пути
(`InstallAsync`, `Uninstall`) завершаются вызовом `Save`.

Алгоритм `SyncLegacyProjectReferences`:

1. Прочитать `project.ProjectPath` (`XDocument.Load(..., LoadOptions.PreserveWhitespace)`).
2. Для каждого пакета из `project.Packages` вычислить папку распаковки:
   `packagesDir = <каталог .csproj>\packages\<id>.<version>\lib`.
3. Выбрать TFM-подпапку:
   - точное совпадение с `project.TargetFramework` (`net472` для `RPA-1`) — приоритет;
   - иначе первая подходящая `net*`-папка (детерминированно, по алфавиту);
   - если подходящей папки нет — пакет пропустить (не падать, не писать битые ссылки).
4. Перечислить `*.dll` в выбранной папке. Для каждой:
   - `assemblyName = Path.GetFileNameWithoutExtension(dll)`;
   - `hintPath = packages\<id>.<version>\lib\<tfm>\<dll>` (относительный путь от каталога `.csproj`,
     с прямыми слэшами или через `\` — как в остальном проекте).
5. Удалить из `.csproj` «пакетные» `<Reference>`, которыми управляет эта логика:
   - критерий: у `<Reference>` есть `<HintPath>`, начинающийся с `packages\` (или `packages/`),
     **и** путь относится к одному из `id`, присутствующих в `project.Packages`
     (префикс `packages\<id>.`), чтобы не трогать ссылки на другие пакеты/каталоги.
   - это гарантирует корректную замену при смене версии и удалении.
6. Добавить новые `<Reference>` в `<ItemGroup>`:
   - переиспользовать первый `<ItemGroup>`, уже содержащий `<Reference>`; если его нет — создать
     `<ItemGroup>` перед первым `<ItemGroup>` с `<Compile>` (или перед `</Project>`, если compile
     нет — для шаблонных проектов).
7. Сохранить документ с сохранением BOM/переносов строк (`document.Save` уже сохраняет как
   UTF-8 с BOM, если исходный файл был с BOM — проверить в тесте).

Формат добавляемого элемента:

```xml
<Reference Include="Activities.ExternalActivitiyTest">
  <HintPath>packages\Activities.ExternalActivitiyTest.1.0.0\lib\net472\Activities.ExternalActivitiyTest.dll</HintPath>
</Reference>
```

`<Private>` не обязателен: для `<Reference>` копирование в вывод включено по умолчанию
(что подтверждается сборкой `RPA-1`: DLL пакета оказывается в `bin\Debug`).

Важные требования к реализации:

- не бросать исключения, если папка `packages\<id>.<version>\lib` отсутствует (например,
  установка ещё не выполнена, пакет без lib, unit-тесты с фиктивными пакетами) — просто пропустить
  пакет;
- не удалять `<Reference>` без `<HintPath>` (это системные/рамки) и `<Reference>` с `HintPath`,
  не указывающим в `packages\`;
- сохранять порядок и форматирование остальной части `.csproj`.

### 3.2. `RPA.NuGet/Services/NuGetInstallService.cs` (проверка, изменений может не понадобиться)

`InstallAsync` для legacy уже вызывает `NuGetProjectConfig.Save(project)` после распаковки пакетов,
а `Uninstall` — `NuGetProjectConfig.Remove` + `Save`. Поэтому при реализации синхронизации в
`SavePackagesConfig` отдельные правки в `NuGetInstallService` не требуются.

Проверить один нюанс: порядок вызовов в `InstallAsync` — `Extract` должен выполняться **до**
`Save`, что сейчас так и есть (главный пакет и зависимости распаковываются перед финальным
`NuGetProjectConfig.Save`).

### 3.3. Не трогаем

- `RPA-1/RPA-1.csproj` — не правим вручную (он эталон; после фикса ссылки появятся сами при
  установке через студию);
- дизайнерские ссылки WF в `RPA-1.csproj` — вне скоупа этой задачи;
- `NuGetInstallService.PublishToLocalFeed` и прочие незакоммиченные правки из текущей ветки —
  не относятся к этому дефекту.

## 4. Регрессионные тесты

### 4.1. Юнит-тест уровня `NuGetProjectConfig`

Файл: `AiRpaStudio.Tests/NuGetProjectConfigTests.cs` (namespace `AiRpaStudio.Tests;`).

Тест 1: `Save_LegacyProject_WritesPackageReferencesWithHintPathsIntoCsproj`

Сценарий:

1. Создать временный каталог с `Legacy.csproj` (`TargetFrameworkVersion=v4.7.2`, с существующим
   `<ItemGroup><Reference Include="System" /></ItemGroup>` и `<ItemGroup><Compile ... /></ItemGroup>`).
2. Создать `packages.config` с одним пакетом.
3. На диске создать `packages\Fake.Activities.1.0.0\lib\net472\Fake.Activities.dll`
   (можно скопировать тестовую сборку или создать пустой файл — для проверки XML достаточно
   существования файла; имя DLL определяет `Include`).
4. `var project = NuGetProjectConfig.Load(csproj);`
   `NuGetProjectConfig.Add(project, "Fake.Activities", "1.0.0");`
   `NuGetProjectConfig.Save(project);`
5. Прочитать `.csproj` и проверить:
   - содержит `<Reference Include="Fake.Activities">`;
   - содержит `<HintPath>packages\Fake.Activities.1.0.0\lib\net472\Fake.Activities.dll</HintPath>`;
   - сохранён существующий `<Reference Include="System" />`;
   - сохранён `<Compile ... />`.

Тест 2: `Save_LegacyProject_RemovesPackageReferenceWhenPackageRemoved`

Сценарий:

1. Настроить csproj с уже добавленной ссылкой на `packages\Fake.Activities.1.0.0\lib\net472\...`.
2. `Remove(project, "Fake.Activities")` + `Save`.
3. Проверить, что `<Reference Include="Fake.Activities">` и соответствующий `<HintPath>` исчезли,
   а `<Reference Include="System" />` остался.

Тест 3 (граничный): `Save_LegacyProject_WithoutExtractedLib_DoesNotWriteBrokenReferences`

Сценарий: пакет в `packages.config` есть, но папка `packages\<id>.<version>\lib` отсутствует.
`Save` не должен падать и не должен добавлять `<Reference>` на несуществующий путь.

Тест 4 (граничный, если нужно): `Save_LegacyProject_PreservesNonPackageHintPaths`

Сценарий: в csproj уже есть `<Reference Include="Other"><HintPath>..\lib\Other.dll</HintPath></Reference>`.
После `Save` эта ссылка не должна быть удалена.

### 4.2. Регрессионный тест сценария «RPA-1 + внешняя активность»

Файл: новый `AiRpaStudio.Tests/NuGetLegacyWfProjectReferenceTests.cs`
(или дополнить существующий `NuGetProjectIntegrationTests.cs`).

Тест: `InstallAsync_IntoLegacyWfProject_AddsReference_AndBuildsWithoutXamlTypeResolutionErrors`

Это прямой регрессионный тест исходного инцидента. Сценарий:

1. Найти корень репозитория (`AiRpa.sln`), как в `ExternalActivityLoadingTests`.
2. Подготовить эталон пакета:
   - переиспользовать `Activities.ExternalActivitiyTest` и `tools\BuildExternalActivity`, либо
   - взять уже собранный `.nupkg`/DLL из `packages\Activities.ExternalActivitiyTest.1.0.0`
     (если его нет — собрать через `BuildExternalActivity` аналогично `ExternalActivityLoadingTests.Build`).
3. Создать временный legacy WF-проект:
   - `.csproj` в формате `RPA-1` (`ProjectTypeGuids` WF + C#, `TargetFrameworkVersion=v4.7.2`,
     `XamlAppDef Include="Main.xaml"`);
   - `Main.xaml` с `xmlns:ae="clr-namespace:Activities.ExternalActivitiyTest;
     assembly=Activities.ExternalActivitiyTest"` и элементом `<ae:TestLoadActivityAndRefs ... />`
     (можно скопировать структуру `RPA-1\Main.xaml` без лишних активностей);
   - пустой `packages.config`.
4. Подменить источник (`NuGetSearchService`-заглушку) так, чтобы `DownloadNupkgAsync` отдавал
   реальный `.nupkg` пакета `Activities.ExternalActivitiyTest` (или, если проще, вызвать
   `NuGetProjectConfig.Add/Save` + предварительно вручную распаковать пакет в `packages\`).
5. Выполнить установку (`NuGetInstallService.InstallAsync` или `NuGetProjectConfig.Save`).
6. Проверить `.csproj`: появился `<Reference Include="Activities.ExternalActivitiyTest">` с
   `HintPath` на `packages\Activities.ExternalActivitiyTest.1.0.0\lib\net472\...dll`.
7. Собрать проект через `VsProjectBuilder.BuildWithToolchain` (как в
   `RobotExternalDependencyTests.Build`) с `restore:false`.
8. Проверить:
   - сборка успешна;
   - в ошибках/логе **нет** `XC1027`/`XC1031`/`XC1040` для `Activities.ExternalActivitiyTest`
     (фильтровать вывод сборки на `XC\d{4}`).

Опционально (более тяжёлый вариант, но максимально близкий к инциденту):

- скопировать реальный `RPA-1` во временный каталог,
- выполнить установку реального пакета,
- открыть/собрать `RPA-1.csproj` и проверить отсутствие `XC*`-предупреждений для внешней активности.

Тест должен быть помечен/написан так, чтобы при отсутствии MSBuild пропускался (`Assert.Ignore`),
как в существующих MSBuild-тестах.

## 5. Критерии приёмки

- Новые тесты проходят.
- `NuGetProjectConfig.Save` для legacy-проекта после установки пакета прописывает в `.csproj`
  `<Reference>` + `<HintPath>` на реально существующий DLL пакета.
- После удаления пакета ссылка убирается, а системные/посторонние ссылки сохраняются.
- Интеграционный тест собирает legacy WF-проект с внешней активностью без `XC1027`/`XC1031`.
- SDK-style (`PackageReference`) поведение не изменено (существующие тесты зелёные).

## 6. Порядок выполнения

1. Реализовать `SyncLegacyProjectReferences` в `NuGetProjectConfig.SavePackagesConfig`.
2. Добавить юнит-тесты 4.1.
3. Добавить интеграционный регрессионный тест 4.2.
4. Запустить точечно новые тесты, затем весь набор `AiRpaStudio.Tests` (или релевантные фикстуры
   `NuGet*`, `ActivityDependencyContract`, `NuGetProjectIntegration`).
5. Ручная проверка сценария: на чистой копии `RPA-1` установить `Activities.ExternalActivitiyTest`
   через студию и убедиться, что `RPA-1.csproj` получил ссылку, а Error List пуст по `XC*`.

## 7. Риски и примечания

- Пакет может содержать несколько DLL в `lib\<tfm>` (например, activity + designer) — нужно
  добавлять ссылку на каждую, а не только на одну.
- У пакета может не быть `lib\net472`, а быть `lib\netstandard2.0`/`lib\net45` — выбор TFM должен
  быть детерминированным и не создавать ссылки на несуществующий файл.
- Синхронизация должна быть идемпотентной (повторный `Save` не дублирует `<Reference>`).
- Не трогать `<Reference>` без `HintPath` в `packages\` — это системные ссылки и ссылки на
  framework.
- Относительный путь `HintPath` писать относительно каталога `.csproj` (без `..\` для локальной
  папки `packages` рядом с проектом).

## 8. Итог реализации

- `RPA.NuGet/Services/NuGetProjectConfig.cs`: в `SavePackagesConfig` после сохранения
  `packages.config` вызывается `SyncLegacyProjectReferences` — он удаляет управляемые ссылки на
  локальную `packages\` и добавляет `<Reference>` + `<HintPath>` для каждого DLL из
  `packages\<id>.<version>\lib\<tfm>` каждого пакета. Элементы создаются в namespace проекта
  (иначе сериализуются с `xmlns=""`).
- `AiRpaStudio.Tests/NuGetProjectConfigTests.cs`: 4 юнит-теста (добавление ссылки, удаление ссылки,
  отсутствие битых ссылок без распакованного `lib`, сохранение посторонних `HintPath`).
- `AiRpaStudio.Tests/NuGetLegacyWfProjectReferenceTests.cs`: интеграционный регрессионный тест —
  legacy WF-проект с `Main.xaml`, использующим `Activities.ExternalActivitiyTest`, после
  `NuGetProjectConfig.Save` собирается без `XC1027/XC1031/XC1040`.
- Проверено: `dotnet test` по `NuGetProjectConfigTests | NuGetTransitiveDependenciesTests |
  NuGetLegacyWfProjectReferenceTests` — 28/28 passed.
