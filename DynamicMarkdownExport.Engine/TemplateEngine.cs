using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace DynamicMarkdownExport.Engine;

/// <summary>
/// A Handlebars-inspired Markdown template engine.
/// </summary>
/// <remarks>
/// <para>Supported expressions:</para>
/// <list type="bullet">
///   <item><description><c>{{key}}</c> — variable substitution</description></item>
///   <item><description><c>{{key:format}}</c> — .NET format string (numbers, dates)</description></item>
///   <item><description><c>{{#each list}} … {{/each}}</c> — loop over a list</description></item>
///   <item><description><c>{{@index}}</c> / <c>{{@number}}</c> — 0-based / 1-based loop counter</description></item>
///   <item><description><c>{{../key}}</c> — access the parent loop's context</description></item>
///   <item><description><c>{{sum(list.field):format}}</c> — aggregation: sum, avg, count, min, max</description></item>
/// </list>
/// <para>
/// Data is passed as any plain object — anonymous types, POCOs, or arrays.
/// Property names are matched case-insensitively and normalised to camelCase in templates.
/// </para>
/// <para>The engine is thread-safe and designed to be registered as a singleton.</para>
/// </remarks>
public sealed class TemplateEngine : ITemplateEngine
{
    private static readonly Regex AggregationRegex = new(
        @"^(sum|count|avg|min|max)\(([^)]*)\)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <inheritdoc/>
    public string Render(string template, object data)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(data);
        return RenderInternal(template, Normalize(data), []);
    }

    // ── Object → context normaliser ──────────────────────────────────────
    // Converts any object graph (anonymous type, POCO, array) into the
    // Dictionary<string,object> / List<Dictionary<string,object>> shape
    // the renderer works with. Types are preserved so format strings work.

    private static Dictionary<string, object> Normalize(object data)
    {
        if (data is Dictionary<string, object> already)
            return already;

        var ctx = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        foreach (var prop in data.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var value = prop.GetValue(data);
            if (value is null) continue;
            ctx[ToCamelCase(prop.Name)] = NormalizeValue(value);
        }

        return ctx;
    }

    private static object NormalizeValue(object value)
    {
        // Primitive / value types — pass through as-is so format strings work
        if (value is string or bool
            or int or uint or long or ulong or short or ushort or byte or sbyte
            or decimal or double or float
            or DateTime or DateOnly)
            return value;

        if (value.GetType().IsEnum)
            return value.ToString()!;

        // IEnumerable (excluding string) → List<Dictionary<string, object>>
        if (value is IEnumerable enumerable)
            return enumerable
                .Cast<object?>()
                .Where(item => item is not null)
                .Select(item => Normalize(item!))
                .ToList();

        // Nested object → recurse
        return Normalize(value);
    }

    private static string ToCamelCase(string s) =>
        s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    // ── Core renderer ────────────────────────────────────────────────────

    private string RenderInternal(
        string template,
        Dictionary<string, object> context,
        List<Dictionary<string, object>> contextStack)
    {
        var sb  = new StringBuilder();
        int pos = 0;

        while (pos < template.Length)
        {
            int open = template.IndexOf("{{", pos, StringComparison.Ordinal);
            if (open < 0) { sb.Append(template[pos..]); break; }

            sb.Append(template[pos..open]);

            int close = template.IndexOf("}}", open + 2, StringComparison.Ordinal);
            if (close < 0) { sb.Append(template[open..]); break; }

            string tag = template[(open + 2)..close].Trim();

            if (tag.StartsWith("#each ", StringComparison.Ordinal))
            {
                int blockStart = close + 2;
                int blockEnd   = FindEachBlockEnd(template, blockStart);
                int afterBlock = blockEnd + "{{/each}}".Length;
                string body    = template[blockStart..blockEnd];
                string listKey = tag[6..].Trim();

                if (ResolveValue(listKey, context, contextStack) is List<Dictionary<string, object>> list)
                {
                    var newStack = new List<Dictionary<string, object>>(contextStack) { context };
                    for (int i = 0; i < list.Count; i++)
                    {
                        var itemCtx = new Dictionary<string, object>(list[i], StringComparer.OrdinalIgnoreCase)
                        {
                            ["@index"]  = i,
                            ["@number"] = i + 1,
                        };
                        sb.Append(RenderInternal(body, itemCtx, newStack));
                    }
                }

                pos = afterBlock;
            }
            else if (tag == "/each")
            {
                pos = close + 2;
            }
            else
            {
                sb.Append(ResolveExpression(tag, context, contextStack));
                pos = close + 2;
            }
        }

        return sb.ToString();
    }

