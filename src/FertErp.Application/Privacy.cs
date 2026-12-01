using System.Text.RegularExpressions;
namespace FertErp.Application;

public static partial class Privacy
{
    private static readonly int[,] D = {
        {0,1,2,3,4,5,6,7,8,9},{1,2,3,4,0,6,7,8,9,5},{2,3,4,0,1,7,8,9,5,6},{3,4,0,1,2,8,9,5,6,7},{4,0,1,2,3,9,5,6,7,8},
        {5,9,8,7,6,0,4,3,2,1},{6,5,9,8,7,1,0,4,3,2},{7,6,5,9,8,2,1,0,4,3},{8,7,6,5,9,3,2,1,0,4},{9,8,7,6,5,4,3,2,1,0}};
    private static readonly int[,] P = {
        {0,1,2,3,4,5,6,7,8,9},{1,5,7,6,2,8,3,0,9,4},{5,8,0,3,7,9,6,1,4,2},{8,9,1,6,0,4,3,5,2,7},
        {9,4,5,3,1,2,6,8,7,0},{4,2,8,6,5,7,3,9,0,1},{2,7,9,3,8,0,6,4,1,5},{7,0,4,6,9,1,3,2,5,8}};

    [GeneratedRegex(@"(?<!\d)[2-9]\d{3}[ -]?\d{4}[ -]?\d{4}(?!\d)")] private static partial Regex TwelveDigits();

    public static bool VerhoeffValid(string digits)
    {
        var c = 0;
        for (var i = 0; i < digits.Length; i++) c = D[c, P[i % 8, digits[^(i + 1)] - '0']];
        return c == 0;
    }
    /// <summary>True when the text holds a number shaped like an Aadhaar number with a valid check digit.</summary>
    public static bool LooksLikeAadhaar(string? text) => text is not null &&
        TwelveDigits().Matches(text).Any(m => VerhoeffValid(m.Value.Replace(" ", "").Replace("-", "")));

    public static void RejectAadhaar(params string?[] values) =>
        Guard.That(!values.Any(LooksLikeAadhaar), "Do not enter Aadhaar numbers. Authentication stays on the government PoS.");

    public static string MaskMobile(string? m) =>
        string.IsNullOrEmpty(m) ? "" : m.Length <= 4 ? "****" : new string('*', m.Length - 4) + m[^4..];
}
