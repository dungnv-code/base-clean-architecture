#nullable disable

using Application;
using Application.IRepositories;
using Application.IServices;
using Application.Services;
using Infrastructure.Email;
using Infrastructure.Persistence;
using Infrastructure.Repositories;
using Infrastructure.Settings.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("DefaultConnection"),
                b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        // Generic repository
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));

        // Typed repositories
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserRoleRepository, UserRoleRepository>();
        services.AddScoped<IAuthSessionRepository, AuthSessionRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        // Email
        services.Configure<EmailSettings>(configuration.GetSection("Email"));
        services.AddSingleton<IEmailRepository, SmtpEmailService>();

        // Redis (cache) - bỏ qua nếu chưa cấu hình connection string
        var redisConnection = configuration.GetConnectionString("Redis")
            ?? configuration["Redis:Connection"];

        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ =>
            {
                var options = ConfigurationOptions.Parse(redisConnection);

                // Mật khẩu Redis (nếu có) lấy từ config Redis:Password (được nạp từ
                // biến môi trường REDIS_PASSWORD). Gán trực tiếp để không phải escape
                // ký tự đặc biệt trong connection string.
                var redisPassword = configuration["Redis:Password"];
                if (!string.IsNullOrWhiteSpace(redisPassword))
                    options.Password = redisPassword;

                options.AbortOnConnectFail = false;
                options.ConnectRetry = 3;
                options.ConnectTimeout = 5000;
                options.KeepAlive = 60;
                options.ClientName = "basebe-api";
                return ConnectionMultiplexer.Connect(options);
            });
            services.AddSingleton<IRedisService, RedisService>();
        }
        else
        {
            // Chưa cấu hình Redis -> dùng no-op để inject IRedisService vẫn chạy bình thường.
            services.AddSingleton<IRedisService, NullRedisService>();
        }

        // Application services
        services.AddApplication();

        return services;
    }
}
