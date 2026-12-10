namespace LoanTracker.Ingestion.Validation;

using System.Collections.Frozen;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Parsing;
using LoanTracker.Ingestion.Profiles;

/// <summary>
/// Maps raw records onto the canonical model and validates them against every rule in
/// docs/DATA_FORMATS.md. All errors of a record are collected (never stop at the first) so the lender
/// gets one complete defect report. One instance per file: it remembers loan numbers for DUPLICATE_LOAN.
/// </summary>
internal sealed class LoanRecordMapper
{
    private const string RequiredPolicyFieldsText = "CoverageType, Carrier, PolicyNumber, CoverageAmount, EffectiveDate and ExpirationDate";

    private readonly LenderProfile _profile;
    private readonly DateOnly _fileDate;
    private readonly string[] _dateFormats;
    private readonly string _dateFormatsText;
    private readonly FrozenDictionary<string, LoanType> _loanTypes;
    private readonly FrozenDictionary<string, CoverageType> _coverageTypes;
    private readonly FrozenDictionary<string, string> _floodZones;
    private readonly HashSet<string> _seenLoanNumbers = new(StringComparer.Ordinal);

    public LoanRecordMapper(LenderProfile profile, DateOnly fileDate)
    {
        _profile = profile;
        _fileDate = fileDate;
        _dateFormats = [.. profile.DateFormats];
        _dateFormatsText = string.Join(" or ", _dateFormats);
        _loanTypes = BuildCodeMap<LoanType>(profile, CanonicalField.LoanType);
        _coverageTypes = BuildCodeMap<CoverageType>(profile, CanonicalField.CoverageType);
        _floodZones = BuildFloodZoneMap(profile);
    }

    public RecordResult Map(RawRecord raw)
    {
        var fields = raw.Fields;
        var mapping = _profile.Fields;
        var loanNumberText = Read(mapping, fields, CanonicalField.LoanNumber);
        var errors = new ErrorCollector(raw.RowNumber, Truncate(loanNumberText));

        if (raw.MalformedReason is not null)
        {
            errors.Add(default, ErrorCodes.MalformedRecord, raw.MalformedReason);
            return errors.ToResult();
        }

        var loanNumber = Text(loanNumberText, new(CanonicalField.LoanNumber), FieldLimits.LoanNumber, required: true, errors);
        var borrower = Text(Read(mapping, fields, CanonicalField.BorrowerName), new(CanonicalField.BorrowerName), FieldLimits.BorrowerName, required: true, errors);
        var street = Text(Read(mapping, fields, CanonicalField.PropertyStreet), new(CanonicalField.PropertyStreet), FieldLimits.PropertyStreet, required: true, errors);
        var city = Text(Read(mapping, fields, CanonicalField.PropertyCity), new(CanonicalField.PropertyCity), FieldLimits.PropertyCity, required: true, errors);
        var state = State(Read(mapping, fields, CanonicalField.PropertyState), errors);
        var zip = Zip(Read(mapping, fields, CanonicalField.PropertyZip), errors);
        var loanType = Code(Read(mapping, fields, CanonicalField.LoanType), new(CanonicalField.LoanType), _loanTypes, required: true, errors);

        var originalText = Read(mapping, fields, CanonicalField.OriginalBalance);
        var principalText = Read(mapping, fields, CanonicalField.PrincipalBalance);
        var original = Amount(originalText, new(CanonicalField.OriginalBalance), allowZero: false, required: true, errors);
        var principal = Amount(principalText, new(CanonicalField.PrincipalBalance), allowZero: true, required: true, errors);

        var originationText = Read(mapping, fields, CanonicalField.OriginationDate);
        var maturityText = Read(mapping, fields, CanonicalField.MaturityDate);
        var origination = Date(originationText, new(CanonicalField.OriginationDate), required: true, errors);
        var maturity = Date(maturityText, new(CanonicalField.MaturityDate), required: true, errors);

        var floodZone = FloodZone(Read(mapping, fields, CanonicalField.FloodZone), errors);

        if (origination is { } originated)
        {
            if (originated > _fileDate)
            {
                errors.Add(new(CanonicalField.OriginationDate), ErrorCodes.FutureDate,
                    $"{originated:yyyy-MM-dd} is after the file date {_fileDate:yyyy-MM-dd}.", originationText);
            }

            if (maturity is { } matures && matures <= originated)
            {
                errors.Add(new(CanonicalField.MaturityDate), ErrorCodes.DateOrder,
                    $"{matures:yyyy-MM-dd} must be after OriginationDate {originated:yyyy-MM-dd}.", maturityText);
            }
        }

        if (loanType is { } type && type != LoanType.Heloc && original is { } originalBalance &&
            principal is { } principalBalance && principalBalance > originalBalance)
        {
            errors.Add(new(CanonicalField.PrincipalBalance), ErrorCodes.BalanceExceedsOriginal,
                $"{principalBalance} exceeds OriginalBalance {originalBalance}; only a HELOC balance may exceed it.", principalText);
        }

        if (loanNumber is not null && !_seenLoanNumbers.Add(loanNumber))
        {
            errors.Add(new(CanonicalField.LoanNumber), ErrorCodes.DuplicateLoan,
                $"'{loanNumber}' already appeared earlier in this file.", loanNumber);
        }

        var policies = MapPolicies(raw, errors);

        if (errors.Count > 0)
        {
            return errors.ToResult();
        }

        return RecordResult.Valid(raw.RowNumber, new LoanRecord
        {
            LoanNumber = loanNumber!,
            BorrowerName = borrower!,
            PropertyStreet = street!,
            PropertyCity = city!,
            PropertyState = state!,
            PropertyZip = zip!,
            LoanType = loanType!.Value,
            OriginalBalance = original!.Value,
            PrincipalBalance = principal!.Value,
            OriginationDate = origination!.Value,
            MaturityDate = maturity!.Value,
            FloodZone = floodZone,
            Policies = policies,
        });
    }

