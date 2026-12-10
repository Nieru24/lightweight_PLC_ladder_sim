namespace LadderSim;

/// <summary>Answers "why is this coil off?" from the power of the last scan.</summary>
public static class Explain
{
    /// <summary>
    /// The cells that stop power reaching a coil: each one has power on its left but passes
    /// none on. Empty if the coil is powered, or if nothing connects it to the left rail.
    /// </summary>
    public static List<(int Row, int Col)> Blockers(Engine engine, Rung rung, int row, int col)
    {
        var found = new List<(int Row, int Col)>();
        if (engine.PowerOf(rung) is not { } power || power[row, col]) return found;

        var seen = new HashSet<(int, int)>();
        Walk(row, col);
        found.Sort();
        return found;

        // Looks left from an unpowered point: x is the right edge of column x - 1.
        void Walk(int r, int x)
        {
            if (x == 0) return;
            // Every row joined to this one by vertical links is the same point.
            int first = r, last = r;
            while (first > 0 && rung.Grid[first, x - 1].LinkUp) first--;
            while (last + 1 < Rung.Rows && rung.Grid[last + 1, x - 1].LinkUp) last++;

            for (int i = first; i <= last; i++)
            {
                if (!seen.Add((i, x))) continue;
                var type = rung.Grid[i, x - 1].Type;
                if (type == ElType.None || type.IsCoil()) continue;
                if (power[i, x - 1]) found.Add((i, x - 1));
                else Walk(i, x - 1);
            }
        }
    }

    /// <summary>What a blocking cell is waiting for, in plain words.</summary>
    public static string Need(Cell cell) => cell.Type switch
    {
        ElType.NO => $"{cell.Tag} must be on",
        ElType.NC => $"{cell.Tag} must be off",
        ElType.RisingEdge => $"{cell.Tag} must switch from off to on",
        ElType.FallingEdge => $"{cell.Tag} must switch from on to off",
        ElType.Compare => $"{cell.Tag} {cell.Op} {cell.Limit} is not true yet",
        ElType.TON or ElType.TOF or ElType.TP => $"timer {cell.Tag} has no output yet",
        ElType.CTU or ElType.CTD => $"counter {cell.Tag} has no output yet",
        _ => cell.Tag,
    };

    /// <summary>One line about a coil, or null if the cell is not an unpowered coil.</summary>
    public static string? Coil(Engine engine, Rung rung, int row, int col)
    {
        var coil = rung.Grid[row, col];
        if (!coil.Type.IsCoil() || engine.PowerOf(rung) is not { } power || power[row, col]) return null;
        var needs = Blockers(engine, rung, row, col).Select(b => Need(rung.Grid[b.Row, b.Col])).Distinct().ToList();
        return needs.Count == 0
            ? $"{coil.Tag} has no power: nothing connects it to the left rail."
            : $"{coil.Tag} has no power. Blocked here: {string.Join("; ", needs)}.";
    }
}
