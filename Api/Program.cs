using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Application.Constants;
using Application.DTOs.EForm;
using Application.Services;
using Application.Settings;
using DotNetEnv;
using Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Application.IRepositories;
using Application.IServices;
using Domain.Entities;
Env.Load();

var builder = WebApplication.CreateBuilder(args);
builder.Configuration["Jwt:Secret"] = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
builder.Configuration["Email:Password"] = Environment.GetEnvironmentVariable("EMAIL_PASSWORD");

// Mật khẩu Redis lấy từ biến môi trường REDIS_PASSWORD (không commit vào appsettings).
// Truyền qua config riêng thay vì nối chuỗi để tránh trùng "password=" hoặc vỡ
// connection string khi mật khẩu chứa ký tự đặc biệt (',', '=', ...).
var redisPassword = Environment.GetEnvironmentVariable("REDIS_PASSWORD");
if (!string.IsNullOrWhiteSpace(redisPassword))
{
    builder.Configuration["Redis:Password"] = redisPassword;
}

builder.Services.Configure<JwtSettings>(
    builder.Configuration.GetSection("JwtSettings")
);

builder.Services.AddOptions<JwtSettings>()
    .Bind(builder.Configuration.GetSection(JwtSettings.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

var jwt = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()!;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true, // Kiểm tra issuer của token
            ValidateAudience = true, // Kiểm tra audience của token
            ValidateLifetime = true, // Kiểm tra thời hạn token
            ValidateIssuerSigningKey = true, // Kiểm tra chữ ký issuer
            ValidIssuer = jwt.Issuer, // Issuer hợp lệ
            ValidAudience = jwt.Audience, // Audience hợp lệ
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret)), // Khóa ký token
            ClockSkew = TimeSpan.FromMinutes(1), // Cho phép lệch thời gian 1 phút
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = JwtRegisteredClaimNames.Name
        };
        o.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                var sidRaw = ctx.Principal?.FindFirstValue(CustomClaimTypes.SessionId);
                var tvRaw = ctx.Principal?.FindFirstValue(CustomClaimTypes.TokenVersion);

                if (!Guid.TryParse(sidRaw, out var sessionId) || !int.TryParse(tvRaw, out var tokenVersion))
                {
                    ctx.Fail("Invalid session claims");
                    return;
                }

                var sessionRepo = ctx.HttpContext.RequestServices
                .GetRequiredService<IAuthSessionRepository>();

                var session = await sessionRepo.GetByIdAsNoTrackingAsync(sessionId);

                if (session == null
                || session.Status != AuthSessionStatus.Active
                || session.RevokedAt != null
                || session.ExpiresAt <= DateTime.UtcNow
                || session.AbsoluteExpiresAt <= DateTime.UtcNow
                || session.TokenVersion != tokenVersion)
                {
                    ctx.Fail("Token revoked");
                }
            },
            OnChallenge = ctx =>
            {
                ctx.HandleResponse();
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return ctx.Response.WriteAsJsonAsync(
                    TResponse.FailResponse(CommonMessage.UNAUTHORIZED, 401));
            },
            OnForbidden = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return ctx.Response.WriteAsJsonAsync(
                    TResponse.FailResponse(CommonMessage.ACCESS_DENIED, 403));
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddControllers();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new()
    {
        Title = "base",
        Version = "v1",
        Description = "base"
    });

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    c.IncludeXmlComments(xmlPath);

    // Cấu hình auth cho Swagger
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Nhập JWT Token"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyMethod().AllowAnyHeader());
});

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.Configure<ForwardedHeadersOptions>(o =>
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "base v1");
    c.RoutePrefix = "swagger";
});

app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow }));

app.UseForwardedHeaders();

app.UseCors();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await app.RunAsync();
