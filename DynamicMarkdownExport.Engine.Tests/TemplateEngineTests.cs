using DynamicMarkdownExport.Engine;
using FluentAssertions;
using Xunit;

namespace DynamicMarkdownExport.Engine.Tests;

public class TemplateEngineTests
{
    private readonly ITemplateEngine _engine = new TemplateEngine();

    // ── Variables ────────────────────────────────────────────────────────

    [Fact]
    public void Render_SimpleVariable_Substituted()
    {
        _engine.Render("Hello, {{name}}!", new { name = "Alice" })
               .Should().Be("Hello, Alice!");
    }

    [Fact]
    public void Render_UndefinedVariable_EmptyString()
    {
        _engine.Render("{{missing}}", new { })
               .Should().BeEmpty();
    }

    [Fact]
    public void Render_MultipleVariables_AllSubstituted()
    {
        _engine.Render("{{first}} {{last}}", new { first = "John", last = "Doe" })
               .Should().Be("John Doe");
    }

    [Fact]
    public void Render_NoExpressions_PassthroughUnchanged()
    {
        const string tpl = "# Just markdown\nNo expressions here.";
        _engine.Render(tpl, new { }).Should().Be(tpl);
    }

    [Fact]
    public void Render_PascalCaseProperty_MatchesCamelCaseTemplate()
    {
        _engine.Render("{{invoiceNumber}}", new { InvoiceNumber = 42 })
               .Should().Be("42");
    }

    [Fact]
    public void Render_CaseInsensitiveLookup_Works()
    {
        _engine.Render("{{NAME}}", new { name = "Bob" })
               .Should().Be("Bob");
    }

    // ── Format strings ───────────────────────────────────────────────────

    [Fact]
    public void Render_DecimalWithCurrencyFormat_Formatted()
    {
        _engine.Render("{{price:C2}}", new { price = 1234.5m })
               .Should().Contain("1,234.50");
    }

    [Fact]
    public void Render_DecimalWithNoFormat_PlainToString()
    {
        _engine.Render("{{val}}", new { val = 42m })
               .Should().Be("42");
    }

    [Fact]
    public void Render_DateWithFormat_Formatted()
    {
        _engine.Render("{{d:yyyy-MM-dd}}", new { d = new DateTime(2025, 3, 15) })
               .Should().Be("2025-03-15");
    }

    [Fact]
    public void Render_IntegerWithThousandsSeparator_Formatted()
    {
        _engine.Render("{{n:N0}}", new { n = 1_000_000 })
               .Should().Be("1,000,000");
    }

    // ── Loops ─────────────────────────────────────────────────────────────

    [Fact]
    public void Render_EachLoop_IteratesAllItems()
    {
        var result = _engine.Render(
            "{{#each items}}-{{name}}\n{{/each}}",
            new
            {
                items = new[]
                {
                    new { name = "Apple" },
                    new { name = "Banana" },
                    new { name = "Cherry" },
                }
            });

        result.Should().Be("-Apple\n-Banana\n-Cherry\n");
    }

    [Fact]
    public void Render_EachLoopEmpty_ProducesNothing()
    {
        _engine.Render("{{#each items}}{{name}}{{/each}}", new { items = Array.Empty<object>() })
               .Should().BeEmpty();
    }

    [Fact]
    public void Render_EachLoopMissingProperty_ProducesNothing()
    {
        _engine.Render("{{#each missing}}{{x}}{{/each}}", new { })
               .Should().BeEmpty();
    }

    // ── Loop counters ────────────────────────────────────────────────────

    [Fact]
    public void Render_AtIndex_ZeroBased()
    {
        var result = _engine.Render(
            "{{#each items}}{{@index}}{{/each}}",
            new { items = new[] { new { }, new { }, new { } } });

        result.Should().Be("012");
    }

    [Fact]
    public void Render_AtNumber_OneBased()
    {
        var result = _engine.Render(
            "{{#each items}}{{@number}}{{/each}}",
            new { items = new[] { new { }, new { } } });

        result.Should().Be("12");
    }

    // ── Nested loops ──────────────────────────────────────────────────────

