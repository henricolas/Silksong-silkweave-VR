using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace SilkweaveInstaller;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

internal static class Program
{
    // Si la ventana no se puede abrir, sale con un error e instalar-linux.sh pasa al menú de texto.
    [STAThread]
    public static int Main(string[] args)
    {
        try { return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
        catch (Exception e)
        {
            Console.Error.WriteLine("Silkweave VR: " + e.Message);
            return 1;
        }
    }

    // Dibujo por software: la ventana es sencilla y así no depende del driver gráfico.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new X11PlatformOptions { RenderingMode = new[] { X11RenderingMode.Software }, WmClass = "silkweave-vr-installer" })
        .WithInterFont();
}
