# Баг: открытие корневого XAML с root-аргументами падает с `Cannot set unknown member 'DynamicActivity.InputParams'`

- **Дата:** 2026-12
- **Статус:** воспроизведено на реальном проекте; раздел 6.1 применён и проверен (headless-репродукция + 16 loose-тестов)
- **Проект-репродукция:** `RPA-3\Activity1.xaml` (реальный WF-проект в репозитории)
- **Затрагиваемые файлы (план):**
  - `AiRpaStudio\Core\Workflow\LooseActivityXamlSchemaContext.cs`
  - `AiRpaStudio.Tests\Workflow\LooseXamlDocumentPersistenceServiceTests.cs`
  - `AiRpaStudio.Tests\Workflow\LooseActivityXamlSchemaContextTests.cs`

---

## 1. Симптом

На проблемной машине при открытии `Main.xaml` в конструкторе WF студия падает:

```
System.Xaml.XamlObjectWriterException: 'Cannot set unknown member
'System.Activities.DynamicActivity.InputParams'.' Line number '28' and line position '4'.
  at System.Xaml.XamlObjectWriter.WriteStartMember(XamlMember property)
  at System.Xaml.XamlServices.Transform(XamlReader xamlReader, XamlWriter xamlWriter, Boolean closeWriter)
  at System.Xaml.XamlServices.Load(XamlReader xamlReader)
  at RPA.Core.Workflow.LooseXamlDocumentPersistenceService.Load(String fileName) in
      ...\AiRpaStudio\Core\Workflow\LooseXamlDocumentPersistenceService.cs:line 76
  at System.Activities.Presentation.WorkflowDesigner.Load(String fileName)
```

В UI это выглядит как:

```
Workflow Designer encountered problems with your document
Please check the document for invalid content, namespaces, references or reference loops.

'Cannot set unknown member 'System.Activities.DynamicActivity.InputParams'.' Line number '28' and line position '4'.
```

На проблемной машине строка 28 — это `<local:Main.InputParams>`, т.е. default-value
корневого аргумента. В локальной репродукции (`RPA-3\Activity1.xaml`) та же ошибка
возникает на строке 17 — `<local:Activity1.InputParams>`.

---

## 2. Почему это проявляется именно на реальном проекте (а не в старых тестах)

Баг требует **одновременно двух условий**:

1. В корневом XAML есть default-value корневых аргументов:
   ```xml
   <x:Members>
     <x:Property Name="InputParams" Type="InArgument(...)" />
     ...
   </x:Members>
   <local:Activity1.InputParams> ... </local:Activity1.InputParams>
   ```

2. Сам корневой XAML (`Activity1.xaml`) попал в `WorkflowTypeRegistry`
   (как фасад `RPA_3.Activity1`).

Оба условия выполняются на реальном WF-проекте, но **не** в существующих тестах
`LooseXamlDocumentPersistenceServiceTests`: там в реестр сканируется только
`SubProcessN.xaml`, а корневой `Main.xaml` — нет, поэтому `local:Main` резолвится
штатным неизвестным XAML-типом с правильным `Name="Main"` и баг не воспроизводится.

На реальном проекте `LooseXamlProjectService.BuildRegistry` делает
`WorkflowTypeRegistry.Scan(EnumerateXamlFiles(project))`, а `EnumerateXamlFiles`
включает корневой XAML (он `XamlAppDef`). Поэтому `local:Activity1` резолвится в
`LooseActivityXamlType`, и именно этот тип даёт сбой.

Проверено экспериментально (см. раздел 5):

| Реестр (`Scan`) | Результат `LooseXamlDocumentPersistenceService.Load` |
|---|---|
| `[Activity1.xaml]` (count = 1) | `XamlObjectWriterException`, строка 17, позиция 4 |
| `[]` (count = 0) | успешно, `System.Activities.ActivityBuilder` |

---

## 3. Репродукция

### 3.1. Артефакт

Репродукция выполнена в существующем реальном WF-проекте `RPA-3`:

- `RPA-3\RPA-3.csproj` (`RootNamespace=RPA_3`, `AssemblyName=RPA_3`, `TargetFrameworkVersion=v4.7.2`)
- `RPA-3\Activity1.xaml`
- `RPA-3\Properties\AssemblyInfo.cs`

В `Activity1.xaml` добавлены корневые аргументы и их default-value — это и есть
триггер бага:

