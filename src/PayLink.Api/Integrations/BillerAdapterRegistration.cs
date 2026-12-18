using Microsoft.Extensions.DependencyInjection.Extensions;

namespace PayLink.Api.Integrations;

// Registers every IBillerAdapter found in this assembly, so a new biller is added by
// dropping in one adapter class. Program.cs calls this once and never needs to change
// again when a biller is added (hard case 8, NFR-4).
public static class BillerAdapterRegistration
{
    public static IServiceCollection AddBillerAdapters(this IServiceCollection services)
    {
        var adapterTypes = typeof(IBillerAdapter).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false }
                        && typeof(IBillerAdapter).IsAssignableFrom(t));

        foreach (var type in adapterTypes)
            services.TryAddEnumerable(ServiceDescriptor.Scoped(typeof(IBillerAdapter), type));

        return services;
    }
}