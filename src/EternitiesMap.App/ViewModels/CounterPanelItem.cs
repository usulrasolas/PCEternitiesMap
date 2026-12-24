using CommunityToolkit.Mvvm.Input;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card's counters with ± buttons (side panel and zoom overlay); <see cref="DisabledReason"/> says why ± are off.</summary>
public sealed record CounterPanelItem(string Name, string CounterName, bool IsNamed, int Value, IRelayCommand Plus, IRelayCommand Minus,
    string? DisabledReason = null)
{
    /// <summary>Screen-reader names for the ± buttons, which otherwise read as a bare sign.</summary>
    public string PlusName => IsNamed ? string.Format(Strings.Counter_AddNamed, CounterName, Name) : string.Format(Strings.Counter_Add, Name);
    public string MinusName => IsNamed ? string.Format(Strings.Counter_RemoveNamed, CounterName, Name) : string.Format(Strings.Counter_Remove, Name);
}
