# План оптимизации запуска редактора кода/XAML

> Цель: сократить время «клик → появление текста» при открытии файлов во встроенном
> редакторе кода (`CodeEditorView` / AvalonEdit) для всех поддерживаемых типов:
> `.xaml`, `.cs`, `.json`, `.xml`, `.xshd`, `.config`.
> Сейчас весь путь открытия выполняется синхронно на UI-потоке, из-за чего большие
> файлы открываются по 20–30 с.

## 1. Область

Только редактор кода/XAML (не WF-дизайнер). Пути открытия:

- `Main.CmdTryLoadFile` → `Main.CmdOpenInCodeEditor` — `AiRpaStudio\Models\Main.cs`.
- `MainView.AddCodeDocumentTab` — `AiRpaStudio\Views\MainView.xaml.cs`.
- `CodeDocument.Load` / `CodeDocument.FromText` — `AiRpaStudio\Models\CodeDocument.cs`.
- `CodeEditorView.LoadDocument` / `ApplyLanguage` / `RefreshFoldings` —
  `AiRpaStudio\Controls\CodeEditorView.xaml.cs`.
- `StudioEditorTheme.Apply` / `GetDefinition` — `AiRpaStudio\Helpers\StudioEditorTheme.cs`.
- `CodeLanguageProvider` — `AiRpaStudio\Helpers\CodeLanguageProvider.cs`.

## 2. Диагноз (текущее состояние)

Открытие идёт одной синхронной цепочкой на UI-потоке:

1. `Main.CmdOpenInCodeEditor` — `AiRpaStudio\Models\Main.cs:550`.
2. `CodeDocument.Load` → `File.ReadAllText` — `AiRpaStudio\Models\CodeDocument.cs:80-82`
   (синхронное чтение всего файла).
3. `OpenCodeDocuments.Add(...)` → `CollectionChanged` →
   `MainView.AddCodeDocumentTab` — `AiRpaStudio\Views\MainView.xaml.cs:1311`.
4. В `AddCodeDocumentTab`: `new CodeEditorView()` → `InitializeComponent()` (AvalonEdit),
   затем `view.LoadDocument`.
5. В `CodeEditorView.LoadDocument` — `AiRpaStudio\Controls\CodeEditorView.xaml.cs:52`:
   - `editor.Text = Document.Text` — построение документа + первый рендер;
   - `ApplyLanguage` → `StudioEditorTheme.Apply` — первая загрузка XSHD/подсветки;
   - `RefreshFoldings` → `XmlFoldingStrategy.UpdateFoldings` — для XAML/XML
     O(n)-сканирование всего документа.

Для `.cs`/`.json` свёртки нет (`CreateFoldingStrategy` возвращает `null`), там основной
вклад — чтение с диска + построение AvalonEdit-документа + первая подсветка.

## 3. Метрики и замеры

Используется существующий `AiRpaStudio\Logging\OpenDocumentTimer.cs` (метки
`[OpenDocument]` в `log.txt` с дельтой и суммарным временем).

### Этап 1 — замеры «до»

1. Детализировать метки внутри `CodeEditorView.LoadDocument` (сейчас три этапа свёрнуты
   в одну метку):
   - `editor.Text = ...`;
   - `ApplyLanguage` / `StudioEditorTheme.Apply`;
   - `RefreshFoldings` / `UpdateFoldings` (XAML/XML).
2. Добавить метку первого рендера вкладки (`LayoutDocument.Loaded` /
   `DispatcherPriority.Loaded`) — фиксирует «момент появления текста».
3. Подготовить воспроизводимые большие файлы всех типов (XAML с множеством элементов,
   `.cs` с множеством методов, большой `.json`, большой `.xml`).
4. Снять эталон и зафиксировать цифры «до» в `log.txt`.

## 4. Оптимизация (по приоритету)

1. **Фоновое чтение файла.** `File.ReadAllText` в `CodeDocument.Load` — через `Task.Run`;
   `CmdOpenInCodeEditor` сделать асинхронным: на UI-потоке только проверка «уже открыт»,
   создание вкладки и `CodeDocument.FromText` после фонового чтения.
   Файлы: `AiRpaStudio\Models\CodeDocument.cs`, `AiRpaStudio\Models\Main.cs`.
2. **Скелет вкладки + кольцо до содержимого.** Реструктурировать
   `MainView.AddCodeDocumentTab`: сначала `LayoutDocument` с прогрессом, `CodeEditorView`
   создаётся/наполняется после готовности текста.
   Файл: `AiRpaStudio\Views\MainView.xaml.cs`.
3. **Отложить первую свёртку.** `RefreshFoldings` / `UpdateFoldings` — на
   `DispatcherPriority.ApplicationIdle` / `Loaded` вкладки; подсветку оставить немедленной
   (кэш `StudioEditorTheme.GetDefinition` уже есть, XSHD грузится один раз).
   Файл: `AiRpaStudio\Controls\CodeEditorView.xaml.cs`.
4. **Фоновая сериализация дизайнера.** `designer.Flush()` / `designer.Text` при
   переключении «дизайнер → код» — вынести из UI-потока.
   Файл: `AiRpaStudio\Models\Main.cs` (строки ~585-588).
5. **Проверить кэш подсветки.** `StudioEditorTheme.GetDefinition` кэширует по
   «язык|тема»; убедиться, что XSHD не грузится повторно при повторном открытии языка.
6. **Повторное открытие.** Оставить через `ActivateCodeDocument` без повторного
   `CodeDocument.Load` / `AddCodeDocumentTab`.

## 5. Стражи (защита от регресса)

Добавить стражи по части C `Performance_Test_Coverage_Plan.md`:

- фоновое чтение через `Task.Run` в `CmdOpenInCodeEditor` / `CodeDocument.Load`;
- вкладка создаётся до создания/наполнения `CodeEditorView`;
- `UpdateFoldings` не выполняется синхронно до первого кадра вкладки;
- повторное открытие идёт через `ActivateCodeDocument` без повторного чтения.

Обновить существующие source-guard тесты, проверяющие структуру методов:
`Main_CmdOpenInCodeEditor_LoadsStashedBuffer`, `MainView_AddCodeDocumentTab_UsesLoadDocument`,
`DesignerToCodeTabTests` и смежные.

## 6. Критерии приёмки

- Вкладка редактора появляется сразу; UI-поток не замирает дольше ~100 мс на вкладку.
- Чтение файла и сериализация дизайнера не выполняются синхронно на UI-потоке.
- В `log.txt` есть `[OpenDocument]`-метки «до/после» для всех типов файлов, видно улучшение.

## 7. Порядок работ

1. Детализация `OpenDocumentTimer` + снятие эталона «до».
2. Оптимизация пп. 1–4 раздела 4.
3. Повторный замер «после» и фиксация цифр.
4. Добавление/обновление стражей раздела 5.

## 8. Чек-лист

- [ ] Метки `[OpenDocument]` детализированы по этапам `LoadDocument`.
- [ ] Есть метка первого рендера вкладки («текст виден»).
- [ ] `File.ReadAllText` выполняется в фоне.
- [ ] Вкладка создаётся до `CodeEditorView`.
- [ ] `UpdateFoldings` отложена на первый кадр/Idle.
- [ ] `designer.Flush()`/`designer.Text` выполняется в фоне.
- [ ] Цифры «до/после» зафиксированы в `log.txt`.
