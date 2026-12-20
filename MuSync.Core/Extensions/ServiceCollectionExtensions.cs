using Microsoft.Extensions.DependencyInjection;
using MuSync.Core.Services;

namespace MuSync.Core.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDatabase(this IServiceCollection services)
    {
        services.AddSingleton<DatabaseService>();
        services.AddSingleton<LogService>();

        return services;
    }
}