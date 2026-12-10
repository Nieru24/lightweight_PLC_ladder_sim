using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace LadderSim;

/// <summary>Lamp display of all tags, one column each for inputs, memory and outputs.</summary>
public sealed class IoPanel : ScrollableControl
{
    private const int HeaderH = 22, RowH = 20;

    private static readonly (TagType Type, string Title, Color Lamp)[] Columns =
    {
        (TagType.Input, "Inputs", Color.FromArgb(0, 170, 60)),
        (TagType.Memory, "Memory", Color.FromArgb(240, 170, 0)),
        (TagType.Output, "Outputs", Color.FromArgb(220, 50, 40)),
    };

    private Project? _project;

    /// <summary>Raised after the user clicks an input.</summary>
    public event Action? ValuesChanged;

    public IoPanel()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Color.White;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Project? Project
    {
        get => _project;
        set { _project = value; Relayout(); }
    }

    private float Zoom => DeviceDpi / 96f;

    private List<Tag> TagsOf(TagType type) => _project?.Tags.Where(t => t.Type == type).ToList() ?? new();

    /// <summary>Call when tags are added or change type.</summary>
    public void Relayout()
    {
        int rows = Columns.Max(c => TagsOf(c.Type).Count);
        AutoScrollMinSize = new Size(0, (int)((HeaderH + rows * RowH) * Zoom));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.TranslateTransform(0, AutoScrollPosition.Y);
        g.ScaleTransform(Zoom, Zoom);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float width = ClientSize.Width / Zoom / Columns.Length;

        using var bold = new Font(Font, FontStyle.Bold);
        using var format = new StringFormat
        {
            Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap,
        };
        for (int i = 0; i < Columns.Length; i++)
        {
            var (type, title, colour) = Columns[i];
            float x = i * width;
            g.DrawString(title, bold, Brushes.Black, x + 4, 3);
            var tags = TagsOf(type);
            for (int row = 0; row < tags.Count; row++)
            {
                float y = HeaderH + row * RowH;
                using var fill = new SolidBrush(tags[row].Value ? colour : Color.Gainsboro);
                g.FillEllipse(fill, x + 6, y + 4, 11, 11);
                g.DrawEllipse(Pens.Gray, x + 6, y + 4, 11, 11);
                g.DrawString(tags[row].Name, Font, Brushes.Black, new RectangleF(x + 21, y + 2, width - 23, 16), format);
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _project is null) return;
        float y = (e.Y - AutoScrollPosition.Y) / Zoom - HeaderH;
        int column = e.X * Columns.Length / Math.Max(ClientSize.Width, 1);
        if (y < 0 || column != 0) return; // only inputs can be clicked
        var inputs = TagsOf(TagType.Input);
        int row = (int)(y / RowH);
        if (row >= inputs.Count) return;
        _project.SetValue(inputs[row], !inputs[row].Value);
        ValuesChanged?.Invoke();
    }
}