    [Fact]
    public void Render_NestedLoops_BothExpandCorrectly()
    {
        var result = _engine.Render(
            "{{#each outer}}{{label}}:{{#each inner}}{{v}}{{/each}};{{/each}}",
            new
            {
                outer = new[]
                {
                    new { label = "A", inner = new[] { new { v = "1" }, new { v = "2" } } },
                    new { label = "B", inner = new[] { new { v = "3" } } },
                }
            });

        result.Should().Be("A:12;B:3;");
    }

    [Fact]
    public void Render_NestedLoops_InnerCounterResetsPerOuter()
    {
        var result = _engine.Render(
            "{{#each rows}}{{#each cells}}{{@number}}{{v}}{{/each}}|{{/each}}",
            new
            {
                rows = new[]
                {
                    new { cells = new[] { new { v = "a" }, new { v = "b" } } },
                    new { cells = new[] { new { v = "c" }, new { v = "d" } } },
                }
            });

        result.Should().Be("1a2b|1c2d|");
    }

    // ── Parent context ────────────────────────────────────────────────────

    [Fact]
    public void Render_ParentContext_ResolvesOuterField()
    {
        var result = _engine.Render(
            "{{#each items}}{{name}}({{../category}}){{/each}}",
            new
            {
                category = "Fruits",
                items    = new[] { new { name = "Apple" }, new { name = "Mango" } },
            });

        result.Should().Be("Apple(Fruits)Mango(Fruits)");
    }

    // ── Aggregations ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("{{sum(orders.amount)}}", "750")]
    [InlineData("{{avg(orders.amount)}}", "250")]
    [InlineData("{{min(orders.amount)}}", "100")]
    [InlineData("{{max(orders.amount)}}", "500")]
    [InlineData("{{count(orders)}}",      "3")]
    public void Render_Aggregation_CorrectResult(string template, string expected)
    {
        var data = new
        {
            orders = new[]
            {
                new { amount = 100m },
                new { amount = 150m },
                new { amount = 500m },
            }
        };

        _engine.Render(template, data).Should().Be(expected);
    }

    [Fact]
    public void Render_AggregationWithFormat_FormatsResult()
    {
        _engine.Render(
            "{{sum(sales.total):C2}}",
            new { sales = new[] { new { total = 1000m }, new { total = 2000.5m } } })
            .Should().Contain("3,000.50");
    }

    [Fact]
    public void Render_AggregationEmptyList_ReturnsZero()
    {
        _engine.Render("{{sum(items.val)}}", new { items = Array.Empty<object>() })
               .Should().Be("0");
    }

    // ── Nested object properties ──────────────────────────────────────────

    [Fact]
    public void Render_NestedObjectDotNotation_Resolves()
    {
        _engine.Render(
            "{{address.city}}, {{address.country}}",
            new { address = new { city = "Prague", country = "CZ" } })
            .Should().Be("Prague, CZ");
    }

    // ── POCO class support ────────────────────────────────────────────────

    [Fact]
    public void Render_PocoClass_PropertiesResolved()
    {
        var data = new Invoice { Number = 99, Customer = "Acme" };
        _engine.Render("Invoice #{{number}} for {{customer}}", data)
               .Should().Be("Invoice #99 for Acme");
    }

    private sealed class Invoice
    {
        public int    Number   { get; set; }
        public string Customer { get; set; } = string.Empty;
    }

    // ── Guard conditions ─────────────────────────────────────────────────

    [Fact]
    public void Render_NullTemplate_ThrowsArgumentNull()
    {
        var act = () => _engine.Render(null!, new { });
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Render_NullData_ThrowsArgumentNull()
    {
        var act = () => _engine.Render("{{x}}", (object)null!);
        act.Should().Throw<ArgumentNullException>();
    }

    // ── Edge cases ───────────────────────────────────────────────────────

    [Fact]
    public void Render_UnclosedExpression_PassthroughRemainder()
    {
        _engine.Render("Hello {{unclosed", new { })
               .Should().Be("Hello {{unclosed");
    }

    [Fact]
    public void Render_ExpressionWithWhitespace_TrimsKey()
    {
        _engine.Render("{{ name }}", new { name = "Bob" })
               .Should().Be("Bob");
    }
}
