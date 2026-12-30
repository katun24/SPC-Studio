namespace SpcStudio.Audio;

// A preview of a stretch of points that a window's transport drives: the range it plays, the loop point it wraps back to at its end, the next point it
// reads and whether it sounds, kept under one lock the player built on it reads its points under too.
public abstract class PointPreview
{
    public const int NoLoop = -1;

    protected readonly object PreviewLock = new();
    private int _start;
    private int _loopPoint = NoLoop;

    // Whether the preview is sounding.
    public bool IsPlaying
    {
        get
        {
            lock (PreviewLock)
            {
                return IsSounding;
            }
        }
    }

    // The point the preview has reached, or null where none is loaded.
    public int? Point
    {
        get
        {
            lock (PreviewLock)
            {
                return Points is null ? null : PlayedPosition;
            }
        }
    }

    protected short[]? Points { get; set; }
    protected int Position { get; set; }
    protected bool IsSounding { get; set; }
    protected int End { get; set; }

    // Where the preview wraps back to at its end, or no loop.
    protected int LoopPoint
    {
        get
        {
            return _loopPoint;
        }
    }

    // The point a player reports as reached, which is the next point it reads unless it says otherwise.
    protected virtual int PlayedPosition
    {
        get
        {
            return Position;
        }
    }

    // Whether the range holds any point to play.
    private bool HasRangeToPlay
    {
        get
        {
            return _start < End;
        }
    }

    // Puts a loaded preview's position back at the start of its range.
    public void SeekToStart()
    {
        WhileLoaded(() => Position = _start);
    }

    // Plays on from where the preview was paused, or from the start again where it had reached the end.
    public void Resume()
    {
        WhileLoaded(ResumeLoaded);
    }

    // Stops the preview and leaves the position where it is.
    public void Pause()
    {
        lock (PreviewLock)
        {
            IsSounding = false;
        }
    }

    // Stops the preview and unloads it, so there is no position to draw.
    public void Stop()
    {
        Pause();
        lock (PreviewLock)
        {
            Points = null;
            OnStopped();
        }
    }

    // Where audio played whole goes back to at its end: its loop point, or nowhere for audio that does not loop.
    public static int LoopPointOfWhole(bool doesLoop, int loopStartPoint)
    {
        return doesLoop ? loopStartPoint : NoLoop;
    }

    // Where audio played whole over and over goes back to at its end: its loop point, or its first point for audio that does not loop.
    public static int LoopPointOfWholeLooped(bool doesLoop, int loopStartPoint)
    {
        return doesLoop ? loopStartPoint : 0;
    }

    // Forgets what the player's reading holds from before, so the next point it reads comes in from silence.
    protected abstract void ClearReadHistory();

    // Lets go of whatever the player holds besides its points as the preview is stopped.
    protected virtual void OnStopped()
    {
    }

    // Runs a step under the lock where a preview is loaded, and does nothing where none is.
    protected void WhileLoaded(Action step)
    {
        lock (PreviewLock)
        {
            if (Points is not null)
            {
                step();
            }
        }
    }

    // Holds a range and a loop point to a count of points, a loop at or past the end being no loop.
    protected void SetRange(int pointCount, int start, int end, int loopPoint)
    {
        End = Math.Clamp(end, 0, pointCount);
        _start = Math.Clamp(start, 0, End);
        _loopPoint = loopPoint >= 0 && loopPoint < End ? loopPoint : NoLoop;
    }

    // Puts the position at the start of the range with the reading cleared, as a key-on does, and plays where there is anything to play.
    protected void StartFromRangeStart()
    {
        Position = _start;
        ClearReadHistory();
        IsSounding = HasRangeToPlay;
    }

    // Moves a position left outside the range back to its start.
    protected void KeepPositionInRange()
    {
        if (Position < _start || Position >= End)
        {
            Position = _start;
        }
    }

    // Whether the position has reached the end of a range that does not loop.
    protected bool HasEnded()
    {
        return Position >= End && _loopPoint == NoLoop;
    }

    // Plays on from the position, or from the start again where it had reached the end.
    private void ResumeLoaded()
    {
        if (Position >= End)
        {
            StartFromRangeStart();
            return;
        }

        IsSounding = HasRangeToPlay;
    }

    // Moves the position back to the loop point where it has reached the end of a range that loops, answering whether it did.
    protected bool TryWrapAtEnd()
    {
        if (Position < End || _loopPoint == NoLoop)
        {
            return false;
        }

        Position = _loopPoint;
        return true;
    }
}
