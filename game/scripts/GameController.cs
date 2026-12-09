using Crossing.Core;
using Godot;
using CoreEngine = Crossing.Core.Engine;

namespace Game;

/// <summary>
/// Owns the current game state. Turns input into commands for the rules core nad plays the
/// evens it returns, in order, one at a time. It never changes the state itself and decides
/// no rule: what is legal comes from <c>Engine.Apply</c> and <c>Queries</c>.
/// </summary>
public partial class GameController : Node3D
{
    private readonly Queue<GameEvent> _events = new();

    private GameState _state = DemoLevel.CreateState();
    private bool _playing;

    private BoardView _board = null!;
    private UnitView _hero = null!;
    private IsoCamera _camera = null!;
    private DecisionPanel _panel = null!;

    public override void _Ready()
    {
        _board = GetNode<BoardView>("BoardView");
        _hero = GetNode<UnitView>("UnitView");
        _camera = GetNode<IsoCamera>("IsoCamera");
        _panel = GetNode<DecisionPanel>("UI/DecisionPanel");

        _board.Build(_state.Map);
        _camera.Frame(_state.Map.Width, _state.Map.Height);
        _hero.Place(_state.FindUnit(DemoLevel.Hero)!.Pos);
        _hero.MoveFinished += PlayNext;
        _panel.OptionChosen += Answer;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton click && click.IsActionPressed("select"))
        {
            WalkTo(click.Position);
        }
    }

    /// <summary>
    /// True while input must be ignored: events are still playing or decision is pending.
    /// </summary>
    private bool Busy => _playing || _events.Count > 0 || _state.Pending is not null;

    private void WalkTo(Vector2 screen)
    {
        if (Busy)
        {
            return;
        }

        var target = GridCoords.Pick(_camera, screen);
        if (target is null)
        {
            return;
        }

        var path = Queries.FindPath(_state, DemoLevel.Hero, target.Value);
        if (path is null)
        {
            return;
        }

        foreach (var unused in path.Value.Where(dir =>
                     !Submit(new MoveCommand(DemoLevel.Hero, dir)) || _state.Pending is not null))
        {
            break;
        }

        PlayNext();
    }

    private void Answer(int optionIndex)
    {
        if (_playing || _events.Count > 0 || _state.Pending is not { } pending)
        {
            return;
        }

        if (Submit(new AnswerDecisionCommand(pending.Id, optionIndex)))
        {
            PlayNext();
        }
    }

    /// <summary>
    /// Applies a command. If the core accepts it, adopts the new state and queues its events.
    /// </summary>
    private bool Submit(Command command)
    {
        var result = CoreEngine.Apply(_state, command);
        if (!result.Ok)
        {
            return false;
        }

        _state = result.State;
        foreach (var e in result.Events)
        {
            _events.Enqueue(e);
        }

        return true;
    }

    private void PlayNext()
    {
        _playing = true;
        while (_events.Count > 0)
        {
            if (Play(_events.Dequeue()))
            {
                return;
            }
        }

        _playing = false;
    }

    /// <summary>
    /// Shows one event. Returns true if it started an animation that must end before the next event.
    /// </summary>
    private bool Play(GameEvent e)
    {
        switch (e)
        {
            case UnitMoved moved:
                _hero.MoveTo(moved.To);
                return true;
            case DecisionRequested requested:
                _panel.Open(requested.Decision);
                return false;
            case DecisionResolved:
                _panel.Close();
                return false;
            case TileChanged changed:
                _board.SetTile(changed.Pos, changed.Tile);
                return false;
            default:
                return false;
        }
    }
}