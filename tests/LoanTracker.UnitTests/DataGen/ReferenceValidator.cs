using System.Globalization;
using System.Text.RegularExpressions;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;

namespace LoanTracker.UnitTests.DataGen;

/// <summary>
/// A deliberately independent, minimal implementation of the record rules in docs/DATA_FORMATS.md,
/// used to prove the generator's truth manifest is exact: each defect row must produce exactly the
/// one error it claims, and every other row none. It works on <see cref="RawRecord"/> strings, i.e.
/// exactly what the writers put in the file.
/// </summary>
internal sealed partial class ReferenceValidator(LenderDialect dialect, DateOnly fileDate)
{
    private static readonly HashSet<string> UspsCodes = new(StringComparer.Ordinal)
    {
        "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "DC", "FL", "GA", "HI", "ID", "IL", "IN", "IA", "KS", "KY",
        "LA", "ME", "MD", "MA", "MI", "MN", "MS", "MO", "MT", "NE", "NV", "NH", "NJ", "NM", "NY", "NC", "ND", "OH",
        "OK", "OR", "PA", "RI", "SC", "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY",
        "AS", "GU", "MP", "PR", "VI", "UM", "AA", "AE", "AP",
    };

    private static readonly HashSet<string> FloodZones = new(StringComparer.OrdinalIgnoreCase)
    {
        "A", "AE", "AH", "AO", "AR", "A99", "V", "VE", "X", "B", "C", "D",
    };

    private readonly HashSet<string> _seenLoanNumbers = new(StringComparer.Ordinal);

    public sealed record Error(string Code, string Field);

    [GeneratedRegex(@"^\d{5}(-\d{4})?$")]
    private static partial Regex ZipPattern();

    /// <summary>Validates one record; call in file order (duplicate detection is stateful).</summary>
    public List<Error> Validate(RawRecord record)
    {
        var errors = new List<Error>();

        var loanNumber = record.LoanNumber.Trim();
        if (loanNumber.Length == 0)
        {
            errors.Add(new(ErrorCodes.Required, CanonicalField.LoanNumber));
        }
        else if (loanNumber.Length > 30)
        {
            errors.Add(new(ErrorCodes.TooLong, CanonicalField.LoanNumber));
        }
        else if (!_seenLoanNumbers.Add(loanNumber))
        {
            errors.Add(new(ErrorCodes.DuplicateLoan, CanonicalField.LoanNumber));
        }

        Text(errors, CanonicalField.BorrowerName, record.BorrowerName, 200);
        Text(errors, CanonicalField.PropertyStreet, record.PropertyStreet, 200);
        Text(errors, CanonicalField.PropertyCity, record.PropertyCity, 100);

        var state = record.PropertyState.Trim();
        if (state.Length == 0)
        {
            errors.Add(new(ErrorCodes.Required, CanonicalField.PropertyState));
        }
        else if (!UspsCodes.Contains(state.ToUpperInvariant()))
        {
            errors.Add(new(ErrorCodes.InvalidState, CanonicalField.PropertyState));
        }

        var zip = record.PropertyZip.Trim();
        if (zip.Length == 0)
        {
            errors.Add(new(ErrorCodes.Required, CanonicalField.PropertyZip));
        }
        else if (!ZipPattern().IsMatch(zip))
        {
            errors.Add(new(ErrorCodes.InvalidZip, CanonicalField.PropertyZip));
        }

        LoanType? loanType = null;
        var typeCode = record.LoanType.Trim();
        if (typeCode.Length == 0)
        {
            errors.Add(new(ErrorCodes.Required, CanonicalField.LoanType));
        }
        else if (dialect.LoanTypeCodes.TryGetValue(typeCode, out var t))
        {
            loanType = t;
        }
        else
        {
            errors.Add(new(ErrorCodes.UnknownCode, CanonicalField.LoanType));
        }

        var original = Amount(errors, CanonicalField.OriginalBalance, record.OriginalBalance, allowZero: false);
        var principal = Amount(errors, CanonicalField.PrincipalBalance, record.PrincipalBalance, allowZero: true);
        if (original is { } o && principal is { } p && p > o && loanType != LoanType.Heloc)
        {
            errors.Add(new(ErrorCodes.BalanceExceedsOriginal, CanonicalField.PrincipalBalance));
        }

        var origination = Date(errors, CanonicalField.OriginationDate, record.OriginationDate, required: true);
        if (origination > fileDate)
        {
            errors.Add(new(ErrorCodes.FutureDate, CanonicalField.OriginationDate));
        }

        var maturity = Date(errors, CanonicalField.MaturityDate, record.MaturityDate, required: true);
        if (origination is { } od && maturity is { } md && md <= od)
        {
            errors.Add(new(ErrorCodes.DateOrder, CanonicalField.MaturityDate));
        }

        var zone = record.FloodZone.Trim();
        if (zone.Length > 0 && !FloodZones.Contains(zone))
        {
            errors.Add(new(ErrorCodes.UnknownCode, CanonicalField.FloodZone));
        }

        for (var i = 0; i < record.Policies.Count; i++)
        {
            ValidatePolicy(errors, record.Policies[i], i);
        }

        return errors;
    }

