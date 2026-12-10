namespace LadderSim;

public enum Severity { Error, Warning }

public sealed record Message(Severity Severity, string Text);

/// <summary>Runs the scan. No UI code and no WinForms references.</summary>
public sealed class Engine
{
    private readonly Dictionary<string, TimerState> _timers = new();
    private readonly Dictionary<string, Counter> _counters = new();
    private readonly Dictionary<Rung, bool[,]> _power = new();
    private readonly Dictionary<Cell, bool> _lastBit = new(); // for edge contacts

    public Project Project { get; }
    public IReadOnlyDictionary<string, TimerState> Timers => _timers;
    public IReadOnlyDictionary<string, Counter> Counters => _counters;

    public Engine(Project project)
    {
        Project = project;
        Reset();
    }

    /// <summary>Sets tags to their initial values and clears timers and counters.</summary>
    public void Reset()
    {
        foreach (var tag in Project.Tags) tag.Value = tag.Init != 0;
        _timers.Clear();
        _counters.Clear();
        _power.Clear();
        _lastBit.Clear();
        foreach (var cylinder in Project.Cylinders) cylinder.Reset(Project);
    }

    /// <summary>
    /// Power at each point of a rung from the last scan: [row, x], where x = 0 is the left rail
    /// and x = c + 1 is the right edge of column c. Null before the first scan.
    /// </summary>
    public bool[,]? PowerOf(Rung rung) => _power.GetValueOrDefault(rung);

    public bool Read(string name)
    {
        if (name.EndsWith(".Q", StringComparison.Ordinal))
        {
            string instance = name[..^2];
            if (_timers.TryGetValue(instance, out var t)) return t.Q;
            if (_counters.TryGetValue(instance, out var c)) return c.Q;
            return false;
        }
        return Project.FindTag(name)?.Value ?? false;
    }

    public static readonly string[] CompareOperators = { ">=", ">", "==", "!=", "<=", "<" };

    /// <summary>A number for a compare block: C1.CV or T1.ET. Anything else reads as 0.</summary>
    public int ReadNumber(string name)
    {
        if (name.EndsWith(".CV", StringComparison.Ordinal))
            return _counters.TryGetValue(name[..^3], out var c) ? c.Cv : 0;
        if (name.EndsWith(".ET", StringComparison.Ordinal))
            return _timers.TryGetValue(name[..^3], out var t) ? t.EtMs : 0;
        return 0;
    }

    private static bool Compare(int value, string op, int limit) => op switch
    {
        ">=" => value >= limit,
        ">" => value > limit,
        "==" => value == limit,
        "!=" => value != limit,
        "<=" => value <= limit,
        "<" => value < limit,
        _ => false,
    };

    public void Scan(int elapsedMs)
    {
        // Rungs run top to bottom, so later rungs see earlier changes.
        foreach (var rung in Project.Rungs) ScanRung(rung, elapsedMs);
        // Cylinders move after the logic, and their sensors are read on the next scan.
        foreach (var cylinder in Project.Cylinders) cylinder.Step(Project, elapsedMs);
    }

    private void ScanRung(Rung rung, int elapsedMs)
    {
        var power = new bool[Rung.Rows, Rung.Cols + 1];
        var coils = new List<(ElType Type, string Tag, bool Power)>();
        for (int r = 0; r < Rung.Rows; r++) power[r, 0] = true;

        // Power only flows left to right through cells, and vertical links join points in the
        // same column boundary. So one pass, column by column, resolves every branch.
        for (int c = 0; c < Rung.Cols; c++)
        {
            for (int r = 0; r < Rung.Rows; r++)
            {
                var cell = rung.Grid[r, c];
                bool input = power[r, c];
                bool output = false;
                switch (cell.Type)
                {
                    case ElType.Wire:
                        output = input;
                        break;
                    case ElType.NO:
                        output = input && Read(cell.Tag);
                        break;
                    case ElType.NC:
                        output = input && !Read(cell.Tag);
                        break;
                    case ElType.Compare:
                        output = input && Compare(ReadNumber(cell.Tag), cell.Op, cell.Limit);
                        break;
                    case ElType.RisingEdge:
                    case ElType.FallingEdge:
                        bool now = Read(cell.Tag);
                        bool before = _lastBit.GetValueOrDefault(cell);
                        _lastBit[cell] = now; // remembered even when no power arrives
                        output = input && now != before && now == (cell.Type == ElType.RisingEdge);
                        break;
                    case ElType.Coil:
                    case ElType.SetCoil:
                    case ElType.ResetCoil:
                        coils.Add((cell.Type, cell.Tag, input));
                        break;
                    case ElType.TON:
                    case ElType.TOF:
                    case ElType.TP:
                        output = UpdateTimer(cell, input, elapsedMs);
                        break;
                    case ElType.CTU:
                    case ElType.CTD:
                        bool second = r + 1 < Rung.Rows && power[r + 1, c]; // R, or LD for a CTD
                        output = UpdateCounter(cell, input, second);
                        break;
                }
                power[r, c + 1] = output;
            }
            JoinLinks(rung, c, power);
        }

        // Coils are written after the rung is solved, so the whole rung sees the same values.
        foreach (var (type, name, powered) in coils)
        {
            if (Project.FindTag(name) is not { } tag) continue;
            if (type == ElType.Coil) tag.Value = powered;
            else if (powered) tag.Value = type == ElType.SetCoil; // set/reset only act while powered
        }
        _power[rung] = power;
    }

