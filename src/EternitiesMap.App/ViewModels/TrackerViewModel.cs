using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.Core;
using EternitiesMap.Core.State;

namespace EternitiesMap.App.ViewModels;

/// <summary>A name in the player strip; <see cref="TakesNextTurn"/> marks a granted extra turn.</summary>
public sealed record TrackerPlayer(string Name, bool IsActive, bool TakesNextTurn, string? DisabledReason = null)
{
    public string ToolTipText => DisabledReason ?? "Right-click or long-press for more";
}

/// <summary>
/// The player strip (spec §13). Actions go through the board's runner, so their results become toasts and the
/// board refreshes; the board calls <see cref="Refresh"/> after every action (undo may replace State.Turns).
/// </summary>
public sealed partial class TrackerViewModel : ViewModelBase
{
    private readonly Game _game;
    private readonly Func<string?> _blockedByBoard;

    /// <param name="run">Runs a game action and shows its result (the board's runner).</param>
    /// <param name="blockedByBoard">A reason every turn action is disabled (an open message), or null.</param>
    public TrackerViewModel(Game game, Action<Func<ActionResult>> run, Func<string?> blockedByBoard)
    {
        _game = game;
        _blockedByBoard = blockedByBoard;
        NextTurnCommand = new RelayCommand(() => run(game.NextTurn), CanAct);
        ExtraTurnCommand = new RelayCommand<string?>(p => run(() => game.ExtraTurn(p)), _ => CanAct());
        SetActiveCommand = new RelayCommand<string>(p => run(() => game.SetActivePlayer(p ?? "")), _ => CanAct());
        RemoveCommand = new RelayCommand<string>(p => run(() => game.RemovePlayer(p ?? "")), _ => CanAct());
    }

    [ObservableProperty] private IReadOnlyList<TrackerPlayer> _players = [];

    /// <summary>Why Next turn / Extra turn / set active / remove are disabled (tooltip); null when allowed.</summary>
    [ObservableProperty] private string? _turnDisabledReason;

    public IRelayCommand NextTurnCommand { get; }

    /// <summary>Parameter: the player to take the next turn; null means the active player.</summary>
    public IRelayCommand<string?> ExtraTurnCommand { get; }

    public IRelayCommand<string> SetActiveCommand { get; }
    public IRelayCommand<string> RemoveCommand { get; }

    private bool CanAct() => TurnDisabledReason is null;

    internal void Refresh(GameState state)
    {
        var turns = state.Turns;
        var disabledReason = _blockedByBoard() ?? _game.NextTurnBlockedReason;
        Players = turns is null
            ? []
            : turns.Players.Select(p => new TrackerPlayer(p, p == turns.Active, p == turns.NextOverride, disabledReason)).ToList();
        TurnDisabledReason = disabledReason;
        NextTurnCommand.NotifyCanExecuteChanged();
        ExtraTurnCommand.NotifyCanExecuteChanged();
        SetActiveCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }
}
