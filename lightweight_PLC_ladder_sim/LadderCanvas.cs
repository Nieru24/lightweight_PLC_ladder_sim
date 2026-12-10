using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LadderSim;

/// <summary>Items in the element bar. Names other than Branch match <see cref="ElType"/>.</summary>
public enum Tool { NO, NC, RisingEdge, FallingEdge, Coil, SetCoil, ResetCoil, TON, TOF, TP, CTU, CTD, Compare, Branch, Wire }

/// <summary>Draws all rungs and handles selection and drag and drop.</summary>
public sealed class LadderCanvas : ScrollableControl
{
    private const int CellW = 86, CellH = 62, LeftMargin = 28, TopMargin = 10, HeaderH = 24, Gap = 14;

    private sealed record Hit(int Rung, int Row, int Col);
    private sealed record Moving(Hit From);
    private sealed record MovingRung(int From);

    private Engine? _engine;
    private Hit? _selected;
    private Hit? _dropTarget;
    private object? _dragData;
    private Point _mouseDownAt;
    private Hit? _mouseDownHit;
    private readonly ToolTip _tip = new();
    private string _tipText = "";
    private int _headerDown = -1; // rung whose title line was pressed
    private int _insertAt = -1;   // where a dragged rung would land

    private readonly Font _font = new("Segoe UI", 8.5f);
    private readonly Font _bold = new("Segoe UI", 9f, FontStyle.Bold);

    private static readonly Color On = Color.FromArgb(0, 160, 60);
    private static readonly Color Off = Color.FromArgb(120, 120, 120);

    /// <summary>True while the scan runs: editing is locked and clicks operate inputs.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Running { get; set; }

    public event Action? Edited;
    public event Action? ValuesChanged;
    public event Action? ZoomChanged;
    /// <summary>Asks the form to edit the tag of a cell (rung, row, column).</summary>
    public event Action<Cell>? CellEditRequested;

    public LadderCanvas()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        AllowDrop = true;
        BackColor = Color.White;
        SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Engine? Engine
    {
        get => _engine;
        set { _engine = value; _selected = null; Relayout(); }
    }

    public int SelectedRung =>
        _selected is { } s && _engine is not null && s.Rung < _engine.Project.Rungs.Count ? s.Rung : -1;

    private const float Scale96 = 0.8f; // on-screen size of the ladder; PNG export stays full size

    private float Zoom => DeviceDpi / 96f * Scale96 * UserZoom;

    /// <summary>The zoom chosen with Ctrl + mouse wheel: 1 is normal, from 0.5 to 2.</summary>
    public float UserZoom { get; private set; } = 1;

