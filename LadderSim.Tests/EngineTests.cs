using LadderSim;
using Xunit;

namespace LadderSim.Tests;

public class EngineTests
{
    private static Cell No(string tag, bool linkUp = false) => new() { Type = ElType.NO, Tag = tag, LinkUp = linkUp };
    private static Cell Nc(string tag) => new() { Type = ElType.NC, Tag = tag };
    private static Cell Coil(string tag) => new() { Type = ElType.Coil, Tag = tag };

    private static Rung Row(params Cell[] cells)
    {
        var rung = new Rung();
        for (int c = 0; c < cells.Length; c++) rung.Grid[0, c] = cells[c];
        return rung;
    }

    private static Engine Make(params Rung[] rungs)
    {
        var project = new Project();
        project.Rungs.AddRange(rungs);
        project.EnsureTags();
        return new Engine(project);
    }

    private static void Set(Engine e, string tag, bool value) => e.Project.FindTag(tag)!.Value = value;

    private static Rung LatchRung()
    {
        var rung = Row(No("START_PB"), Nc("STOP_PB"), Coil("START_LATCH"));
        rung.Grid[1, 0] = No("START_LATCH", linkUp: true);
        return rung;
    }

    [Fact]
    public void Latch_StaysOnAfterPulse_AndStopClearsIt()
    {
        var e = Make(LatchRung());
        e.Scan(50);
        Assert.False(e.Read("START_LATCH"));

        Set(e, "START_PB", true); e.Scan(50);
        Set(e, "START_PB", false); e.Scan(50);
        Assert.True(e.Read("START_LATCH"));

        Set(e, "STOP_PB", true); e.Scan(50);
        Assert.False(e.Read("START_LATCH"));
    }

    [Fact]
    public void Ton_TurnsOnAfterPreset_AndResetsWhenInputDrops()
    {
        var e = Make(Row(No("IN"), new Cell { Type = ElType.TON, Tag = "T1", PtMs = 200 }, Coil("OUT")));
        Set(e, "IN", true);
        e.Scan(50); // IN rises, ET = 0
        for (int i = 0; i < 3; i++) e.Scan(50);
        Assert.False(e.Read("OUT"));
        Assert.Equal(150, e.Timers["T1"].EtMs);

        e.Scan(50);
        Assert.True(e.Read("OUT"));
        Assert.True(e.Read("T1.Q"));

        Set(e, "IN", false); e.Scan(50);
        Assert.Equal(0, e.Timers["T1"].EtMs);
        Assert.False(e.Read("OUT"));
    }

    [Fact]
    public void StepChain_OnlyOneStepOnAtATime()
    {
        static Rung Step(string prev, string go, string self, string next)
        {
            var rung = Row(No(prev), No(go), Nc(next), Coil(self));
            rung.Grid[1, 0] = new Cell { Type = ElType.Wire };
            rung.Grid[1, 0] = No(self);
            rung.Grid[1, 1] = new Cell { Type = ElType.Wire, LinkUp = true };
            return rung;
        }
        var e = Make(Step("S0", "A", "S1", "S2"), Step("S1", "B", "S2", "S3"), Step("S2", "C", "S3", "S4"));
        Set(e, "S0", true);

        Set(e, "A", true); e.Scan(50);
        Set(e, "A", false); Set(e, "S0", false); e.Scan(50);
        Assert.Equal((true, false, false), (e.Read("S1"), e.Read("S2"), e.Read("S3")));

        Set(e, "B", true); e.Scan(50); e.Scan(50);
        Set(e, "B", false); e.Scan(50);
        Assert.Equal((false, true, false), (e.Read("S1"), e.Read("S2"), e.Read("S3")));

        Set(e, "C", true); e.Scan(50); e.Scan(50);
        Set(e, "C", false); e.Scan(50);
        Assert.Equal((false, false, true), (e.Read("S1"), e.Read("S2"), e.Read("S3")));
    }

    [Fact]
    public void DuplicateCoil_IsAnError()
    {
        var e = Make(Row(No("A"), Coil("Y")), Row(No("B"), Coil("Y")));
        var messages = Engine.Validate(e.Project);
        Assert.True(Engine.HasErrors(messages));
        Assert.Contains(messages, m => m.Text.Contains("Duplicate coil: Y"));
    }

    private static Rung CounterRung()
    {
        var rung = Row(No("CU"), new Cell { Type = ElType.CTU, Tag = "C1", Pv = 3 }, Coil("DONE"));
        rung.Grid[1, 0] = No("R");
        return rung;
    }

