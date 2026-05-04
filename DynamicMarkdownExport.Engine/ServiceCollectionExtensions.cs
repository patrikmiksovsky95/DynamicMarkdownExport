using Microsoft.Extensions.DependencyInjection;

namespace DynamicMarkdownExport.Engine;

/// <summary>
/// Extension methods for registering the template engine with the DI container.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ITemplateEngine"/> as a singleton using the built-in
    /// <see cref="TemplateEngine"/> implementation.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddDynamicMarkdownEngine(this IServiceCollection services)
    {
        services.AddSingleton<ITemplateEngine, TemplateEngine>();
        return services;
    }
}
