using CommunityToolkit.Mvvm.ComponentModel;

namespace EternitiesMap.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    /// <summary>The screen currently shown (start menu or board); a placeholder until those exist.</summary>
    [ObservableProperty]
    private ViewModelBase _current = new PlaceholderViewModel("Eternities Map");
}

/// <summary>Temporary screen shown until the start menu and board view-models exist.</summary>
public sealed class PlaceholderViewModel(string text) : ViewModelBase
{
    public string Text { get; } = text;
}