    [Fact]
    public void Counter_CountsRisingEdges_ResetsAndGoesPastPreset()
    {
        var e = Make(CounterRung());
        void Pulse() { Set(e, "CU", true); e.Scan(50); e.Scan(50); Set(e, "CU", false); e.Scan(50); }

        Pulse(); Pulse();
        Assert.Equal(2, e.Counters["C1"].Cv); // holding CU counts once
        Assert.False(e.Read("C1.Q"));
        Pulse();
        Assert.True(e.Read("C1.Q"));
        Assert.True(e.Read("DONE"));
        Pulse();
        Assert.Equal(4, e.Counters["C1"].Cv);

        Set(e, "R", true); e.Scan(50);
        Assert.Equal(0, e.Counters["C1"].Cv);
        Assert.False(e.Read("C1.Q"));
    }

    [Fact]
    public void Validate_CleanCounter_HasNoMessages() =>
        Assert.Empty(Engine.Validate(Make(CounterRung()).Project));

    [Fact]
    public void Validate_UnwiredReset_IsAWarning()
    {
        var rung = CounterRung();
        rung.Grid[1, 0] = new Cell();
        var messages = Engine.Validate(Make(rung).Project);
        Assert.Contains(messages, m => m.Severity == Severity.Warning && m.Text.Contains("never be reset"));
    }

    [Fact]
    public void Validate_MissingTagAndPreset_AreErrors()
    {
        var messages = Engine.Validate(Make(Row(No(""), new Cell { Type = ElType.TON, Tag = "T1" })).Project);
        Assert.Equal(2, messages.Count(m => m.Severity == Severity.Error));
    }

    [Fact]
    public void Reset_RestoresInitialValuesAndClearsCounters()
    {
        var e = Make(CounterRung());
        e.Project.FindTag("R")!.Init = 0;
        Set(e, "CU", true); e.Scan(50);
        e.Reset();
        Assert.False(e.Read("CU"));
        Assert.Empty(e.Counters);
    }

    [Fact]
    public void Opposites_AreNeverBothOn_AndSurviveSaving()
    {
        var project = Make(Row(No("EXT"), No("RET"), Coil("Y"))).Project;
        project.SetOpposite(project.FindTag("EXT")!, project.FindTag("RET")!);
        var loaded = ProjectIO.FromJson(ProjectIO.ToJson(project));
        var ext = loaded.FindTag("EXT")!;
        var ret = loaded.FindTag("RET")!;

        loaded.SetValue(ext, true);
        loaded.SetValue(ret, true);
        Assert.Equal((false, true), (ext.Value, ret.Value));
        loaded.SetValue(ret, false); // mid-travel: both off
        Assert.Equal((false, false), (ext.Value, ret.Value));
    }

    [Fact]
    public void SetAndResetCoils_LatchTheBit()
    {
        var e = Make(
            Row(No("ON"), new Cell { Type = ElType.SetCoil, Tag = "M" }),
            Row(No("OFF"), new Cell { Type = ElType.ResetCoil, Tag = "M" }));
        Assert.Empty(Engine.Validate(e.Project));

        Set(e, "ON", true); e.Scan(50);
        Set(e, "ON", false); e.Scan(50);
        Assert.True(e.Read("M"));
        Set(e, "OFF", true); e.Scan(50);
        Assert.False(e.Read("M"));
    }

    [Fact]
    public void NormalCoilPlusSetCoil_IsAnError()
    {
        var e = Make(Row(No("A"), Coil("M")), Row(No("B"), new Cell { Type = ElType.SetCoil, Tag = "M" }));
        Assert.True(Engine.HasErrors(Engine.Validate(e.Project)));
    }

    [Fact]
    public void Rename_UpdatesContactsCoilsOppositesAndCylinders()
    {
        var project = Make(LatchRung()).Project;
        project.SetOpposite(project.FindTag("START_PB")!, project.FindTag("STOP_PB")!);
        project.Cylinders.Add(new Cylinder { ExtendOutput = "START_LATCH" });

        Assert.True(project.Rename(project.FindTag("START_LATCH")!, "RUN") is null);
        Assert.True(project.Rename(project.FindTag("START_PB")!, "GO") is null);
        Assert.Equal("RUN", project.Rungs[0].Grid[0, 2].Tag);
        Assert.Equal("RUN", project.Rungs[0].Grid[1, 0].Tag);
        Assert.Equal("RUN", project.Cylinders[0].ExtendOutput);
        Assert.Equal("GO", project.FindTag("STOP_PB")!.Opposite);
        Assert.False(project.Rename(project.FindTag("GO")!, "RUN") is null); // name taken
    }

    [Theory]
    [InlineData(ElType.RisingEdge, true)]
    [InlineData(ElType.FallingEdge, false)]
    public void EdgeContact_PassesPowerForOneScan(ElType type, bool triggerLevel)
    {
        var e = Make(Row(new Cell { Type = type, Tag = "A" }, Coil("Y")));
        Set(e, "A", !triggerLevel); e.Scan(50); e.Scan(50);
        Assert.False(e.Read("Y"));
        Set(e, "A", triggerLevel); e.Scan(50);
        Assert.True(e.Read("Y"));
        e.Scan(50);
        Assert.False(e.Read("Y"));
    }

