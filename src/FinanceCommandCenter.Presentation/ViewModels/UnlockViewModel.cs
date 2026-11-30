using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Core.Storage;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>Asks for the password and opens the encrypted database.</summary>
public sealed partial class UnlockViewModel(IVault vault, Action<IUnlockedSession> onUnlocked) : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    private string _password = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private int _failedAttempts;

    /// <summary>Raised after a failed attempt so the view can clear and refocus the password box.</summary>
    public event EventHandler? PasswordRejected;

    private bool CanUnlock() => !IsBusy && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task UnlockAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var session = await vault.UnlockAsync(Password);
            Password = "";
            FailedAttempts = 0;
            onUnlocked(session);
        }
        catch (IncorrectPasswordException)
        {
            FailedAttempts++;
            Password = "";
            ErrorMessage = "Incorrect password. Please try again.";
            PasswordRejected?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or NotSupportedException)
        {
            Password = "";
            ErrorMessage = "The data could not be opened: " + ex.Message;
            PasswordRejected?.Invoke(this, EventArgs.Empty);
        }
        catch (WrongDatabaseKeyException)
        {
            Password = "";
            ErrorMessage = "The key file does not belong to this database (or the database is damaged).";
            PasswordRejected?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
