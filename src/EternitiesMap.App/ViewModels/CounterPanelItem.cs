using CommunityToolkit.Mvvm.Input;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card's counters with ± buttons (side panel and zoom overlay); <see cref="DisabledReason"/> says why ± are off.</summary>
public sealed record CounterPanelItem(string Name, string CounterName, bool IsNamed, int Value, IRelayCommand Plus, IRelayCommand Minus,
    string? DisabledReason = null)
{
    /// <summary>Screen-reader names for the ± buttons, which otherwise read as a bare sign.</summary>
    public string PlusName => IsNamed ? $"Add a {CounterName} counter to {Name}" : $"Add a counter to {Name}";
    public string MinusName => IsNamed ? $"Remove a {CounterName} counter from {Name}" : $"Remove a counter from {Name}";
}
