using System;
using System.Windows;
using RPA.Helpers;

namespace RPA.Views
{
    /// <summary>
    /// Диалог «Встроенные активности»: управление загрузкой библиотек студии
    /// (<c>Activities.Flow</c>/<c>Activities.Debug</c>/<c>Activities.OS</c>) в палитру.
    /// Значение пишется в <c>Properties.Settings.Default.LoadBuiltinActivities</c> и
    /// сохраняется методом <c>Save()</c>. При выключении эти сборки перестают считаться
    /// хост-сборками и могут подменяться внешними NuGet-пакетами или сборками робота.
    /// </summary>
    public partial class BuiltinActivitiesView : Window
    {
        public BuiltinActivitiesView()
        {
            InitializeComponent();
            LoadBuiltinActivitiesCheckBox.IsChecked = ReadLoadBuiltinActivities();
            ApplyLocalizedFallbacks();
        }

        /// <summary>Выбранное значение настройки (по умолчанию — включено).</summary>
        public bool LoadBuiltinActivities => LoadBuiltinActivitiesCheckBox.IsChecked == true;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            // Скругление окна: DWM на Windows 11; на Windows 10 — region-fallback через WindowChrome.
            _ = WindowCorner.Enable(this);
        }

        private static bool ReadLoadBuiltinActivities()
        {
            try
            {
                return Properties.Settings.Default.LoadBuiltinActivities;
            }
            catch (Exception)
            {
                // Нечитаемая настройка не должна мешать открытию диалога.
                return true;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            Properties.Settings.Default.LoadBuiltinActivities = LoadBuiltinActivities;
            Properties.Settings.Default.Save();
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        /// <summary>
        /// Подписи приходят из словаря ресурсов (<c>{DynamicResource lang_*}</c>), который
        /// создаёт <c>App.Language</c>. Если словаря нет (тесты/оффлайн) — подставляем
        /// значения через <see cref="LocalizeHelper"/>.
        /// </summary>
        private void ApplyLocalizedFallbacks()
        {
            if (string.IsNullOrEmpty(Title))
            {
                Title = Localize("lang_builtin_activities_title");
            }

            if (string.IsNullOrEmpty(SaveButton.Content as string))
            {
                SaveButton.Content = Localize("lang_save");
            }

            if (string.IsNullOrEmpty(CancelButton.Content as string))
            {
                CancelButton.Content = Localize("lang_cancel");
            }

            if (string.IsNullOrEmpty(LoadBuiltinActivitiesCheckBox.Content as string))
            {
                LoadBuiltinActivitiesCheckBox.Content = Localize("lang_builtin_activities_checkbox");
            }
        }

        private static string Localize(string key)
        {
            try
            {
                return LocalizeHelper.Get(key);
            }
            catch (Exception)
            {
                // Отсутствующий ресурс не должен мешать показать диалог.
                return null;
            }
        }
    }
}
