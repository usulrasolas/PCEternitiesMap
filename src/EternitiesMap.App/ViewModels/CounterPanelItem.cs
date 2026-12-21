using CommunityToolkit.Mvvm.Input;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card's counters with ± buttons (side panel and zoom overlay); <see cref="DisabledReason"/> says why ± are off.</summary>
public sealed record CounterPanelItem(string Name, string CounterName, int Value, IRelayCommand Plus, IRelayCommand Minus,
    string? DisabledReason = null);
