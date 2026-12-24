using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.Core.Randomness;

namespace EternitiesMap.App.ViewModels;

/// <summary>One editable player name in the setup list.</summary>
public sealed partial class PlayerNameViewModel(string name) : ViewModelBase
{
    [ObservableProperty]
    private string _name = name;
}

/// <summary>Per-session player list for turn tracking (not saved): none, or 2–12 different names.</summary>
public sealed partial class PlayerSetupViewModel : ViewModelBase
{
    public const int MaxPlayers = 12;
    public static string InvalidMessage => Strings.Players_Invalid;

    private readonly IRandom _random;

    public PlayerSetupViewModel(IRandom random)
    {
        _random = random;
        Names.CollectionChanged += OnNamesChanged;
    }

    public ObservableCollection<PlayerNameViewModel> Names { get; } = [];

    /// <summary>Typed into the "add player" box; blank adds "Player N".</summary>
    [ObservableProperty]
    private string _newName = "";

    /// <summary>Null when the list can start a game, otherwise <see cref="InvalidMessage"/>.</summary>
    public string? Validation
    {
        get
        {
            if (Names.Count == 0) return null;
            var trimmed = Names.Select(n => n.Name.Trim()).ToList();
            var ok = trimmed.Count is >= 2 and <= MaxPlayers
                     && trimmed.All(n => n.Length > 0)
                     && trimmed.Distinct(StringComparer.OrdinalIgnoreCase).Count() == trimmed.Count;
            return ok ? null : InvalidMessage;
        }
    }

    /// <summary>Trimmed names in turn order, or null for no turn tracking. Only meaningful when <see cref="Validation"/> is null.</summary>
    public IReadOnlyList<string>? ForGame() => Names.Count == 0 ? null : Names.Select(n => n.Name.Trim()).ToList();

    private bool CanAdd() => Names.Count < MaxPlayers;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        if (!CanAdd()) return;
        var name = NewName.Trim();
        if (name.Length == 0)
        {
            var n = Names.Count + 1;
            while (Names.Any(p => string.Equals(p.Name.Trim(), string.Format(Strings.Players_DefaultName, n), StringComparison.OrdinalIgnoreCase))) n++;
            name = string.Format(Strings.Players_DefaultName, n);
        }
        Names.Add(new PlayerNameViewModel(name));
        NewName = "";
    }

    [RelayCommand]
    private void Remove(PlayerNameViewModel? player)
    {
        if (player is not null) Names.Remove(player);
    }

    [RelayCommand]
    private void MoveUp(PlayerNameViewModel? player) => Move(player, -1);

    [RelayCommand]
    private void MoveDown(PlayerNameViewModel? player) => Move(player, +1);

    /// <summary>Rotates the list so a random player goes first; the seating order stays the same.</summary>
    [RelayCommand]
    private void RandomFirst()
    {
        if (Names.Count < 2) return;
        var k = _random.NextInt(Names.Count);
        for (var i = 0; i < k; i++) Names.Move(0, Names.Count - 1);
    }

    private void Move(PlayerNameViewModel? player, int delta)
    {
        if (player is null) return;
        var from = Names.IndexOf(player);
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Names.Count) return;
        Names.Move(from, to);
    }

    private void OnNamesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var p in e.OldItems?.OfType<PlayerNameViewModel>() ?? []) p.PropertyChanged -= OnNameChanged;
        foreach (var p in e.NewItems?.OfType<PlayerNameViewModel>() ?? []) p.PropertyChanged += OnNameChanged;
        AddCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Validation));
    }

    private void OnNameChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(Validation));
}
