using System.Text.RegularExpressions;

namespace Bastion.Security;

public static partial class SecurityPatterns
{
    private static readonly Regex[] Patterns =
    [
        TautologyPattern(),
        UnionPattern(),
        DdlPattern(),
        InlineCommentPattern(),
        BlockCommentPattern(),
        StackedQueryPattern(),
        ChainedOrPattern()
    ];

    public static bool IsMalicious(string input)
    {
        foreach (var pattern in Patterns)
        {
            if (pattern.IsMatch(input))
                return true;
        }
        return false;
    }

    // 1. Tautology: ' OR '1'='1
    [GeneratedRegex(@"(\b(OR|AND)\b\s*['""]?\d+['""]?\s*[=<>!]+\s*['""]?\d+['""]?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TautologyPattern();

    // 2. UNION SELECT
    [GeneratedRegex(@"\bUNION\b.*\bSELECT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnionPattern();

    // 3. DDL: DROP, DELETE, INSERT, UPDATE, ALTER, CREATE, TRUNCATE
    [GeneratedRegex(@"\b(DROP|DELETE|INSERT|UPDATE|ALTER|CREATE|TRUNCATE|EXEC|EXECUTE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DdlPattern();

    // 4. Inline comments: --
    [GeneratedRegex(@"--", RegexOptions.CultureInvariant)]
    private static partial Regex InlineCommentPattern();

    // 5. Block comments: /* */
    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.CultureInvariant)]
    private static partial Regex BlockCommentPattern();

    // 6. Stacked queries: ;
    [GeneratedRegex(@";\s*(SELECT|INSERT|UPDATE|DELETE|DROP|CREATE|ALTER|TRUNCATE|EXEC|EXECUTE)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StackedQueryPattern();

    // 7. Chained OR: ' OR 1=1 -- (multiple OR patterns)
    [GeneratedRegex(@"\bOR\b.*?\d+\s*=\s*\d+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChainedOrPattern();
}