    // ── Block end finder (depth-aware) ───────────────────────────────────

    private static int FindEachBlockEnd(string template, int startPos)
    {
        int depth = 1;
        int pos   = startPos;

        while (pos < template.Length && depth > 0)
        {
            int open = template.IndexOf("{{", pos, StringComparison.Ordinal);
            if (open < 0) break;

            int close = template.IndexOf("}}", open + 2, StringComparison.Ordinal);
            if (close < 0) break;

            string tag = template[(open + 2)..close].Trim();
            if (tag.StartsWith("#each ", StringComparison.Ordinal)) depth++;
            else if (tag == "/each")                                 depth--;

            if (depth == 0) return open;
            pos = close + 2;
        }

        return template.Length;
    }

    // ── Expression resolver ──────────────────────────────────────────────

    private string ResolveExpression(
        string raw,
        Dictionary<string, object> context,
        List<Dictionary<string, object>> contextStack)
    {
        var (expr, format) = SplitFormat(raw);

        var aggMatch = AggregationRegex.Match(expr);
        if (aggMatch.Success)
            return ResolveAggregation(
                aggMatch.Groups[1].Value.ToLowerInvariant(),
                aggMatch.Groups[2].Value.Trim(),
                context, contextStack, format);

        return FormatValue(ResolveValue(expr, context, contextStack), format);
    }

    // ── Aggregation functions ────────────────────────────────────────────

    private string ResolveAggregation(
        string func, string path,
        Dictionary<string, object> context,
        List<Dictionary<string, object>> contextStack,
        string? format)
    {
        int    dot      = path.IndexOf('.');
        string listPath = dot >= 0 ? path[..dot] : path;
        string? field   = dot >= 0 ? path[(dot + 1)..] : null;

        if (ResolveValue(listPath, context, contextStack) is not List<Dictionary<string, object>> list)
            return string.Empty;

        if (func == "count")
            return FormatValue(list.Count, format);

        if (field is null)
            return string.Empty;

        var nums = list
            .Select(item => item.TryGetValue(field, out var v) ? v : null)
            .Where(v => v is not null)
            .Select(v => Convert.ToDecimal(v))
            .ToList();

        if (nums.Count == 0)
            return FormatValue(0m, format);

        object result = func switch
        {
            "sum" => nums.Sum(),
            "avg" => nums.Average(),
            "min" => nums.Min()!,
            "max" => nums.Max()!,
            _     => 0m,
        };

        return FormatValue(result, format);
    }

    // ── Value resolver (supports ../ for parent scope) ───────────────────

    private static object? ResolveValue(
        string path,
        Dictionary<string, object> context,
        List<Dictionary<string, object>> contextStack)
    {
        if (path.StartsWith("../", StringComparison.Ordinal))
        {
            if (contextStack.Count == 0) return null;
            return ResolveValue(path[3..], contextStack[^1], contextStack[..^1].ToList());
        }

        var     parts = path.Split('.');
        object? cur   = context.TryGetValue(parts[0], out var v) ? v : null;

        for (int i = 1; i < parts.Length && cur is not null; i++)
            cur = cur is Dictionary<string, object> d && d.TryGetValue(parts[i], out var n) ? n : null;

        return cur;
    }

    // ── Formatting ───────────────────────────────────────────────────────

    private static string FormatValue(object? value, string? format)
    {
        if (value is null) return string.Empty;
        if (format is null) return value.ToString() ?? string.Empty;

        return value switch
        {
            decimal  d  => d.ToString(format),
            double   d  => d.ToString(format),
            float    f  => f.ToString(format),
            int      i  => i.ToString(format),
            long     l  => l.ToString(format),
            DateTime dt => dt.ToString(format),
            DateOnly d  => d.ToString(format),
            _           => value.ToString() ?? string.Empty,
        };
    }

    private static (string expr, string? format) SplitFormat(string raw)
    {
        int depth = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if      (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ':' && depth == 0)
                return (raw[..i].Trim(), raw[(i + 1)..]);
        }
        return (raw.Trim(), null);
    }
}
