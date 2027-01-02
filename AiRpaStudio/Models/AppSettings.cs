using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using AvalonDock;
using Agent.Mvvm;
using MaterialDesignThemes.Wpf;
using RPA.Helpers;
using RPA.Logging;
using Agent.Core.Models;
using RPA.Shared.Models;

namespace RPA.Models
{
    public class AppSettings : BaseModel
    {
        private DockingManager _dockManager;
        private StudioTheme _currentTheme = StudioTheme.Dark;

        #region Singleton

        private static readonly AppSettings instance = new AppSettings();

        public static AppSettings GetInstance()
        {
            return instance;
        }

        public AppSettings()
        {
        }

        #endregion Singleton

        #region Commands

        /// <summary>
        /// Открывает журнал студии тем же приложением, назначенным в ОС для <c>.txt</c>, что и пункт
        /// меню «Инструменты → Открыть лог»: путь разрешает <see cref="RPA.Core.Services.LogFileLauncher"/>
        /// (папка приложения, как у NLog), а не зашитый Notepad++ и не путь относительно рабочего каталога.
        /// </summary>
        public void OpenLog()
        {
            switch (RPA.Core.Services.LogFileLauncher.Open(out string logFilePath, out Exception error))
            {
                case RPA.Core.Services.LogOpenResult.FileMissing:
                    ShowDialogMessage(LocalizeHelper.Get("lang_msg_log_file_not_found", logFilePath));
                    break;
                case RPA.Core.Services.LogOpenResult.Failed:
                    ErrorDialog.ShowException(error, LocalizeHelper.Get("lang_main_open_log"));
                    break;
            }
        }

        internal void SetDockingManager(DockingManager dockManager)
        {
            _dockManager = dockManager;
        }

        /// <summary>
        /// Применяет тему студии. Единственная точка, где меняется <see cref="StudioPalette.Current"/>:
        /// все подсистемы (кисти Studio.*, системные кисти, дизайнер WF, докинг, чат) читают тему оттуда,
        /// а не угадывают её по яркости кисти MaterialDesign.
        /// </summary>
        internal void ApplyTheme(StudioTheme theme)
        {
            // Тема запоминается ДО первой пересборки кистей: иначе StudioBrushes/WfDesignerTheme
            // соберут палитру предыдущей темы и студия отстанет на один переключатель.
            StudioPalette.ApplyCurrent(theme);

            ApplyMaterialDesignTheme(theme);

            // Алиасы Studio.* и системные кисти пересобираются из новой палитры: в словаре должны
            // лежать настоящие Brush, иначе WPF падает на Style-сеттерах (см. StudioBrushes).
            StudioBrushes.ApplyToApplication();
            StudioFonts.ApplyToApplication();

            // Ключи дизайнера WF (F-05/F-04): та же точка, что и Studio.*, — смена темы перекрашивает
            // поверхность дизайнера, PropertyInspector и контекстные меню без пересоздания документов.
            WfDesignerTheme.ApplyToApplication();

            _currentTheme = theme;

            ReapplyDockManagerResources();
        }

        /// <summary>Активная тема студии (ставится <see cref="ApplyTheme"/>).</summary>
        internal StudioTheme CurrentTheme => _currentTheme;

        /// <summary>
        /// Раскладывает кисти AvalonDock по ресурсам DockingManager и плавающих окон.
        /// Вызывать при смене темы и при появлении новых плавающих окон: откреплённая панель получает
        /// собственную копию темы Metro, в которой вкладки объявлены светлыми.
        /// </summary>
        internal void ReapplyDockManagerResources()
        {
            if (_dockManager == null)
            {
                return;
            }

            StudioTheme theme = _currentTheme;

            // 1) Ресурсы приложения: из них кисти копирует ThemeBrushBridge в ядре AvalonDock
            //    (оверлей перетаскивания, Ctrl+Tab и плавающие окна получают тему в изолированные Resources).
            DockingThemeBrushes.Apply(Application.Current?.Resources, theme);

            // 2) Ресурсы менеджера и уже созданных плавающих окон.
            ApplyDockManagerResources(_dockManager.Resources);

            // 3) Контекстные меню панелей (документы и инструменты): их ContextMenu объявлены в теме
            //    Metro, но собственного эталона у них нет — без явного применения они уходят в
            //    неявные стили MaterialDesign. Тот же шаг, что и для остальных меню студии.
            ApplyDockManagerMenuTheme(theme);

            // Коллекция плавающих окон может измениться прямо во время LayoutChanged.
            try
            {
                _dockManager.FloatingWindows
                    .ToList()
                    .ForEach(floatingWindow => ApplyDockManagerResources(floatingWindow.Resources));
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }
        }

        /// <summary>
        /// Ставит контекстные меню <see cref="DockingManager"/> (панель документов и панель инструментов)
        /// на единый стиль студии — <see cref="StudioMenuTheme.Apply"/>: поверхность <c>Surface</c>,
        /// hairline <c>SeparatorStrong</c>, радиус 6, padding 4, пункт 12/6, hover <c>Hover</c>,
        /// недоступный пункт <c>ForegroundMuted</c> (эталон — меню WF-дизайнера).
        /// <para>
        /// Пункты этих меню статические (объявлены в <c>AvalonDock.Themes.Metro\Theme.xaml</c>), поэтому
        /// применение меняет только оформление: <c>Command</c>-привязки, значки и правила видимости
        /// остаются на месте. Список документов (<c>ContextMenuEx</c> из шапки панели) сюда не входит —
        /// он привязан к данным и живёт на собственных шаблонах темы.
        /// </para>
        /// </summary>
        private void ApplyDockManagerMenuTheme(StudioTheme theme)
        {
            StudioThemeColors palette = StudioPalette.For(theme);

            // Меню приходит из темы Metro и появляется только после применения шаблона DockingManager:
            // до этого свойства равны null, и Apply просто ничего не делает (null-guard внутри).
            StudioMenuTheme.Apply(_dockManager.DocumentContextMenu, palette);
            StudioMenuTheme.Apply(_dockManager.AnchorableContextMenu, palette);
        }

        private void ApplyDockManagerResources(ResourceDictionary target)
        {
            if (target == null)
            {
                return;
            }

            // Значения берутся только из палитры студии (StudioPalette): акцент MaterialDesign
            // (Primary/Secondary) в кисти AvalonDock не попадает.
            DockingThemeBrushes.Apply(target, _currentTheme);
        }
        private static void ApplyMaterialDesignTheme(StudioTheme theme)
        {
            // M-04 плана: Primary/Secondary нейтральные и берутся из палитры студии — раньше здесь были
            // фиолетовый и лаймовый акцент, из-за чего он пробивался в фокус, выделение и скроллбары контролов.
            StudioThemeColors palette = StudioPalette.For(theme);

            PaletteHelper paletteHelper = new PaletteHelper();
            Theme newTheme = Theme.Create(
                theme == StudioTheme.Dark ? BaseTheme.Dark : BaseTheme.Light,
                palette.SeparatorStrong,        // Primary: нейтральный серый (было фиолетовым)
                palette.ForegroundMuted);       // Secondary: нейтральный серый (было лаймовым)
            paletteHelper.SetTheme(newTheme);
        }

        #endregion Commands
    }
}
