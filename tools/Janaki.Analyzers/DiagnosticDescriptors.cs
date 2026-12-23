using Microsoft.CodeAnalysis;

namespace Janaki.Analyzers;

public static class DiagnosticDescriptors
{
    public const string MethodLengthId = "SS001";
    public const string StatementPackingId = "SS002";
    public const string SyntaxErrorFailClosedId = "SS003";

    public static readonly DiagnosticDescriptor MethodTooLong = new(
        MethodLengthId,
        "Method exceeds 10 implementation lines",
        "'{0}' has {1} implementation lines (maximum allowed is 10 per SS-STD-001)",
        "SS-STD-001",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor StatementPacking = new(
        StatementPackingId,
        "Multiple statements compressed onto one line",
        "Multiple statements on one physical line detected in '{0}' (SS-STD-001 anti-evasion)",
        "SS-STD-001",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor SyntaxErrorFailClosed = new(
        SyntaxErrorFailClosedId,
        "Syntax error prevents method-length verification",
        "Syntax error prevents SS-STD-001 method-length verification; parse errors cannot silently pass",
        "SS-STD-001",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