    [Fact]
    public void Tof_StaysOnForPresetAfterInputDrops()
    {
        var e = Make(Row(No("IN"), new Cell { Type = ElType.TOF, Tag = "T1", PtMs = 100 }, Coil("Y")));
        e.Scan(50);
        Assert.False(e.Read("Y"));
        Set(e, "IN", true); e.Scan(50);
        Assert.True(e.Read("Y"));
        Set(e, "IN", false); e.Scan(50); // IN falls, timing starts
        e.Scan(50);
        Assert.True(e.Read("Y"));
        e.Scan(50);
        Assert.False(e.Read("Y"));
    }

    [Fact]
    public void Tp_GivesFixedPulse_WhateverTheInputDoes()
    {
        var e = Make(Row(No("IN"), new Cell { Type = ElType.TP, Tag = "T1", PtMs = 100 }, Coil("Y")));
        Set(e, "IN", true); e.Scan(50);
        Assert.True(e.Read("Y"));
        Set(e, "IN", false); e.Scan(50);
        Assert.True(e.Read("Y"));
        e.Scan(50);
        Assert.False(e.Read("Y"));
        Set(e, "IN", true); e.Scan(50);
        for (int i = 0; i < 5; i++) e.Scan(50);
        Assert.False(e.Read("Y")); // holding IN does not restart it
    }

    [Fact]
    public void Ctd_LoadsPresetAndCountsDownToZero()
    {
        var rung = Row(No("CD"), new Cell { Type = ElType.CTD, Tag = "C1", Pv = 2 }, Coil("DONE"));
        rung.Grid[1, 0] = No("LD");
        var e = Make(rung);
        void Pulse() { Set(e, "CD", true); e.Scan(50); Set(e, "CD", false); e.Scan(50); }

        Set(e, "LD", true); e.Scan(50); Set(e, "LD", false); e.Scan(50);
        Assert.Equal(2, e.Counters["C1"].Cv);
        Pulse();
        Assert.False(e.Read("DONE"));
        Pulse();
        Assert.True(e.Read("DONE"));
        Pulse();
        Assert.Equal(0, e.Counters["C1"].Cv);
    }

    [Fact]
    public void Compare_ReadsCounterValue_AndIsSaved()
    {
        var e = Make(CounterRung(),
            Row(new Cell { Type = ElType.Compare, Tag = "C1.CV", Op = ">=", Limit = 2 }, Coil("TWO")));
        void Pulse() { Set(e, "CU", true); e.Scan(50); Set(e, "CU", false); e.Scan(50); }
        Pulse();
        Assert.False(e.Read("TWO"));
        Pulse();
        Assert.True(e.Read("TWO"));
        Assert.Empty(Engine.Validate(e.Project));

        var loaded = ProjectIO.FromJson(ProjectIO.ToJson(e.Project)).Rungs[1].Grid[0, 0];
        Assert.Equal((">=", 2), (loaded.Op, loaded.Limit));
    }

    [Fact]
    public void Compare_UnknownValue_IsAnError()
    {
        var e = Make(Row(new Cell { Type = ElType.Compare, Tag = "C9.CV", Op = ">=" }, Coil("Y")));
        Assert.True(Engine.HasErrors(Engine.Validate(e.Project)));
    }

    [Fact]
    public void RemoveTag_OnlyWhenUnused()
    {
        var project = Make(LatchRung()).Project;
        project.Tags.Add(new Tag { Name = "SPARE", Type = TagType.Input });
        project.SetOpposite(project.FindTag("SPARE")!, project.FindTag("STOP_PB")!);

        Assert.False(project.RemoveTag(project.FindTag("START_PB")!));
        Assert.True(project.RemoveTag(project.FindTag("SPARE")!));
        Assert.True(project.FindTag("SPARE") is null);
        Assert.Equal("", project.FindTag("STOP_PB")!.Opposite);
    }

    [Fact]
    public void Json_RoundTrips()
    {
        var project = Make(LatchRung(), CounterRung()).Project;
        string json = ProjectIO.ToJson(project);
        Assert.Equal(json, ProjectIO.ToJson(ProjectIO.FromJson(json)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"rungs\":[null]}")]
    [InlineData("{\"rungs\":[{\"cells\":[{\"r\":99,\"c\":0,\"type\":\"NO\"}]}]}")]
    public void Json_BadInput_ThrowsInvalidData(string json) =>
        Assert.Throws<InvalidDataException>(() => ProjectIO.FromJson(json));
}
