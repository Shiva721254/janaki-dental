using System.Globalization;
using System.Text.RegularExpressions;

namespace Janaki.Modules.Catalogue.Domain;

public sealed partial record TreatmentCode
{
    public const int MinLength = 2;
    public const int MaxLength = 32;

    private TreatmentCode(string value) => Value = value;

    public string Value { get; }

    public static CatalogueDomainResult<TreatmentCode> Create(string? rawCode)
    {
        var normalized = (rawCode ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length is < MinLength or > MaxLength)
        {
            return CatalogueDomainResult.Failure<TreatmentCode>(
                CatalogueErrorCode.InvalidCode,
                "Treatment code must be between 2 and 32 characters.");
        }

        if (!ValidCodePattern().IsMatch(normalized))
        {
            return CatalogueDomainResult.Failure<TreatmentCode>(
                CatalogueErrorCode.InvalidCode,
                "Treatment code must use ASCII letters, digits, hyphens or underscores.");
        }

        return CatalogueDomainResult.Success(new TreatmentCode(normalized));
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[A-Z0-9](?:[A-Z0-9_-]*[A-Z0-9])?$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidCodePattern();
}

public sealed partial record TreatmentName
{
    public const int MinLength = 2;
    public const int MaxLength = 120;

    private TreatmentName(string value) => Value = value;

    public string Value { get; }

    public static CatalogueDomainResult<TreatmentName> Create(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName) || ContainsControlCharacter(rawName))
        {
            return CatalogueDomainResult.Failure<TreatmentName>(
                CatalogueErrorCode.InvalidName,
                "Treatment name is required and must not contain control characters.");
        }

        var normalized = WhitespaceRunPattern().Replace(rawName.Trim(), " ");
        if (normalized.Length is < MinLength or > MaxLength)
        {
            return CatalogueDomainResult.Failure<TreatmentName>(
                CatalogueErrorCode.InvalidName,
                "Treatment name must be between 2 and 120 characters.");
        }

        return CatalogueDomainResult.Success(new TreatmentName(normalized));
    }

    public override string ToString() => Value;

    private static bool ContainsControlCharacter(string value) =>
        value.Any(char.IsControl);

    [GeneratedRegex("\\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRunPattern();
}

public readonly record struct TreatmentDuration
{
    public const int MinMinutes = 5;
    public const int MaxMinutes = 480;

    private TreatmentDuration(int minutes) => Minutes = minutes;

    public int Minutes { get; }

    public bool IsValid => Minutes is >= MinMinutes and <= MaxMinutes;

    public static CatalogueDomainResult<TreatmentDuration> Create(int minutes)
    {
        if (minutes is < MinMinutes or > MaxMinutes)
        {
            return CatalogueDomainResult.Failure<TreatmentDuration>(
                CatalogueErrorCode.InvalidDuration,
                "Treatment duration must be between 5 and 480 minutes.");
        }

        return CatalogueDomainResult.Success(new TreatmentDuration(minutes));
    }
}

public readonly record struct NprMoney : IComparable<NprMoney>
{
    public const decimal MinAmount = 0.00m;
    public const decimal MaxAmount = 9_999_999_999.99m;
    public const string CurrencyCode = "NPR";

    private NprMoney(decimal amount) => Amount = amount;

    public decimal Amount { get; }

    public bool IsValid =>
        Amount is >= MinAmount and <= MaxAmount &&
        decimal.Round(Amount, 2, MidpointRounding.ToEven) == Amount;

    public static CatalogueDomainResult<NprMoney> Create(decimal amount)
    {
        if (amount is < MinAmount or > MaxAmount)
        {
            return CatalogueDomainResult.Failure<NprMoney>(
                CatalogueErrorCode.InvalidFeeAmount,
                "Treatment fee in NPR must be between 0.00 and 9,999,999,999.99.");
        }

        if (decimal.Round(amount, 2, MidpointRounding.ToEven) != amount)
        {
            return CatalogueDomainResult.Failure<NprMoney>(
                CatalogueErrorCode.InvalidFeePrecision,
                "Treatment fee in NPR must have at most 2 decimal places.");
        }

        var normalized = NormalizeScale(amount);
        return CatalogueDomainResult.Success(new NprMoney(normalized));
    }

    public string ToCanonicalString() =>
        Amount.ToString("0.00", CultureInfo.InvariantCulture);

    public int CompareTo(NprMoney other) =>
        Amount.CompareTo(other.Amount);

    public static bool operator <(NprMoney left, NprMoney right) => left.Amount < right.Amount;

    public static bool operator <=(NprMoney left, NprMoney right) => left.Amount <= right.Amount;

    public static bool operator >(NprMoney left, NprMoney right) => left.Amount > right.Amount;

    public static bool operator >=(NprMoney left, NprMoney right) => left.Amount >= right.Amount;

    private static decimal NormalizeScale(decimal value) =>
        decimal.Parse(value.ToString("0.00", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
