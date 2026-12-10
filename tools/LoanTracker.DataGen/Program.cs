using LoanTracker.DataGen;
using LoanTracker.DataGen.Dialects;

// "Today" only matters when --as-of is omitted; go through TimeProvider like the rest of the codebase.
var today = DateOnly.FromDateTime(TimeProvider.System.GetLocalNow().Date);
var parsed = CommandLine.Parse(args, today);

if (parsed.ShowHelp)
{
    Console.WriteLine(CommandLine.Usage);
    return 0;
}

if (parsed.Options is not { } options)
{
    await Console.Error.WriteLineAsync(parsed.Error);
    await Console.Error.WriteLineAsync(CommandLine.Usage);
    return 2;
}

Console.WriteLine(
    $"Generating {options.Rows:N0} rows per lender (seed {options.Seed}, as of {options.AsOf:yyyy-MM-dd}, " +
    $"error rate {options.ErrorRate:P1}{(options.Messy ? ", messy" : "")}) into {Path.GetFullPath(options.OutputDirectory)}");

foreach (var code in options.Lenders)
{
    var result = GenerationRunner.RunToDirectory(LenderDialect.For(code), options);
    var size = new FileInfo(result.DataPath).Length / 1024d / 1024d;
    Console.WriteLine(
        $"  {result.Lender,-5} {Path.GetFileName(result.DataPath),-32} {result.Rows,10:N0} rows  {result.Defects,8:N0} defects  " +
        $"{size,8:N1} MB  {result.Elapsed.TotalSeconds,6:N2} s  {result.RowsPerSecond,10:N0} rows/s");
}

return 0;
