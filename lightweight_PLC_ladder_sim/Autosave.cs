namespace LadderSim;

/// <summary>
/// A spare copy of unsaved work. It exists only while there are unsaved changes, so finding
/// one at start-up means the app did not close properly.
/// </summary>
// One file for the whole app: two windows open at once would share it.
public sealed class Autosave(string file)
{
    /// <summary>The leftover project text, or null if there is none or it cannot be read.</summary>
    public string? Read()
    {
        try { return File.Exists(file) ? File.ReadAllText(file) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public void Write(string json) => Try(() =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // Write beside it and swap, so a crash mid-write cannot spoil the last good copy.
        File.WriteAllText(file + ".tmp", json);
        File.Move(file + ".tmp", file, overwrite: true);
    });

    public void Delete() => Try(() => File.Delete(file));

    // Autosave is a safety net: if the disk refuses, the app carries on without it.
    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