```xml
<Activity x:Class="RPA_3.Activity1"
          xmlns="http://schemas.microsoft.com/netfx/2009/xaml/activities"
          mc:Ignorable="sap2010"
          xmlns:local="clr-namespace:RPA_3"
          xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
          xmlns:mca="clr-namespace:Microsoft.CSharp.Activities;assembly=System.Activities"
          xmlns:s="clr-namespace:System;assembly=mscorlib"
          xmlns:scg="clr-namespace:System.Collections.Generic;assembly=mscorlib"
          xmlns:sco="clr-namespace:System.Collections.ObjectModel;assembly=mscorlib"
          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
          sap2010:ExpressionActivityEditor.ExpressionActivityEditor="C#"
          xmlns:sap2010="http://schemas.microsoft.com/netfx/2010/xaml/activities/presentation">
  <x:Members>
    <x:Property Name="InputParams" Type="InArgument(scg:Dictionary(x:String, x:String))" />
    <x:Property Name="OutputAttachmentsPath" Type="InArgument(x:String)" />
  </x:Members>
  <local:Activity1.InputParams>
    <InArgument x:TypeArguments="scg:Dictionary(x:String, x:String)">
      <mca:CSharpValue x:TypeArguments="scg:Dictionary(x:String, x:String)">new Dictionary&lt;string, string&gt; { { "year", "2026" } }</mca:CSharpValue>
    </InArgument>
  </local:Activity1.InputParams>
  <local:Activity1.OutputAttachmentsPath>
    <InArgument x:TypeArguments="x:String">
      <mca:CSharpValue x:TypeArguments="x:String">"C:\\Temp\\out"</mca:CSharpValue>
    </InArgument>
  </local:Activity1.OutputAttachmentsPath>
  <TextExpression.NamespacesForImplementation>...</TextExpression.NamespacesForImplementation>
  <TextExpression.ReferencesForImplementation>...</TextExpression.ReferencesForImplementation>
</Activity>
```

> `TextExpression.*` оставлены из исходного `Activity1.xaml` и сокращены здесь —
> на воспроизведение бага они не влияют.

### 3.2. Ручное воспроизведение в студии

1. Открыть проект `RPA-3` (файл `RPA-3\RPA-3.csproj`) в студии.
2. Открыть `RPA-3\Activity1.xaml` в конструкторе WF.
3. Наблюдать баннер `Workflow Designer encountered problems with your document` и
   `Cannot set unknown member 'System.Activities.DynamicActivity.InputParams'. Line number '17' ...`.

### 3.3. Headless-воспроизведение (использовалось для доказательства)

Собрать студию (`Release`) и вызвать внутренний loose-загрузчик через рефлексию.
Упрощённая схема (PowerShell):

```powershell
$bin = '...\AiRpaStudio\bin\Release'
$asm = [System.Reflection.Assembly]::LoadFrom((Join-Path $bin 'AiRpaStudio.exe'))

$regType  = $asm.GetType('RPA.Core.Workflow.WorkflowTypeRegistry', $true)
$svcType  = $asm.GetType('RPA.Core.Workflow.LooseXamlDocumentPersistenceService', $true)
$xamlPath = '...\RPA-3\Activity1.xaml'

$scan     = $regType.GetMethod('Scan', [System.Reflection.BindingFlags]'Static,Public,NonPublic')
$registry = $scan.Invoke($null, @([string[]]@($xamlPath)))   # здесь: реестр содержит Activity1.xaml

$ctor = $svcType.GetConstructors([System.Reflection.BindingFlags]'Instance,Public,NonPublic')[0]
$svc  = $ctor.Invoke(@($registry, $null, $null))

$load = $svcType.GetMethod('Load', [System.Reflection.BindingFlags]'Instance,Public,NonPublic')
$load.Invoke($svc, @($xamlPath))   # -> XamlObjectWriterException, строка 17
```

> Точная команда с обработкой `TargetInvocationException` воспроизводилась и дала
> результат из раздела 5. Для контроля запускался тот же вызов с `Scan([])` —
> загрузка завершалась успешно (`ActivityBuilder`).

---

## 4. Корневая причина

Путь загрузки loose-XAML:

```
LooseXamlDocumentPersistenceService.Load
  -> LooseActivityXamlSchemaContext (кастомный XamlSchemaContext)
  -> XamlDebuggerXmlReader
  -> ActivityXamlServices.CreateBuilderReader  (= DynamicActivityXamlReader, isBuilder=true)
  -> XamlServices.Load
```

