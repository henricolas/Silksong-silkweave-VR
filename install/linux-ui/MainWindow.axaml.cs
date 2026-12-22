using System.Diagnostics;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SilkweaveInstaller;

// Solo es la cara: el estado lo da «instalar-linux.sh status», y cada botón llama a una orden de ese script.
public partial class MainWindow : Window
{
    const string Launch = "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%";
    const string AppId = "1030300";

    static readonly bool Es = IsSpanish();
    static string T(string es, string en) => Es ? es : en;

    readonly string _script = Env("SVR_SCRIPT") ?? System.IO.Path.Combine(AppContext.BaseDirectory, "instalar-linux.sh");
    Dictionary<string, string> _state = new();
    string _game = "";
    bool _busy, _showingResult;

    public MainWindow()
    {
        InitializeComponent();
        Title = T("Instalar Silkweave VR", "Install Silkweave VR");
        Icon = MakeIcon();
        WinTitle.Text = T("Instalador", "Installer");
        Subtitle.Text = T("Realidad virtual para Hollow Knight: Silksong. Estéreo real y head tracking: el juego flota delante de ti con profundidad.",
                          "Virtual reality for Hollow Knight: Silksong. Real stereo and head tracking: the game floats in front of you with depth.");
        FolderLabel.Text = T("CARPETA DEL JUEGO", "GAME FOLDER");
        FolderBox.Watermark = T("Elige la carpeta o pega aquí su ruta", "Choose the folder or paste its path here");
        BrowseBtn.Content = T("Cambiar…", "Change…");
        PurgeText.Text = T("Al desinstalar, borrar también mis ajustes", "When uninstalling, also delete my settings");
        InstallBtn.Content = T("Instalar", "Install");
        UninstallBtn.Content = T("Desinstalar", "Uninstall");
        LogsBtn.Content = T("¿Algo falla? Juntar los registros en un archivo", "Something wrong? Pack the logs into a file");
        SteamTitle.Text = T("Último paso, en Steam (solo la primera vez)", "Last step, in Steam (first time only)");
        SteamText.Text = T("En Steam: Silksong → Propiedades → General → Opciones de lanzamiento. Pega esta línea; sin ella, el juego sale sin el mod.",
                           "In Steam: Silksong → Properties → General → Launch options. Paste this line; without it, the game starts without the mod.");
        LaunchText.Text = Launch;
        CopyBtn.Content = T("Copiar", "Copy");
        SteamBtn.Content = T("Abrir las propiedades en Steam", "Open the properties in Steam");
        Footer.Text = T("Mod no oficial de aficionados, no hecho ni aprobado por Team Cherry. Solo añade archivos a la carpeta del juego, y al desinstalar quita los suyos.",
                        "Unofficial fan mod, not made or approved by Team Cherry. It only adds files to the game folder, and uninstalling removes them.");
        EnableButtons();

        CloseBtn.Click += (_, _) => Close();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        // Se arrastra desde cualquier hueco de la ventana, pero no desde los botones ni los textos que se seleccionan.
        PointerPressed += (_, e) =>
        {
            if (!e.Handled && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.Source is not SelectableTextBlock) BeginMoveDrag(e);
        };
        InstallBtn.Click += async (_, _) => await Act("install");
        UninstallBtn.Click += async (_, _) => await Act(PurgeBox.IsChecked == true ? "purge" : "uninstall");
        LogsBtn.Click += async (_, _) => await Act("logs");
        BrowseBtn.Click += async (_, _) => await Browse();
        CopyBtn.Click += async (_, _) => await Copy();
        SteamBtn.Click += (_, _) => OpenSteam();
        FolderBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await ChooseFolder(FolderBox.Text); };
        FolderBox.LostFocus += async (_, _) => await ChooseFolder(FolderBox.Text);
        // Al volver de Steam se mira otra vez: puede que ya estén las opciones de lanzamiento o la versión de Proton.
        Activated += async (_, _) => { if (_state.Count > 0) await Refresh(); };
        Opened += async (_, _) => await Start();
    }

    async Task Start()
    {
        // Sin compositor no hay transparencia: esquinas rectas en vez de esquinas negras.
        if (ActualTransparencyLevel == WindowTransparencyLevel.None) Frame.CornerRadius = new CornerRadius(0);
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen != null) MaxHeight = Math.Max(420, screen.WorkingArea.Height / screen.Scaling - 24);
        SizeChanged += (_, e) => KeepOnScreen(e.NewSize);

        await Refresh();
        if (Env("SVR_SNAPSHOT") is { } png) await Snapshot(png);
    }

    // La ventana crece hacia abajo con la tarjeta de Steam: si se sale de la pantalla, sube.
    void KeepOnScreen(Size size)
    {
        var screen = Screens.ScreenFromWindow(this);
        if (screen == null) return;
        int bottom = Position.Y + (int)(size.Height * RenderScaling), over = bottom - screen.WorkingArea.Bottom;
        if (over > 0) Position = new PixelPoint(Position.X, Math.Max(screen.WorkingArea.Y, Position.Y - over));
    }

    // ---------------------------------------------------------------- estado

    string Get(string key) => _state.GetValueOrDefault(key, "");

    async Task Refresh()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var state = new Dictionary<string, string>();
            string error = "";
            await RunScript("status", (line, isError) =>
            {
                int i = line.IndexOf('=');
                if (isError || i < 1) error = line; else state[line[..i]] = line[(i + 1)..];
            });
            _state = state;
            if (!state.ContainsKey("version"))
            {
                Lines.Children.Clear();
                AddLine("err", T("No puedo ejecutar instalar-linux.sh. Descomprime el archivo entero y abre el instalador desde esa carpeta.",
                                 "Cannot run instalar-linux.sh. Extract the whole archive and open the installer from that folder.") + (error == "" ? "" : "\n" + error), true);
                return;
            }
            VersionText.Text = Get("version");
            if (_game == "") _game = Get("game");
            if (!FolderBox.IsFocused) FolderBox.Text = Short(_game);
            if (!_showingResult) ShowStatus();
        }
        finally { _busy = false; EnableButtons(); }
    }

    bool GameOk => Get("exe") == "1";
    bool ModInstalled => Get("mod") is "same" or "other";

    void EnableButtons()
    {
        bool ready = !_busy && Get("files") == "1";
        InstallBtn.IsEnabled = ready && GameOk && Get("bepinex") != "6";
        UninstallBtn.IsEnabled = ready && (ModInstalled || Get("settings") == "1");
        PurgeBox.IsEnabled = UninstallBtn.IsEnabled;
        LogsBtn.IsEnabled = !_busy && Get("game") != "";
        BrowseBtn.IsEnabled = !_busy;
        InstallBtn.Content = Get("mod") switch { "same" => T("Reinstalar", "Reinstall"), "other" => T("Actualizar", "Update"), _ => T("Instalar", "Install") };
        SteamCard.IsVisible = GameOk && ModInstalled && Get("launch") != "1";
    }

    void ShowStatus()
    {
        Lines.Children.Clear();
        string v = Get("version");
        if (Get("files") != "1")
        {
            AddLine("err", T("Falta la carpeta files. Descomprime el archivo entero antes de abrir el instalador.", "The files folder is missing. Extract the whole archive before opening the installer."), true);
            return;
        }
        if (Get("game") == "")
        {
            AddLine("err", _game == "" ? T("No encuentro Hollow Knight: Silksong en tus bibliotecas de Steam. Pulsa «Cambiar» y elige la carpeta del juego.",
                                           "Hollow Knight: Silksong was not found in your Steam libraries. Press \"Change\" and choose the game folder.")
                                       : T("Esa carpeta no existe.", "That folder does not exist."), true);
            return;
        }
        if (!GameOk)
        {
            if (Get("exe") != "linux")
                AddLine("err", T("Aquí no está Hollow Knight: Silksong. Elige la carpeta que tiene Hollow Knight Silksong.exe.",
                                 "Hollow Knight: Silksong is not here. Choose the folder that has Hollow Knight Silksong.exe."), true);
            else
            {
                AddLine("warn", T("El juego está en su versión de Linux, y el mod necesita la de Windows con Proton.", "The game is installed as its Linux version, and the mod needs the Windows one with Proton."), true);
                AddLine("info", T("En Steam: Silksong → Propiedades → Compatibilidad → «Forzar el uso de una herramienta de compatibilidad» → Proton. Cuando termine la descarga, vuelve a esta ventana.",
                                  "In Steam: Silksong → Properties → Compatibility → \"Force the use of a specific Steam Play compatibility tool\" → Proton. When the download ends, come back to this window."), true);
            }
            return;
        }
        AddLine("ok", T("Hollow Knight: Silksong encontrado", "Hollow Knight: Silksong found"), true);
        switch (Get("bepinex"))
        {
            case "6": AddLine("err", T("Hay BepInEx 6 y Silkweave VR necesita BepInEx 5. Quita BepInEx 6 para instalar.", "BepInEx 6 is installed, and Silkweave VR needs BepInEx 5. Remove BepInEx 6 to install."), true); break;
            case "5": AddLine("ok", T("BepInEx 5 ya está instalado: se deja como está", "BepInEx 5 is already installed: it is left as it is"), true); break;
            default: AddLine("info", T("BepInEx 5 se instalará junto con el mod", "BepInEx 5 will be installed along with the mod"), true); break;
        }
        switch (Get("mod"))
        {
            case "same": AddLine("ok", T($"Silkweave VR {v} ya está instalado", $"Silkweave VR {v} is already installed"), true); break;
            case "other": AddLine("info", T($"Hay otra versión de Silkweave VR: se cambiará por la {v}", $"Another Silkweave VR version is installed: it will be replaced by {v}"), true); break;
            default: AddLine("info", T($"Silkweave VR {v} todavía no está instalado", $"Silkweave VR {v} is not installed yet"), true); break;
        }
        if (ModInstalled && Get("launch") == "1") AddLine("ok", T("Las opciones de lanzamiento de Steam ya están puestas", "Steam's launch options are already set"), true);
        if (Get("runtime") != "") AddLine("ok", T("Runtime de OpenXR: ", "OpenXR runtime: ") + Get("runtime"), true);
        else AddLine("warn", T("No veo ningún runtime de OpenXR activo. Abre SteamVR una vez y, en Ajustes → OpenXR, elígelo. Sin él, el juego se ve en plano.",
                               "No active OpenXR runtime was found. Start SteamVR once and choose it in Settings → OpenXR. Without one, the game runs flat."), true);
        if (Get("sterallax") == "1") AddLine("warn", T("Sterallax6DOF también está instalado: los dos mods mueven la cámara. Quítalo de BepInEx/plugins.",
                                                       "Sterallax6DOF is also installed: both mods move the camera. Remove it from BepInEx/plugins."), true);
        if (Get("running") == "1") AddLine("warn", T("Silksong está abierto: ciérralo antes de instalar o desinstalar.", "Silksong is running: close it before installing or uninstalling."), true);
    }

    static readonly Dictionary<string, string> Colors = new() { ["ok"] = "#7CC47F", ["info"] = "#8E9DAD", ["warn"] = "#E2A84B", ["err"] = "#E5535C" };

    void AddLine(string kind, string text, bool plain)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 4) };
        row.Children.Add(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 6, 12, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Fill = Brush.Parse(Colors[kind]) });
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Foreground = Brush.Parse(plain || kind == "info" ? "#D8CFC4" : Colors[kind]) };
        Grid.SetColumn(label, 1);
        row.Children.Add(label);
        Lines.Children.Add(row);
    }

    // ---------------------------------------------------------------- acciones

    async Task Act(string what)
    {
        if (_busy) return;
        _busy = true;
        _showingResult = true;
        EnableButtons();
        Lines.Children.Clear();
        Cursor = new Cursor(StandardCursorType.Wait);
        try
        {
            int code = await RunScript(what, (line, isError) =>
            {
                int i = line.IndexOf('|');
                if (i > 0 && Colors.ContainsKey(line[..i])) AddLine(line[..i], line[(i + 1)..], false);
                else if (line.Trim() != "") AddLine(isError ? "err" : "info", line, false);
            });
            if (code != 0 && Lines.Children.Count == 0) AddLine("err", T("Algo falló (código ", "Something failed (code ") + code + ").", false);
        }
        finally { Cursor = null; _busy = false; }
        await Refresh();
    }

    async Task Browse()
    {
        try
        {
            var start = Directory.Exists(_game) ? await StorageProvider.TryGetFolderFromPathAsync(_game) : null;
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = T("Elige la carpeta de Hollow Knight: Silksong", "Choose the Hollow Knight: Silksong folder"),
                SuggestedStartLocation = start,
            });
            if (picked.Count > 0) await ChooseFolder(picked[0].TryGetLocalPath());
        }
        catch (Exception)
        {
            // Sin selector de archivos (escritorios mínimos, sin portal): la ruta se escribe en el cuadro.
            FolderBox.Focus();
            FolderBox.SelectAll();
        }
    }

    async Task ChooseFolder(string? path)
    {
        path = (path ?? "").Trim().Trim('"', '\'');
        if (path.StartsWith("~/")) path = Home + path[1..];
        if (path == _game) return;
        _game = path;
        _showingResult = false;
        FolderBox.Text = Short(path);
        while (_busy) await Task.Delay(30);
        await Refresh();
    }

    async Task Copy()
    {
        if (Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(Launch);
        // En X11 el texto copiado se pierde al cerrar la ventana que lo copió.
        CopyBtn.Content = T("Copiado: pégalo antes de cerrar esta ventana", "Copied: paste it before closing this window");
        await Task.Delay(4000);
        CopyBtn.Content = T("Copiar", "Copy");
    }

    void OpenSteam()
    {
        string id = Get("appid") is { Length: > 0 } a ? a : AppId;
        try { Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { "steam://gameproperties/" + id }, UseShellExecute = false })?.Dispose(); }
        catch (Exception e) { AddLine("warn", T("No pude abrir Steam: ", "Could not open Steam: ") + e.Message, true); }
    }

    async Task<int> RunScript(string command, Action<string, bool> onLine)
    {
        var info = new ProcessStartInfo(Env("SVR_BASH") ?? "bash")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add(_script);
        info.ArgumentList.Add(command);
        if (_game != "") info.ArgumentList.Add(_game);
        info.Environment["SVR_GUI"] = "1";
        info.Environment["SVR_ES"] = Es ? "1" : "0";
        try
        {
            using var process = Process.Start(info)!;
            process.StandardInput.Close();
            await Task.WhenAll(Pump(process.StandardOutput, false), Pump(process.StandardError, true));
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Exception e) { onLine(e.Message, true); return 1; }

        async Task Pump(StreamReader reader, bool isError)
        {
            while (await reader.ReadLineAsync() is { } line) onLine(line, isError);
        }
    }

    // ---------------------------------------------------------------- varios

    // La carpeta personal se enseña como «~», para que la ruta quepa.
    static readonly string Home = Env("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string Short(string path) => path.StartsWith(Home + "/") ? "~" + path[Home.Length..] : path;

    static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

    // El mismo orden que usa el sistema: LC_ALL, LC_MESSAGES, LANG.
    static bool IsSpanish() => (Env("LC_ALL") ?? Env("LC_MESSAGES") ?? Env("LANG") ?? "").StartsWith("es", StringComparison.OrdinalIgnoreCase);

    static WindowIcon MakeIcon()
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var dc = bitmap.CreateDrawingContext())
        {
            dc.DrawRectangle(Brush.Parse("#22181A"), null, new Rect(0, 0, 64, 64), 14, 14);
            dc.DrawGeometry(null, new Pen(Brush.Parse("#C93A44"), 5, lineCap: PenLineCap.Round), Geometry.Parse("M12,46 C22,8 40,58 50,18"));
            dc.DrawEllipse(Brush.Parse("#EFE7DC"), null, new Point(50, 18), 5.5, 5.5);
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        stream.Position = 0;
        return new WindowIcon(stream);
    }

    // Para revisar el diseño: guarda la ventana en un PNG (tras pulsar un botón, si SVR_CLICK lo dice) y la cierra.
    async Task Snapshot(string path)
    {
        if (Env("SVR_CLICK") is { } click) await Act(click);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(200);
        var bitmap = new RenderTargetBitmap(new PixelSize((int)(Bounds.Width * 1.5), (int)(Bounds.Height * 1.5)), new Vector(144, 144));
        bitmap.Render(this);
        bitmap.Save(path);
        Close();
    }
}
