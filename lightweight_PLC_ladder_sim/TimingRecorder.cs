namespace LadderSim;

/// <summary>Remembers the last 30 seconds of every input and output. No UI code.</summary>
public sealed class TimingRecorder
{
    public const int WindowMs = 30_000;

    public sealed record Sample(long TimeMs, bool[] Values);

    private readonly List<Sample> _samples = new();

    public IReadOnlyList<string> Names { get; private set; } = Array.Empty<string>();
    public IReadOnlyList<Sample> Samples => _samples;
    public long NowMs { get; private set; }

    public void Clear()
    {
        _samples.Clear();
        NowMs = 0;
    }

    public void Record(Project project, int elapsedMs)
    {
        // Inputs first, then outputs.
        var tags = project.Tags.Where(t => t.Type != TagType.Memory).OrderBy(t => t.Type == TagType.Output).ToList();
        var names = tags.Select(t => t.Name).ToArray();
        if (!names.SequenceEqual(Names))
        {
            Clear();
            Names = names;
        }

        NowMs += elapsedMs;
        var values = tags.Select(t => t.Value).ToArray();
        // Only changes are stored, which keeps this small.
        if (_samples.Count == 0 || !_samples[^1].Values.SequenceEqual(values))
            _samples.Add(new Sample(NowMs, values));

        // Drop old changes, keeping the one that was in force at the left edge of the window.
        while (_samples.Count > 1 && _samples[1].TimeMs <= NowMs - WindowMs) _samples.RemoveAt(0);
    }
}
