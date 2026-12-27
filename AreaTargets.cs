using System.Numerics;
using Lumina.Excel.Sheets;

namespace FCCommands;

internal static class AreaTargets
{
    internal static uint QuestRow(ushort id) => 0x10000u + id;

    // Area levels describe the search circle, not the thing to interact with.
    // Only trust an object owned by this quest or named in the current step.
    internal static bool Matches(Quest quest, byte sequence, uint id, uint owner,
        Vector3 position, Vector3 center, float radius)
    {
        if (id == 0 || radius <= 0 || !float.IsFinite(radius)) return false;
        var offset = new Vector2(position.X-center.X,position.Z-center.Z);
        if (!(offset.LengthSquared() <= radius*radius)) return false;
        bool listed = false;
        foreach (var actor in quest.QuestListenerParams)
        {
            if (actor.Listener != id) continue;
            listed = true;
            if (actor.ActorSpawnSeq == sequence) return true;
            if (actor.ActorSpawnSeq < sequence && sequence < actor.ActorDespawnSeq) return true;
        }
        return !listed && owner == quest.RowId;
    }
}
