namespace LoanTracker.DataGen.Generation;

using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;

/// <summary>Generation pipeline for one lender: fake → format (+noise) → inject. Lazy and I/O free.</summary>
internal static class DataGenerator
{
    public static IEnumerable<GeneratedRow> Generate(LenderDialect dialect, GeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(dialect);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Rows);

        var faker = new LoanFaker(dialect, options.AsOf, options.Seed, options.ChangeRate);
        var formatter = new RecordFormatter(dialect, options.Messy, options.Seed);
        var injector = new DefectInjector(dialect, options.AsOf, options.Rows, options.ErrorRate, options.Seed);
        return Iterate(options.Rows, faker, formatter, injector);
    }

    private static IEnumerable<GeneratedRow> Iterate(int rows, LoanFaker faker, RecordFormatter formatter, DefectInjector injector)
    {
        for (var row = 1; row <= rows; row++)
        {
            var loan = faker.Next(row);
            var record = formatter.Format(loan);
            var defect = injector.Process(loan, record);
            yield return new GeneratedRow(loan, record, defect);
        }
    }
}
