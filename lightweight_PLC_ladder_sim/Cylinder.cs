namespace LadderSim;

// A double-acting cylinder driven by a solenoid valve. No UI code.

/// <summary>OnOffSolenoid is not a cylinder: just a spring-return solenoid with no sensors.</summary>
public enum ValveType { SingleSolenoid, DoubleSolenoid, ClosedCentre, OnOffSolenoid }

public sealed class Cylinder
{
    public string Name { get; set; } = "";
    public ValveType Valve { get; set; }
    public string ExtendOutput { get; set; } = "";
    /// <summary>Only used by valves with two solenoids.</summary>
    public string RetractOutput { get; set; } = "";
    public string RetractedSensor { get; set; } = "";
    public string ExtendedSensor { get; set; } = "";
    public int TravelMs { get; set; } = 1000;

    /// <summary>0 = fully retracted, 1 = fully extended.</summary>
    public double Position { get; private set; }
    // Where the valve spool sits: +1 extends, -1 retracts, 0 is closed (5/3 only).
    private int _spool = -1;

    public bool HasTwoSolenoids => Valve is ValveType.DoubleSolenoid or ValveType.ClosedCentre;

    public Cylinder Clone() => (Cylinder)MemberwiseClone();

    public void Reset(Project project)
    {
        Position = 0;
        _spool = -1;
        WriteSensors(project);
    }

    public void Step(Project project, int elapsedMs)
    {
        bool extend = project.FindTag(ExtendOutput)?.Value ?? false;
        bool retract = project.FindTag(RetractOutput)?.Value ?? false;

        if (Valve == ValveType.OnOffSolenoid)
        {
            Position = extend ? 1 : 0;          // switches at once
            return;
        }

        if (Valve == ValveType.SingleSolenoid)
            _spool = extend ? 1 : -1;           // the spring pushes the spool back
        else if (Valve == ValveType.ClosedCentre)
            _spool = extend == retract ? 0 : extend ? 1 : -1; // springs centre it, trapping the air
        else if (extend != retract)
            _spool = extend ? 1 : -1;           // with both on or both off the spool stays put

        double move = (double)elapsedMs / Math.Max(TravelMs, 1);
        Position = Math.Clamp(Position + _spool * move, 0, 1);
        // Avoid stopping a hair short of the end because of rounding.
        if (Position > 0.9999) Position = 1;
        if (Position < 0.0001) Position = 0;
        WriteSensors(project);
    }

    private void WriteSensors(Project project)
    {
        if (project.FindTag(RetractedSensor) is { } retracted) retracted.Value = Position <= 0;
        if (project.FindTag(ExtendedSensor) is { } extended) extended.Value = Position >= 1;
    }
}
