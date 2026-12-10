namespace LadderSim;

/// <summary>Small dialog to set the tag (and preset) of one element.</summary>
internal sealed class CellDialog : Form
{
    private readonly ComboBox _name = new() { Width = 200 };
    private readonly NumericUpDown _preset = new() { Width = 200, Maximum = 100_000_000 };

    private readonly ComboBox _operator = new() { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _limit = new() { Width = 200, Minimum = -100_000_000, Maximum = 100_000_000 };

    private CellDialog(Project project, Cell cell)
    {
        bool block = cell.Type.IsBlock();
        bool compare = cell.Type == ElType.Compare;
        Text = block ? $"{cell.Type} settings" : compare ? "Compare" : "Choose tag";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(12) };
        layout.Controls.Add(new Label { Text = block ? "Name" : "Tag", AutoSize = true, Anchor = AnchorStyles.Left });
        layout.Controls.Add(_name);
        _name.Text = cell.Tag;

        if (block)
        {
            layout.Controls.Add(new Label
            {
                Text = cell.Type.IsTimer() ? "PT (ms)" : "PV (count)", AutoSize = true, Anchor = AnchorStyles.Left,
            });
            _preset.Value = Math.Clamp(cell.Type.IsTimer() ? cell.PtMs : cell.Pv, 0, 100_000_000);
            layout.Controls.Add(_preset);
        }
        else if (compare)
        {
            foreach (var other in project.Rungs.SelectMany(r => r.Grid.Cast<Cell>()))
                if (other.Type.IsBlock() && other.Tag.Length > 0)
                    _name.Items.Add(other.Tag + (other.Type.IsTimer() ? ".ET" : ".CV"));
            _operator.Items.AddRange(Engine.CompareOperators);
            _operator.SelectedIndex = Math.Max(0, Array.IndexOf(Engine.CompareOperators, cell.Op));
            _limit.Value = Math.Clamp(cell.Limit, -100_000_000, 100_000_000);
            layout.Controls.Add(new Label { Text = "Is", AutoSize = true, Anchor = AnchorStyles.Left });
            layout.Controls.Add(_operator);
            layout.Controls.Add(new Label { Text = "Number", AutoSize = true, Anchor = AnchorStyles.Left });
            layout.Controls.Add(_limit);
        }
        else
        {
            _name.Items.AddRange(project.Tags.Select(t => (object)t.Name).ToArray());
            // Contacts can also read a timer or counter output.
            if (!cell.Type.IsCoil())
                foreach (var other in project.Rungs.SelectMany(r => r.Grid.Cast<Cell>()))
                    if (other.Type.IsBlock() && other.Tag.Length > 0)
                        _name.Items.Add(other.Tag + ".Q");
        }

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
        buttons.Controls.AddRange(new Control[] { ok, cancel });
        layout.Controls.Add(buttons);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    /// <summary>Returns true if the cell was changed.</summary>
    public static bool Edit(IWin32Window owner, Project project, Cell cell)
    {
        using var dialog = new CellDialog(project, cell);
        if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
        string name = dialog._name.Text.Trim();
        int preset = (int)dialog._preset.Value;
        bool changed = name != cell.Tag
            || (cell.Type.IsTimer() && preset != cell.PtMs)
            || (cell.Type.IsCounter() && preset != cell.Pv);
        if (cell.Type == ElType.Compare)
        {
            string op = (string)dialog._operator.SelectedItem!;
            int limit = (int)dialog._limit.Value;
            changed |= op != cell.Op || limit != cell.Limit;
            cell.Op = op;
            cell.Limit = limit;
        }
        cell.Tag = name;
        if (cell.Type.IsTimer()) cell.PtMs = preset;
        if (cell.Type.IsCounter()) cell.Pv = preset;
        return changed;
    }
}
