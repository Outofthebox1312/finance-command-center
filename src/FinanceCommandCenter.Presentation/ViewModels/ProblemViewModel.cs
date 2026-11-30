using CommunityToolkit.Mvvm.ComponentModel;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>Explains a start-up problem in plain language (never contains financial data).</summary>
public sealed class ProblemViewModel(string title, string message) : ObservableObject
{
    public string Title { get; } = title;
    public string Message { get; } = message;
}
