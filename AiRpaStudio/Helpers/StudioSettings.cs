using System;

namespace RPA.Helpers
{
    /// <summary>
    /// Единая точка чтения настроек студии, влияющих на загрузку активностей.
    /// <para>
    /// Обёртка над <c>RPA.Properties.Settings</c>: чтение настройки может происходить в фоновых
    /// потоках (например, <c>BuildPaletteModel</c> через <c>Task.Run</c>), поэтому любой сбой
    /// чтения откатывается к безопасному значению по умолчанию, а не роняет палитру/резолвер.
    /// </para>
    /// </summary>
    internal static class StudioSettings
    {
        /// <summary>
        /// Загружать ли встроенные библиотеки активностей студии
        /// (<c>Activities.Flow</c>/<c>Activities.Debug</c>/<c>Activities.OS</c>) в палитру.
        /// При выключенной настройке эти сборки перестают считаться хост-сборками и могут
        /// подменяться внешними NuGet-пакетами или сборками из выходного каталога робота.
        /// </summary>
        internal static bool LoadBuiltinActivities
        {
            get
            {
                try
                {
                    return RPA.Properties.Settings.Default.LoadBuiltinActivities;
                }
                catch (Exception)
                {
                    // Настройка недоступна (например, в окружении без App.config) — сохраняем
                    // совместимость: встроенные активности загружаются, как раньше.
                    return true;
                }
            }
        }
    }
}