    private void ValidatePolicy(List<Error> errors, RawPolicy policy, int index)
    {
        if (policy.IsEmpty && (dialect.FixedPolicySlots || policy.CoverageType.Trim().Length == 0))
        {
            return; // "no policy"
        }

        string F(string field) => $"Policies[{index}].{field}";

        if (dialect.HasCoverageTypeField)
        {
            var type = policy.CoverageType.Trim();
            if (type.Length == 0)
            {
                errors.Add(new(ErrorCodes.PolicyIncomplete, F(CanonicalField.CoverageType)));
                return;
            }

            if (!dialect.CoverageTypeCodes.ContainsKey(type))
            {
                errors.Add(new(ErrorCodes.UnknownCode, F(CanonicalField.CoverageType)));
            }
        }

        string[] required = [CanonicalField.Carrier, CanonicalField.PolicyNumber, CanonicalField.CoverageAmount, CanonicalField.EffectiveDate, CanonicalField.ExpirationDate];
        var missing = required.FirstOrDefault(f => policy.Get(f).Trim().Length == 0);
        if (missing is not null)
        {
            errors.Add(new(ErrorCodes.PolicyIncomplete, F(missing)));
            return;
        }

        if (policy.Carrier.Trim().Length > 100)
        {
            errors.Add(new(ErrorCodes.TooLong, F(CanonicalField.Carrier)));
        }

        if (policy.PolicyNumber.Trim().Length > 50)
        {
            errors.Add(new(ErrorCodes.TooLong, F(CanonicalField.PolicyNumber)));
        }

        Amount(errors, F(CanonicalField.CoverageAmount), policy.CoverageAmount, allowZero: false);
        var effective = Date(errors, F(CanonicalField.EffectiveDate), policy.EffectiveDate, required: true);
        var expiration = Date(errors, F(CanonicalField.ExpirationDate), policy.ExpirationDate, required: true);
        var cancelled = Date(errors, F(CanonicalField.CancellationDate), policy.CancellationDate, required: false);
        if (effective is { } e && expiration is { } x && x <= e)
        {
            errors.Add(new(ErrorCodes.DateOrder, F(CanonicalField.ExpirationDate)));
        }

        if (effective is { } e2 && cancelled is { } c && c < e2)
        {
            errors.Add(new(ErrorCodes.DateOrder, F(CanonicalField.CancellationDate)));
        }
    }

    private static void Text(List<Error> errors, string field, string value, int maxLength)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            errors.Add(new(ErrorCodes.Required, field));
        }
        else if (trimmed.Length > maxLength)
        {
            errors.Add(new(ErrorCodes.TooLong, field));
        }
    }

    private static decimal? Amount(List<Error> errors, string field, string value, bool allowZero)
    {
        var cleaned = value.Replace("$", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal).Trim();
        if (cleaned.Length == 0)
        {
            errors.Add(new(ErrorCodes.Required, field));
            return null;
        }

        if (!decimal.TryParse(cleaned, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
        {
            errors.Add(new(ErrorCodes.InvalidAmount, field));
            return null;
        }

        if (amount < 0 || (amount == 0 && !allowZero))
        {
            errors.Add(new(ErrorCodes.NonPositiveAmount, field));
            return null;
        }

        return amount;
    }

    private DateOnly? Date(List<Error> errors, string field, string value, bool required)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            if (required)
            {
                errors.Add(new(ErrorCodes.Required, field));
            }

            return null;
        }

        if (!DateOnly.TryParseExact(trimmed, [.. dialect.DateFormats], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            errors.Add(new(ErrorCodes.InvalidDate, field));
            return null;
        }

        return date;
    }
}
