using FertErp.Domain;
namespace FertErp.Application;

public static class AccountCodes
{
    public const string Cash = "1000", Bank = "1010", Upi = "1020", Card = "1030", Receivable = "1100",
        Inventory = "1200", InputGst = "1300", SchemeReceivable = "1400", Payable = "2000", OutputGst = "2100",
        OpeningEquity = "3000", Sales = "4000", SchemeIncome = "4100", Cogs = "5000", StockLoss = "5100",
        Expenses = "5200", RoundOff = "5300";

    public static readonly (string Code, string Name, AccountType Type)[] Chart =
    {
        (Cash, "Cash in hand", AccountType.Asset), (Bank, "Bank", AccountType.Asset),
        (Upi, "UPI collections", AccountType.Asset), (Card, "Card collections", AccountType.Asset),
        (Receivable, "Farmer receivables", AccountType.Asset), (Inventory, "Stock in hand", AccountType.Asset),
        (InputGst, "Input GST", AccountType.Asset), (SchemeReceivable, "Supplier scheme claims", AccountType.Asset),
        (Payable, "Supplier payables", AccountType.Liability), (OutputGst, "Output GST", AccountType.Liability),
        (OpeningEquity, "Opening balance equity", AccountType.Equity), (Sales, "Sales", AccountType.Income),
        (SchemeIncome, "Scheme and rebate income", AccountType.Income), (Cogs, "Cost of goods sold", AccountType.Expense),
        (StockLoss, "Stock loss and adjustment", AccountType.Expense), (Expenses, "Shop expenses", AccountType.Expense),
        (RoundOff, "Round off", AccountType.Expense)
    };

    public static string ForMode(PaymentMode mode) => mode switch
    {
        PaymentMode.Cash => Cash, PaymentMode.Upi => Upi, PaymentMode.Card => Card,
        PaymentMode.Bank => Bank, PaymentMode.Credit => Receivable, _ => throw new RuleException("Unknown payment mode.")
    };
}

public record Posting(string Account, decimal Debit, decimal Credit, int? FarmerId = null, int? SupplierId = null);

/// <summary>Collects postings and refuses to produce an unbalanced entry.</summary>
public class JournalBuilder
{
    private readonly List<Posting> _lines = new();
    /// <summary>A negative amount moves to the other side. Zero is ignored.</summary>
    public JournalBuilder Debit(string account, decimal amount, int? farmerId = null, int? supplierId = null)
    {
        if (amount > 0) _lines.Add(new Posting(account, amount, 0, farmerId, supplierId));
        else if (amount < 0) _lines.Add(new Posting(account, 0, -amount, farmerId, supplierId));
        return this;
    }
    public JournalBuilder Credit(string account, decimal amount, int? farmerId = null, int? supplierId = null) =>
        Debit(account, -amount, farmerId, supplierId);

    public IReadOnlyList<Posting> Build()
    {
        var difference = _lines.Sum(l => l.Debit) - _lines.Sum(l => l.Credit);
        if (difference != 0) throw new InvalidOperationException($"Journal entry does not balance by {difference}.");
        return _lines;
    }
}
