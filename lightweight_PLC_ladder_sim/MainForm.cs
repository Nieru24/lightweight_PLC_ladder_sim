using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace LadderSim;

public sealed class MainForm : Form
{
    private const string AppName = "Ladder Sim v0.1";
    private const string NoOpposite = "-";
    private const string Disclaimer = "Practice tool. Final check on the real station.";
    private const string FileFilter = "Ladder project (*.ladder.json)|*.ladder.json|All files (*.*)|*.*";

    private readonly LadderCanvas _canvas = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _tags = new() { Dock = DockStyle.Fill };
    private readonly IoPanel _io = new() { Dock = DockStyle.Top, Height = 190 };
    private readonly CylinderPanel _cylinders = new() { Dock = DockStyle.Top };
    private readonly ListBox _watch =new() { Dock = DockStyle.Bottom, Height = 80, IntegralHeight = false };
    private readonly ListBox _messages = new()
    {
        Dock = DockStyle.Bottom, Height = 70, IntegralHeight = false, HorizontalScrollbar = true,
    };
    private readonly ToolStrip _elements = ElementBar.Create();
    private readonly ToolStripButton _run = new("▶ Run");
    private readonly ToolStripButton _pause = new("⏸ Pause") { Enabled = false };
    private readonly ToolStripButton _stepScan = new("⏭ Step") { ToolTipText = "Run one scan, then pause" };
    private readonly NumericUpDown _scanMs = new() { Minimum = 10, Maximum = 1000, Value = 50, Width = 60 };
    private readonly ToolStripComboBox _speed = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 60 };
    private readonly ToolStripStatusLabel _status = new();
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Stopwatch _clock = new();
    private readonly List<Control> _editControls = new();

    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private Engine _engine = null!;
    private string _snapshot = "";
    private string _savedSnapshot = "";
    private string? _path;
    private Rung? _copiedRung;
    private readonly TimingRecorder _recorder = new();
    private ChartForm? _chart;
    private Autosave? _autosave;

    public MainForm()
    {
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1340, 680);
        Font = new Font("Segoe UI", 8.25f);
        StartPosition = FormStartPosition.CenterScreen;

        BuildTagTable();

        var rungButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34 };
        var add = new Button { Text = "Add rung", AutoSize = true };
        var delete = new Button { Text = "Delete rung", AutoSize = true };
        add.Click += (_, _) => AddRung();
        delete.Click += (_, _) => DeleteRung();
        rungButtons.Controls.AddRange(new Control[] { add, delete });
        _editControls.AddRange(new Control[] { add, delete, _elements });

        var centre = new Panel { Dock = DockStyle.Fill };
        centre.Controls.Add(_canvas);
        centre.Controls.Add(rungButtons);

        var right = new Panel { Dock = DockStyle.Right, Width = 500 };
        right.Controls.Add(_tags);
        right.Controls.Add(_cylinders);
        right.Controls.Add(_io);
        right.Controls.Add(new Label { Text = "Timers and counters", Dock = DockStyle.Bottom, Height = 20 });
        right.Controls.Add(_watch);

        var status = new StatusStrip();
        status.Items.Add(_status);

        // Docking is applied from the last control added to the first.
        Controls.Add(centre);
        Controls.Add(right);
        Controls.Add(_messages);
        Controls.Add(status);
        Controls.Add(_elements); // sits under the main toolbar
        Controls.Add(BuildToolStrip());
        var menu = BuildMenu();
        Controls.Add(menu);
        MainMenuStrip = menu;

        _canvas.Edited += CommitEdit;
        _canvas.ValuesChanged += RefreshValues;
        _io.ValuesChanged += RefreshValues;
        _canvas.CellEditRequested += cell =>
        {
            if (CellDialog.Edit(this, _engine.Project, cell)) CommitEdit();
        };
        _timer.Tick += (_, _) => Tick();
        // On the ladder only, so Ctrl+C and Ctrl+V still work in text boxes.
        _canvas.KeyDown += (_, e) =>
        {
            if (!e.Control) return;
            if (e.KeyCode == Keys.C) CopyRung();
            if (e.KeyCode == Keys.V) PasteRung();
        };

        NewProject();
    }

    // ----- Building the window -----

    private MenuStrip BuildMenu()
    {
        static ToolStripMenuItem Item(string text, Action action, Keys keys = Keys.None)
        {
            var item = new ToolStripMenuItem(text, null, (_, _) => action()) { ShortcutKeys = keys };
            return item;
        }

        var samples = new ToolStripMenuItem("Open sample");
        string folder = Path.Combine(AppContext.BaseDirectory, "Samples");
        if (Directory.Exists(folder))
            foreach (string file in Directory.GetFiles(folder, "*.ladder.json").Order())
            {
                string name = Path.GetFileName(file).Replace(".ladder.json", "");
                samples.DropDownItems.Add(Item(name, () => { if (ConfirmDiscard()) OpenFile(file, isSample: true); }));
            }
        samples.Enabled = samples.DropDownItems.Count > 0;

        var file_ = new ToolStripMenuItem("&File");
        file_.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("New", () => { if (ConfirmDiscard()) NewProject(); }, Keys.Control | Keys.N),
            Item("Open...", Open, Keys.Control | Keys.O),
            samples,
            Item("Save", () => Save(), Keys.Control | Keys.S),
            Item("Save as...", () => Save(saveAs: true)),
            new ToolStripSeparator(),
            Item("Export PNG...", ExportPng),
            Item("Export text...", ExportText),
        });

        var edit = new ToolStripMenuItem("&Edit");
        edit.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("Undo", () => Step(_undo, _redo), Keys.Control | Keys.Z),
            Item("Redo", () => Step(_redo, _undo), Keys.Control | Keys.Y),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Copy rung", null, (_, _) => CopyRung()) { ShortcutKeyDisplayString = "Ctrl+C" },
            new ToolStripMenuItem("Paste rung", null, (_, _) => PasteRung()) { ShortcutKeyDisplayString = "Ctrl+V" },
            Item("Rung comment...", EditComment),
            Item("Cylinders...", EditCylinders),
            Item("Rename tag...", RenameTag, Keys.F2),
        });

        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.Add(Item("About", () => MessageBox.Show(this, $"{AppName}\n\n{Disclaimer}", "About")));

        var menu = new MenuStrip();
        menu.Items.AddRange(new ToolStripItem[] { file_, edit, help });
        return menu;
    }

    private ToolStrip BuildToolStrip()
    {
        var strip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
        strip.Items.Add(new ToolStripButton("New", null, (_, _) => { if (ConfirmDiscard()) NewProject(); }));
        strip.Items.Add(new ToolStripButton("Open", null, (_, _) => Open()));
        strip.Items.Add(new ToolStripButton("Save", null, (_, _) => Save()));
        strip.Items.Add(new ToolStripSeparator());
        _run.Click += (_, _) => { if (IsRunning) Stop(); else Run(); };
        strip.Items.Add(_run);
        _pause.Click += (_, _) => TogglePause();
        strip.Items.Add(_pause);
        _stepScan.Click += (_, _) => StepScan();
        strip.Items.Add(_stepScan);
        strip.Items.Add(new ToolStripButton("Reset", null, (_, _) =>
        {
            _engine.Reset();
            ClearChart();
            RefreshValues();
        }));
        strip.Items.Add(new ToolStripSeparator());
        strip.Items.Add(new ToolStripLabel("Scan (ms)"));
        _scanMs.ValueChanged += (_, _) => ApplyTimerInterval();
        strip.Items.Add(new ToolStripControlHost(_scanMs));
        strip.Items.Add(new ToolStripLabel("Speed"));
        _speed.Items.AddRange(new object[] { "1x", "1/2", "1/4", "1/10" });
        _speed.SelectedIndex = 0;
        _speed.SelectedIndexChanged += (_, _) => ApplyTimerInterval();
        strip.Items.Add(_speed);
        strip.Items.Add(new ToolStripSeparator());
        strip.Items.Add(new ToolStripButton("Cylinders", null, (_, _) => EditCylinders()));
        strip.Items.Add(new ToolStripButton("Timing chart", null, (_, _) => ShowChart()));
        strip.Items.Add(new ToolStripSeparator());
        var zoom = new ToolStripButton("Zoom 100%") { ToolTipText = "Back to normal size (Ctrl+0)" };
        zoom.Click += (_, _) => _canvas.SetZoom(1);
        _canvas.ZoomChanged += () => zoom.Text = $"Zoom {Math.Round(_canvas.UserZoom * 100)}%";
        strip.Items.Add(zoom);
        return strip;
    }

    private void BuildTagTable()
    {
        _tags.AllowUserToAddRows = false;
        _tags.AllowUserToDeleteRows = false;
        _tags.RowHeadersVisible = false;
        _tags.AllowUserToResizeRows = false;
        _tags.AllowUserToResizeColumns = false;
        _tags.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _tags.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _tags.BackgroundColor = SystemColors.Window;
        _tags.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = "Tag", ReadOnly = true, FillWeight = 170 });
        var type = new DataGridViewComboBoxColumn { Name = "type", HeaderText = "Type", FillWeight = 100 };
        type.Items.AddRange(Enum.GetNames<TagType>());
        _tags.Columns.Add(type);
        _tags.Columns.Add(new DataGridViewCheckBoxColumn { Name = "init", HeaderText = "Initial", FillWeight = 60 });
        _tags.Columns.Add(new DataGridViewButtonColumn { Name = "value", HeaderText = "Value", FillWeight = 60 });
        // Two sensors that can never both be on, such as extended and retracted.
        _tags.Columns.Add(new DataGridViewComboBoxColumn { Name = "opposite", HeaderText = "Opposite of", FillWeight = 140 });
        _tags.Columns.Add(new DataGridViewTextBoxColumn { Name = "description", HeaderText = "Description", FillWeight = 190 });

        // Commit drop-down and checkbox changes straight away.
        _tags.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_tags.IsCurrentCellDirty) _tags.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _tags.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || _tags.Rows[e.RowIndex].Tag is not Tag tag) return;
            var cell = _tags.Rows[e.RowIndex].Cells[e.ColumnIndex];
            string column = _tags.Columns[e.ColumnIndex].Name;
            if (column == "description")
            {
                string text = (cell.Value as string ?? "").Trim();
                if (text == tag.Description) return;
                tag.Description = text;
                CommitTagChange();
            }
            else if (column == "type" && cell.Value is string s && Enum.Parse<TagType>(s) != tag.Type)
            {
                tag.Type = Enum.Parse<TagType>(s);
                if (tag.Type != TagType.Input) _engine.Project.SetOpposite(tag, null); // only inputs pair up
                CommitTagChange();
                BeginInvoke(RebuildTagTable); // the grid cannot be rebuilt inside its own event
            }
            else if (column == "init" && cell.Value is bool b && b != (tag.Init != 0))
            {
                tag.Init = b ? 1 : 0;
                _engine.Project.SetValue(tag, b);
                if (b && _engine.Project.FindTag(tag.Opposite) is { } other) other.Init = 0;
                CommitTagChange();
                BeginInvoke(RebuildTagTable);
            }
            else if (column == "opposite" && cell.Value is string name)
            {
                var other = _engine.Project.FindTag(name);
                if ((other?.Name ?? "") == tag.Opposite) return;
                _engine.Project.SetOpposite(tag, other);
                CommitTagChange();
                BeginInvoke(RebuildTagTable);
            }
        };
        var tagMenu = new ContextMenuStrip();
        tagMenu.Items.Add("Rename...", null, (_, _) => RenameTag());
        tagMenu.Items.Add("Delete", null, (_, _) => DeleteTag());
        _tags.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete) return;
            e.Handled = true;
            BeginInvoke(DeleteTag); // the grid cannot be rebuilt inside its own event
        };
        _tags.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
            {
                _tags.CurrentCell = _tags.Rows[e.RowIndex].Cells["name"];
                tagMenu.Show(Cursor.Position);
                return;
            }
            if (e.Button != MouseButtons.Left || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_tags.Columns[e.ColumnIndex].Name != "value" || _tags.Rows[e.RowIndex].Tag is not Tag tag) return;
            _engine.Project.SetValue(tag, !tag.Value);
            RefreshValues();
        };
    }

    // ----- Project, undo and redo -----

    private void NewProject()
    {
        var project = new Project();
        project.Rungs.Add(Rung.Blank());
        Show(project);
        _path = null;
        ClearHistory();
    }

    private void Show(Project project)
    {
        Stop();
        _engine = new Engine(project);
        _canvas.Engine = _engine;
        ClearChart();
        RebuildTagTable();
        ShowMessages(Engine.Validate(project));
        RefreshValues();
    }

    private void ClearHistory()
    {
        _undo.Clear();
        _redo.Clear();
        _snapshot = _savedSnapshot = ProjectIO.ToJson(_engine.Project);
        UpdateTitle();
    }

    private void CommitEdit()
    {
        _engine.Project.EnsureTags();
        _engine.Reset();
        ClearChart();
        RecordSnapshot();
        _canvas.Relayout();
        RebuildTagTable();
        ShowMessages(Engine.Validate(_engine.Project));
        RefreshValues();
    }

    private void CommitTagChange()
    {
        RecordSnapshot();
        RefreshValues();
    }

    private void RecordSnapshot()
    {
        string now = ProjectIO.ToJson(_engine.Project);
        if (now == _snapshot) return;
        _undo.Push(_snapshot);
        _redo.Clear();
        _snapshot = now;
        UpdateTitle();
    }

    private void Step(Stack<string> from, Stack<string> to)
    {
        if (IsRunning || from.Count == 0) return;
        to.Push(_snapshot);
        _snapshot = from.Pop();
        Show(ProjectIO.FromJson(_snapshot));
        UpdateTitle();
    }

    private void AddRung()
    {
        int selected = _canvas.SelectedRung;
        var rungs = _engine.Project.Rungs;
        rungs.Insert(selected < 0 ? rungs.Count : selected + 1, Rung.Blank());
        CommitEdit();
    }

    private void DeleteRung()
    {
        int selected = _canvas.SelectedRung;
        if (selected < 0)
        {
            ShowMessage("Click a rung first, then press Delete rung.");
            return;
        }
        _engine.Project.Rungs.RemoveAt(selected);
        _canvas.Engine = _engine; // clears the selection
        CommitEdit();
    }

    private void CopyRung()
    {
        int selected = _canvas.SelectedRung;
        if (selected < 0)
        {
            ShowMessage("Click a rung first, then copy it.");
            return;
        }
        // Keep a private copy, so later edits to the original do not change it.
        _copiedRung = _engine.Project.Rungs[selected].Clone();
    }

    private void PasteRung()
    {
        if (IsRunning || _copiedRung is null) return;
        var rungs = _engine.Project.Rungs;
        int selected = _canvas.SelectedRung;
        rungs.Insert(selected < 0 ? rungs.Count : selected + 1, RungEditor.Duplicate(_engine.Project, _copiedRung));
        CommitEdit();
    }

    private void EditComment()
    {
        int selected = _canvas.SelectedRung;
        if (IsRunning || selected < 0)
        {
            ShowMessage("Stop the simulation and click a rung first.");
            return;
        }
        var rung = _engine.Project.Rungs[selected];
        if (Prompt($"Network {selected + 1} comment", rung.Comment) is not { } comment) return;
        rung.Comment = comment;
        CommitEdit();
    }

    /// <summary>Asks for one line of text. Returns null if cancelled.</summary>
    private string? Prompt(string title, string initial)
    {
        using var dialog = new Form
        {
            Text = title, ClientSize = new Size(360, 80),
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false,
        };
        var box = new TextBox { Left = 12, Top = 12, Width = 336, Text = initial };
        var ok = new Button { Text = "OK", Left = 273, Top = 45, DialogResult = DialogResult.OK };
        dialog.Controls.AddRange(new Control[] { box, ok });
        dialog.AcceptButton = ok;
        return dialog.ShowDialog(this) == DialogResult.OK ? box.Text.Trim() : null;
    }

    private void DeleteTag()
    {
        if (IsRunning || _tags.CurrentRow?.Tag is not Tag tag)
        {
            ShowMessage("Stop the simulation and click a tag in the table first.");
            return;
        }
        var usages = _engine.Project.UsagesOf(tag.Name);
        if (usages.Count > 0)
        {
            MessageBox.Show(this,
                $"{tag.Name} is still used in {string.Join(", ", usages)}.\nRemove it there first.", AppName);
            return;
        }
        if (_engine.Project.RemoveTag(tag)) CommitEdit();
    }

    private void RenameTag()
    {
        if (IsRunning || _tags.CurrentRow?.Tag is not Tag tag)
        {
            ShowMessage("Stop the simulation and click a tag in the table first.");
            return;
        }
        if (Prompt($"Rename {tag.Name}", tag.Name) is not { } name || name == tag.Name) return;
        if (_engine.Project.Rename(tag, name) is { } problem) ShowMessage(problem);
        else CommitEdit();
    }

    private void EditCylinders()
    {
        if (IsRunning)
        {
            ShowMessage("Stop the simulation before changing cylinders.");
            return;
        }
        if (CylinderDialog.Edit(this, _engine.Project)) CommitEdit();
    }

    // ----- Files -----

    private void Open()
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new OpenFileDialog { Filter = FileFilter };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenFile(dialog.FileName);
    }

    /// <summary>Loads a project. A bad file shows a message and leaves the current project alone.</summary>
    public void OpenFile(string path, bool isSample = false)
    {
        Project project;
        try { project = ProjectIO.Load(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowMessage($"Could not open {Path.GetFileName(path)}: {ex.Message}");
            return;
        }
        Show(project);
        _path = isSample ? null : path; // saving a sample asks for a new name
        ClearHistory();
    }

    private bool Save(bool saveAs = false)
    {
        string? path = _path;
        if (saveAs || path is null)
        {
            using var dialog = new SaveFileDialog { Filter = FileFilter, DefaultExt = "ladder.json" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            path = dialog.FileName;
        }
        if (!TryWrite(path, () => ProjectIO.Save(_engine.Project, path))) return false;
        _path = path;
        _savedSnapshot = _snapshot;
        UpdateTitle();
        return true;
    }

    private void ExportPng()
    {
        using var dialog = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", DefaultExt = "png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        TryWrite(dialog.FileName, () =>
        {
            using var image = _canvas.RenderBitmap();
            image.Save(dialog.FileName, ImageFormat.Png);
        });
    }

    private void ExportText()
    {
        using var dialog = new SaveFileDialog { Filter = "Text file (*.txt)|*.txt", DefaultExt = "txt" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        TryWrite(dialog.FileName, () => File.WriteAllText(dialog.FileName, BooleanExport.ToText(_engine.Project)));
    }

    private bool TryWrite(string path, Action write)
    {
        try { write(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or System.Runtime.InteropServices.ExternalException)
        {
            ShowMessage($"Could not save {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Starts keeping a spare copy, first offering back any left over from a crash.</summary>
    public void EnableAutosave(string file, Func<bool> askRecover)
    {
        var autosave = new Autosave(file);
        if (autosave.Read() is { } json && askRecover()) Recover(json);
        _autosave = autosave;
        UpdateAutosave();
    }

    private void Recover(string json)
    {
        Project project;
        try { project = ProjectIO.FromJson(json); }
        catch (InvalidDataException ex)
        {
            ShowMessage($"Could not recover your work: {ex.Message}");
            return;
        }
        Show(project);
        _path = null;
        ClearHistory();
        _savedSnapshot = ""; // still unsaved
        UpdateTitle();
    }

    private void UpdateAutosave()
    {
        if (_snapshot == _savedSnapshot) _autosave?.Delete();
        else _autosave?.Write(_snapshot);
    }

    private bool ConfirmDiscard()
    {
        if (_snapshot == _savedSnapshot) return true;
        var answer = MessageBox.Show(this, "Save your changes first?", AppName, MessageBoxButtons.YesNoCancel);
        return answer == DialogResult.No || (answer == DialogResult.Yes && Save());
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!ConfirmDiscard()) e.Cancel = true;
        else _autosave?.Delete(); // closed properly, nothing to recover
        base.OnFormClosing(e);
    }

    private void UpdateTitle()
    {
        string name = _path is null ? "untitled" : Path.GetFileName(_path);
        Text = $"{AppName} - {name}{(_snapshot == _savedSnapshot ? "" : " *")}";
        UpdateAutosave();
    }

    // ----- Running -----

    /// <summary>True from Run until Stop, including while paused.</summary>
    public bool IsRunning => _canvas.Running;

    public bool IsPaused => IsRunning && !_timer.Enabled;

    public void TogglePause()
    {
        if (!IsRunning) return;
        if (IsPaused)
        {
            _clock.Restart(); // time spent paused does not count
            _timer.Start();
        }
        else _timer.Stop();
        _pause.Text = IsPaused ? "▶ Resume" : "⏸ Pause";
        RefreshValues();
    }

    /// <summary>Runs exactly one scan and stays paused. Starts the simulation first if needed.</summary>
    public void StepScan()
    {
        if (!IsRunning) Run();
        if (!IsRunning) return; // the program has errors
        if (!IsPaused) TogglePause();
        Advance((int)_scanMs.Value);
    }

    private void Run()
    {
        var messages = Engine.Validate(_engine.Project);
        ShowMessages(messages);
        if (Engine.HasErrors(messages))
        {
            _messages.Items.Insert(0, "Cannot run until the errors below are fixed.");
            return;
        }
        _canvas.Running = true;
        foreach (var control in _editControls) control.Enabled = false;
        _run.Text = "■ Stop";
        _pause.Enabled = true;
        _clock.Restart();
        ApplyTimerInterval();
        _timer.Start();
    }

    private void Stop()
    {
        _timer.Stop();
        _canvas.Running = false;
        foreach (var control in _editControls) control.Enabled = true;
        _run.Text = "▶ Run";
        _pause.Enabled = false;
        _pause.Text = "⏸ Pause";
    }

    /// <summary>How many times slower than real time: 1, 2, 4 or 10.</summary>
    private int SlowFactor => _speed.SelectedIndex switch { 1 => 2, 2 => 4, 3 => 10, _ => 1 };

    private void ApplyTimerInterval() => _timer.Interval = (int)_scanMs.Value * SlowFactor;

    private void Tick()
    {
        // In slow motion, simulated time passes more slowly than real time.
        int elapsed = (int)(_clock.ElapsedMilliseconds / SlowFactor);
        _clock.Restart();
        Advance(elapsed);
    }

    private void Advance(int elapsed)
    {
        _engine.Scan(elapsed);
        _recorder.Record(_engine.Project, elapsed);
        _chart?.RefreshChart();
        RefreshValues();
    }

    private void ClearChart()
    {
        _recorder.Clear();
        _chart?.RefreshChart();
    }

    private void ShowChart()
    {
        if (_chart is null)
        {
            _chart = new ChartForm(_recorder) { Font = Font };
            _chart.FormClosed += (_, _) => _chart = null;
            _chart.Show(this);
        }
        _chart.RefreshChart();
        _chart.Activate();
    }

    // ----- Side panels -----

    private void RebuildTagTable()
    {
        _io.Project = _engine.Project;
        _cylinders.Project = _engine.Project;
        _tags.Rows.Clear();
        foreach (var tag in _engine.Project.Tags)
        {
            int i = _tags.Rows.Add(tag.Name, tag.Type.ToString(), tag.Init != 0, tag.Value ? "1" : "0");
            _tags.Rows[i].Cells["description"].Value = tag.Description;
            _tags.Rows[i].Tag = tag;

            var opposite = (DataGridViewComboBoxCell)_tags.Rows[i].Cells["opposite"];
            if (tag.Type != TagType.Input)
            {
                opposite.ReadOnly = true;
                opposite.DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing;
                continue;
            }
            opposite.Items.Add(NoOpposite);
            foreach (var other in _engine.Project.Tags)
                if (other != tag && other.Type == TagType.Input) opposite.Items.Add(other.Name);
            opposite.Value = opposite.Items.Contains(tag.Opposite) ? tag.Opposite : NoOpposite;
        }
    }

    private void RefreshValues()
    {
        foreach (DataGridViewRow row in _tags.Rows)
        {
            if (row.Tag is not Tag tag) continue;
            string value = tag.Value ? "1" : "0";
            if (!Equals(row.Cells["value"].Value, value)) row.Cells["value"].Value = value;
        }

        var lines = _engine.Timers.Values
            .Select(t => $"{t.Name}.Q = {(t.Q ? 1 : 0)}    {t.Name}.ET = {t.EtMs} ms")
            .Concat(_engine.Counters.Values.Select(c => $"{c.Name}.Q = {(c.Q ? 1 : 0)}    {c.Name}.CV = {c.Cv}"))
            .ToArray();
        if (!lines.SequenceEqual(_watch.Items.Cast<string>()))
        {
            _watch.Items.Clear();
            _watch.Items.AddRange(lines);
        }

        var steps = _engine.Project.Tags.Where(t => t.Value && Regex.IsMatch(t.Name, @"^S\d+$")).Select(t => t.Name);
        _status.Text = $"{(IsPaused ? "Paused" : IsRunning ? "Running" : "Stopped")}    Active steps: {string.Join(", ", steps)}";
        if (_canvas.SelectedExplanation is { } why) _status.Text += $"    {why}";
        _canvas.Invalidate();
        _io.Invalidate();
        _cylinders.Invalidate();
    }

    private void ShowMessages(List<Message> messages)
    {
        _messages.Items.Clear();
        foreach (var m in messages.OrderBy(m => m.Severity))
            _messages.Items.Add($"{m.Severity}: {m.Text}");
    }

    private void ShowMessage(string text) => _messages.Items.Insert(0, text);

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
