using System.Text;
using System.Windows;

namespace freakBurguer;

public partial class App : Application
{
    public App()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }
}
