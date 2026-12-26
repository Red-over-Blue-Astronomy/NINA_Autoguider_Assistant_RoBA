using System.ComponentModel.Composition;
using System.Windows;

namespace AutoguiderAssistant {

    [Export(typeof(ResourceDictionary))]
    public partial class Options : ResourceDictionary {

        public Options() {
            InitializeComponent();
        }
    }
}
