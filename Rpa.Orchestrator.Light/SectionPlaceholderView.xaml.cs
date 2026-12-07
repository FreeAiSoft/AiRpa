using System.Windows;
using System.Windows.Controls;

namespace Rpa.Orchestrator.Light.Views
{
    /// <summary>
    /// Переиспользуемая страница-заглушка для секций оркестратора.
    /// Показывает заголовок и краткое описание; в будущем заменяется
    /// на полноценную страницу конкретной секции.
    /// </summary>
    public partial class SectionPlaceholderView : UserControl
    {
        public SectionPlaceholderView()
        {
            InitializeComponent();
        }

        public static readonly DependencyProperty HeaderProperty =
            DependencyProperty.Register(
                nameof(Header),
                typeof(string),
                typeof(SectionPlaceholderView),
                new PropertyMetadata(string.Empty, OnHeaderChanged));

        public static readonly DependencyProperty DescriptionProperty =
            DependencyProperty.Register(
                nameof(Description),
                typeof(string),
                typeof(SectionPlaceholderView),
                new PropertyMetadata(string.Empty, OnDescriptionChanged));

        public string Header
        {
            get { return (string)GetValue(HeaderProperty); }
            set { SetValue(HeaderProperty, value); }
        }

        public string Description
        {
            get { return (string)GetValue(DescriptionProperty); }
            set { SetValue(DescriptionProperty, value); }
        }

        private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var view = (SectionPlaceholderView)d;
            view.HeaderText.Text = e.NewValue as string ?? string.Empty;
        }

        private static void OnDescriptionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var view = (SectionPlaceholderView)d;
            view.DescriptionText.Text = e.NewValue as string ?? string.Empty;
        }
    }
}
