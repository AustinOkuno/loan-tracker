namespace LoanTracker.Infrastructure.Importing;

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using LoanTracker.Domain.Entities;

/// <summary>
/// A 64-bit fingerprint of a loan's policy set, stored on the loan (<c>loans.policy_set_hash</c>) so a
/// re-import can tell "same policies as last time" without reading <c>insurance_policies</c>. Order
/// independent (the set is canonically sorted first) and stable across processes (SHA-256, not
/// <see cref="object.GetHashCode"/>). A collision would only mean a changed policy set is kept as it
/// was, at a probability of about 2^-64 per changed loan.
/// </summary>
internal static class PolicySetHash
{
    public static long Compute(ICollection<InsurancePolicy> policies)
    {
        ArgumentNullException.ThrowIfNull(policies);
        var ordered = new InsurancePolicy[policies.Count];
        policies.CopyTo(ordered, 0);
        Array.Sort(ordered, Compare);

        // Length-prefixed fields, so ("AB","C") and ("A","BC") cannot serialize to the same bytes.
        var buffer = new ArrayBufferWriterLite(256);
        buffer.WriteInt32(ordered.Length);
        foreach (var p in ordered)
        {
            buffer.WriteInt32((int)p.CoverageType);
            buffer.WriteString(p.Carrier);
            buffer.WriteString(p.PolicyNumber);
            buffer.WriteDecimal(p.CoverageAmount);
            buffer.WriteInt32(p.EffectiveDate.DayNumber);
            buffer.WriteInt32(p.ExpirationDate.DayNumber);
            buffer.WriteInt32(p.CancellationDate?.DayNumber ?? -1);
        }

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(buffer.WrittenSpan, hash);
        return BinaryPrimitives.ReadInt64LittleEndian(hash);
    }

    private static int Compare(InsurancePolicy a, InsurancePolicy b)
    {
        var c = a.CoverageType.CompareTo(b.CoverageType);
        if (c == 0) { c = a.EffectiveDate.CompareTo(b.EffectiveDate); }
        if (c == 0) { c = a.ExpirationDate.CompareTo(b.ExpirationDate); }
        if (c == 0) { c = string.CompareOrdinal(a.PolicyNumber, b.PolicyNumber); }
        if (c == 0) { c = string.CompareOrdinal(a.Carrier, b.Carrier); }
        if (c == 0) { c = a.CoverageAmount.CompareTo(b.CoverageAmount); }
        if (c == 0) { c = Nullable.Compare(a.CancellationDate, b.CancellationDate); }
        return c;
    }

    private sealed class ArrayBufferWriterLite(int capacity)
    {
        private byte[] _buffer = new byte[capacity];
        private int _length;

        public ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, _length);

        public void WriteInt32(int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(Reserve(4), value);
        }

        public void WriteString(string value)
        {
            var count = Encoding.UTF8.GetByteCount(value);
            WriteInt32(count);
            Encoding.UTF8.GetBytes(value, Reserve(count));
        }

        public void WriteDecimal(decimal value)
        {
            // In cents, as numeric(14,2) stores it, so 100.5 and 100.50 hash the same.
            var cents = (long)decimal.Round(value * 100m, MidpointRounding.AwayFromZero);
            BinaryPrimitives.WriteInt64LittleEndian(Reserve(8), cents);
        }

        private Span<byte> Reserve(int count)
        {
            if (_length + count > _buffer.Length)
            {
                Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + count));
            }

            var span = _buffer.AsSpan(_length, count);
            _length += count;
            return span;
        }
    }
}
