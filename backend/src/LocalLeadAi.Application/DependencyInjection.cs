using Microsoft.Extensions.DependencyInjection;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Application.Services;

namespace LocalLeadAi.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        return services;
    }
}
