namespace LadderSim;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        var form = new MainForm();
        string autosave = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LadderSim", "autosave.ladder.json");
        form.Shown += (_, _) => form.EnableAutosave(autosave, () => MessageBox.Show(form,
            "Ladder Sim did not close properly last time. Get your unsaved work back?",
            "Ladder Sim", MessageBoxButtons.YesNo) == DialogResult.Yes);
        Application.Run(form);
    }
}
