using System.Collections.Generic;
using System.Collections.ObjectModel;
using Agent.Mvvm;
using RPA.Core;
using RPA.Entities;
using RPA.Models;

namespace RPA.ViewModels
{
    public class MainViewModel : BaseViewModel
    {
        private Models.Main main;

        public override void InitializeViewModel()
        {
            if (main != null)
            {
                main.ProjectManager.PropertyChanged -= ProjectManager_PropertyChanged;
            }

            main = (Models.Main)Model;

            // Заглушка пустого дизайнера знает два состояния: проект не открыт и файл не открыт.
            // Второе берёт сама панель документов (Model.ChildrenCount), первое — это свойство,
            // поэтому подписываемся на ProjectFolder: его меняют и открытие, и закрытие проекта.
            main.ProjectManager.PropertyChanged += ProjectManager_PropertyChanged;
        }

        #region Properties

        public ObservableCollection<WorkflowDesignerEx> WorkflowDesigners => main.CustomWfDesigner.WorkflowDesigners;

        public WorkflowDesignerEx ActiveWorkflowDesigner => main.CustomWfDesigner.ActiveWorkflowDesignerEx;

        public ObservableCollection<FSNode> FSNodes => main.ProjectManager.FSNodes;

        public ObservableCollection<CodeDocument> OpenCodeDocuments => main.OpenCodeDocuments;

        public ObservableCollection<RecentProjectEntry> RecentProjects => main.RecentProjects;

        public CustomWfDesigner CustomWfDesignerState => main.CustomWfDesigner;

        public string Language
        {
            get => main.Language;
            set => main.Language = value;
        }

        public List<string> Langs => new List<string> { "RU", "EN" };

        /// <summary>
        /// Открыт ли проект (известна его папка). Переключает подсказку заглушки пустого дизайнера:
        /// «проект не открыт» (есть кнопки открытия/создания проекта) или «файл не открыт»
        /// (есть кнопки создания активности/открытия XAML).
        /// </summary>
        public bool IsProjectLoaded => !string.IsNullOrWhiteSpace(main?.ProjectManager?.ProjectFolder);

        public bool CanSave => main.CanSave;

        public bool CanSaveAll => main.CanSaveAll;

        #endregion Properties

        private void ProjectManager_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ProjectManager.ProjectFolder))
            {
                OnPropertyChanged(nameof(IsProjectLoaded));
            }
        }

        /// <summary>Открывает недавний проект по его пути (вызывается из меню «Файл → Недавние проекты»).</summary>
        public void OpenRecentProject(string path) => main.CmdOpenRecentProject(path);
    }
}
