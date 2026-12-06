using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using PStudio.Composition;
using PStudio.Interfaces;
using PStudio.Presentation;
using PStudio.Services;
using PStudio.ViewModels;
using PStudio.Views;

namespace PStudio.Headless.Tests;

/// <summary>
/// The real application (theme and resources), rendered by Skia without a display.
/// </summary>
public static class HeadlessTestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}

/// <summary>
/// Runs a scenario on the UI thread of a shared headless session, with the production services and a shown editor window.
/// </summary>
internal static class Scenario
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Scenario).Assembly);

    public static async Task Run(Func<Editor, Task> scenario)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        // The bridge through the thread pool keeps the next test from running inside the dispatcher
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Session.Dispatch<bool>(
            async () =>
            {
                using var editor = new Editor();
                await scenario(editor);
                return true;
            },
            timeout.Token).ContinueWith(
                task =>
                {
                    if (task.Exception is { } error)
                    {
                        completion.TrySetException(error.InnerExceptions);
                    }
                    else if (task.IsCanceled)
                    {
                        completion.TrySetCanceled();
                    }
                    else
                    {
                        completion.TrySetResult();
                    }
                },
                TaskScheduler.Default);

        await completion.Task.WaitAsync(timeout.Token);
    }

    public static Task DisposeAsync() => Session.DisposeAsync().AsTask();
}

[TestClass]
public sealed class ScenarioLifecycle
{
    [AssemblyCleanup]
    public static Task Cleanup() => Scenario.DisposeAsync();
}

/// <summary>
/// An editor window with its own service container and temporary directory.
/// </summary>
internal sealed class Editor : IDisposable
{
    private readonly ServiceProvider services;

    public Editor()
    {
        Directory = Path.Combine(Path.GetTempPath(), "pstudio-headless-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);

        var collection = new ServiceCollection();
        collection.AddPresentation();
        collection.AddServices();
        collection.AddViewModels();
        // The chosen forms and the settings are kept in the temporary directory, not in the user's ones
        collection.AddSingleton<IFormMemory>(new FormMemory(Path.Combine(Directory, "forms.prmt")));
        collection.AddSingleton<ISettingsStore>(new SettingsStore(Path.Combine(Directory, "settings.prmt")));
        services = collection.BuildServiceProvider();

        ViewModel = services.GetRequiredService<MainWindowViewModel>();
        Window = new MainWindow { DataContext = ViewModel, Width = 1100, Height = 720 };
        services.GetRequiredService<IWindowContext>().MainWindow = Window;
        Window.Show();
        Window.Activate();
        Pump();
    }

    public string Directory { get; }

    public MainWindowViewModel ViewModel { get; }

    public MainWindow Window { get; }

    /// <summary>Runs the pending UI work (layout, bindings, rendering).</summary>
    public static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Types a text as a keyboard does, key by key: the key goes down (with its symbol), its text is typed only if the
    /// key was not handled (a handled key types nothing on a real platform), and the key goes up. KeyTextInput alone
    /// would type even where a real keyboard can not.
    /// </summary>
    public void Type(string text)
    {
        bool handled = false;
        EventHandler<Avalonia.Input.KeyEventArgs> watch = (_, e) => handled = e.Handled;
        Window.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, watch, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);

        try
        {
            foreach (char c in text)
            {
                Avalonia.Input.Key key = KeyOf(c);
                string symbol = c.ToString();
                handled = false;
                Window.KeyPress(key, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, symbol);

                if (!handled)
                {
                    Window.KeyTextInput(symbol);
                }

                Window.KeyRelease(key, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, symbol);
                Pump();
            }
        }
        finally
        {
            Window.RemoveHandler(Avalonia.Input.InputElement.KeyDownEvent, watch);
        }
    }

    private static Avalonia.Input.Key KeyOf(char c) => char.ToUpperInvariant(c) switch
    {
        >= 'A' and <= 'Z' and var letter => Avalonia.Input.Key.A + (letter - 'A'),
        >= '0' and <= '9' => Avalonia.Input.Key.D0 + (c - '0'),
        ' ' => Avalonia.Input.Key.Space,
        '-' => Avalonia.Input.Key.OemMinus,
        '+' => Avalonia.Input.Key.OemPlus,
        '.' => Avalonia.Input.Key.OemPeriod,
        ',' => Avalonia.Input.Key.OemComma,
        '*' => Avalonia.Input.Key.Multiply,
        _ => Avalonia.Input.Key.None,
    };

    /// <summary>Shows the tab of the raw tree (a serializable tree, a new one too, is opened in the serializer view).</summary>
    public void ShowRawView()
    {
        ViewModel.SelectedViewIndex = MainWindowViewModel.RawView;
        Pump();
    }

    /// <summary>The raw tree (the serializer view has a tree view too).</summary>
    public TreeView Tree => Window.FindControl<TreeView>("Tree")!;

    /// <summary>The items of the raw tree.</summary>
    public IEnumerable<TreeViewItem> TreeItems => Tree.GetVisualDescendants().OfType<TreeViewItem>();

    /// <summary>The panel of the serializer view (its buttons and its tree).</summary>
    public DockPanel SerializerPanel() => Window.FindControl<DockPanel>("SerializerPanel")!;

    /// <summary>The serializer view.</summary>
    public TreeView SerializerTree => Window.FindControl<TreeView>("SerializerTree")!;

    public IEnumerable<T> Find<T>()
        where T : Visual
    {
        return Window.GetVisualDescendants().OfType<T>();
    }

    /// <summary>Saves a picture of the window, if PSTUDIO_SCREENSHOTS names a directory.</summary>
    public void Screenshot(string name)
    {
        if (Environment.GetEnvironmentVariable("PSTUDIO_SCREENSHOTS") is { Length: > 0 } directory)
        {
            Pump();
            using var frame = Window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(directory, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    public void Dispose()
    {
        // The windows stay open: the scenarios leave unsaved changes behind, and closing would ask about them
        services.Dispose();
        System.IO.Directory.Delete(Directory, recursive: true);
    }
}
