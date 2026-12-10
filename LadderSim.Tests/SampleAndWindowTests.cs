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
        Assert.Equal(12, Samples().Length);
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

    /// <summary>Follows the written procedure of Experiment 3, both phases and back again.</summary>
    [Fact]
    public void PusherSample_FollowsTheProcedure()
    {
        var project = ProjectIO.Load(Samples().Single(f => f.Contains("pusher")));
        var e = new Engine(project);
        var seen = new List<string>();
        void RunUntil(string step)
        {
            for (int i = 0; i < 400; i++)
            {
                e.Scan(50);
                var active = Enumerable.Range(1, 7).Select(n => $"S{n}").Where(e.Read).ToList();
                // Between two steps both can be on for one scan; record settled states only.
                if (active.Count == 1 && (seen.Count == 0 || seen[^1] != Describe(active[0])))
                    seen.Add(Describe(active[0]));
                if (active.Count == 1 && active[0] == step) return;
            }
            throw new Exception($"never reached {step}; saw {string.Join(" ", seen)}");
        }
        string Describe(string s) => s;
        string Outputs() => $"magnet {(e.Read("MAGNET") ? 1 : 0)}, feed {(e.Read("FEED_CYLINDER") ? 1 : 0)}";

        project.SetValue(project.FindTag("START_PB")!, true);
        RunUntil("S1"); e.Scan(50);
        Assert.Equal("magnet 1, feed 0", Outputs());
        RunUntil("S2"); e.Scan(50);
        Assert.Equal("magnet 1, feed 1", Outputs());
        RunUntil("S3"); e.Scan(50);
        Assert.Equal("magnet 0, feed 1", Outputs());
        RunUntil("S4"); e.Scan(50);
        Assert.Equal("magnet 0, feed 0", Outputs());
        RunUntil("S1"); // the cycle repeats while the pusher is not fully out

        project.SetValue(project.FindTag("EXT_PUSH")!, true);
        RunUntil("S5"); e.Scan(50);
        Assert.Equal("magnet 0, feed 1", Outputs());
        RunUntil("S6"); e.Scan(50);
        Assert.Equal("magnet 1, feed 1", Outputs());
        RunUntil("S7"); e.Scan(50);
        Assert.Equal("magnet 1, feed 0", Outputs());
        RunUntil("S5"); // reverse phase repeats while the pusher is not fully back

        project.SetValue(project.FindTag("RETR_PUSH")!, true);
        RunUntil("S7");
        RunUntil("S1"); // back to the first phase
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

    [Fact]
    public void Window_StepRunsOneScanAndStaysPaused()
    {
        using var form = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000) };
        form.Show();
        form.OpenFile(Samples().Single(f => f.Contains("Start-stop")), isSample: true);
        form.StepScan();
        Assert.True(form.IsRunning);
        Assert.True(form.IsPaused);
        form.TogglePause();
        Assert.False(form.IsPaused);
        form.TogglePause();
        Assert.True(form.IsPaused);
    }

    [Fact]
    public void Explain_PointsAtTheContactThatBlocksTheCoil()
    {
        var project = ProjectIO.Load(Samples().Single(f => f.Contains("Start-stop")));
        var e = new Engine(project);
        var rung = project.Rungs[0];
        var (row, col) = Enumerable.Range(0, Rung.Cols).Select(c => (0, c))
            .Single(p => rung.Grid[p.Item1, p.c].Type.IsCoil());
        Assert.True(Explain.Coil(e, rung, row, col) is null); // nothing to say before the first scan

        e.Scan(50);
        var blockers = Explain.Blockers(e, rung, row, col);
        Assert.True(blockers.Count > 0);
        foreach (var (r, c) in blockers) Assert.True(e.PowerOf(rung)![r, c]);
        Assert.True(Explain.Coil(e, rung, row, col)!.Contains("must be"));
    }

    [Theory]
    [InlineData(0, 3, "BCA")]
    [InlineData(2, 0, "CAB")]
    [InlineData(0, 2, "BAC")]
    [InlineData(1, 1, "ABC")]
    [InlineData(1, 2, "ABC")]
    public void MoveRung_ReordersRungs(int from, int insertAt, string expected)
    {
        var project = new Project();
        foreach (string name in new[] { "A", "B", "C" })
        {
            var rung = Rung.Blank();
            rung.Comment = name;
            project.Rungs.Add(rung);
        }
        RungEditor.MoveRung(project, from, insertAt);
        Assert.Equal(expected, string.Concat(project.Rungs.Select(r => r.Comment)));
    }

    [Fact]
    public void Zoom_StaysWithinItsLimits()
    {
        using var canvas = new LadderCanvas();
        canvas.SetZoom(5);
        Assert.Equal(2f, canvas.UserZoom);
        canvas.SetZoom(0.1f);
        Assert.Equal(0.5f, canvas.UserZoom);
        canvas.SetZoom(1);
        Assert.Equal(1f, canvas.UserZoom);
    }

    [Fact]
    public void Description_SurvivesSaveAndLoad()
    {
        var project = new Project();
        project.Rungs.Add(Rung.Blank());
        project.Tags.Add(new Tag { Name = "S1", Description = "feeder extends" });
        var loaded = ProjectIO.FromJson(ProjectIO.ToJson(project));
        Assert.Equal("feeder extends", loaded.FindTag("S1")!.Description);
    }

    [Fact]
    public void Autosave_LeftoverWorkIsOfferedBack()
    {
        string file = Path.Combine(Path.GetTempPath(), $"ladder-test-{Guid.NewGuid():N}", "autosave.ladder.json");
        var project = new Project();
        project.Rungs.Add(Rung.Blank());
        project.Tags.Add(new Tag { Name = "RESCUED" });
        new Autosave(file).Write(ProjectIO.ToJson(project));

        using var form = new MainForm();
        bool asked = false;
        form.EnableAutosave(file, () => asked = true);
        Assert.True(asked);
        Assert.True(form.Text.EndsWith("*"));
        Assert.True(new Autosave(file).Read()!.Contains("RESCUED")); // kept until it is saved

        new Autosave(file).Delete();
        Assert.True(new Autosave(file).Read() is null);
        Directory.Delete(Path.GetDirectoryName(file)!);
    }
}
