using CommunityToolkit.Mvvm.Input;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card's counters with ± buttons (side panel and zoom overlay); <see cref="DisabledReason"/> says why ± are off.</summary>
public sealed record CounterPanelItem(string Name, string CounterName, int Value, IRelayCommand Plus, IRelayCommand Minus,
    string? DisabledReason = null)
{
    /// <summary>Screen-reader names for the ± buttons, which otherwise read as a bare sign.</summary>
    public string PlusName => string.IsNullOrEmpty(SingularCounter) ? $"Add a counter to {Name}" : $"Add a {SingularCounter} counter to {Name}";
    public string MinusName => string.IsNullOrEmpty(SingularCounter) ? $"Remove a counter from {Name}" : $"Remove a {SingularCounter} counter from {Name}";
    private string SingularCounter => CounterName == "counters" ? "" : CounterName;
}
