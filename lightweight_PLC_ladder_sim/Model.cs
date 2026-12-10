namespace LadderSim;

// Plain data. No UI code here, so the engine can be tested on its own.

public enum ElType { None, NO, NC, Coil, TON, CTU, Wire, SetCoil, ResetCoil, RisingEdge, FallingEdge, TOF, TP, CTD, Compare }

public static class ElTypes
{
    public static bool IsContact(this ElType t) =>
        t is ElType.NO or ElType.NC or ElType.RisingEdge or ElType.FallingEdge;
    public static bool IsCoil(this ElType t) => t is ElType.Coil or ElType.SetCoil or ElType.ResetCoil;
    public static bool IsTimer(this ElType t) => t is ElType.TON or ElType.TOF or ElType.TP;
    public static bool IsCounter(this ElType t) => t is ElType.CTU or ElType.CTD;
    /// <summary>A timer or counter: it has an instance name and a preset.</summary>
    public static bool IsBlock(this ElType t) => t.IsTimer() || t.IsCounter();
}

public enum TagType { Input, Memory, Output }

public sealed class Cell
{
    public ElType Type { get; set; }
    /// <summary>Tag name, or the instance name for a timer or counter.</summary>
    public string Tag { get; set; } = "";
    public int PtMs { get; set; }
    public int Pv { get; set; }
    /// <summary>Compare block: the operator, and the number it compares against.</summary>
    public string Op { get; set; } = "";
    public int Limit { get; set; }
    /// <summary>Vertical link at the right edge of this cell, joining it to the row above.</summary>
    public bool LinkUp { get; set; }

    public bool IsEmpty => Type == ElType.None && !LinkUp;
    public bool IsElement => Type is not (ElType.None or ElType.Wire);

    public Cell Clone() => (Cell)MemberwiseClone();
}

public sealed class Rung
{
    public const int Rows = 8;
    public const int Cols = 10;

    public Cell[,] Grid { get; } = new Cell[Rows, Cols];
    public string Comment { get; set; } = "";

    public Rung()
    {
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                Grid[r, c] = new Cell();
    }

    public Rung Clone()
    {
        var copy = new Rung { Comment = Comment };
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                copy.Grid[r, c] = Grid[r, c].Clone();
        return copy;
    }

    /// <summary>A new rung with a plain wire across the top row, ready for elements.</summary>
    public static Rung Blank()
    {
        var rung = new Rung();
        for (int c = 0; c < Cols; c++) rung.Grid[0, c].Type = ElType.Wire;
        return rung;
    }

    /// <summary>Number of rows in use (at least 1).</summary>
    public int UsedRows
    {
        get
        {
            int last = 0;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    if (!Grid[r, c].IsEmpty) last = Math.Max(last, r);
                    if (Grid[r, c].Type.IsCounter() && r + 1 < Rows) last = Math.Max(last, r + 1);
                }
            return last + 1;
        }
    }
}

public sealed class Tag
{
    public string Name { get; set; } = "";
    public TagType Type { get; set; } = TagType.Memory;
    public int Init { get; set; }
    public bool Value { get; set; }
    /// <summary>Name of an input that can never be on at the same time as this one, or empty.</summary>
    public string Opposite { get; set; } = "";
    /// <summary>What the tag stands for, such as "feeder extends". Optional.</summary>
    public string Description { get; set; } = "";
}

public sealed class TimerState
{
    public string Name { get; set; } = "";
    public int EtMs { get; set; }
    public bool Q { get; set; }
    public bool LastIn { get; set; }
    /// <summary>TP only: a pulse is in progress.</summary>
    public bool Running { get; set; }
}

public sealed class Counter
{
    public string Name { get; set; } = "";
    public int Cv { get; set; }
    public bool LastCu { get; set; }
    public bool Q { get; set; }
}

public sealed class Project
{
    public List<Rung> Rungs { get; } = new();
    public List<Tag> Tags { get; } = new();
    public List<Cylinder> Cylinders { get; } = new();

    /// <summary>True if a cylinder switches this tag, so the user cannot.</summary>
    public bool IsCylinderSensor(string name) =>
        name.Length > 0 && Cylinders.Any(c => c.RetractedSensor == name || c.ExtendedSensor == name);

    public Tag? FindTag(string name) => Tags.Find(t => t.Name == name);

