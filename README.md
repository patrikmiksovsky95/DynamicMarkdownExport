# DynamicMarkdownExport.Engine

[![CI](https://github.com/YOUR_GITHUB_USERNAME/DynamicMarkdownExport/actions/workflows/ci.yml/badge.svg)](https://github.com/YOUR_GITHUB_USERNAME/DynamicMarkdownExport/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/badge/nuget-GitHub%20Packages-blue)](https://github.com/YOUR_GITHUB_USERNAME/DynamicMarkdownExport/pkgs/nuget/DynamicMarkdownExport.Engine)

A lightweight, zero-dependency Markdown template engine for .NET 8+.

Embed data into plain Markdown using a Handlebars-inspired syntax — variables, format strings, loops, nested loops, parent-context references, and aggregation functions. Thread-safe and DI-friendly.

---

## Installation

### From GitHub Packages

1. Add the GitHub Packages source to your `nuget.config` (create one in the repo root if it doesn't exist):

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="github" value="https://nuget.pkg.github.com/YOUR_GITHUB_USERNAME/index.json" />
  </packageSources>
  <packageSourceCredentials>
    <github>
      <add key="Username" value="YOUR_GITHUB_USERNAME" />
      <!-- Use a GitHub Personal Access Token with read:packages scope -->
      <add key="ClearTextPassword" value="YOUR_GITHUB_PAT" />
    </github>
  </packageSourceCredentials>
</configuration>
```

2. Install the package:

```bash
dotnet add package DynamicMarkdownExport.Engine
```

### From source (project reference)

Clone this repository and reference the library project directly:

```bash
git clone https://github.com/YOUR_GITHUB_USERNAME/DynamicMarkdownExport.git
```

```xml
<ProjectReference Include="../DynamicMarkdownExport/DynamicMarkdownExport.Engine/DynamicMarkdownExport.Engine.csproj" />
```

---

## Quick start

### Without DI

```csharp
using DynamicMarkdownExport.Engine;

var engine = new TemplateEngine();

var data = new Dictionary<string, object>
{
    ["name"]  = "Alice",
    ["score"] = 98.5m,
    ["date"]  = DateTime.Today,
};

string markdown = engine.Render(
    "# Hello, {{name}}!\n\nScore: **{{score:F1}}**  \nDate: {{date:yyyy-MM-dd}}",
    data);
```

### ASP.NET Core / Blazor (DI)

```csharp
// Program.cs
using DynamicMarkdownExport.Engine;

builder.Services.AddDynamicMarkdownEngine();
```

```csharp
// Inject wherever needed
public class ReportService(ITemplateEngine engine)
{
    public string Generate(ReportData data) =>
        engine.Render(TemplateStore.InvoiceTemplate, data.ToContext());
}
```

```razor
@* Blazor component *@
@inject ITemplateEngine Engine
```

---

## Template syntax

Every expression is wrapped in `{{ }}`. Everything outside an expression is passed through unchanged.

### Variables

```
{{key}}
```

Substitutes the value of `key` from the data dictionary. Undefined keys render as an empty string.

```
Hello, {{firstName}} {{lastName}}!
```

---

### Format strings

```
{{key:format}}
```

Appends a standard [.NET numeric](https://learn.microsoft.com/en-us/dotnet/standard/base-types/standard-numeric-format-strings)
or [date/time](https://learn.microsoft.com/en-us/dotnet/standard/base-types/custom-date-and-time-format-strings) format string after a colon.

| Expression | Value | Result |
|---|---|---|
| `{{price:C2}}` | `1234.5` | `$1,234.50` |
| `{{rate:P1}}` | `0.156` | `15.6%` |
| `{{qty:N0}}` | `1000000` | `1,000,000` |
| `{{pi:F4}}` | `3.14159` | `3.1416` |
| `{{date:yyyy-MM-dd}}` | `DateTime` | `2025-03-15` |
| `{{date:MMMM dd, yyyy}}` | `DateTime` | `March 15, 2025` |
| `{{date:dddd}}` | `DateTime` | `Saturday` |

---

### Loops

```
{{#each listKey}}
  {{field}}
{{/each}}
```

Iterates over a `List<Dictionary<string, object>>`. Inside the block the context shifts to the current item.

```markdown
## Products

{{#each products}}
- **{{name}}** — {{price:C2}}
{{/each}}
```

---

### Loop counters

Two automatic variables are available inside every loop:

| Variable | Description |
|---|---|
| `{{@index}}` | 0-based position |
| `{{@number}}` | 1-based position |

```markdown
| # | Name | Price |
|---|------|------:|
{{#each products}}| {{@number}} | {{name}} | {{price:C2}} |
{{/each}}
```

---

### Nested loops

Loops can be nested to any depth. Each level has its own `@index` / `@number` counters.

```markdown
{{#each departments}}
## {{name}}

{{#each members}}
{{@number}}. {{firstName}} {{lastName}}
{{/each}}

{{/each}}
```

Data shape:
```csharp
new Dictionary<string, object>
{
    ["departments"] = new List<Dictionary<string, object>>
    {
        new()
        {
            ["name"]    = "Engineering",
            ["members"] = new List<Dictionary<string, object>>
            {
                new() { ["firstName"] = "Alice", ["lastName"] = "Chen" },
                new() { ["firstName"] = "Bob",   ["lastName"] = "Singh" },
            }
        }
    }
}
```

---

### Parent context (`../`)

Access a field from the outer loop's context by prefixing with `../`. Chain multiple levels with `../../`.

```markdown
{{#each departments}}
{{#each members}}
- {{firstName}} belongs to **{{../name}}**
{{/each}}
{{/each}}
```

---

### Aggregation functions

Compute statistics over a list's numeric field. Format strings work here too.

```
{{func(list.field)}}
{{func(list.field):format}}
```

| Function | Description |
|---|---|
| `sum` | Total of all values |
| `avg` | Arithmetic mean |
| `count` | Number of items (no field required) |
| `min` | Smallest value |
| `max` | Largest value |

```markdown
| Metric | Value |
|--------|------:|
| Items  | {{count(orders)}} |
| Total  | {{sum(orders.amount):C2}} |
| Avg    | {{avg(orders.amount):C2}} |
| Min    | {{min(orders.amount):C2}} |
| Max    | {{max(orders.amount):C2}} |
```

---

## Full example

```csharp
var engine = new TemplateEngine();

var items = new List<Dictionary<string, object>>
{
    new() { ["desc"] = "Design",  ["qty"] = 1, ["price"] = 1500m, ["total"] = 1500m },
    new() { ["desc"] = "Hosting", ["qty"] = 3, ["price"] =   50m, ["total"] =  150m },
};

decimal subtotal = 1650m;
decimal tax      = 165m;

var data = new Dictionary<string, object>
{
    ["invoiceNo"] = 1042,
    ["customer"]  = "Acme Corp",
    ["date"]      = new DateTime(2025, 5, 4),
    ["items"]     = items,
    ["subtotal"]  = subtotal,
    ["tax"]       = tax,
    ["grandTotal"]= subtotal + tax,
};

const string template = """
    # Invoice \#{{invoiceNo}}

    **Customer:** {{customer}}  
    **Date:** {{date:MMMM dd, yyyy}}

    | \# | Description | Qty | Price | Total |
    |---|---|:---:|---:|---:|
    {{#each items}}| {{@number}} | {{desc}} | {{qty}} | {{price:C2}} | {{total:C2}} |
    {{/each}}

    | | |
    |---:|---:|
    | Subtotal | {{subtotal:C2}} |
    | Tax (10%) | {{tax:C2}} |
    | **Grand Total** | **{{grandTotal:C2}}** |
    """;

string markdown = engine.Render(template, data);
```

---

## Data model reference

| Value type | How to pass it |
|---|---|
| `string`, `int`, `long` | Directly as `Dictionary<string, object>` value |
| `decimal`, `double`, `float` | Same — use these for monetary values |
| `DateTime`, `DateOnly` | Pass the struct; format with a date format string |
| List for `{{#each}}` | `List<Dictionary<string, object>>` |
| Nested object | `Dictionary<string, object>` — access with dot notation `{{address.city}}` |

---

## Releasing a new version

1. Update `<Version>` in `DynamicMarkdownExport.Engine.csproj`.
2. Commit and push.
3. Create a **GitHub Release** with a tag like `v1.2.3`.
4. The [publish workflow](.github/workflows/publish.yml) automatically packs and pushes to GitHub Packages.

To also publish to [nuget.org](https://nuget.org), add a `NUGET_API_KEY` secret in your repo settings and uncomment the relevant step in the workflow.

---

## Contributing

Pull requests are welcome. Please add or update tests in `DynamicMarkdownExport.Engine.Tests` for any changed behaviour.

```bash
dotnet test
```

## License

[MIT](LICENSE)
