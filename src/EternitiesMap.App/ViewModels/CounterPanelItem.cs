using CommunityToolkit.Mvvm.Input;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card's counters with ± buttons (side panel and zoom overlay).</summary>
public sealed record CounterPanelItem(string Name, string CounterName, int Value, IRelayCommand Plus, IRelayCommand Minus);
