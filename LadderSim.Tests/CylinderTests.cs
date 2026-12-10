using LadderSim;
using Xunit;

namespace LadderSim.Tests;

public class CylinderTests
{
    private static (Engine, Cylinder) Make(ValveType valve)
    {
        var project = new Project();
        var cylinder = new Cylinder
        {
            Name = "A", Valve = valve, TravelMs = 100, ExtendOutput = "EXT", RetractOutput = "RET",
            RetractedSensor = "IN", ExtendedSensor = "OUT",
        };
        project.Cylinders.Add(cylinder);
        project.EnsureTags();
        return (new Engine(project), cylinder);
    }

    private static void Set(Engine e, string tag, bool value) => e.Project.FindTag(tag)!.Value = value;

    [Fact]
    public void SingleSolenoid_ExtendsWhileOn_AndSpringsBack()
    {
        var (e, c) = Make(ValveType.SingleSolenoid);
        Assert.True(e.Read("IN"));
        Set(e, "EXT", true);
        e.Scan(50);
        Assert.Equal((false, false), (e.Read("IN"), e.Read("OUT"))); // mid-stroke
        e.Scan(50);
        Assert.True(e.Read("OUT"));
        Set(e, "EXT", false);
        e.Scan(100);
        Assert.Equal(0.0, c.Position);
        Assert.True(e.Read("IN"));
    }

    [Fact]
    public void DoubleSolenoid_KeepsGoingAfterAPulse_AndHolds()
    {
        var (e, c) = Make(ValveType.DoubleSolenoid);
        Set(e, "EXT", true); e.Scan(10);
        Set(e, "EXT", false); e.Scan(200);
        Assert.Equal(1.0, c.Position);
        e.Scan(200);
        Assert.True(e.Read("OUT"));
        Set(e, "RET", true); e.Scan(200);
        Assert.True(e.Read("IN"));
    }

    [Fact]
    public void ClosedCentre_StopsMidStroke()
    {
        var (e, c) = Make(ValveType.ClosedCentre);
        Set(e, "EXT", true); e.Scan(50);
        Set(e, "EXT", false); e.Scan(500);
        Assert.Equal(0.5, c.Position);
        Set(e, "RET", true); e.Scan(500);
        Assert.Equal(0.0, c.Position);
    }

    [Fact]
    public void RemovingACylinder_RemovesItsTags_ButKeepsOnesTheLadderUses()
    {
        var (e, _) = Make(ValveType.DoubleSolenoid);
        var rung = Rung.Blank();
        rung.Grid[0, 0] = new Cell { Type = ElType.NO, Tag = "OUT" };
        e.Project.Rungs.Add(rung);

        e.Project.ReplaceCylinders(new List<Cylinder>());
        Assert.Equal("OUT", string.Join(",", e.Project.Tags.Select(t => t.Name)));
    }

    [Fact]
    public void OnOffSolenoid_FollowsItsOutput_AndNeedsNoSensors()
    {
        var project = new Project();
        var solenoid = new Cylinder { Name = "S", Valve = ValveType.OnOffSolenoid, ExtendOutput = "Y" };
        project.Cylinders.Add(solenoid);
        project.EnsureTags();
        var e = new Engine(project);
        Assert.Equal(1, project.Tags.Count);
        Assert.Empty(Engine.Validate(project));

        Set(e, "Y", true); e.Scan(10);
        Assert.Equal(1.0, solenoid.Position);
        Set(e, "Y", false); e.Scan(10);
        Assert.Equal(0.0, solenoid.Position);
    }

    [Fact]
    public void SensorsCannotBeClicked_AndCylindersAreSaved()
    {
        var (e, _) = Make(ValveType.DoubleSolenoid);
        e.Project.SetValue(e.Project.FindTag("OUT")!, true);
        Assert.False(e.Read("OUT"));
        e.Project.Rungs.Add(Rung.Blank());
        string json = ProjectIO.ToJson(e.Project);
        Assert.Equal(json, ProjectIO.ToJson(ProjectIO.FromJson(json)));
        Assert.Equal(1, ProjectIO.FromJson(json).Cylinders.Count);
    }
}
