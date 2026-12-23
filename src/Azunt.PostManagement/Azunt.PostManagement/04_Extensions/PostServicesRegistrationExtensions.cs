using Azunt.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Azunt.PostManagement;

/// <summary>
/// PostApp 의존성 주입 확장 메서드
/// </summary>
public static class PostServicesRegistrationExtensions
{
    /// <summary>
    /// 세 가지 구현을 키별로 등록합니다. 키 없는 주입과 Default 키는 선택한 구현을 공유합니다.
    /// 기존 단일 구현 등록 메서드와 둘 중 하나만 사용합니다.
    /// </summary>
    public static IServiceCollection AddKeyedPostRepositories(
        this IServiceCollection services,
        string connectionString,
        string defaultKey = PostRepositoryKeys.EfCore)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        if (defaultKey is not (PostRepositoryKeys.EfCore or PostRepositoryKeys.Dapper or PostRepositoryKeys.AdoNet))
        {
            throw new ArgumentException("Expected EfCore, Dapper or AdoNet.", nameof(defaultKey));
        }

        services.AddDbContext<PostDbContext>(options => options.UseSqlServer(connectionString),
            ServiceLifetime.Transient);
        services.TryAddTransient<PostDbContextFactory>();

        // Each operation opens its own DbContext or SQL connection, including in a Blazor circuit.
        services.AddKeyedScoped<IPostRepository>(PostRepositoryKeys.EfCore, (sp, _) =>
            new PostRepository(sp.GetRequiredService<PostDbContextFactory>(),
                sp.GetRequiredService<ILoggerFactory>(), connectionString));
        services.AddKeyedScoped<IPostRepository>(PostRepositoryKeys.Dapper, (sp, _) =>
            new PostRepositoryDapper(connectionString, sp.GetRequiredService<ILoggerFactory>()));
        services.AddKeyedScoped<IPostRepository>(PostRepositoryKeys.AdoNet, (sp, _) =>
            new PostRepositoryAdoNet(connectionString, sp.GetRequiredService<ILoggerFactory>()));

        services.AddKeyedScoped<IPostRepository>(PostRepositoryKeys.Default, (sp, _) =>
            sp.GetRequiredKeyedService<IPostRepository>(defaultKey));
        services.AddScoped<IPostRepository>(sp => sp.GetRequiredKeyedService<IPostRepository>(defaultKey));
        return services;
    }

    /// <summary>
    /// PostApp 모듈의 서비스를 등록합니다.
    /// </summary>
    /// <param name="services">서비스 컬렉션</param>
    /// <param name="connectionString">기본 연결 문자열</param>
    /// <param name="mode">레포지토리 모드 (EfCore, Dapper, AdoNet)</param>
    /// <param name="dbContextLifetime">DbContext 수명 주기 (기본: Transient)</param>
    public static void AddDependencyInjectionContainerForPostApp(
        this IServiceCollection services,
        string connectionString,
        RepositoryMode mode = Azunt.Models.Enums.RepositoryMode.EfCore,
        ServiceLifetime dbContextLifetime = ServiceLifetime.Transient)
    {
        switch (mode)
        {
            case RepositoryMode.EfCore:
                // EF Core 방식 등록
                services.AddDbContext<PostDbContext>(
                    options => options.UseSqlServer(connectionString),
                    dbContextLifetime);
                services.TryAddTransient<PostDbContextFactory>();
                services.AddTransient<IPostRepository>(sp =>
                    new PostRepository(sp.GetRequiredService<PostDbContextFactory>(),
                        sp.GetRequiredService<ILoggerFactory>(), connectionString));
                break;

            case RepositoryMode.Dapper:
                // Dapper 방식 등록
                services.AddTransient<IPostRepository>(provider =>
                    new PostRepositoryDapper(
                        connectionString,
                        provider.GetRequiredService<ILoggerFactory>()));
                break;

            case RepositoryMode.AdoNet:
                // ADO.NET 방식 등록
                services.AddTransient<IPostRepository>(provider =>
                    new PostRepositoryAdoNet(
                        connectionString,
                        provider.GetRequiredService<ILoggerFactory>()));
                break;

            default:
                throw new InvalidOperationException(
                    $"Invalid repository mode '{mode}'. Supported modes: EfCore, Dapper, AdoNet.");
        }
    }
}