`DynamicActivityXamlReader` (эталонный код .NET Framework 4.8,
`System.Activities\System\Activities\XamlIntegration\DynamicActivityXamlReader.cs`)
распознаёт default-value корневого аргумента `<local:Activity1.InputParams>` методом
`IsXClassName(XamlType)`:

```csharp
bool IsXClassName(XamlType xamlType)
{
    if (xamlType == null || this.xClassName == null || xamlType.Name != this.xClassName.Name)
        return false;

    string preferredNamespace = xamlType.PreferredXamlNamespace;
    if (preferredNamespace.Contains(clrNamespacePart))
        return IsXClassName(preferredNamespace);
    ...
}
```

То есть для `<local:Activity1.InputParams>` должно выполняться:

- `xamlType.Name == "Activity1"`;
- `xamlType.PreferredXamlNamespace == "clr-namespace:RPA_3"`.

Проблема в `LooseActivityXamlType`:

```csharp
internal LooseActivityXamlType(XamlTypeFacade facade, XamlSchemaContext schemaContext)
    : base(typeof(DynamicActivity), schemaContext)   // <-- отсюда Name="DynamicActivity"
```

Из-за базового конструктора `XamlType(typeof(DynamicActivity), ...)` тип сообщает:

- `Name = "DynamicActivity"` (а нужно `"Activity1"`);
- `PreferredXamlNamespace` — XAML-namespace активностей, а не `clr-namespace:RPA_3`.

Поэтому `IsXClassName` возвращает `false`, ридер не буферизует
`<local:Activity1.InputParams>` как значение `DynamicActivityProperty.Value`, а
передаёт его дальше как «член типа DynamicActivity». `XamlObjectWriter` не находит
такого члена и бросает:

```
Cannot set unknown member 'System.Activities.DynamicActivity.InputParams'.
```

Ключевой нюанс: в .NET Framework 4.8 у `System.Xaml.XamlType` свойство `Name` —
**не виртуальное** (нет `LookupName`), имя задаётся только конструктором. Поэтому
«просто переопределить имя» нельзя; нужен schema-конструктор `XamlType(string
unknownTypeNamespace, string unknownTypeName, IList<XamlType>, XamlSchemaContext)`,
а CLR-поведение `DynamicActivity` возвращается через `LookupUnderlyingType` /
`LookupIsUnknown` / `LookupInvoker`.

---

## 5. Фактический результат репродукции

Реестр `Scan([Activity1.xaml])` (count = 1):

```
EXCEPTION TYPE: System.Xaml.XamlObjectWriterException
MESSAGE: "Cannot set unknown member 'System.Activities.DynamicActivity.InputParams'.":
         Line number '17' and line position '4'.
```

Реестр `Scan([])` (count = 0) — контроль:

```
LOADED OK: System.Activities.ActivityBuilder
```

Это подтверждает, что причина именно в фасаде корневого `Activity1.xaml`, а не в самом XAML.

---

## 6. План правки

> **Код применён.** Ниже — итоговая реализация (проверена headless-репродукцией и тестами).

### 6.1. `AiRpaStudio\Core\Workflow\LooseActivityXamlSchemaContext.cs`

Переписать `LooseActivityXamlType` так, чтобы XAML-инфраструктура видела «настоящие»
`Name` и `PreferredXamlNamespace` из `XamlTypeFacade`, а поведение осталось
`DynamicActivity`.

```csharp
internal sealed class LooseActivityXamlType : XamlType
{
    private const string ClrNamespacePrefix = "clr-namespace:";

    private readonly XamlTypeFacade _facade;

    internal LooseActivityXamlType(XamlTypeFacade facade, XamlSchemaContext schemaContext)
        : base(
            facade == null
                ? throw new ArgumentNullException(nameof(facade))
                : facade.Name ?? string.Empty,
            Array.Empty<XamlType>(),
            schemaContext)
    {
        _facade = facade;
    }

    // CLR-тип остаётся DynamicActivity: фасад обязан материализовываться в DynamicActivity.
    protected override Type LookupUnderlyingType()
    {
        return typeof(DynamicActivity);
    }

    // Тип известный (не "unknown"): защищённый конструктор по имени не помечает тип как unknown.
    protected override bool LookupIsUnknown()
    {
        return false;
    }

    // Страховка: PreferredXamlNamespace обязан быть clr-namespace:<ns>,
    // чтобы DynamicActivityXamlReader.IsXClassName увидел <local:Activity1.Prop>.
    public override IList<string> GetXamlNamespaces()
    {
        return new[] { ClrNamespacePrefix + (_facade.Namespace ?? string.Empty) };
    }

    protected override XamlTypeInvoker LookupInvoker()
    {
        return new LooseActivityXamlTypeInvoker(this, _facade);
    }
}
```

