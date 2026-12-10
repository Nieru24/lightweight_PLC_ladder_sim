namespace LadderSim;

/// <summary>Table for adding, changing and removing cylinders.</summary>
internal sealed class CylinderDialog : Form
{
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
    };

    private static readonly (ValveType Type, string Label)[] Valves =
    {
        (ValveType.SingleSolenoid, "Single solenoid, spring return"),
        (ValveType.DoubleSolenoid, "Double solenoid"),
        (ValveType.ClosedCentre, "5/3, centre closed"),
        (ValveType.OnOffSolenoid, "Solenoid only (on/off, no sensors)"),
    };

    private CylinderDialog(IEnumerable<Cylinder> cylinders)
    {
        Text = "Cylinders";
        ClientSize = new Size(900, 260);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;

        Column("name", "Name", 70);
        var valve = new DataGridViewComboBoxColumn { Name = "valve", HeaderText = "Valve", FillWeight = 160 };
        valve.Items.AddRange(Valves.Select(v => (object)v.Label).ToArray());
        _grid.Columns.Add(valve);
        Column("extend", "Extend output", 100);
        Column("retract", "Retract output", 100);
        Column("retracted", "Retracted sensor", 110);
        Column("extended", "Extended sensor", 110);
        Column("travel", "Travel (ms)", 70);
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewComboBoxCell)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };

        foreach (var c in cylinders) AddRow(c);

        var add = new Button { Text = "Add cylinder", AutoSize = true };
        var remove = new Button { Text = "Remove", AutoSize = true };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        add.Click += (_, _) =>
        {
            int n = 1;
            while (_grid.Rows.Cast<DataGridViewRow>().Any(r => Text_(r, "name") == $"CYL{n}")) n++;
            AddRow(new Cylinder
            {
                Name = $"CYL{n}", ExtendOutput = $"CYL{n}_EXT", RetractOutput = $"CYL{n}_RET",
                RetractedSensor = $"CYL{n}_IN", ExtendedSensor = $"CYL{n}_OUT",
            });
        };
        remove.Click += (_, _) =>
        {
            if (_grid.CurrentRow is { } row) _grid.Rows.Remove(row);
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36 };
        buttons.Controls.AddRange(new Control[] { add, remove, ok, cancel });
        var help = new Label
        {
            Dock = DockStyle.Top, Height = 22,
            Text = "Type the tag names your ladder uses. \"Solenoid only\" needs just the name and extend output.",
        };
        Controls.Add(_grid);
        Controls.Add(help);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    private void Column(string name, string header, int weight) =>
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight });

    private void AddRow(Cylinder c) => _grid.Rows.Add(
        c.Name, Valves.First(v => v.Type == c.Valve).Label, c.ExtendOutput, c.RetractOutput,
        c.RetractedSensor, c.ExtendedSensor, c.TravelMs.ToString());

    private static string Text_(DataGridViewRow row, string column) =>
        row.Cells[column].Value?.ToString()?.Trim() ?? "";

    private List<Cylinder> Result() => _grid.Rows.Cast<DataGridViewRow>().Select(row => new Cylinder
    {
        Name = Text_(row, "name"),
        Valve = Valves.First(v => v.Label == Text_(row, "valve")).Type,
        ExtendOutput = Text_(row, "extend"),
        RetractOutput = Text_(row, "retract"),
        RetractedSensor = Text_(row, "retracted"),
        ExtendedSensor = Text_(row, "extended"),
        TravelMs = int.TryParse(Text_(row, "travel"), out int ms) && ms > 0 ? ms : 1000,
    }).Select(DropUnusedFields).ToList();

    private static Cylinder DropUnusedFields(Cylinder c)
    {
        if (c.Valve == ValveType.OnOffSolenoid)
            c.RetractOutput = c.RetractedSensor = c.ExtendedSensor = "";
        return c;
    }

    /// <summary>Returns true if the user pressed OK; the project's cylinders are then replaced.</summary>
    public static bool Edit(IWin32Window owner, Project project)
    {
        using var dialog = new CylinderDialog(project.Cylinders);
        if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
        dialog._grid.EndEdit();
        project.ReplaceCylinders(dialog.Result());
        return true;
    }
}
