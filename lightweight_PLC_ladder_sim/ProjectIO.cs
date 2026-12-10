using System.Text.Json;
using System.Text.Json.Serialization;

namespace LadderSim;

/// <summary>Reads and writes the .ladder.json format.</summary>
public static class ProjectIO
{
    private sealed class FileDto
    {
        public List<TagDto>? Tags { get; set; }
        public List<RungDto>? Rungs { get; set; }
        public List<CylinderDto>? Cylinders { get; set; }
    }

    private sealed class CylinderDto
    {
        public string? Name { get; set; }
        public ValveType Valve { get; set; }
        public string? ExtendOutput { get; set; }
        public string? RetractOutput { get; set; }
        public string? RetractedSensor { get; set; }
        public string? ExtendedSensor { get; set; }
        public int TravelMs { get; set; } = 1000;
    }

    private sealed class TagDto
    {
        public string? Name { get; set; }
        public TagType Type { get; set; } = TagType.Memory;
        public int Init { get; set; }
        public string? Opposite { get; set; }
        public string? Description { get; set; }
    }

    private sealed class RungDto
    {
        public string? Comment { get; set; }
        public List<CellDto>? Cells { get; set; }
    }

    private sealed class CellDto
    {
        public int R { get; set; }
        public int C { get; set; }
        public ElType Type { get; set; }
        public string? Tag { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Pt { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Pv { get; set; }
        public string? Op { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Value { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool LinkUp { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(Project project)
    {
        var dto = new FileDto
        {
            Cylinders = project.Cylinders.Count == 0 ? null : project.Cylinders.Select(c => new CylinderDto
            {
                Name = c.Name, Valve = c.Valve, TravelMs = c.TravelMs,
                ExtendOutput = c.ExtendOutput, RetractOutput = c.RetractOutput,
                RetractedSensor = c.RetractedSensor, ExtendedSensor = c.ExtendedSensor,
            }).ToList(),
            Tags = project.Tags.Select(t => new TagDto
            {
                Name = t.Name, Type = t.Type, Init = t.Init,
                Opposite = t.Opposite.Length == 0 ? null : t.Opposite,
                Description = t.Description.Length == 0 ? null : t.Description,
            }).ToList(),
            Rungs = project.Rungs.Select(rung =>
            {
                var cells = new List<CellDto>();
                for (int r = 0; r < Rung.Rows; r++)
                    for (int c = 0; c < Rung.Cols; c++)
                    {
                        var cell = rung.Grid[r, c];
                        if (cell.IsEmpty) continue;
                        cells.Add(new CellDto
                        {
                            R = r, C = c, Type = cell.Type,
                            Tag = cell.Tag.Length == 0 ? null : cell.Tag,
                            Pt = cell.PtMs, Pv = cell.Pv, LinkUp = cell.LinkUp,
                            Op = cell.Op.Length == 0 ? null : cell.Op, Value = cell.Limit,
                        });
                    }
                return new RungDto { Comment = rung.Comment, Cells = cells };
            }).ToList(),
        };
        return JsonSerializer.Serialize(dto, Options);
    }

    /// <exception cref="InvalidDataException">The text is not a valid project.</exception>
    public static Project FromJson(string json)
    {
        FileDto? dto;
        try { dto = JsonSerializer.Deserialize<FileDto>(json, Options); }
        catch (JsonException ex) { throw new InvalidDataException($"Not a valid ladder file: {ex.Message}", ex); }
        if (dto?.Rungs is null) throw new InvalidDataException("Not a valid ladder file: no rungs found.");

        var project = new Project();
        foreach (var t in dto.Tags ?? new())
        {
            if (t is null || string.IsNullOrWhiteSpace(t.Name) || project.FindTag(t.Name) is not null) continue;
            project.Tags.Add(new Tag
            {
                Name = t.Name, Type = t.Type, Init = t.Init, Value = t.Init != 0, Description = t.Description ?? "",
            });
        }
        // Pair opposites once every tag exists.
        foreach (var t in dto.Tags ?? new())
            if (t?.Name is { } name && t.Opposite is { } opposite
                && project.FindTag(name) is { Opposite: "" } a && project.FindTag(opposite) is { Opposite: "" } b)
            {
                project.SetOpposite(a, b);
                a.Value = a.Init != 0;
                b.Value = b.Init != 0;
            }
        foreach (var r in dto.Rungs)
        {
            if (r is null) throw new InvalidDataException("Not a valid ladder file: empty rung entry.");
            var rung = new Rung { Comment = r.Comment ?? "" };
            foreach (var c in r.Cells ?? new())
            {
                if (c is null || c.R < 0 || c.R >= Rung.Rows || c.C < 0 || c.C >= Rung.Cols)
                    throw new InvalidDataException(
                        $"Not a valid ladder file: cell outside the {Rung.Rows} x {Rung.Cols} grid.");
                if (!Enum.IsDefined(c.Type))
                    throw new InvalidDataException("Not a valid ladder file: unknown element type.");
                rung.Grid[c.R, c.C] = new Cell
                {
                    Type = c.Type, Tag = c.Tag ?? "", PtMs = c.Pt, Pv = c.Pv, LinkUp = c.LinkUp,
                    Op = c.Op ?? "", Limit = c.Value,
                };
            }
            project.Rungs.Add(rung);
        }
        foreach (var c in dto.Cylinders ?? new())
        {
            if (c is null || !Enum.IsDefined(c.Valve))
                throw new InvalidDataException("Not a valid ladder file: bad cylinder entry.");
            project.Cylinders.Add(new Cylinder
            {
                Name = c.Name ?? "", Valve = c.Valve, TravelMs = c.TravelMs,
                ExtendOutput = c.ExtendOutput ?? "", RetractOutput = c.RetractOutput ?? "",
                RetractedSensor = c.RetractedSensor ?? "", ExtendedSensor = c.ExtendedSensor ?? "",
            });
        }
        project.EnsureTags();
        return project;
    }

    public static void Save(Project project, string path) => File.WriteAllText(path, ToJson(project));

    public static Project Load(string path) => FromJson(File.ReadAllText(path));
}