Пояснения:

- Защищённый конструктор `XamlType(string typeName, IList<XamlType>, XamlSchemaContext)`
  задаёт `Name = facade.Name`, а `GetXamlNamespaces()` задаёт `PreferredXamlNamespace = clr-namespace:<ns>`.
- `LookupUnderlyingType() = typeof(DynamicActivity)` сохраняет текущее поведение
  (`LooseActivityXamlType` ведёт себя как `DynamicActivity`).
- `LookupIsUnknown() = false` — страховка; сам protected-конструктор уже даёт `IsUnknown=false` (в отличие от unknown-конструктора).
- `GetXamlNamespaces()` задаёт namespace явно: именно из него `PreferredXamlNamespace`
  берёт значение (в .NET Framework 4.8 `PreferredXamlNamespace` не переопределяется).
- `LookupInvoker()` не меняется: инвокер по-прежнему создаёт `DynamicActivity`
  с `Name = x:Class` и `DisplayName = короткое имя` (нужно для вложенных
  `SubProcessN` и round-trip).

Побочных эффектов на `LooseXamlRoundTripSerializer` не ожидается: `Flush` переписывает
`<DynamicActivity Name="...">` в `<local:...>` по строке сериализованного XAML, а не по
`XamlType.Name`.

### 6.2. Регрессионные тесты

`AiRpaStudio.Tests\Workflow\LooseXamlDocumentPersistenceServiceTests.cs` — тест,
повторяющий сценарий репродукции:

- `Activity1.xaml` с `x:Class="RPA_3.Activity1"`, `x:Members` (`InputParams` типа
  `InArgument(scg:Dictionary(x:String, x:String))`) и `<local:Activity1.InputParams>`
  с `mca:CSharpValue`;
- **важно:** в `Scan` передавать и корневой `Activity1.xaml` (как в реальном
  `BuildRegistry`), а не только `SubProcessN.xaml`;
- проверить `ActivityBuilder`, `builder.Properties["InputParams"]`:
  - `Type == typeof(InArgument<Dictionary<string, string>>)`;
  - `Value is InArgument<Dictionary<string, string>>`.

`AiRpaStudio.Tests\Workflow\LooseActivityXamlSchemaContextTests.cs` — тест на резолв:

```csharp
XamlType t = schema.GetXamlType(new XamlTypeName(LocalNs, "SubProcess1"));
Assert.That(t.Name, Is.EqualTo("SubProcess1"));
Assert.That(t.PreferredXamlNamespace, Is.EqualTo("clr-namespace:RPA_1"));
Assert.That(t.UnderlyingType, Is.EqualTo(typeof(DynamicActivity)));
```

### 6.3. Порядок проверки

1. `build` (Release).
2. Прогнать:
   - `LooseXamlDocumentPersistenceServiceTests`;
   - `LooseActivityXamlSchemaContextTests`;
   - `LooseXamlDesignerIntegrationTests` (там есть стражи исходников схемы — не должны сломаться).
3. Открыть `RPA-3\Activity1.xaml` в конструкторе: ошибка строки 17 должна уйти,
   аргументы `InputParams`/`OutputAttachmentsPath` должны отобразиться в панели аргументов.

---

## 7. Итог по задаче №1

- Воспроизведено на реальном WF-проекте `RPA-3` (файл `RPA-3\Activity1.xaml`).
- Точная ошибка подтверждена: `Cannot set unknown member
  'System.Activities.DynamicActivity.InputParams'. Line number '17' and line position '4'.`
- Показана граница воспроизведения: `Scan([Activity1.xaml])` → падение,
  `Scan([])` → `ActivityBuilder` (контроль).

---

## 8. Примечания

- В исходном присланном фрагменте `xmlns:mc="http://openxmlformats.org"` — вероятно,
  опечатка при копировании; корректное значение:
  `http://schemas.openxmlformats.org/markup-compatibility/2006`.
  На репродукцию это не влияет (в проекте `RPA-3` использовано корректное значение).
- В проблемном файле объявлены внешние пространства имён `Activities.*`; в репродукции
  они не используются, т.к. в теле нет элементов этих пространств имён. На ошибку
  строки 17 они не влияют.