    public void SetZoom(float zoom)
    {
        UserZoom = Math.Clamp(MathF.Round(zoom, 1), 0.5f, 2f);
        Relayout();
        ZoomChanged?.Invoke();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) == 0)
        {
            base.OnMouseWheel(e); // plain wheel scrolls
            return;
        }
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        SetZoom(UserZoom + Math.Sign(e.Delta) * 0.1f);
    }

    private static int RowsShown(Rung rung) => Math.Min(Rung.Rows, rung.UsedRows + 1);

    private static int RungHeight(Rung rung) => HeaderH + RowsShown(rung) * CellH + Gap;

    private Size ContentSize()
    {
        int height = TopMargin + (_engine?.Project.Rungs.Sum(RungHeight) ?? 0);
        return new Size(LeftMargin * 2 + Rung.Cols * CellW, height);
    }

    public void Relayout()
    {
        var size = ContentSize();
        AutoScrollMinSize = new Size((int)(size.Width * Zoom), (int)(size.Height * Zoom));
        Invalidate();
    }

    private int RungTop(int index)
    {
        int y = TopMargin;
        for (int i = 0; i < index; i++) y += RungHeight(_engine!.Project.Rungs[i]);
        return y;
    }

    private static Rectangle CellRect(int top, int r, int c) =>
        new(LeftMargin + c * CellW, top + HeaderH + r * CellH, CellW, CellH);

    private Hit? HitTest(Point client)
    {
        if (_engine is null) return null;
        float x = (client.X - AutoScrollPosition.X) / Zoom;
        float y = (client.Y - AutoScrollPosition.Y) / Zoom;
        int top = TopMargin;
        for (int i = 0; i < _engine.Project.Rungs.Count; i++)
        {
            var rung = _engine.Project.Rungs[i];
            int h = RungHeight(rung);
            if (y >= top && y < top + h)
            {
                int c = (int)Math.Floor((x - LeftMargin) / CellW);
                int r = (int)Math.Floor((y - top - HeaderH) / CellH);
                if (c < 0 || c >= Rung.Cols || r >= RowsShown(rung)) return null;
                return new Hit(i, Math.Max(r, 0), c);
            }
            top += h;
        }
        return null;
    }

    private Cell CellAt(Hit h) => _engine!.Project.Rungs[h.Rung].Grid[h.Row, h.Col];

    /// <summary>The description of the tag in a cell, or empty.</summary>
    private void ShowDescription(Point at)
    {
        string text = HeaderAt(at) < 0 && HitTest(at) is { } hit
            ? _engine!.Project.FindTag(CellAt(hit).Tag)?.Description ?? "" : "";
        if (text == _tipText) return; // setting it again would make it flicker
        _tipText = text;
        _tip.SetToolTip(this, text);
    }

    /// <summary>Why the selected coil has no power, or null.</summary>
    public string? SelectedExplanation =>
        SelectedRung >= 0 && _selected is { } s
            ? Explain.Coil(_engine!, _engine!.Project.Rungs[s.Rung], s.Row, s.Col) : null;

    // ----- Drawing -----

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        e.Graphics.ScaleTransform(Zoom, Zoom);
        Draw(e.Graphics, interactive: true);
    }

    /// <summary>All rungs as one image, without selection or drop highlights.</summary>
    public Bitmap RenderBitmap()
    {
        var size = ContentSize();
        var bitmap = new Bitmap(size.Width, Math.Max(size.Height, 1), PixelFormat.Format32bppArgb);
        bitmap.SetResolution(96, 96);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        Draw(g, interactive: false);
        return bitmap;
    }

    private void Draw(Graphics g, bool interactive)
    {
        if (_engine is null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        int top = TopMargin;
        for (int i = 0; i < _engine.Project.Rungs.Count; i++)
        {
            if (interactive && _insertAt == i) DrawInsertLine(g, top);
            DrawRung(g, i, top, interactive);
            top += RungHeight(_engine.Project.Rungs[i]);
        }
        if (interactive && _insertAt == _engine.Project.Rungs.Count) DrawInsertLine(g, top);
    }

    private static void DrawInsertLine(Graphics g, int y)
    {
        using var pen = new Pen(Color.DodgerBlue, 4);
        g.DrawLine(pen, LeftMargin, y - 3, LeftMargin + Rung.Cols * CellW, y - 3);
    }

    private void DrawRung(Graphics g, int index, int top, bool interactive)
    {
        var rung = _engine!.Project.Rungs[index];
        var power = _engine.PowerOf(rung);
        bool Powered(int r, int x) => power is not null && power[r, x];

        string title = $"Network {index + 1}" + (rung.Comment.Length > 0 && !rung.Comment.StartsWith("Network ")
            ? $": {rung.Comment}" : "");
        g.DrawString(title, _bold, Brushes.Black, LeftMargin - 4, top + 2);

        int rows = RowsShown(rung);
        using (var rail = new Pen(Color.Black, 3))
            g.DrawLine(rail, LeftMargin, top + HeaderH, LeftMargin, top + HeaderH + rung.UsedRows * CellH);

        if (interactive && _dragData is not null)
        {
            using var green = new SolidBrush(Color.FromArgb(55, 0, 190, 70));
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < Rung.Cols; c++)
                    if (CanDrop(new Hit(index, r, c)))
                    {
                        var area = Rectangle.Inflate(CellRect(top, r, c), -3, -3);
                        g.FillRectangle(green, area);
                        if (_dropTarget == new Hit(index, r, c)) g.DrawRectangle(Pens.Green, area);
                    }
        }

        for (int r = 0; r < rows; r++)
            for (int c = 0; c < Rung.Cols; c++)
            {
                var cell = rung.Grid[r, c];
                var rect = CellRect(top, r, c);
                int mid = rect.Y + CellH / 2;

                if (interactive && _selected == new Hit(index, r, c))
                {
                    using var pick = new Pen(Color.DodgerBlue, 2) { DashStyle = DashStyle.Dash };
                    g.DrawRectangle(pick, Rectangle.Inflate(rect, -2, -2));
                }

                using var left = new Pen(Powered(r, c) ? On : Off, Powered(r, c) ? 3 : 2);
                using var right = new Pen(Powered(r, c + 1) ? On : Off, Powered(r, c + 1) ? 3 : 2);

                switch (cell.Type)
                {
                    case ElType.Wire:
                        g.DrawLine(left, rect.Left, mid, rect.Right, mid);
                        break;
                    case ElType.NO:
                    case ElType.NC:
                    case ElType.RisingEdge:
                    case ElType.FallingEdge:
                        DrawContact(g, cell, rect, mid, left, right);
                        break;
                    case ElType.Compare:
                        DrawCompare(g, cell, rect, mid, left, right);
                        break;
                    case ElType.Coil:
                    case ElType.SetCoil:
                    case ElType.ResetCoil:
                        DrawCoil(g, cell, rect, mid, left);
                        break;
                    case ElType.TON:
                    case ElType.TOF:
                    case ElType.TP:
                    case ElType.CTU:
                    case ElType.CTD:
                        DrawBlock(g, cell, rect, mid, left, right, r + 1 < Rung.Rows && Powered(r + 1, c));
                        break;
                }

                if (cell.LinkUp && r > 0)
                    g.DrawLine(right, rect.Right, mid, rect.Right, mid - CellH);
            }

        // With a coil selected, ring in orange whatever stops power reaching it.
        if (!interactive || _selected is not { } s || s.Rung != index || !rung.Grid[s.Row, s.Col].Type.IsCoil())
            return;
        using var orange = new Pen(Color.DarkOrange, 3);
        using var tint = new SolidBrush(Color.FromArgb(45, Color.DarkOrange));
        foreach (var (r, c) in Explain.Blockers(_engine, rung, s.Row, s.Col))
        {
            var area = Rectangle.Inflate(CellRect(top, r, c), -4, -2);
            g.FillRectangle(tint, area);
            g.DrawRectangle(orange, area);
        }
    }

    private void DrawContact(Graphics g, Cell cell, Rectangle rect, int mid, Pen left, Pen right)
    {
        int a = rect.X + CellW / 2 - 8, b = rect.X + CellW / 2 + 8;
        g.DrawLine(left, rect.Left, mid, a, mid);
        g.DrawLine(right, b, mid, rect.Right, mid);
        bool edge = cell.Type is ElType.RisingEdge or ElType.FallingEdge;
        // An edge contact is only closed for the single scan in which the bit changes.
        bool closed = edge ? right.Color == On : _engine!.Read(cell.Tag) == (cell.Type == ElType.NO);
        using var bars = new Pen(closed ? On : Color.Black, 2);
        if (edge)
            g.DrawString(cell.Type == ElType.RisingEdge ? "P" : "N", _bold, Brushes.Black, a + 2, mid - 8);
        g.DrawLine(bars, a, mid - 11, a, mid + 11);
        g.DrawLine(bars, b, mid - 11, b, mid + 11);
        if (cell.Type == ElType.NC) g.DrawLine(bars, a - 3, mid + 10, b + 3, mid - 10);
        DrawName(g, cell.Tag, rect);
    }

    private void DrawCompare(Graphics g, Cell cell, Rectangle rect, int mid, Pen left, Pen right)
    {
        var box = new Rectangle(rect.X + 14, mid - 11, CellW - 28, 22);
        g.FillRectangle(Brushes.WhiteSmoke, box);
        g.DrawRectangle(Pens.Black, box);
        g.DrawLine(left, rect.Left, mid, box.Left, mid);
        g.DrawLine(right, box.Right, mid, rect.Right, mid);
        DrawName(g, cell.Tag, rect);
        using var centre = new StringFormat
        {
            Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        g.DrawString($"{cell.Op} {cell.Limit}", _font, Brushes.Black, box, centre);
        g.DrawString($"now {_engine!.ReadNumber(cell.Tag)}", _font, Brushes.DimGray,
            new RectangleF(rect.X, mid + 13, rect.Width, 15), centre);
    }

    private void DrawCoil(Graphics g, Cell cell, Rectangle rect, int mid, Pen left)
    {
        int cx = rect.X + CellW / 2;
        g.DrawLine(left, rect.Left, mid, cx - 12, mid);
        using var pen = new Pen(_engine!.Read(cell.Tag) ? On : Color.Black, 2);
        g.DrawArc(pen, cx - 12, mid - 12, 14, 24, 90, 180);
        g.DrawArc(pen, cx - 2, mid - 12, 14, 24, 270, 180);
        if (cell.Type != ElType.Coil)
            g.DrawString(cell.Type == ElType.SetCoil ? "S" : "R", _bold, Brushes.Black, cx - 6, mid - 8);
        DrawName(g, cell.Tag, rect);
    }

    private void DrawBlock(Graphics g, Cell cell, Rectangle rect, int mid, Pen left, Pen right, bool reset)
    {
        bool counter = cell.Type.IsCounter();
        var box = new Rectangle(rect.X + 14, rect.Y + 15, CellW - 28, counter ? CellH + 30 : CellH - 21);
        g.FillRectangle(Brushes.WhiteSmoke, box);
        g.DrawRectangle(Pens.Black, box);
        g.DrawLine(left, rect.Left, mid, box.Left, mid);
        g.DrawLine(right, box.Right, mid, rect.Right, mid);
        DrawName(g, cell.Tag, rect);

        using var centre = new StringFormat { Alignment = StringAlignment.Center };
        if (counter)
        {
            using var r = new Pen(reset ? On : Off, reset ? 3 : 2);
            g.DrawLine(r, rect.Left, mid + CellH, box.Left, mid + CellH);
            bool up = cell.Type == ElType.CTU;
            g.DrawString(up ? "CU" : "CD", _font, Brushes.Black, box.X + 2, mid - 8);
            g.DrawString(up ? "R" : "LD", _font, Brushes.Black, box.X + 2, mid + CellH - 8);
            int cv = _engine!.Counters.TryGetValue(cell.Tag, out var n) ? n.Cv : 0;
            g.DrawString(cell.Type.ToString(), _bold, Brushes.Black, new RectangleF(box.X, mid + 12, box.Width, 16), centre);
            g.DrawString($"{cv} / {cell.Pv}", _font, Brushes.Black,
                new RectangleF(box.X, mid + 28, box.Width, 16), centre);
        }
        else
        {
            int et = _engine!.Timers.TryGetValue(cell.Tag, out var t) ? t.EtMs : 0;
            g.DrawString(cell.Type.ToString(), _bold, Brushes.Black, new RectangleF(box.X, box.Y + 3, box.Width, 16), centre);
            g.DrawString($"{et}/{cell.PtMs}", _font, Brushes.Black,
                new RectangleF(box.X - 6, box.Y + 21, box.Width + 12, 16), centre);
        }
    }

    private void DrawName(Graphics g, string name, Rectangle rect)
    {
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        g.DrawString(name.Length == 0 ? "???" : name, _font, name.Length == 0 ? Brushes.Red : Brushes.Black,
            new RectangleF(rect.X, rect.Y, rect.Width, 15), format);
    }

    // ----- Mouse and keyboard -----

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        var hit = HitTest(e.Location);
        // The title line of a rung selects the whole rung, and dragging it moves the rung.
        _headerDown = HeaderAt(e.Location);
        if (_headerDown >= 0) hit = new Hit(_headerDown, 0, 0);
        _selected = hit;
        _mouseDownAt = e.Location;
        _mouseDownHit = hit;
        ValuesChanged?.Invoke(); // the status bar explains the selected coil
        Invalidate();
        if (hit is null || _headerDown >= 0 || !Running) return;

        var cell = CellAt(hit);
        if (!cell.Type.IsContact()) return;
        var tag = _engine!.Project.FindTag(cell.Tag);
        if (tag is not { Type: TagType.Input }) return;
        _engine.Project.SetValue(tag, !tag.Value);
        ValuesChanged?.Invoke();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _mouseDownHit = null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = !Running && HeaderAt(e.Location) >= 0 ? Cursors.SizeNS : Cursors.Default;
        ShowDescription(e.Location);
        if (Running || e.Button != MouseButtons.Left || _mouseDownHit is not { } from) return;
        var drag = SystemInformation.DragSize;
        if (Math.Abs(e.X - _mouseDownAt.X) < drag.Width && Math.Abs(e.Y - _mouseDownAt.Y) < drag.Height) return;
        _mouseDownHit = null;
        if (_headerDown >= 0)
        {
            DoDragDrop(new MovingRung(_headerDown), DragDropEffects.Move);
            EndDrag();
            return;
        }
        if (!CellAt(from).IsElement) return;
        DoDragDrop(new Moving(from), DragDropEffects.Move | DragDropEffects.Copy);
        EndDrag();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (Running || HitTest(e.Location) is not { } hit) return;
        var cell = CellAt(hit);
        if (cell.IsElement) CellEditRequested?.Invoke(cell);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Control && e.KeyCode is Keys.D0 or Keys.NumPad0) SetZoom(1);
        if (e.KeyCode != Keys.Delete || Running || _selected is not { } s || _engine is null) return;
        if (RungEditor.Delete(_engine.Project.Rungs[s.Rung], s.Row, s.Col)) NotifyEdited();
    }

    // ----- Drag and drop -----

    private static object? DragPayload(DragEventArgs e) =>
        e.Data?.GetData(typeof(Moving)) ?? (e.Data?.GetData(typeof(Tool)) is Tool tool ? tool : null);

    private bool CanDrop(Hit hit)
    {
        var rung = _engine!.Project.Rungs[hit.Rung];
        switch (_dragData)
        {
            case Tool.Branch:
                return hit.Row > 0 && !RungEditor.IsReserved(rung, hit.Row, hit.Col)
                    && !rung.Grid[hit.Row, hit.Col].Type.IsCoil();
            case Tool tool:
                return RungEditor.CanPlace(rung, hit.Row, hit.Col, ToElement(tool));
            case Moving m:
                return m.From != hit && RungEditor.CanPlace(rung, hit.Row, hit.Col, CellAt(m.From).Type);
            default:
                return false;
        }
    }

    private static ElType ToElement(Tool tool) => Enum.Parse<ElType>(tool.ToString());

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        if (!Running && _engine is not null && e.Data?.GetData(typeof(MovingRung)) is MovingRung)
        {
            _insertAt = InsertIndex(PointToClient(new Point(e.X, e.Y)));
            e.Effect = DragDropEffects.Move;
            Invalidate();
            return;
        }
        _dragData = Running || _engine is null ? null : DragPayload(e);
        _dropTarget = HitTest(PointToClient(new Point(e.X, e.Y)));
        bool ok = _dragData is not null && _dropTarget is not null && CanDrop(_dropTarget);
        bool copy = _dragData is Tool || (e.KeyState & 8) != 0; // 8 = Ctrl
        e.Effect = !ok ? DragDropEffects.None : copy ? DragDropEffects.Copy : DragDropEffects.Move;
        Invalidate();
    }

    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        EndDrag();
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (e.Data?.GetData(typeof(MovingRung)) is MovingRung moved)
        {
            int at = InsertIndex(PointToClient(new Point(e.X, e.Y)));
            EndDrag();
            if (Running || _engine is null || !RungEditor.MoveRung(_engine.Project, moved.From, at)) return;
            _selected = new Hit(at > moved.From ? at - 1 : at, 0, 0);
            Focus();
            NotifyEdited();
            return;
        }
        var data = DragPayload(e);
        var hit = HitTest(PointToClient(new Point(e.X, e.Y)));
        EndDrag();
        if (Running || _engine is null || hit is null || data is null) return;

        var project = _engine.Project;
        var rung = project.Rungs[hit.Rung];
        Cell? added = null;
        bool changed = false;

        if (data is Tool.Branch)
        {
            bool emptyRow = Enumerable.Range(0, Rung.Cols).All(c => rung.Grid[hit.Row, c].IsEmpty);
            changed = emptyRow
                ? RungEditor.Place(rung, hit.Row, hit.Col, new Cell { Type = ElType.Wire })
                : RungEditor.ToggleLink(rung, hit.Row, hit.Col);
        }
        else if (data is Tool tool)
        {
            var cell = new Cell { Type = ToElement(tool) };
            if (cell.Type.IsTimer()) { cell.Tag = RungEditor.NextInstanceName(project, "T"); cell.PtMs = 1000; }
            if (cell.Type.IsCounter()) { cell.Tag = RungEditor.NextInstanceName(project, "C"); cell.Pv = 3; }
            if (cell.Type == ElType.Compare) cell.Op = ">=";
            changed = RungEditor.Place(rung, hit.Row, hit.Col, cell);
            if (changed && tool is not Tool.Wire) added = rung.Grid[hit.Row, hit.Col];
        }
        else if (data is Moving m)
        {
            bool copy = (e.KeyState & 8) != 0;
            var cell = CellAt(m.From).Clone();
            if (copy && cell.Type.IsBlock())
                cell.Tag = RungEditor.NextInstanceName(project, cell.Type.IsTimer() ? "T" : "C");
            changed = RungEditor.Move(project.Rungs[m.From.Rung], m.From.Row, m.From.Col,
                rung, hit.Row, hit.Col, cell, copy);
        }

        if (!changed) return;
        _selected = hit;
        Focus();
        NotifyEdited();
        // Ask for a tag right after dropping a new contact or coil.
        if (added is not null && (added.Type.IsContact() || added.Type.IsCoil() || added.Type == ElType.Compare))
            BeginInvoke(() => CellEditRequested?.Invoke(added));
    }

    private void EndDrag()
    {
        _dragData = null;
        _dropTarget = null;
        _insertAt = -1;
        Invalidate();
    }

    /// <summary>The rung whose title line is under the mouse, or -1.</summary>
    private int HeaderAt(Point client)
    {
        if (_engine is null) return -1;
        float y = (client.Y - AutoScrollPosition.Y) / Zoom;
        int top = TopMargin;
        for (int i = 0; i < _engine.Project.Rungs.Count; i++)
        {
            if (y >= top && y < top + HeaderH) return i;
            top += RungHeight(_engine.Project.Rungs[i]);
        }
        return -1;
    }

    /// <summary>Where a dragged rung would land: before the first rung whose middle is below the mouse.</summary>
    private int InsertIndex(Point client)
    {
        float y = (client.Y - AutoScrollPosition.Y) / Zoom;
        int top = TopMargin;
        for (int i = 0; i < _engine!.Project.Rungs.Count; i++)
        {
            int h = RungHeight(_engine.Project.Rungs[i]);
            if (y < top + h / 2) return i;
            top += h;
        }
        return _engine.Project.Rungs.Count;
    }

    private void NotifyEdited()
    {
        Relayout();
        Edited?.Invoke();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _font.Dispose(); _bold.Dispose(); _tip.Dispose(); }
        base.Dispose(disposing);
    }
}
