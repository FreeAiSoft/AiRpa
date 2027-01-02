using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Agent.Mvvm;
using RPA.Core;
using RPA.Entities;
using RPA.Models;

namespace RPA.ViewModels
{
    public class MainViewModel : BaseViewModel
    {
        private Models.Main main;

        /// <summary>Коллекции, на которые подписан критерий пустого дизайнера (для отписки при повторном входе).</summary>
        private ObservableCollection<WorkflowDesignerEx> subscribedDesigners;
        private ObservableCollection<CodeDocument> subscribedCodeDocuments;
        private bool subscribed;
        private bool isNuGetPanelOpen;

        public override void InitializeViewModel()
        {
            Unsubscribe();

            main = (Models.Main)Model;

            // Заглушка пустого дизайнера знает два состояния: проект не открыт и файл не открыт.
            // Первое — свойство (подписка на ProjectFolder: его меняют и открытие, и закрытие
            // проекта), второе — критерий IsDesignerEmpty: он обязан узнавать о каждой вкладке.
            main.ProjectManager.PropertyChanged += ProjectManager_PropertyChanged;

            subscribedDesigners = WorkflowDesigners;
            subscribedDesigners.CollectionChanged += StudioDocuments_CollectionChanged;
            subscribedCodeDocuments = OpenCodeDocuments;
            subscribedCodeDocuments.CollectionChanged += StudioDocuments_CollectionChanged;
            subscribed = true;
        }

        /// <summary>Снимает подписки критерия пустого дизайнера (повторный <see cref="InitializeViewModel"/>).</summary>
        private void Unsubscribe()
        {
            if (main != null)
            {
                main.ProjectManager.PropertyChanged -= ProjectManager_PropertyChanged;
            }

            if (!subscribed)
            {
                return;
            }

            subscribed = false;
            subscribedDesigners.CollectionChanged -= StudioDocuments_CollectionChanged;
            subscribedCodeDocuments.CollectionChanged -= StudioDocuments_CollectionChanged;
            subscribedDesigners = null;
            subscribedCodeDocuments = null;
        }

        private void StudioDocuments_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            OnPropertyChanged(nameof(IsDesignerEmpty));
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

        /// <summary>
        /// В студии нет ни одного открытого документа: вкладки дизайнеров, редакторы кода/XAML и
        /// панель NuGet. Это и есть критерий показа заглушки пустого дизайнера.
        /// <para>
        /// Счётчик вкладок панели документов (<c>LayoutDocumentPane.ChildrenCount</c>) для этого не
        /// годится: он ненулевой и от вкладки без содержимого, и от вкладки NuGet, и от вкладки,
        /// контент которой не состоялся, — заглушка пропадала на пустом, по сути, дизайнере
        /// (дефект «заглушки нет при открытом проекте», план <c>Designer_EmptyState_Fix_Plan.md</c>).
        /// </para>
        /// </summary>
        public bool IsDesignerEmpty => main == null
            || IsDesignerEmptyFor(WorkflowDesigners.Count, OpenCodeDocuments.Count, isNuGetPanelOpen);

        /// <summary>Открыта ли панель NuGet (её вкладка в панели документов — тоже документ студии).</summary>
        public bool IsNuGetPanelOpen
        {
            get => isNuGetPanelOpen;
            set
            {
                if (isNuGetPanelOpen == value)
                {
                    return;
                }

                isNuGetPanelOpen = value;
                OnPropertyChanged(nameof(IsNuGetPanelOpen));
                OnPropertyChanged(nameof(IsDesignerEmpty));
            }
        }

        /// <summary>Критерий «в студии нет открытых документов» в чистом виде — для стражей и тестов.</summary>
        internal static bool IsDesignerEmptyFor(int designers, int codeDocuments, bool nuGetPanelOpen)
        {
            return designers == 0 && codeDocuments == 0 && !nuGetPanelOpen;
        }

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
