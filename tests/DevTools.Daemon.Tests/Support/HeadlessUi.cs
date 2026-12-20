using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DevTools.Daemon.Tests.Support;

public sealed class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

internal static class HeadlessUi
{
    private static readonly Lazy<HeadlessUnitTestSession> Session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp), AvaloniaTestIsolationLevel.PerAssembly));

    public static void Run(Action body) => Session.Value.Dispatch(body, CancellationToken.None).GetAwaiter().GetResult();

    public static void Run(Func<Task> body) =>
        Session.Value.Dispatch(async () =>
        {
            await body();
            return 0;
        }, CancellationToken.None).GetAwaiter().GetResult();

    public static void Flush() => Dispatcher.UIThread.RunJobs();

    public static T Find<T>(Visual root, string automationId) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == automationId)
        ?? throw new AssertFailedException($"No {typeof(T).Name} with AutomationId '{automationId}'.");

    public static void Invoke(Control control) =>
        Provider<IInvokeProvider>(control).Invoke();

    public static void Toggle(Control control) =>
        Provider<IToggleProvider>(control).Toggle();

    public static T Provider<T>(Control control) where T : class =>
        ControlAutomationPeer.CreatePeerForElement(control).GetProvider<T>()
        ?? throw new AssertFailedException($"{control.GetType().Name} has no {typeof(T).Name}.");
}
