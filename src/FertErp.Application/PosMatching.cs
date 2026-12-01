using FertErp.Domain;
namespace FertErp.Application;

public record PosExportRow(string Reference, decimal Quantity);
public record ErpPosRow(string Reference, int SalesInvoiceId, decimal SubsidisedQuantity);
public record PosMatch(int SalesInvoiceId, string Reference, PosStatus Status, string Note);

/// <summary>File-based reconciliation (no government API is assumed). Matches by reference and total bags.</summary>
public static class PosMatching
{
    public static (List<PosMatch> Matches, List<string> OnlyOnPos) Match(IEnumerable<ErpPosRow> erp, IEnumerable<PosExportRow> pos)
    {
        var posByRef = pos.GroupBy(p => p.Reference.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity), StringComparer.OrdinalIgnoreCase);
        var matches = new List<PosMatch>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in erp)
        {
            seen.Add(e.Reference);
            if (!posByRef.TryGetValue(e.Reference, out var qty))
                matches.Add(new PosMatch(e.SalesInvoiceId, e.Reference, PosStatus.Pending, "Not in this PoS export."));
            else if (qty != e.SubsidisedQuantity)
                matches.Add(new PosMatch(e.SalesInvoiceId, e.Reference, PosStatus.Mismatch, $"PoS quantity {qty}, ERP quantity {e.SubsidisedQuantity}."));
            else matches.Add(new PosMatch(e.SalesInvoiceId, e.Reference, PosStatus.Matched, ""));
        }
        return (matches, posByRef.Keys.Where(k => !seen.Contains(k)).ToList());
    }
}
