using System.Data.Common;
using ConnectionFactory;
using ConnectionFactory.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

public static class ConnectionFactoryServiceCollectionExtensions
{
    /// <summary>Registers a scoped session and a factory for caller-owned sessions.</summary>
    /// <param name="services">The host service collection.</param>
    /// <param name="createConnection">Creates a fresh connection owned by each session.</param>
    /// <param name="configureSession">Provides the options for sessions created in this scope.</param>
    public static IServiceCollection AddConnectionFactory(
        this IServiceCollection services,
        Func<IServiceProvider, DbConnection> createConnection,
        Func<IServiceProvider, SessionOptions>? configureSession = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(createConnection);

        services.TryAddScoped<ICfConnectionFactory>(provider =>
            CreateFactory(provider, null, createConnection, configureSession));
        services.TryAddScoped<ICfConnection>(provider =>
            provider.GetRequiredService<ICfConnectionFactory>().CreateSession());
        return services;
    }

    /// <summary>Registers an independent scoped session and factory under the given database key.
    /// Repeated registrations of the same key preserve the first configuration.</summary>
    public static IServiceCollection AddKeyedConnectionFactory(
        this IServiceCollection services,
        object serviceKey,
        Func<IServiceProvider, DbConnection> createConnection,
        Func<IServiceProvider, SessionOptions>? configureSession = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(serviceKey);
        ArgumentNullException.ThrowIfNull(createConnection);
        if (ReferenceEquals(serviceKey, KeyedService.AnyKey))
            throw new ArgumentException("Specify a database key instead of the wildcard.", nameof(serviceKey));

        services.TryAddKeyedScoped<ICfConnectionFactory>(serviceKey, (provider, key) =>
            CreateFactory(provider, key, createConnection, configureSession));
        services.TryAddKeyedScoped<ICfConnection>(serviceKey, (provider, key) =>
            provider.GetRequiredKeyedService<ICfConnectionFactory>(key).CreateSession());
        return services;
    }

    private static CfConnectionFactory CreateFactory(
        IServiceProvider provider, object? key, Func<IServiceProvider, DbConnection> createConnection,
        Func<IServiceProvider, SessionOptions>? configureSession)
    {
        var options = configureSession?.Invoke(provider)
            ?? (key == null ? provider.GetService<SessionOptions>() : provider.GetKeyedService<SessionOptions>(key))
            ?? new SessionOptions();
        if (options.Logger == null && provider.GetService<ILogger<CfConnection>>() is { } logger)
            options = options with { Logger = logger };

        var dialect = key == null ? provider.GetService<ISqlDialect>() : provider.GetKeyedService<ISqlDialect>(key);
        return new CfConnectionFactory(() => createConnection(provider), dialect, options);
    }
}
