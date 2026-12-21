using System.Windows;
using AutoCADMepAi.Services.Cad;

namespace AutoCADMepAi.UI
{
    public partial class BlockLibraryWindow : Window
    {
        public StandardBlockSpec SelectedBlock { get; private set; }

        public BlockLibraryWindow()
        {
            InitializeComponent();
            BlocksListBox.ItemsSource = StandardBlockLibraryService.Catalog;
            if (StandardBlockLibraryService.Catalog.Count > 0)
            {
                BlocksListBox.SelectedIndex = 0;
            }
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            if (BlocksListBox.SelectedItem is StandardBlockSpec spec)
            {
                SelectedBlock = spec;
                DialogResult = true;
                Close();
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
