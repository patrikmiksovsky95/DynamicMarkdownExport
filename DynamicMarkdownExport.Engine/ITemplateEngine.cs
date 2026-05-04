namespace DynamicMarkdownExport.Engine;

/// <summary>
/// Renders Markdown templates by substituting expressions with data values.
/// </summary>
public interface ITemplateEngine
{
    /// <summary>
    /// Renders <paramref name="template"/> using the supplied <paramref name="data"/> context.
    /// </summary>
    /// <param name="template">
    /// A Markdown string containing <c>{{expressions}}</c>.
    /// See the README for the full syntax reference.
    /// </param>
    /// <param name="data">
    /// Any object whose public properties become template variables.
    /// Use anonymous types, POCOs, or arrays. Collection properties become
    /// iterable with <c>{{#each}}</c>. Property names are matched
    /// case-insensitively (PascalCase props work alongside camelCase templates).
    /// </param>
    /// <returns>The rendered Markdown string.</returns>
    string Render(string template, object data);
}
