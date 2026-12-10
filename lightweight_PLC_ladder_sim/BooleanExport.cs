using System.Text;

namespace LadderSim;

/// <summary>Writes the rungs as boolean lines, for use in reports.</summary>
public static class BooleanExport
{
    // null = never powered, Always = wired straight to the left rail.
    private sealed record Expr(string Text, bool IsOr);
    private static readonly Expr Always = new("1", false);

    public static string ToText(Project project)
    {
        var output = new StringBuilder();
        for (int i = 0; i < project.Rungs.Count; i++)
        {
            var rung = project.Rungs[i];
            output.AppendLine($"// Network {i + 1}: {rung.Comment}");
            var node = new Expr?[Rung.Rows, Rung.Cols + 1];
            for (int r = 0; r < Rung.Rows; r++) node[r, 0] = Always;

            for (int c = 0; c < Rung.Cols; c++)
            {
                for (int r = 0; r < Rung.Rows; r++)
                {
                    var cell = rung.Grid[r, c];
                    var input = node[r, c];
                    switch (cell.Type)
                    {
                        case ElType.Wire:
                            node[r, c + 1] = input;
                            break;
                        case ElType.NO:
                            node[r, c + 1] = And(input, cell.Tag);
                            break;
                        case ElType.NC:
                            node[r, c + 1] = And(input, "!" + cell.Tag);
                            break;
                        case ElType.Compare:
                            node[r, c + 1] = And(input, $"({cell.Tag} {cell.Op} {cell.Limit})");
                            break;
                        case ElType.RisingEdge:
                            node[r, c + 1] = And(input, $"P({cell.Tag})");
                            break;
                        case ElType.FallingEdge:
                            node[r, c + 1] = And(input, $"N({cell.Tag})");
                            break;
                        case ElType.Coil:
                            output.AppendLine($"{cell.Tag} = {input?.Text ?? "0"}");
                            break;
                        case ElType.SetCoil:
                            output.AppendLine($"SET {cell.Tag} when {input?.Text ?? "0"}");
                            break;
                        case ElType.ResetCoil:
                            output.AppendLine($"RESET {cell.Tag} when {input?.Text ?? "0"}");
                            break;
                        case ElType.TON:
                        case ElType.TOF:
                        case ElType.TP:
                            output.AppendLine($"{cell.Tag}: {cell.Type}(IN = {input?.Text ?? "0"}, PT = {cell.PtMs} ms)");
                            node[r, c + 1] = new Expr(cell.Tag + ".Q", false);
                            break;
                        case ElType.CTU:
                        case ElType.CTD:
                            var second = r + 1 < Rung.Rows ? node[r + 1, c] : null;
                            var (first, other) = cell.Type == ElType.CTU ? ("CU", "R") : ("CD", "LD");
                            output.AppendLine($"{cell.Tag}: {cell.Type}({first} = {input?.Text ?? "0"}, " +
                                $"{other} = {second?.Text ?? "0"}, PV = {cell.Pv})");
                            node[r, c + 1] = new Expr(cell.Tag + ".Q", false);
                            break;
                    }
                }

                int start = 0;
                while (start < Rung.Rows)
                {
                    int end = start;
                    while (end + 1 < Rung.Rows && rung.Grid[end + 1, c].LinkUp) end++;
                    Expr? joined = null;
                    for (int r = start; r <= end; r++) joined = Or(joined, node[r, c + 1]);
                    for (int r = start; r <= end; r++) node[r, c + 1] = joined;
                    start = end + 1;
                }
            }
            output.AppendLine();
        }
        return output.ToString();
    }

    private static Expr? And(Expr? left, string term)
    {
        if (left is null) return null;
        if (left == Always) return new Expr(term, false);
        string text = left.IsOr ? $"({left.Text})" : left.Text;
        return new Expr($"{text} & {term}", false);
    }

    private static Expr? Or(Expr? a, Expr? b)
    {
        if (a is null) return b;
        if (b is null || a == b) return a;
        if (a == Always || b == Always) return Always;
        return new Expr($"{Wrap(a)} | {Wrap(b)}", true);

        static string Wrap(Expr e) => !e.IsOr && e.Text.Contains('&') ? $"({e.Text})" : e.Text;
    }
}
