using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Input;

namespace AutoguiderAssistant {

    [Export(typeof(ResourceDictionary))]
    public partial class Options : ResourceDictionary {

        public Options() {
            InitializeComponent();
        }

        // Clicking the MetaGuide.exe location box opens a file window at the most likely folder
        private void MetaGuideBox_Click(object sender, MouseButtonEventArgs e) {
            if ((sender as FrameworkElement)?.DataContext is AutoguiderAssistantPlugin plugin) {
                plugin.BrowseForMetaGuide();
            }
        }
    }
}
