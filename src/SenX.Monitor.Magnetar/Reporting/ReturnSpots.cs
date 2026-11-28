#nullable enable
using System.Collections.Generic;
using System.Runtime.InteropServices;
using VRageMath;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>
/// Where each admin was before their first --takeme, by identity, so --takeme=done can bring them back. A spot belongs
/// to the character that stood there and to the cluster list it was taken from, so it's dropped when the admin respawns,
/// dies, disconnects, or runs a new list. Game thread only.
/// </summary>
internal sealed class ReturnSpots
{
    private readonly Dictionary<long, Spot> _spots = new();

    // Reused, so tidying up allocates nothing once it has grown.
    private readonly List<long> _gone = new();

    [StructLayout(LayoutKind.Auto)]
    private readonly struct Spot
    {
        public Spot(Vector3D position, long characterId, ulong steamId, ulong caller)
        {
            Position = position;
            CharacterId = characterId;
            SteamId = steamId;
            Caller = caller;
        }

        public Vector3D Position { get; }

        public long CharacterId { get; }

        public ulong SteamId { get; }

        public ulong Caller { get; }
    }

    public int Count => _spots.Count;

    /// <summary>
    /// Keeps where <paramref name="identity"/>'s character stands, unless a spot for that same character is already kept,
    /// because only the first --takeme says where they came from.
    /// </summary>
    public void Remember(long identity, ulong caller, ulong steamId, long characterId, Vector3D position)
    {
        if (_spots.TryGetValue(identity, out Spot kept) && kept.CharacterId == characterId && kept.Caller == caller)
            return;

        _spots[identity] = new Spot(position, characterId, steamId, caller);
    }

    /// <summary>The spot kept for this identity's current character. A spot kept for an earlier character is dropped.</summary>
    public bool TryGet(long identity, long characterId, out Vector3D position)
    {
        position = default;

        if (!_spots.TryGetValue(identity, out Spot kept))
            return false;

        if (kept.CharacterId != characterId)
        {
            _spots.Remove(identity);
            return false;
        }

        position = kept.Position;
        return true;
    }

    public void Remove(long identity) => _spots.Remove(identity);

    /// <summary>The cluster list <paramref name="caller"/>'s spots came from has been replaced, so they go with it.</summary>
    public void ForgetCaller(ulong caller)
    {
        foreach (KeyValuePair<long, Spot> pair in _spots)
        {
            if (pair.Value.Caller == caller)
                _gone.Add(pair.Key);
        }

        RemoveGone();
    }

    /// <summary>
    /// Drops every spot whose admin is offline or no longer has the character it was kept for. <paramref name="livingCharacterOf"/>
    /// gives the id of a Steam id's living character, or zero when they're offline, dead or have none.
    /// </summary>
    public void Tidy(System.Func<ulong, long> livingCharacterOf)
    {
        foreach (KeyValuePair<long, Spot> pair in _spots)
        {
            if (livingCharacterOf(pair.Value.SteamId) != pair.Value.CharacterId)
                _gone.Add(pair.Key);
        }

        RemoveGone();
    }

    private void RemoveGone()
    {
        foreach (long identity in _gone)
            _spots.Remove(identity);

        _gone.Clear();
    }
}
