using System.ComponentModel;

namespace LadderSim;

/// <summary>Animated picture of each cylinder.</summary>
public sealed class CylinderPanel : ScrollableControl
{
    private const int RowH = 38;
    private Project? _project;

    public CylinderPanel()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Color.White;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    private float Zoom => DeviceDpi / 96f;

    /// <summary>Setting the project resizes the panel and hides it when there are no cylinders.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Project? Project
    {
        get => _project;
        set
        {
            _project = value;
            int count = _project?.Cylinders.Count ?? 0;
            Visible = count > 0;
            Height = (int)((Math.Min(count, 3) * RowH + 4) * Zoom);
            AutoScrollMinSize = new Size(0, (int)(count * RowH * Zoom));
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_project is null) return;
        var g = e.Graphics;
        g.TranslateTransform(0, AutoScrollPosition.Y);
        g.ScaleTransform(Zoom, Zoom);

        for (int i = 0; i < _project.Cylinders.Count; i++)
        {
            var cylinder = _project.Cylinders[i];
            int y = i * RowH + 4;
            g.DrawString(cylinder.Name, Font, Brushes.Black, 4, y + 8);
            if (cylinder.Valve == ValveType.OnOffSolenoid)
            {
                DrawSolenoid(g, y, cylinder.Position > 0);
                continue;
            }

            var barrel = new Rectangle(80, y + 4, 130, 22);
            int piston = barrel.X + 4 + (int)(cylinder.Position * (barrel.Width - 14));
            // Rod, then piston, then the barrel outline on top.
            g.FillRectangle(Brushes.Silver, piston, y + 12, barrel.Width, 6);
            g.FillRectangle(Brushes.SteelBlue, piston, barrel.Y + 2, 6, barrel.Height - 3);
            g.DrawRectangle(Pens.Black, barrel);

            Lamp(g, barrel.X, y + 28, cylinder.RetractedSensor);
            Lamp(g, barrel.Right - 8, y + 28, cylinder.ExtendedSensor);
            g.DrawString($"{cylinder.Position * 100:0}%", Font, Brushes.DimGray, 350, y + 8);
        }
    }

    /// <summary>A coil body that fills in, with ON or OFF beside it.</summary>
    private void DrawSolenoid(Graphics g, int y, bool on)
    {
        var body = new Rectangle(80, y + 4, 60, 22);
        using var fill = new SolidBrush(on ? Color.FromArgb(220, 50, 40) : Color.Gainsboro);
        g.FillRectangle(fill, body);
        g.DrawRectangle(Pens.Black, body);
        for (int x = body.X + 10; x < body.Right; x += 10) // windings
            g.DrawLine(Pens.Black, x, body.Y, x - 5, body.Bottom);
        g.DrawString(on ? "ON" : "OFF", Font, on ? Brushes.Black : Brushes.DimGray, body.Right + 10, y + 8);
    }

    private void Lamp(Graphics g, int x, int y, string sensor)
    {
        if (_project!.FindTag(sensor) is not { } tag) return;
        g.FillEllipse(tag.Value ? Brushes.LimeGreen : Brushes.Gainsboro, x, y, 7, 7);
        g.DrawEllipse(Pens.Gray, x, y, 7, 7);
    }
}
