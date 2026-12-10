using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LadderSim;

/// <summary>Window that graphs inputs and outputs over time.</summary>
internal sealed class ChartForm : Form
{
    private const int LabelW = 130, RowH = 34, AxisH = 24;

    private sealed class Surface : Panel
    {
        public Surface()
        {
            DoubleBuffered = true;
            AutoScroll = true;
            BackColor = Color.White;
            ResizeRedraw = true;
        }
    }

    private readonly TimingRecorder _recorder;
    private readonly Surface _surface = new() { Dock = DockStyle.Fill };

    public ChartForm(TimingRecorder recorder)
    {
        _recorder = recorder;
        Text = "Timing chart (last 30 seconds)";
        ClientSize = new Size(760, 360);
        StartPosition = FormStartPosition.CenterParent;

        var export = new Button { Text = "Export PNG...", AutoSize = true };
        export.Click += (_, _) => Export();
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34 };
        bar.Controls.Add(export);
        Controls.Add(_surface);
        Controls.Add(bar);

        _surface.Paint += (_, e) =>
        {
            e.Graphics.TranslateTransform(0, _surface.AutoScrollPosition.Y);
            Draw(e.Graphics, _surface.ClientSize.Width);
        };
    }

    public void RefreshChart()
    {
        _surface.AutoScrollMinSize = new Size(0, AxisH + _recorder.Names.Count * RowH);
        _surface.Invalidate();
    }

    private void Draw(Graphics g, int width)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_recorder.Samples.Count == 0)
        {
            g.DrawString("Press Run to start recording.", Font, Brushes.DimGray, 12, 12);
            return;
        }

        int plotW = Math.Max(width - LabelW - 12, 50);
        // The chart fills from the left, then scrolls once 30 seconds have passed.
        long start = Math.Max(0, _recorder.NowMs - TimingRecorder.WindowMs);
        float X(long ms) => LabelW + (float)(Math.Max(ms - start, 0) * plotW) / TimingRecorder.WindowMs;

        int bottom = _recorder.Names.Count * RowH;
        for (long s = (start + 4999) / 5000 * 5000; s <= start + TimingRecorder.WindowMs; s += 5000)
        {
            g.DrawLine(Pens.Gainsboro, X(s), 0, X(s), bottom);
            g.DrawString($"{s / 1000}s", Font, Brushes.DimGray, X(s) - 8, bottom + 4);
        }

        using var line = new Pen(Color.FromArgb(0, 140, 60), 2);
        for (int row = 0; row < _recorder.Names.Count; row++)
        {
            int high = row * RowH + 8, low = row * RowH + RowH - 8;
            g.DrawString(_recorder.Names[row], Font, Brushes.Black, 6, high + 2);
            g.DrawLine(Pens.Gainsboro, 0, (row + 1) * RowH, LabelW + plotW, (row + 1) * RowH);

            var points = new List<PointF>();
            for (int i = 0; i < _recorder.Samples.Count; i++)
            {
                var sample = _recorder.Samples[i];
                long until = i + 1 < _recorder.Samples.Count ? _recorder.Samples[i + 1].TimeMs : _recorder.NowMs;
                float y = sample.Values[row] ? high : low;
                points.Add(new PointF(X(sample.TimeMs), y));
                points.Add(new PointF(X(until), y));
            }
            g.DrawLines(line, points.ToArray());
        }
    }

    private void Export()
    {
        using var dialog = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", DefaultExt = "png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var image = RenderBitmap();
            image.Save(dialog.FileName, ImageFormat.Png);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or System.Runtime.InteropServices.ExternalException)
        {
            MessageBox.Show(this, $"Could not save the picture: {ex.Message}", Text);
        }
    }

    public Bitmap RenderBitmap()
    {
        var bitmap = new Bitmap(900, Math.Max(AxisH + _recorder.Names.Count * RowH, 40));
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        Draw(g, bitmap.Width);
        return bitmap;
    }
}
