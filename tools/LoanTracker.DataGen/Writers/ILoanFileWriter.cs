namespace LoanTracker.DataGen.Writers;

using LoanTracker.DataGen.Model;

/// <summary>
/// Streams raw records into one lender's file layout. Writers decide layout only, never content:
/// every value comes verbatim from the <see cref="RawRecord"/>. Call order: <see cref="WriteStart"/>,
/// <see cref="Write"/> per record, <see cref="WriteEnd"/>. Disposing flushes but leaves the stream open.
/// </summary>
internal interface ILoanFileWriter : IDisposable
{
    void WriteStart();

    void Write(RawRecord record);

    void WriteEnd();
}
