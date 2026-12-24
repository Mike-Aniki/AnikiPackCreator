using Velopack;

namespace AnikiVisualPackCreator;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        var application = new App();
        application.InitializeComponent();
        application.Run();
    }
}