    private List<PolicyRecord> MapPolicies(RawRecord raw, ErrorCollector errors)
    {
        var policies = new List<PolicyRecord>(Math.Max(_profile.PolicyGroups.Count, raw.Policies.Count));
        if (_profile.PolicyGroups.Count > 0)
        {
            // Flat layout: column groups in the loan row, coverage type implied by the group.
            for (var i = 0; i < _profile.PolicyGroups.Count; i++)
            {
                var group = _profile.PolicyGroups[i];
                MapPolicy(i, group.CoverageType, group.Fields, raw.Fields, errors, policies);
            }
        }
        else
        {
            for (var i = 0; i < raw.Policies.Count; i++)
            {
                MapPolicy(i, fixedType: null, _profile.PolicyFields, raw.Policies[i], errors, policies);
            }
        }

        return policies;
    }

    private void MapPolicy(
        int index,
        CoverageType? fixedType,
        IReadOnlyDictionary<string, IReadOnlyList<string>> mapping,
        IReadOnlyDictionary<string, string?> values,
        ErrorCollector errors,
        List<PolicyRecord> output)
    {
        var typeText = fixedType is null ? Read(mapping, values, CanonicalField.CoverageType) : null;
        var carrierText = Read(mapping, values, CanonicalField.Carrier);
        var numberText = Read(mapping, values, CanonicalField.PolicyNumber);
        var amountText = Read(mapping, values, CanonicalField.CoverageAmount);
        var effectiveText = Read(mapping, values, CanonicalField.EffectiveDate);
        var expirationText = Read(mapping, values, CanonicalField.ExpirationDate);
        var cancellationText = Read(mapping, values, CanonicalField.CancellationDate);

        if (typeText is null && carrierText is null && numberText is null && amountText is null &&
            effectiveText is null && expirationText is null && cancellationText is null)
        {
            return; // An all-blank group/node means "no policy".
        }

        var errorsBefore = errors.Count;
        if (fixedType is null)
        {
            RequirePolicyField(typeText, new(CanonicalField.CoverageType, index), errors);
        }

        RequirePolicyField(carrierText, new(CanonicalField.Carrier, index), errors);
        RequirePolicyField(numberText, new(CanonicalField.PolicyNumber, index), errors);
        RequirePolicyField(amountText, new(CanonicalField.CoverageAmount, index), errors);
        RequirePolicyField(effectiveText, new(CanonicalField.EffectiveDate, index), errors);
        RequirePolicyField(expirationText, new(CanonicalField.ExpirationDate, index), errors);

        var coverageType = fixedType ?? Code(typeText, new(CanonicalField.CoverageType, index), _coverageTypes, required: false, errors);
        var carrier = Text(carrierText, new(CanonicalField.Carrier, index), FieldLimits.Carrier, required: false, errors);
        var policyNumber = Text(numberText, new(CanonicalField.PolicyNumber, index), FieldLimits.PolicyNumber, required: false, errors);
        var amount = Amount(amountText, new(CanonicalField.CoverageAmount, index), allowZero: false, required: false, errors);
        var effective = Date(effectiveText, new(CanonicalField.EffectiveDate, index), required: false, errors);
        var expiration = Date(expirationText, new(CanonicalField.ExpirationDate, index), required: false, errors);
        var cancellation = Date(cancellationText, new(CanonicalField.CancellationDate, index), required: false, errors);

        if (effective is { } starts)
        {
            if (expiration is { } ends && ends <= starts)
            {
                errors.Add(new(CanonicalField.ExpirationDate, index), ErrorCodes.DateOrder,
                    $"{ends:yyyy-MM-dd} must be after EffectiveDate {starts:yyyy-MM-dd}.", expirationText);
            }

            if (cancellation is { } cancelled && cancelled < starts)
            {
                errors.Add(new(CanonicalField.CancellationDate, index), ErrorCodes.DateOrder,
                    $"{cancelled:yyyy-MM-dd} must not be before EffectiveDate {starts:yyyy-MM-dd}.", cancellationText);
            }
        }

        if (errors.Count == errorsBefore)
        {
            output.Add(new PolicyRecord
            {
                CoverageType = coverageType!.Value,
                Carrier = carrier!,
                PolicyNumber = policyNumber!,
                CoverageAmount = amount!.Value,
                EffectiveDate = effective!.Value,
                ExpirationDate = expiration!.Value,
                CancellationDate = cancellation,
            });
        }
    }

