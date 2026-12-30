using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Covenant.Common.Utils.Extensions;

public static partial class StringExtensions
{
    private const int MaxExactWordLength = 2;

    extension(Guid id)
    {
        public string ToInvoiceBlobName() => ToAccountingFileBlobName("Invoice", id);

        public string ToPayStubBlobName() => ToAccountingFileBlobName("PayStub", id);
    }

    extension(string value)
    {
        public bool IsValidLength(int min, int max)
        {
            int length = value?.Length ?? 0;
            return length >= min && length <= max;
        }

        public string MaskSIN()
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var lastFour = value.Length <= 4 ? value : value[^4..];
            return "******" + lastFour;
        }

        public string RemoveWhitespace() => WhitespaceRegex().Replace(value, string.Empty);

        public string RemoveDiacritics()
        {
            if (string.IsNullOrEmpty(value)) return value;
            var decomposed = value.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
            }
            return builder.ToString().Normalize(NormalizationForm.FormC);
        }

        public bool ContainsNormalized(string other)
        {
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(other)) return false;
            return value.RemoveDiacritics().IndexOf(other.RemoveDiacritics(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public string CollapseWhitespace() =>
            string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : string.Join(' ', value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        public string ToComparisonKey() => value.RemoveDiacritics().CollapseWhitespace().ToLowerInvariant();

        public string[] ToSearchTokens() =>
            string.IsNullOrWhiteSpace(value)
                ? []
                : [.. value.RemoveDiacritics().ToLowerInvariant()
                    .Split((char[])null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct()];

        public bool MatchesSearch(params string[] fields)
        {
            var tokens = value.ToSearchTokens();
            if (tokens.Length == 0) return true;
            var values = fields
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => f.RemoveDiacritics().ToLowerInvariant())
                .ToArray();
            return tokens.All(token => values.Any(v => v.Contains(token, StringComparison.Ordinal)));
        }

        public string[] ToWords() =>
            string.IsNullOrWhiteSpace(value)
                ? []
                : [.. WordRegex().Matches(value.RemoveDiacritics().ToLowerInvariant()).Select(m => m.Value).Distinct()];

        public bool MatchesApproximately(params string[] fields)
        {
            var words = fields.SelectMany(f => f.ToWords()).Distinct().ToArray();
            return value.ToWords().All(term => words.Any(word => IsApproximateMatch(term, word)));
        }
    }

    private static bool IsApproximateMatch(string term, string word)
    {
        if (term.Length <= MaxExactWordLength) return word == term;
        if (word.Contains(term, StringComparison.Ordinal)) return true;
        var allowedEdits = AllowedEdits(term);
        return allowedEdits > 0 && Math.Abs(term.Length - word.Length) <= allowedEdits && EditDistance(term, word) <= allowedEdits;
    }

    private static int AllowedEdits(string term)
    {
        if (term.Any(char.IsDigit)) return 0;
        return term.Length switch
        {
            < 5 => 0,
            <= 8 => 1,
            _ => 2
        };
    }

    private static int EditDistance(string source, string target)
    {
        var distances = new int[source.Length + 1, target.Length + 1];
        for (var i = 0; i <= source.Length; i++) distances[i, 0] = i;
        for (var j = 0; j <= target.Length; j++) distances[0, j] = j;
        for (var i = 1; i <= source.Length; i++)
        {
            for (var j = 1; j <= target.Length; j++)
            {
                var cost = source[i - 1] == target[j - 1] ? 0 : 1;
                distances[i, j] = Math.Min(Math.Min(distances[i - 1, j] + 1, distances[i, j - 1] + 1), distances[i - 1, j - 1] + cost);
                var isTransposition = i > 1 && j > 1 && source[i - 1] == target[j - 2] && source[i - 2] == target[j - 1];
                if (isTransposition) distances[i, j] = Math.Min(distances[i, j], distances[i - 2, j - 2] + 1);
            }
        }
        return distances[source.Length, target.Length];
    }

    private static string ToAccountingFileBlobName(string accountingFileType, Guid id) => $"{accountingFileType}_{id:N}.pdf";

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();
}
