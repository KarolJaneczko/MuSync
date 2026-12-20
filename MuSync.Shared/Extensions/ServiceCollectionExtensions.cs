using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MuSync.Shared.Configuration;

namespace MuSync.Shared.Extensions;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSettings<TSettings>()
            where TSettings : class, ISettings, new()
        {
            services.AddOptions<TSettings>()
                .BindConfiguration(TSettings.SectionName, binder => binder.ErrorOnUnknownConfiguration = true);
            services.AddSingleton<IValidateOptions<TSettings>, SettingsValidator<TSettings>>();

            return services;
        }
    }
}