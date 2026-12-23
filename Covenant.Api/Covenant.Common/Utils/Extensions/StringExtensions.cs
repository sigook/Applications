using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Covenant.Common.Utils.Extensions;

public static partial class StringExtensions
{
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
    }

    private static string ToAccountingFileBlobName(string accountingFileType, Guid id) => $"{accountingFileType}_{id:N}.pdf";

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
