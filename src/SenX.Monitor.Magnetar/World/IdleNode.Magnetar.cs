#nullable enable
using SenX.Monitor.Core;

namespace SenX.Monitor.Magnetar.World;

/// <summary>
/// Tells the frame engine when this cluster node has nothing to run, once a second and off the frame hook. The cluster's
/// word alone isn't enough: if it stopped listing what a node runs, real lag would be taken for rest. So the census has to
/// have found nothing of the node's own too, and not long ago.
/// </summary>
internal sealed class IdleNode(ICensusOwner owner)
{
    // A pass that was already under way can count what has just gone, so once isn't always enough. Past this, what the
    // cluster says and what's here don't agree, and what's here wins.
    private const int MostRecounts = 5;

    // A pass that couldn't ask says nothing either way, and the one before still holds. A census that has stopped doesn't.
    private const long CountHoldsSeconds = 120L;

    private long _next;
    private long _read = -1L;
    private long _countedAt;
    private bool _nothingHere;
    private int _recounts;

    public void Check(long now)
    {
        if (now < _next)
            return;

        _next = now + Clock.Frequency;
        ReadCensus(now);

        if (!owner.RunsNothing())
        {
            _recounts = 0;
            FrameEngine.Idle = false;
            return;
        }

        FrameEngine.Idle = _nothingHere && now - _countedAt < CountHoldsSeconds * Clock.Frequency;

        if (FrameEngine.Idle)
        {
            _recounts = 0;
        }
        else if (_recounts < MostRecounts)
        {
            // The last pass can be from when the node still ran something, and the next can be 30 seconds away.
            _recounts++;
            Census.MakeDue();
        }
    }

    private void ReadCensus(long now)
    {
        long newest = Census.Rows.Head - 1L;
        CensusRecord row = default;

        if (newest < 0L || newest == _read || !Census.Rows.TryCopy(newest, out row))
            return;

        _read = newest;

        if (row.Ownership != (uint)CensusOwnership.Known)
            return;

        // When the cluster couldn't say who is elsewhere, players on other nodes are counted here, so they say nothing.
        _nothingHere = row.Grids == 0U && (row.OnlinePlayers == 0U || row.PlayersElsewhere == Census.PlayersUnknown);
        _countedAt = now;
    }
}