    /// <summary>Spreads power up and down through the vertical links after column c.</summary>
    private static void JoinLinks(Rung rung, int c, bool[,] power)
    {
        int start = 0;
        while (start < Rung.Rows)
        {
            int end = start;
            while (end + 1 < Rung.Rows && rung.Grid[end + 1, c].LinkUp) end++;
            bool any = false;
            for (int r = start; r <= end; r++) any |= power[r, c + 1];
            for (int r = start; r <= end; r++) power[r, c + 1] = any;
            start = end + 1;
        }
    }

    private bool UpdateTimer(Cell cell, bool input, int elapsedMs)
    {
        if (!_timers.TryGetValue(cell.Tag, out var t))
            _timers[cell.Tag] = t = new TimerState { Name = cell.Tag };

        int Advance() => (int)Math.Min((long)t.EtMs + elapsedMs, cell.PtMs);

        switch (cell.Type)
        {
            case ElType.TON: // on-delay
                if (!input)
                    t.EtMs = 0;
                else if (t.LastIn) // time only counts once IN was already on at the previous scan
                    t.EtMs = Advance();
                t.Q = input && t.EtMs >= cell.PtMs;
                break;

            case ElType.TOF: // off-delay: Q follows IN on, and stays on for PT after IN drops
                if (input)
                {
                    t.EtMs = 0;
                    t.Q = true;
                }
                else if (t.Q)
                {
                    if (!t.LastIn) t.EtMs = Advance();
                    t.Q = t.EtMs < cell.PtMs;
                }
                break;

            case ElType.TP: // pulse: a rising IN gives Q for exactly PT
                if (t.Running)
                {
                    t.EtMs = Advance();
                    t.Running = t.EtMs < cell.PtMs;
                }
                else if (input && !t.LastIn)
                {
                    t.EtMs = 0;
                    t.Running = cell.PtMs > 0;
                }
                else if (!input)
                    t.EtMs = 0;
                t.Q = t.Running;
                break;
        }

        t.LastIn = input;
        return t.Q;
    }

    private bool UpdateCounter(Cell cell, bool count, bool second)
    {
        if (!_counters.TryGetValue(cell.Tag, out var n))
            _counters[cell.Tag] = n = new Counter { Name = cell.Tag };
        bool rising = count && !n.LastCu;

        if (cell.Type == ElType.CTU)
        {
            if (second) n.Cv = 0;                                  // R
            else if (rising && n.Cv < int.MaxValue) n.Cv++;
            n.Q = n.Cv >= cell.Pv;
        }
        else
        {
            if (second) n.Cv = cell.Pv;                            // LD
            else if (rising && n.Cv > 0) n.Cv--;
            n.Q = n.Cv <= 0;
        }

        n.LastCu = count;
        return n.Q;
    }

    public static bool HasErrors(IEnumerable<Message> messages) =>
        messages.Any(m => m.Severity == Severity.Error);

