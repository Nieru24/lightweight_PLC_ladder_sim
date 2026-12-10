using System.Drawing.Imaging;
using LadderSim;
using Xunit;

namespace LadderSim.Tests;

public class SampleAndWindowTests
{
    private static string[] Samples() =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Samples"), "*.ladder.json");

    [Fact]
    public void AllSamples_LoadWithoutErrorsOrWarnings()
    {
        Assert.Equal(11, Samples().Length);
        foreach (string file in Samples())
            Assert.Empty(Engine.Validate(ProjectIO.Load(file)));
    }

    [Fact]
    public void AutoCylinderSample_CyclesAndLightsTheLamp()
    {
        var project = ProjectIO.Load(Samples().Single(f => f.Contains("Auto cylinder")));
        var e = new Engine(project);
        project.SetValue(project.FindTag("RUN")!, true);
        for (int i = 0; i < 200; i++) e.Scan(50); // 10 seconds, about 2 s per stroke
        Assert.True(e.Counters["C1"].Cv >= 3);
        Assert.True(e.Read("THREE_DONE"));
    }

    [Fact]
    public void TwoCylinderSample_RunsInOrder()
    {
        var project = ProjectIO.Load(Samples().Single(f => f.Contains("Two cylinders")));
        var e = new Engine(project);
        void Set(string tag, bool v) { project.SetValue(project.FindTag(tag)!, v); e.Scan(50); e.Scan(50); }
        string Outputs() => $"{(e.Read("CYL_A") ? 1 : 0)}{(e.Read("CYL_B") ? 1 : 0)}";

        Set("START_PB", true); Set("START_PB", false);
        Assert.Equal("10", Outputs());
        Set("A_EXTENDED", true);
        Assert.Equal("11", Outputs());
        Set("B_EXTENDED", true);
        Assert.Equal("00", Outputs());
    }

    /// <summary>Opens the real window off screen. Set LADDER_SHOTS to a folder to keep pictures.</summary>
    [Fact]
    public void Window_OpensEverySample()
    {
        string? shots = Environment.GetEnvironmentVariable("LADDER_SHOTS");
        using var form = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000) };
        form.Show();
        foreach (string file in Samples())
        {
            form.OpenFile(file, isSample: true);
            Application.DoEvents();
            using var picture = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(picture, new Rectangle(Point.Empty, form.Size));
            if (shots is not null)
                picture.Save(Path.Combine(shots, Path.GetFileName(file) + ".png"), ImageFormat.Png);
        }
    }
}
