#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using FDEMCore;
using Fiber2DRVEMetrics;

namespace RandomRVEGenerator;

internal static class RunJournal
{
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FiberDEM2D", "RandomRVEGenerator", "runs.csv");

    private const string Header =
        "run_id,started_utc,status,error,generator_version,metrics_version," +
        "fiber_radius,target_vf,requested_fiber_count,aspect_ratio_h_over_w,boundary_y,boundary_z," +
        "min_fiber_spacing,disallow_overlaps,settings_json," +
        "fiber_count,width_y,height_z,achieved_vf_nominal,generation_seconds," +
        "local_vf_median,local_vf_iqr,fiber_cluster_area_share,matrix_rich_cluster_area_share," +
        "fiber_clusters_per_fiber,matrix_rich_clusters_per_fiber";

    public static void Append(string path, PackingRun run)
    {
        var settings = run.Options;
        var packing = run.Packing;
        var metrics = run.Metrics;
        string status = run.GenerationError != null ? "generation_failed" :
            run.MetricsError != null ? "metrics_unavailable" : "complete";
        object?[] fields =
        [
            run.Id.ToString("N"), run.StartedUtc.ToString("O", CultureInfo.InvariantCulture),
            status, (run.GenerationError ?? run.MetricsError)?.ReplaceLineEndings(" "),
            VersionOf(typeof(RandomRVEGenerationService)), VersionOf(typeof(RVEMetricsService)),
            settings.FiberRadius, settings.FiberVolumeFraction,
            settings.IsNRowsActuallyNFibers ? settings.NRows : (long)settings.NRows * settings.NRows, settings.RVEHOverW,
            settings.SolidBoundaryY ? "solid" : "periodic", settings.SolidBoundaryZ ? "solid" : "periodic",
            settings.MinSpacingBetweenFibers, settings.DoNotAllowOverlaps, JsonSerializer.Serialize(settings),
            packing?.LFibers.Count, packing?.Width, packing?.Height, packing?.FVolFraction, run.Duration.TotalSeconds,
            metrics?.VfMedian, metrics?.VfIqr, metrics?.FCAreaDensity, metrics?.MRCAreaDensity,
            metrics?.FCNumberDensity, metrics?.MRCNumberDensity
        ];

        string row = string.Join(",", fields.Select(FormatField)) + Environment.NewLine;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using FileStream stream = OpenForAppend(path);
        long originalLength = stream.Length;
        stream.Position = originalLength;
        string content = originalLength == 0 ? Header + Environment.NewLine + row : row;
        try
        {
            stream.Write(Encoding.UTF8.GetBytes(content));
            stream.Flush(flushToDisk: true);
        }
        catch (IOException)
        {
            stream.SetLength(originalLength);
            throw;
        }
    }

    private static FileStream OpenForAppend(string path)
    {
        for (int retry = 0; ; retry++)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
            }
            catch (IOException ex) when (retry < 10 && (ex.HResult & 0xffff) is 32 or 33)
            {
                Thread.Sleep(50);
            }
        }
    }

    private static string VersionOf(Type type) =>
        type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? type.Assembly.GetName().Version?.ToString() ?? "";

    private static string FormatField(object? value)
    {
        string text = value switch
        {
            null => "",
            bool flag => flag ? "true" : "false",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };

        return text.IndexOfAny([',', '"', '\r', '\n']) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
