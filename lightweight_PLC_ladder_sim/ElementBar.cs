using System.Drawing.Drawing2D;

namespace LadderSim;

/// <summary>Icon bar of ladder elements, like the one in TIA Portal. Drag an icon onto a rung.</summary>
public static class ElementBar
{
    private static readonly (Tool Tool, string Tip)[] Items =
    {
        (Tool.NO, "NO contact"), (Tool.NC, "NC contact"),
        (Tool.RisingEdge, "Rising edge contact (P)"), (Tool.FallingEdge, "Falling edge contact (N)"),
        (Tool.Coil, "Coil"), (Tool.SetCoil, "Set coil"), (Tool.ResetCoil, "Reset coil"),
        (Tool.TON, "TON on-delay timer"), (Tool.TOF, "TOF off-delay timer"), (Tool.TP, "TP pulse timer"),
        (Tool.CTU, "CTU count-up counter"), (Tool.CTD, "CTD count-down counter"), (Tool.Compare, "Compare"),
        (Tool.Branch, "Branch"), (Tool.Wire, "Wire"),
    };

    public static ToolStrip Create()
    {
        var strip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
        float zoom = strip.DeviceDpi / 96f;
        strip.ImageScalingSize = new Size((int)(32 * zoom), (int)(22 * zoom));
        foreach (var (tool, tip) in Items)
        {
            var button = new ToolStripButton(tip, Icon(tool, zoom))
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                ToolTipText = $"{tip} (drag onto a rung)",
                Margin = new Padding(1),
            };
            button.MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) strip.DoDragDrop(tool, DragDropEffects.Copy);
            };
            strip.Items.Add(button);
        }
        return strip;
    }

    private static Bitmap Icon(Tool tool, float zoom)
    {
        var bitmap = new Bitmap((int)(32 * zoom), (int)(22 * zoom));
        using var g = Graphics.FromImage(bitmap);
        g.ScaleTransform(zoom, zoom);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var pen = new Pen(Color.Black, 1.6f);
        using var font = new Font("Segoe UI", 7.5f, FontStyle.Bold, GraphicsUnit.Point);

        switch (tool)
        {
            case Tool.NO:
            case Tool.NC:
            case Tool.RisingEdge:
            case Tool.FallingEdge:
                g.DrawLine(pen, 2, 11, 10, 11);
                g.DrawLine(pen, 22, 11, 30, 11);
                g.DrawLine(pen, 10, 3, 10, 19);
                g.DrawLine(pen, 22, 3, 22, 19);
                if (tool == Tool.NC) g.DrawLine(pen, 7, 19, 25, 3);
                if (tool is Tool.RisingEdge or Tool.FallingEdge)
                    using (var middle = new StringFormat
                           { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(tool == Tool.RisingEdge ? "P" : "N", font, Brushes.Black,
                            new RectangleF(0, 3, 32, 17), middle);
                break;
            case Tool.Coil:
            case Tool.SetCoil:
            case Tool.ResetCoil:
                g.DrawLine(pen, 2, 11, 7, 11);
                g.DrawLine(pen, 25, 11, 30, 11);
                g.DrawArc(pen, 7, 3, 8, 16, 90, 180);
                g.DrawArc(pen, 17, 3, 8, 16, 270, 180);
                if (tool != Tool.Coil)
                    using (var middle = new StringFormat
                           { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(tool == Tool.SetCoil ? "S" : "R", font, Brushes.Black,
                            new RectangleF(0, 3, 32, 17), middle);
                break;
            case Tool.TON:
            case Tool.TOF:
            case Tool.TP:
            case Tool.CTU:
            case Tool.CTD:
                g.DrawRectangle(pen, 2, 3, 28, 16);
                using (var centre = new StringFormat
                       { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(tool.ToString(), font, Brushes.Black, new RectangleF(0, 3, 32, 17), centre);
                break;
            case Tool.Compare:
                g.DrawRectangle(pen, 2, 3, 28, 16);
                using (var middle = new StringFormat
                       { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(">=", font, Brushes.Black, new RectangleF(0, 3, 32, 17), middle);
                break;
            case Tool.Branch:
                g.DrawLine(pen, 2, 6, 30, 6);
                g.DrawLines(pen, new[] { new Point(8, 6), new Point(8, 17), new Point(24, 17), new Point(24, 6) });
                break;
            case Tool.Wire:
                g.DrawLine(pen, 2, 11, 30, 11);
                break;
        }
        return bitmap;
    }
}
