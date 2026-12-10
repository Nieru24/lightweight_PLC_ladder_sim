namespace LadderSim;

/// <summary>Editing rules for the grid. No UI code.</summary>
public static class RungEditor
{
    public static bool CanPlace(Rung rung, int r, int c, ElType type)
    {
        // Try it on a copy, so the rules live in one place.
        return Place(Copy(rung), r, c, new Cell { Type = type });
    }

    /// <summary>Puts an element or wire at (r, c). Returns false if it is not allowed there.</summary>
    public static bool Place(Rung rung, int r, int c, Cell element)
    {
        if (!Inside(r, c) || element.Type == ElType.None || IsReserved(rung, r, c)) return false;
        var g = rung.Grid;
        for (int x = 0; x < c; x++)
            if (g[r, x].Type == ElType.Coil) return false; // nothing goes after a coil

        var target = g[r, c];
        if (element.Type == ElType.Wire && target.IsElement) return false;

        bool newRow = r > 0 && Enumerable.Range(0, Rung.Cols).All(x => g[r, x].IsEmpty);
        int counterColumn = r > 0 ? CounterColumn(rung, r - 1) : -1;

        if (element.Type == ElType.Coil)
        {
            for (int x = c + 1; x < Rung.Cols; x++)
                if (g[r, x].IsElement || g[r, x].LinkUp || IsReserved(rung, r, x)) return false;
        }

        if (element.Type == ElType.CTU)
        {
            if (r + 1 >= Rung.Rows || g[r + 1, c].IsElement || g[r + 1, c].LinkUp) return false;
        }

        if (target.IsElement && !ShiftRight(rung, r, c)) return false;

        var placed = element.Clone();
        placed.LinkUp = g[r, c].LinkUp; // links belong to the position, not the element
        g[r, c] = placed;

        if (placed.Type == ElType.Coil)
            for (int x = c + 1; x < Rung.Cols; x++) g[r, x] = new Cell();
        if (placed.Type == ElType.CTU)
            g[r + 1, c] = new Cell();

        if (newRow && counterColumn > c)
        {
            // This row feeds a counter's R input: wire it across to the block.
            if (placed.Type != ElType.Coil)
                for (int x = c + 1; x < counterColumn; x++) g[r, x] = new Cell { Type = ElType.Wire };
        }
        else if (newRow && g[r - 1, c].Type != ElType.None)
        {
            // Dropped below an element: make it a parallel branch.
            if (placed.Type != ElType.Coil) g[r, c].LinkUp = true;
            if (c > 0) g[r, c - 1].LinkUp = true;
        }
        return true;
    }

    /// <summary>Adds or removes the vertical link at the right edge of (r, c).</summary>
    public static bool ToggleLink(Rung rung, int r, int c)
    {
        if (!Inside(r, c) || r == 0 || IsReserved(rung, r, c) || rung.Grid[r, c].Type == ElType.Coil) return false;
        rung.Grid[r, c].LinkUp = !rung.Grid[r, c].LinkUp;
        return true;
    }

    /// <summary>First press turns an element into a wire, the next removes the wire, then the link.</summary>
    public static bool Delete(Rung rung, int r, int c)
    {
        if (!Inside(r, c)) return false;
        var cell = rung.Grid[r, c];
        if (cell.IsElement)
            rung.Grid[r, c] = new Cell { Type = ElType.Wire, LinkUp = cell.LinkUp };
        else if (cell.Type == ElType.Wire)
            cell.Type = ElType.None;
        else if (cell.LinkUp)
            cell.LinkUp = false;
        else
            return false;
        return true;
    }

    /// <summary>Moves (or copies) an element. Leaves both rungs unchanged if the target is not allowed.</summary>
    public static bool Move(Rung from, int r, int c, Rung to, int r2, int c2, Cell element, bool copy)
    {
        if (!Inside(r, c) || !Inside(r2, c2)) return false;
        if (from == to && r == r2 && c == c2) return false;
        var original = from.Grid[r, c];
        if (!copy) from.Grid[r, c] = new Cell { Type = ElType.Wire, LinkUp = original.LinkUp };
        if (Place(to, r2, c2, element)) return true;
        from.Grid[r, c] = original;
        return false;
    }

    /// <summary>The cell under a counter belongs to the counter block.</summary>
    public static bool IsReserved(Rung rung, int r, int c) => r > 0 && rung.Grid[r - 1, c].Type == ElType.CTU;

    public static string NextInstanceName(Project project, string prefix)
    {
        var used = project.Rungs.SelectMany(x => x.Grid.Cast<Cell>()).Select(x => x.Tag).ToHashSet();
        int n = 1;
        while (used.Contains(prefix + n)) n++;
        return prefix + n;
    }

    private static bool Inside(int r, int c) => r >= 0 && r < Rung.Rows && c >= 0 && c < Rung.Cols;

    private static int CounterColumn(Rung rung, int r)
    {
        for (int c = 0; c < Rung.Cols; c++)
            if (rung.Grid[r, c].Type == ElType.CTU) return c;
        return -1;
    }

    /// <summary>Makes room at (r, c) by pushing elements right into the next wire or empty cell.</summary>
    private static bool ShiftRight(Rung rung, int r, int c)
    {
        var g = rung.Grid;
        int free = c;
        while (free < Rung.Cols && g[r, free].IsElement) free++;
        if (free >= Rung.Cols || IsReserved(rung, r, free)) return false;
        for (int x = c; x <= free; x++)
        {
            // Moving past a branch point or a counter would break the wiring.
            if (g[r, x].Type == ElType.CTU || IsReserved(rung, r, x)) return false;
            if (x < free && (g[r, x].LinkUp || (r + 1 < Rung.Rows && g[r + 1, x].LinkUp))) return false;
        }
        bool freeLink = g[r, free].LinkUp;
        for (int x = free; x > c; x--) g[r, x] = g[r, x - 1];
        g[r, free].LinkUp = freeLink;
        g[r, c] = new Cell { Type = ElType.Wire };
        return true;
    }

    private static Rung Copy(Rung rung)
    {
        var copy = new Rung();
        for (int r = 0; r < Rung.Rows; r++)
            for (int c = 0; c < Rung.Cols; c++)
                copy.Grid[r, c] = rung.Grid[r, c].Clone();
        return copy;
    }
}
