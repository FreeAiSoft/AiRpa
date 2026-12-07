using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

using Rpa.Orchestrator.Light.ViewModels;
using Rpa.Orchestrator.Light.Views;

namespace Rpa.Orchestrator.Light
{
    internal sealed class NavItem
    {
        public NavItem(string title, UserControl view)
        {
            Title = title;
            View = view;
        }

        public string Title { get; }

        public UserControl View { get; }
    }

    public partial class MainWindow : Window
    {
        private readonly OrchestratorViewModel _viewModel;
        private readonly List<NavItem> _sections;

        public MainWindow()
        {
            InitializeComponent();

            _viewModel = new OrchestratorViewModel();

            var journalView = new JournalView { DataContext = _viewModel.Journal };
            var robotsView = new RobotsView { DataContext = _viewModel.Robots };
            var queueView = new QueueView { DataContext = _viewModel.Queue };
            var runningView = new RunningView { DataContext = _viewModel.Running };
            var schedulerView = new SchedulerView { DataContext = _viewModel.Scheduler };
            var settingsView = new SettingsView { DataContext = _viewModel.Settings };
            var helpView = new HelpView();

            _sections = new List<NavItem>
            {
                new NavItem("Журнал", journalView),
                new NavItem("Задачи", robotsView),
                new NavItem("Очередь задач", queueView),
                new NavItem("В работе", runningView),
                new NavItem("Планировщик", schedulerView),
                new NavItem("Бизнес-процесс", new SectionPlaceholderView
                {
                    Header = "Бизнес-процесс",
                    Description = "Описание и мониторинг бизнес-процессов — вне v1."
                }),
                new NavItem("Серверы", new SectionPlaceholderView
                {
                    Header = "Серверы",
                    Description = "Подключённые серверы и их состояние — вне v1."
                }),
                new NavItem("Справка", helpView),
                new NavItem("Настройки", settingsView)
            };

            NavList.DisplayMemberPath = "Title";
            NavList.ItemsSource = _sections;
            NavList.SelectedIndex = 0;
        }

        protected override void OnClosed(EventArgs e)
        {
            _viewModel.Dispose();
            base.OnClosed(e);
        }

        private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = NavList.SelectedItem as NavItem;

            if (item != null)
            {
                SectionContent.Content = item.View;
            }
        }
    }
}
