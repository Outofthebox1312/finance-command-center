using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Core.Storage;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>
/// First-run setup (D3/D21): choose a password of 12+ characters, repeat it, and type the
/// confirmation phrase to acknowledge that a forgotten password means the data is lost forever.
/// </summary>
public sealed partial class SetupViewModel(IVault vault, Action<IUnlockedSession> onCreated) : ObservableObject
{
    public string Warning { get; } =
        "There is NO recovery option. Your password is the only way to open your financial data. " +
        "If you forget it, the data is permanently lost and nobody (including the developer) can recover it. " +
        "Write it down and keep it somewhere safe.";

    public string ConfirmationInstruction { get; } =
        $"To confirm you understand, type {PasswordPolicy.RequiredConfirmationPhrase} below.";

    public string RequiredPhrase => PasswordPolicy.RequiredConfirmationPhrase;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordProblem), nameof(PasswordHint), nameof(MismatchMessage))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string _password = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MismatchMessage))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string _confirmPassword = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string _confirmationText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    public string? PasswordProblem => Password.Length == 0 ? null : PasswordPolicy.Check(Password).Problem;

    public string? PasswordHint => PasswordPolicy.Check(Password).Hint;

    public string? MismatchMessage =>
        ConfirmPassword.Length > 0 && !string.Equals(Password, ConfirmPassword, StringComparison.Ordinal)
            ? "The two passwords are not the same."
            : null;

    private bool CanCreate() =>
        !IsBusy
        && PasswordPolicy.Check(Password).IsAcceptable
        && string.Equals(Password, ConfirmPassword, StringComparison.Ordinal)
        && PasswordPolicy.IsConfirmationPhraseCorrect(ConfirmationText);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var session = await vault.CreateAsync(Password);
            Password = ConfirmPassword = "";
            onCreated(session);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Messages here never contain financial data.
            ErrorMessage = "Setup failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
