using System;
using System.Collections.Generic;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

internal static class SyntheticVisitTimeline
{
    internal static IReadOnlyList<SyntheticVisitEvent> ForPatient(string clinicNumber) => clinicNumber switch
    {
        "JD-1001" => Array.AsReadOnly<SyntheticVisitEvent>(
            [new(new DateOnly(2026, 12, 14), "Demo arrival review"), new(new DateOnly(2026, 12, 7), "Demo visit scheduling review")]),
        "JD-1003" => Array.AsReadOnly<SyntheticVisitEvent>(
            [new(new DateOnly(2026, 12, 15), "Demo visit scheduling review")]),
        _ => []
    };
}