    private static void RequirePolicyField(string? value, FieldRef field, ErrorCollector errors)
    {
        if (value is null)
        {
            errors.Add(field, ErrorCodes.PolicyIncomplete, $"is missing; a policy needs {RequiredPolicyFieldsText}.");
        }
    }

    private static string? Text(string? value, FieldRef field, int maxLength, bool required, ErrorCollector errors)
    {
        if (value is null)
        {
            AddRequired(field, required, errors);
            return null;
        }

        if (value.Length > maxLength)
        {
            errors.Add(field, ErrorCodes.TooLong, $"is {value.Length} characters long; the maximum is {maxLength}.", value);
            return null;
        }

        return value;
    }

    private static string? State(string? value, ErrorCollector errors)
    {
        var field = new FieldRef(CanonicalField.PropertyState);
        if (value is null)
        {
            AddRequired(field, required: true, errors);
            return null;
        }

        if (ReferenceData.UspsStates.TryGetValue(value, out var code))
        {
            return code;
        }

        errors.Add(field, ErrorCodes.InvalidState, $"'{value}' is not a USPS state or territory code.", value);
        return null;
    }

    private static string? Zip(string? value, ErrorCollector errors)
    {
        var field = new FieldRef(CanonicalField.PropertyZip);
        if (value is null)
        {
            AddRequired(field, required: true, errors);
            return null;
        }

        if (ValueParsers.IsValidZip(value))
        {
            return value;
        }

        errors.Add(field, ErrorCodes.InvalidZip, $"'{value}' is not a 5-digit ZIP or ZIP+4 (12345 or 12345-6789).", value);
        return null;
    }

    private static TEnum? Code<TEnum>(string? value, FieldRef field, FrozenDictionary<string, TEnum> codes, bool required, ErrorCollector errors)
        where TEnum : struct, Enum
    {
        if (value is null)
        {
            AddRequired(field, required, errors);
            return null;
        }

        if (codes.TryGetValue(value, out var mapped))
        {
            return mapped;
        }

        errors.Add(field, ErrorCodes.UnknownCode, $"'{value}' is not a known {field.Name} code.", value);
        return null;
    }

    private string? FloodZone(string? value, ErrorCollector errors)
    {
        if (value is null)
        {
            return null; // Optional: blank means unknown.
        }

        if (_floodZones.TryGetValue(value, out var zone))
        {
            return zone;
        }

        var field = new FieldRef(CanonicalField.FloodZone);
        if (value.Length > FieldLimits.FloodZone)
        {
            errors.Add(field, ErrorCodes.TooLong, $"is {value.Length} characters long; the maximum is {FieldLimits.FloodZone}.", value);
        }
        else
        {
            errors.Add(field, ErrorCodes.UnknownCode, $"'{value}' is not a FEMA flood zone (A, AE, AH, AO, AR, A99, V, VE, X, B, C, D).", value);
        }

        return null;
    }

