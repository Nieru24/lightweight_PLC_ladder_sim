using LadderSim;
using Xunit;

namespace LadderSim.Tests;

public class EditorTests
{
    private static Cell El(ElType type, string tag) => new() { Type = type, Tag = tag };

    [Fact]
    public void DropBelowElement_MakesWorkingParallelBranch()
    {
        var rung = Rung.Blank();
        Assert.True(RungEditor.Place(rung, 0, 0, El(ElType.NO, "A")));
        Assert.True(RungEditor.Place(rung, 0, 1, El(ElType.NO, "B")));
        Assert.True(RungEditor.Place(rung, 0, 9, El(ElType.Coil, "Y")));
        Assert.True(RungEditor.Place(rung, 1, 1, El(ElType.NO, "C"))); // parallel to B

        var project = new Project();
        project.Rungs.Add(rung);
        project.EnsureTags();
        var e = new Engine(project);
        project.FindTag("A")!.Value = true;
        e.Scan(50);
        Assert.False(e.Read("Y"));
        project.FindTag("C")!.Value = true;
        e.Scan(50);
        Assert.True(e.Read("Y"));
        project.FindTag("A")!.Value = false;
        e.Scan(50);
        Assert.False(e.Read("Y"));
    }

    [Fact]
    public void DropOnElement_InsertsInSeries()
    {
        var rung = Rung.Blank();
        RungEditor.Place(rung, 0, 0, El(ElType.NO, "A"));
        Assert.True(RungEditor.Place(rung, 0, 0, El(ElType.NO, "B")));
        Assert.Equal("B", rung.Grid[0, 0].Tag);
        Assert.Equal("A", rung.Grid[0, 1].Tag);
    }

    [Fact]
    public void NothingGoesAfterACoil()
    {
        var rung = Rung.Blank();
        RungEditor.Place(rung, 0, 4, El(ElType.Coil, "Y"));
        Assert.False(RungEditor.CanPlace(rung, 0, 6, ElType.NO));
        Assert.Equal(ElType.None, rung.Grid[0, 5].Type);
    }

    [Fact]
    public void CounterResetRow_IsWiredToTheBlock_NotToTheRungAbove()
    {
        var rung = Rung.Blank();
        Assert.True(RungEditor.Place(rung, 0, 3, new Cell { Type = ElType.CTU, Tag = "C1", Pv = 3 }));
        Assert.False(RungEditor.CanPlace(rung, 1, 3, ElType.NO)); // reserved by the block
        Assert.True(RungEditor.Place(rung, 1, 0, El(ElType.NO, "R")));
        Assert.Equal(ElType.Wire, rung.Grid[1, 2].Type);
        Assert.False(rung.Grid[1, 0].LinkUp);

        var project = new Project();
        project.Rungs.Add(rung);
        Assert.Empty(Engine.Validate(project));
    }

    [Fact]
    public void Duplicate_RenamesTimersAndTheirReferences()
    {
        var rung = Rung.Blank();
        rung.Comment = "delay";
        rung.Grid[0, 0] = El(ElType.NO, "T1.Q");
        rung.Grid[0, 1] = new Cell { Type = ElType.TON, Tag = "T1", PtMs = 500 };
        var project = new Project();
        project.Rungs.Add(rung);

        var copy = RungEditor.Duplicate(project, rung);
        Assert.Equal("T2", copy.Grid[0, 1].Tag);
        Assert.Equal("T2.Q", copy.Grid[0, 0].Tag);
        Assert.Equal("delay", copy.Comment);
        Assert.Equal("T1", rung.Grid[0, 1].Tag); // original untouched
    }

    [Fact]
    public void ElementBar_HasAButtonForEveryTool()
    {
        using var bar = ElementBar.Create();
        Assert.Equal(Enum.GetValues<Tool>().Length, bar.Items.Count);
    }

    [Fact]
    public void Delete_TurnsElementIntoWireThenNothing()
    {
        var rung = Rung.Blank();
        RungEditor.Place(rung, 0, 0, El(ElType.NO, "A"));
        RungEditor.Delete(rung, 0, 0);
        Assert.Equal(ElType.Wire, rung.Grid[0, 0].Type);
        RungEditor.Delete(rung, 0, 0);
        Assert.Equal(ElType.None, rung.Grid[0, 0].Type);
    }

    [Fact]
    public void FailedMove_LeavesElementWhereItWas()
    {
        var rung = Rung.Blank();
        RungEditor.Place(rung, 0, 0, El(ElType.NO, "A"));
        RungEditor.Place(rung, 0, 4, El(ElType.Coil, "Y"));
        Assert.False(RungEditor.Move(rung, 0, 0, rung, 0, 7, rung.Grid[0, 0].Clone(), copy: false));
        Assert.Equal("A", rung.Grid[0, 0].Tag);
    }

    [Fact]
    public void BooleanExport_WritesBranchAsOr()
    {
        var rung = Rung.Blank();
        RungEditor.Place(rung, 0, 0, El(ElType.NO, "A"));
        RungEditor.Place(rung, 0, 1, El(ElType.NC, "B"));
        RungEditor.Place(rung, 0, 2, El(ElType.Coil, "Y"));
        RungEditor.Place(rung, 1, 0, El(ElType.NO, "Y"));
        var project = new Project();
        project.Rungs.Add(rung);
        Assert.True(BooleanExport.ToText(project).Contains("Y = (A | Y) & !B"));
    }
}
