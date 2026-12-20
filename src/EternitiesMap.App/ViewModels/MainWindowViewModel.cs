using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.App.Services;
using EternitiesMap.Core;

namespace EternitiesMap.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    public const string GameStartedPlaceholder = "Game started — board coming in Task 6";

    /// <summary>The screen currently shown (start menu or board).</summary>
    [ObservableProperty]
    private ViewModelBase _current = new PlaceholderViewModel("Eternities Map");

    /// <summary>Switches to the game screen. Until the board view-model exists this shows a placeholder.</summary>
    public void ShowGame(Game game, AppServices services) => Current = new PlaceholderViewModel(GameStartedPlaceholder);
}

/// <summary>Temporary screen shown until the board view-model exists.</summary>
public sealed class PlaceholderViewModel(string text) : ViewModelBase
{
    public string Text { get; } = text;
}