    private static decimal? Amount(string? value, FieldRef field, bool allowZero, bool required, ErrorCollector errors)
    {
        if (value is null)
        {
            AddRequired(field, required, errors);
            return null;
        }

        if (!ValueParsers.TryParseAmount(value, out var amount))
        {
            errors.Add(field, ErrorCodes.InvalidAmount, $"'{value}' is not a valid amount.", value);
            return null;
        }

        if (amount < 0 || (amount == 0 && !allowZero))
        {
            errors.Add(field, ErrorCodes.NonPositiveAmount, allowZero ? "must not be negative." : "must be greater than zero.", value);
            return null;
        }

        return amount;
    }

    private DateOnly? Date(string? value, FieldRef field, bool required, ErrorCollector errors)
    {
        if (value is null)
        {
            AddRequired(field, required, errors);
            return null;
        }

        if (ValueParsers.TryParseDate(value, _dateFormats, out var date))
        {
            return date;
        }

        errors.Add(field, ErrorCodes.InvalidDate, $"'{value}' is not a valid date in the format {_dateFormatsText}.", value);
        return null;
    }

    private static void AddRequired(FieldRef field, bool required, ErrorCollector errors)
    {
        if (required)
        {
            errors.Add(field, ErrorCodes.Required, "is required.");
        }
    }

    /// <summary>Reads a canonical field: trims each source value and joins non-blank ones with a space. Blank is null.</summary>
    private static string? Read(
        IReadOnlyDictionary<string, IReadOnlyList<string>> mapping, IReadOnlyDictionary<string, string?> values, string field)
    {
        if (!mapping.TryGetValue(field, out var sources))
        {
            return null;
        }

        if (sources.Count == 1)
        {
            return Clean(values, sources[0]);
        }

        string? joined = null;
        foreach (var source in sources)
        {
            if (Clean(values, source) is { } part)
            {
                joined = joined is null ? part : string.Concat(joined, " ", part);
            }
        }

        return joined;
    }

    private static string? Clean(IReadOnlyDictionary<string, string?> values, string source) =>
        values.TryGetValue(source, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static string? Truncate(string? value) =>
        value is null || value.Length <= FieldLimits.RawValue ? value : value[..FieldLimits.RawValue];

    /// <summary>A profile's value map if it has one, otherwise the enum names themselves. Case-insensitive.</summary>
    private static FrozenDictionary<string, TEnum> BuildCodeMap<TEnum>(LenderProfile profile, string field)
        where TEnum : struct, Enum =>
        profile.ValueMaps.TryGetValue(field, out var map)
            ? map.ToFrozenDictionary(kv => kv.Key.Trim(), kv => Enum.Parse<TEnum>(kv.Value, ignoreCase: true), StringComparer.OrdinalIgnoreCase)
            : Enum.GetValues<TEnum>().ToFrozenDictionary(v => v.ToString(), StringComparer.OrdinalIgnoreCase);

    /// <summary>FEMA zones are a national standard, so they always apply; a profile map only adds aliases.</summary>
    private static FrozenDictionary<string, string> BuildFloodZoneMap(LenderProfile profile)
    {
        if (!profile.ValueMaps.TryGetValue(CanonicalField.FloodZone, out var aliases))
        {
            return ReferenceData.FemaFloodZones;
        }

        var zones = new Dictionary<string, string>(ReferenceData.FemaFloodZones, StringComparer.OrdinalIgnoreCase);
        foreach (var (alias, zone) in aliases)
        {
            zones[alias.Trim()] = ReferenceData.FemaFloodZones[zone];
        }

        return zones.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A canonical field, optionally inside policy <see cref="PolicyIndex"/> (reported as "Policies[i].Field").</summary>
    private readonly record struct FieldRef(string Name, int PolicyIndex = -1)
    {
        public string Label => PolicyIndex < 0 ? Name : $"Policies[{PolicyIndex}].{Name}";
    }

    private sealed class ErrorCollector(int rowNumber, string? loanNumber)
    {
        private List<RecordError>? _errors;

        public int Count => _errors?.Count ?? 0;

        /// <param name="field">The field, or default for record-level problems.</param>
        /// <param name="message">Completes the sentence "&lt;Field&gt; ...", e.g. "is required.".</param>
        public void Add(FieldRef field, string code, string message, string? rawValue = null)
        {
            var label = field.Name is null ? null : field.Label;
            (_errors ??= []).Add(new RecordError(
                rowNumber, loanNumber, label, code, label is null ? message : $"{label} {message}", Truncate(rawValue)));
        }

        public RecordResult ToResult() => RecordResult.Invalid(rowNumber, _errors ?? []);
    }
}
