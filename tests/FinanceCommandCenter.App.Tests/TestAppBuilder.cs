using Avalonia;
using Avalonia.Headless;

namespace FinanceCommandCenter.App.Tests;

public static class TestAppBuilder
{
    // Real Skia rendering (not the headless stub) so screenshots show what the user will see.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<FinanceCommandCenter.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();
}

/// <summary>Runs test code on the single headless Avalonia UI thread (independent of the xUnit version).</summary>
public static class Ui
{
    private static readonly Lazy<HeadlessUnitTestSession> Session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder)));

    public static Task Run(Action action) =>
        Session.Value.Dispatch(action, TestContext.Current.CancellationToken);

    public static Task Run(Func<Task> action) =>
        Session.Value.Dispatch(async () => { await action(); return true; }, TestContext.Current.CancellationToken);
}
