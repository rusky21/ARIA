using System.Windows;
using System.IO;

namespace Aria.Additive.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var smoke = e.Args.Length == 2 && e.Args[0] == "--smoke-test" ? Path.GetFullPath(e.Args[1]) : null;
        if (smoke is not null) { Directory.CreateDirectory(Path.GetDirectoryName(smoke)!); File.WriteAllText(smoke + ".stage", "app-start"); }
        var window = new MainWindow(smoke, e.Args.Length == 1 && e.Args[0] == "--demo");
        MainWindow = window;
        window.Show();
    }
}
