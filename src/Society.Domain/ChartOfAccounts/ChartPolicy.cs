namespace Society.Domain.ChartOfAccounts;

public static class ChartPolicy
{
    public static bool ValidCode(string? code) => code is { Length: >= 1 and <= 20 }
        && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '/' or '.');

    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 160;
}
