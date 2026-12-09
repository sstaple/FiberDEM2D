#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FDEMCore;

/// <summary>Editable settings and the original text of a random RVE input file.</summary>
public sealed class RandomRVEInputDocument
{
    private static readonly Field<RandomRVEGenerationOptions>[] Required =
    [
        new("r", o => Number(o.FiberRadius)),
        new("Vf", o => Number(o.FiberVolumeFraction)),
        new("nRows", o => Integer(o.NRows)),
        new("nRep", o => Integer(o.NRepetitions))
    ];

    private static readonly Field<RandomRVEGenerationOptions>[] Optional =
    [
        new("MinSpacing", o => Number(o.MinSpacingBetweenFibers)),
        new("FPerSquare", o => Integer(o.NFibersPerSquare)),
        new("Margin", o => Number(o.SquareMargin)),
        new("MultipleRadii", FormatMixture),
        new("RVEHoverW", o => Number(o.RVEHOverW)),
        new("RVEThickness", o => Number(o.RVEThickness)),
        new("ConDamp", o => Number(o.ContactDampingCoeff)),
        new("GlobDamp", o => Number(o.GlobalDampingCoeff)),
        new("IncrDamp", o => Number(o.IncreasingDampingCoeff)),
        new("perKECutoff", o => Number(o.PerKETol)),
        new("MaxSteps", o => Integer(o.NMaxSteps)),
        new("UndampedSteps", o => Integer(o.NUndampedSteps)),
        new("IsNRowsActuallyNFibers", o => o.IsNRowsActuallyNFibers.ToString()),
        new("DoNotAllowOverlaps", o => o.DoNotAllowOverlaps.ToString()),
        new("MinBoundarySpacing", o => Number(o.MinSpacingBetweenFiberAndSolidBoundary)),
        new("BoundaryTypes", o => $"{(o.SolidBoundaryY ? "s" : "p")}/{(o.SolidBoundaryZ ? "s" : "p")}")
    ];

    private static readonly Field<RandomRVEFileOptions>[] Output =
    [
        new("SaveResults", o => o.SaveResults.ToString()),
        new("SaveFinalPositions", o => o.SaveFinalPositions.ToString()),
        new("SaveFinalPositionsWithoutProjections", o => o.SaveFinalPositionsWithoutProjections.ToString()),
        new("SaveVfStatistics", o => o.SaveVfStatistics.ToString()),
        new("SaveConnectionPlot", o => o.SaveConnectionPlot.ToString()),
        new("FxTMesh", o => o.MeshFamily is { } family ? Integer((int)family) : null),
        new("CrossPly", o => o.CrossPlyThickness is { } thickness ? Number(thickness) : null)
    ];

    private readonly string[] lines;
    private readonly string lineEnding;
    private readonly Dictionary<string, List<int>> fieldLines = new(StringComparer.Ordinal);
    private readonly RandomRVEGenerationOptions original;
    private readonly RandomRVEFileOptions originalFile;

    private RandomRVEInputDocument(string text, string path)
    {
        lineEnding = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" :
            text.Contains('\r') && !text.Contains('\n') ? "\r" : "\n";
        lines = text.ReplaceLineEndings("\n").Split('\n');
        int lineIndex = -1;
        int fieldIndex = 0;

        string[] ReadLine()
        {
            while (++lineIndex < lines.Length)
            {
                if (string.IsNullOrWhiteSpace(lines[lineIndex]))
                    continue;

                string[] tokens = InputFile.SplitInputLine(lines[lineIndex]);
                if (tokens[0].Contains("**", StringComparison.Ordinal))
                    continue;

                string key = fieldIndex < Required.Length ? Required[fieldIndex].Name : tokens[0];
                if (!fieldLines.TryGetValue(key, out List<int>? indices))
                {
                    indices = new List<int>();
                    fieldLines.Add(key, indices);
                }
                indices.Add(lineIndex);
                fieldIndex++;
                return tokens;
            }

            throw new FormatException("The input is missing *END or a required setting.");
        }

        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var reader = new RandomRVEGeneratorInputFile(Path.GetFileName(path), Path.GetDirectoryName(path) ?? "");
            original = reader.ReadOptions(ReadLine);
            originalFile = reader.ReadFileOptions();
        }
        catch (Exception ex)
        {
            int number = Math.Min(lineIndex + 1, lines.Length);
            throw new FormatException($"Line {number}. {ex.Message}", ex);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    public static RandomRVEInputDocument Load(string path) => new(File.ReadAllText(path), path);

    public static RandomRVEInputDocument Create()
    {
        string text = string.Join(Environment.NewLine, "** FDEM RANDOM RVE GENERATOR", "r\t1", "Vf\t0.5",
            "nRows\t5", "nRep\t1", "SaveFinalPositions\tTrue", "*END", "");
        return new RandomRVEInputDocument(text, "RandomRVEInput.txt");
    }

    /// <summary>Returns a copy of the generation options, including options outside the GUI.</summary>
    public RandomRVEGenerationOptions CreateOptions() => original.Copy();

    /// <summary>Returns a copy of the batch output settings.</summary>
    public RandomRVEFileOptions CreateFileOptions() => originalFile with { };

    /// <summary>Updates generation values while preserving the original batch options.</summary>
    public void Save(string path, RandomRVEGenerationOptions options) => Save(path, options, originalFile);

    /// <summary>Updates changed generation and output values in the original format.</summary>
    public void Save(string path, RandomRVEGenerationOptions options, RandomRVEFileOptions fileOptions)
    {
        var updated = (string[])lines.Clone();
        var added = new List<string>();
        UpdateFields(Required.Concat(Optional), original, options);
        UpdateFields(Output, originalFile, fileOptions);

        void UpdateFields<T>(IEnumerable<Field<T>> fields, T baseline, T current)
        {
            foreach (Field<T> field in fields)
            {
                string? value = field.Format(current);
                if (value == field.Format(baseline))
                    continue;

                if (fieldLines.TryGetValue(field.Name, out List<int>? indices))
                {
                    if (value == null)
                    {
                        // A disabled option must not fall back to an earlier occurrence.
                        foreach (int index in indices)
                            updated[index] = "** " + updated[index];
                        continue;
                    }

                    int last = indices[^1];
                    var parts = updated[last].Split('\t');
                    parts[1] = value;
                    updated[last] = string.Join('\t', parts);
                }
                else if (value != null)
                {
                    added.Add($"{field.Name}\t{value}");
                }
            }
        }

        int end = fieldLines["*END"][^1];
        string text = string.Join(lineEnding, updated.Take(end).Concat(added).Concat(updated.Skip(end)));
        string destination = Path.GetFullPath(path);
        string temporaryPath = Path.Combine(Path.GetDirectoryName(destination)!, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporaryPath, text);
            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static string? FormatMixture(RandomRVEGenerationOptions options)
    {
        if (options.MultipleRadii is not { } radii)
            return null;

        string sizes = string.Join("/", radii.Select(Number));
        string shares = string.Join("/", options.MultipleRadiiPercentages.Select(Number));
        return $"{sizes}, {shares}";
    }

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Integer(int value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed record Field<T>(string Name, Func<T, string?> Format);
}
