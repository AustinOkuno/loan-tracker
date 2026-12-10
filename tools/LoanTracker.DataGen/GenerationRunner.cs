namespace LoanTracker.DataGen;

using System.Diagnostics;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Generation;
using LoanTracker.DataGen.Model;
using LoanTracker.DataGen.Truth;

internal sealed record GenerationResult(string Lender, string DataPath, int Rows, int Defects, TimeSpan Elapsed)
{
    public double RowsPerSecond => Rows / Math.Max(Elapsed.TotalSeconds, 1e-9);
}

/// <summary>Wires the generator, a lender writer and the truth recorder to streams or files.</summary>
internal static class GenerationRunner
{
    public static GenerationResult Run(LenderDialect dialect, GeneratorOptions options, Stream data, Stream truthManifest, Stream truthLoans)
    {
        ArgumentNullException.ThrowIfNull(dialect);
        ArgumentNullException.ThrowIfNull(options);

        var stopwatch = Stopwatch.StartNew();
        using var truth = new TruthRecorder(dialect, options, truthLoans);
        using (var writer = dialect.CreateWriter(data, options.AsOf))
        {
            writer.WriteStart();
            foreach (var row in DataGenerator.Generate(dialect, options))
            {
                writer.Write(row.Record);
                truth.Add(row);
            }

            writer.WriteEnd();
        }

        truth.WriteManifest(truthManifest);
        stopwatch.Stop();
        return new GenerationResult(dialect.Code, dialect.FileName(options.AsOf), options.Rows, truth.Defects.Count, stopwatch.Elapsed);
    }

    public static GenerationResult RunToDirectory(LenderDialect dialect, GeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(dialect);
        ArgumentNullException.ThrowIfNull(options);

        Directory.CreateDirectory(options.OutputDirectory);
        var dataPath = Path.Combine(options.OutputDirectory, dialect.FileName(options.AsOf));
        using var data = OpenWrite(dataPath);
        using var manifest = OpenWrite(dataPath + TruthRecorder.ManifestSuffix);
        using var loans = OpenWrite(dataPath + TruthRecorder.LoansSuffix);
        var result = Run(dialect, options, data, manifest, loans);
        return result with { DataPath = dataPath };
    }

    private static FileStream OpenWrite(string path) =>
        new(path, FileMode.Create, FileAccess.Write, FileShare.Read, bufferSize: 1 << 16);
}