    /// <summary>Renames a tag everywhere it is used. Returns why not, or null on success.</summary>
    public string? Rename(Tag tag, string newName)
    {
        string old = tag.Name;
        if (newName == old) return null;
        if (string.IsNullOrWhiteSpace(newName)) return "A tag needs a name.";
        if (newName.Contains('.')) return "A tag name cannot contain a dot (that is for timers and counters).";
        if (FindTag(newName) is not null) return $"There is already a tag called {newName}.";

        tag.Name = newName;
        foreach (var rung in Rungs)
            foreach (var cell in rung.Grid)
                if ((cell.Type.IsContact() || cell.Type.IsCoil()) && cell.Tag == old) cell.Tag = newName;
        foreach (var other in Tags)
            if (other.Opposite == old) other.Opposite = newName;
        foreach (var c in Cylinders)
        {
            if (c.ExtendOutput == old) c.ExtendOutput = newName;
            if (c.RetractOutput == old) c.RetractOutput = newName;
            if (c.RetractedSensor == old) c.RetractedSensor = newName;
            if (c.ExtendedSensor == old) c.ExtendedSensor = newName;
        }
        return null;
    }

    /// <summary>Where a tag is used, such as "network 2" or "cylinder CYL1". Empty if nowhere.</summary>
    public List<string> UsagesOf(string name)
    {
        var usages = new List<string>();
        for (int i = 0; i < Rungs.Count; i++)
            if (Rungs[i].Grid.Cast<Cell>().Any(c => (c.Type.IsContact() || c.Type.IsCoil()) && c.Tag == name))
                usages.Add($"network {i + 1}");
        foreach (var c in Cylinders)
            if (c.ExtendOutput == name || (c.HasTwoSolenoids && c.RetractOutput == name)
                || c.RetractedSensor == name || c.ExtendedSensor == name)
                usages.Add($"cylinder {c.Name}");
        return usages;
    }

    /// <summary>Deletes a tag that nothing uses. Returns false if it is still in use.</summary>
    public bool RemoveTag(Tag tag)
    {
        if (UsagesOf(tag.Name).Count > 0) return false;
        SetOpposite(tag, null);
        return Tags.Remove(tag);
    }

    /// <summary>
    /// Swaps in a new list of cylinders. Tags that only the old ones used are deleted;
    /// tags the ladder or a remaining cylinder uses are kept.
    /// </summary>
    public void ReplaceCylinders(IEnumerable<Cylinder> cylinders)
    {
        var old = Cylinders
            .SelectMany(c => new[] { c.ExtendOutput, c.RetractOutput, c.RetractedSensor, c.ExtendedSensor })
            .Where(n => n.Length > 0).Distinct().ToList();
        var replacement = cylinders.ToList();
        Cylinders.Clear();
        Cylinders.AddRange(replacement);
        foreach (string name in old)
            if (FindTag(name) is { } tag) RemoveTag(tag); // does nothing if still used
    }

    /// <summary>Sets a value. Turning a tag on turns its opposite off. Both may be off.</summary>
    public void SetValue(Tag tag, bool value)
    {
        if (IsCylinderSensor(tag.Name)) return;
        tag.Value = value;
        if (value && FindTag(tag.Opposite) is { } other) other.Value = false;
    }

    /// <summary>Pairs two tags as opposites, or unpairs a tag when other is null.</summary>
    public void SetOpposite(Tag tag, Tag? other)
    {
        Unpair(tag);
        if (other is null || other == tag) return;
        Unpair(other);
        tag.Opposite = other.Name;
        other.Opposite = tag.Name;
        if (tag.Init != 0 && other.Init != 0) other.Init = 0;
        if (tag.Value && other.Value) other.Value = false;

        void Unpair(Tag t)
        {
            if (FindTag(t.Opposite) is { } partner) partner.Opposite = "";
            t.Opposite = "";
        }
    }

    /// <summary>Creates any tag used by a contact or coil that does not exist yet (as Memory).</summary>
    public void EnsureTags()
    {
        foreach (var rung in Rungs)
            foreach (var cell in rung.Grid)
            {
                if (!cell.Type.IsContact() && !cell.Type.IsCoil()) continue;
                // Names with a dot (T1.Q, C1.Q) belong to timers and counters.
                if (cell.Tag.Length == 0 || cell.Tag.Contains('.')) continue;
                if (FindTag(cell.Tag) is null) Tags.Add(new Tag { Name = cell.Tag });
            }

        foreach (var cylinder in Cylinders)
        {
            Need(cylinder.ExtendOutput, TagType.Output);
            if (cylinder.HasTwoSolenoids) Need(cylinder.RetractOutput, TagType.Output);
            Need(cylinder.RetractedSensor, TagType.Input);
            Need(cylinder.ExtendedSensor, TagType.Input);
        }

        // A cylinder tag is an input or output, even if a contact created it as Memory first.
        void Need(string name, TagType type)
        {
            if (name.Length == 0) return;
            var tag = FindTag(name);
            if (tag is null) Tags.Add(new Tag { Name = name, Type = type });
            else if (tag.Type == TagType.Memory) tag.Type = type;
        }
    }
}
