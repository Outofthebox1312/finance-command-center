using System.IO;
using System.Windows;
using System.Windows.Controls;
using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Data;
using FinanceCommandCenter.Presentation.ViewModels;
using FinanceCommandCenter.Tests.Shared;

namespace FinanceCommandCenter.App.Tests;

/// <summary>Windows-only checks of the WPF app. They run in the GitHub Actions Windows build.</summary>
public class AppTests
{
    [Fact]
    public void Wpf_app_assembly_does_not_reference_networking_assemblies()
    {
        var assemblies = NetworkReferenceInspector.AssembliesToCheck(AppContext.BaseDirectory);
        Assert.Contains(assemblies, p => Path.GetFileName(p) == "FinanceCommandCenter.dll");
        var violations = assemblies
            .SelectMany(a => NetworkReferenceInspector.FindForbiddenReferences(a).Select(r => $"{Path.GetFileName(a)} -> {r}"))
            .ToList();
        Assert.Empty(violations);
    }

    [Fact]
    public void All_screens_load_and_lay_out_without_errors()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var dataDir = Path.Combine(Path.GetTempPath(), "pfcc-app-tests", Guid.NewGuid().ToString("N"));
            try
            {
                var app = new FinanceCommandCenter.App.App();
                app.InitializeComponent(); // loads App.xaml styles and view templates

                var vault = new LocalVault(dataDir, new KdfParameters(KdfParameters.Argon2id, 1024, 1, 1));
                using var main = new MainViewModel(vault);
                var window = new MainWindow { DataContext = main };
                Layout(window);
                Assert.IsType<SetupViewModel>(main.CurrentPage);

                var setup = (SetupViewModel)main.CurrentPage!;
                setup.Password = setup.ConfirmPassword = "synthetic test passphrase";
                setup.ConfirmationText = PasswordPolicy.RequiredConfirmationPhrase;
                setup.CreateCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                var shell = Assert.IsType<ShellViewModel>(main.CurrentPage);
                Layout(window);

                foreach (var section in shell.Sections)
                {
                    shell.SelectedSection = section;
                    Layout(window);
                }

                shell.LockCommand.Execute(null);
                Assert.IsType<UnlockViewModel>(main.CurrentPage);
                Layout(window);

                window.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                try { Directory.Delete(dataDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Xunit.Sdk.XunitException("UI failed to load: " + failure);
    }

    private static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(1200, 780));
        element.Arrange(new Rect(0, 0, 1200, 780));
        element.UpdateLayout();
    }
}