    public static List<Message> Validate(Project project)
    {
        var messages = new List<Message>();
        var coils = new Dictionary<string, List<int>>();
        var latches = new HashSet<string>(); // tags written by set or reset coils
        var instances = new Dictionary<string, List<int>>();

        for (int i = 0; i < project.Rungs.Count; i++)
        {
            var rung = project.Rungs[i];
            int n = i + 1;
            for (int r = 0; r < Rung.Rows; r++)
                for (int c = 0; c < Rung.Cols; c++)
                {
                    var cell = rung.Grid[r, c];
                    if (!cell.IsElement) continue;
                    bool noName = string.IsNullOrWhiteSpace(cell.Tag);
                    string where = $"Network {n}, row {r + 1}, column {c + 1}";
                    if (noName) Error($"{where}: {cell.Type} has no tag.");

                    if (cell.Type.IsCoil())
                    {
                        if (!noName && cell.Type == ElType.Coil) Add(coils, cell.Tag, n);
                        else if (!noName) latches.Add(cell.Tag);
                        for (int x = c + 1; x < Rung.Cols; x++)
                            if (rung.Grid[r, x].Type != ElType.None)
                            {
                                Error($"{where}: a coil must be the last element in its row.");
                                break;
                            }
                    }

                    switch (cell.Type)
                    {
                        case ElType.TON:
                        case ElType.TOF:
                        case ElType.TP:
                            if (!noName) Add(instances, cell.Tag, n);
                            if (cell.PtMs <= 0) Error($"{where}: timer {cell.Tag} has no PT value.");
                            break;
                        case ElType.CTU:
                        case ElType.CTD:
                            string pin = cell.Type == ElType.CTU ? "R" : "LD";
                            string never = cell.Type == ElType.CTU ? "reset" : "loaded";
                            if (!noName) Add(instances, cell.Tag, n);
                            if (cell.Pv < 1) Error($"{where}: counter {cell.Tag} needs a PV of 1 or more.");
                            if (r + 1 >= Rung.Rows)
                                Error($"{where}: counter {cell.Tag} needs a free row below for its {pin} input.");
                            else if (rung.Grid[r + 1, c].Type != ElType.None)
                                Error($"{where}: the cell below counter {cell.Tag} must be empty.");
                            else if (c == 0)
                                Warn($"{where}: {pin} of counter {cell.Tag} sits on the left rail, so it is always {never}.");
                            else if (!IsWired(rung, r + 1, c))
                                Warn($"{where}: {pin} of counter {cell.Tag} is not connected, so it can never be {never}.");
                            break;
                    }
                }
        }

        // Every compare block must point at a timer or counter that exists.
        var cells = project.Rungs.SelectMany(r => r.Grid.Cast<Cell>()).ToList();
        var numbers = cells.Where(x => x.Type.IsBlock())
            .Select(x => x.Tag + (x.Type.IsTimer() ? ".ET" : ".CV")).ToHashSet();
        foreach (var cell in cells.Where(x => x.Type == ElType.Compare && x.Tag.Length > 0))
        {
            if (!numbers.Contains(cell.Tag)) Error($"Compare: there is no timer or counter value called {cell.Tag}.");
            if (!CompareOperators.Contains(cell.Op)) Error($"Compare {cell.Tag}: unknown operator.");
        }

        var sensors = new HashSet<string>();
        foreach (var cylinder in project.Cylinders)
        {
            if (cylinder.ExtendOutput.Length == 0)
                Error($"Cylinder {cylinder.Name} has no extend output.");
            if (cylinder.HasTwoSolenoids && cylinder.RetractOutput.Length == 0)
                Error($"Cylinder {cylinder.Name} has no retract output.");
            foreach (string sensor in new[] { cylinder.RetractedSensor, cylinder.ExtendedSensor })
            {
                if (sensor.Length == 0) continue;
                if (!sensors.Add(sensor)) Error($"Sensor {sensor} is used by more than one cylinder end.");
                if (coils.ContainsKey(sensor) || latches.Contains(sensor))
                    Error($"{sensor} is a cylinder sensor, so a coil cannot write it.");
            }
        }

        foreach (var (name, nets) in coils.Where(p => p.Value.Count > 1))
            Error($"Duplicate coil: {name} is used in networks {string.Join(", ", nets)}.");
        foreach (string name in coils.Keys.Where(latches.Contains))
            Error($"Duplicate coil: {name} has a normal coil and also a set/reset coil.");
        foreach (var (name, nets) in instances.Where(p => p.Value.Count > 1))
            Error($"Duplicate timer/counter name: {name} is used in networks {string.Join(", ", nets)}.");
        return messages;

        void Error(string text) => messages.Add(new Message(Severity.Error, text));
        void Warn(string text) => messages.Add(new Message(Severity.Warning, text));
        static void Add(Dictionary<string, List<int>> map, string key, int network)
        {
            if (!map.TryGetValue(key, out var list)) map[key] = list = new();
            list.Add(network);
        }
    }

    /// <summary>True if power could reach point x of a row when every contact is closed.</summary>
    private static bool IsWired(Rung rung, int row, int x)
    {
        var power = new bool[Rung.Rows, Rung.Cols + 1];
        for (int r = 0; r < Rung.Rows; r++) power[r, 0] = true;
        for (int c = 0; c < x; c++)
        {
            for (int r = 0; r < Rung.Rows; r++)
                power[r, c + 1] = power[r, c] && rung.Grid[r, c].Type != ElType.None && !rung.Grid[r, c].Type.IsCoil();
            JoinLinks(rung, c, power);
        }
        return power[row, x];
    }
}
