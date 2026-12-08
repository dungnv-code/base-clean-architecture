# Kiến trúc & Công nghệ — basebe API

> Tài liệu mô tả **hiện trạng** kiến trúc và công nghệ của dự án `basebe` (.NET 8, Clean Architecture).
> Ghi chú: một số tài liệu khác (`KienTruc.md`, `temp.md`) là *thiết kế/kế hoạch*, có phần **chưa được implement**. Tài liệu này bám theo code thực tế.

---

## 1. Tổng quan

`basebe` là một **Web API quản lý người dùng & xác thực** xây dựng trên .NET 8 theo mô hình **Clean Architecture** (4 tầng). Chức năng chính:

- CRUD người dùng (`User`) và vai trò (`Role`).
- Xác thực **JWT Access Token** kết hợp **Auth Session** theo thiết bị.
- **Refresh Token** xoay vòng (rotation) + phát hiện tái sử dụng (reuse detection).
- Quản lý phiên đăng nhập (đăng xuất 1 phiên / tất cả phiên, thu hồi phiên).
- Gửi email (SMTP) — hiện dùng cho test.
- Redis cache (hạ tầng dựng sẵn, **chưa tích hợp vào nghiệp vụ**).

---

## 2. Tech Stack

| Thành phần | Công nghệ / Thư viện | Ghi chú |
|------------|----------------------|---------|
| Runtime | **.NET 8** (`net8.0`) | Tất cả project |
| Web framework | ASP.NET Core Web API | `Microsoft.NET.Sdk.Web` |
| ORM | **Entity Framework Core 8** | SQL Server provider |
| Database | **SQL Server** (`UseSqlServer`) | `DbSet`: Users, Roles, UserRoles, AuthSessions, RefreshTokens |
| Migration | EF Core Migrations | `MigrationsAssembly = Infrastructure` |
| Xác thực | **JWT Bearer** (`Microsoft.AspNetCore.Authentication.JwtBearer`) | Custom event `OnTokenValidated` |
| Hash mật khẩu | `Microsoft.AspNetCore.Identity` `PasswordHasher<string>` | Qua `HashPass` |
| Logging | `Microsoft.Extensions.Logging` + **Serilog** (package) | Serilog **chưa được wire** trong `Program.cs` |
| Redis cache | **StackExchange.Redis** | `RedisService` + `NullRedisService` fallback |
| Email | **MailKit** | `SmtpEmailService` (Mailtrap sandbox) |
| API docs | **Swagger / Swashbuckle** | Luôn bật tại `/swagger` |
| Cấu hình bí mật | **DotNetEnv** (`.env`) + Env vars | `JWT_SECRET_KEY`, `EMAIL_PASSWORD` |
| User-Agent parse | **UAParser** | Sinh tên thiết bị cho session |
| Serialization | `System.Text.Json` / `Newtonsoft.Json` | JSON cache dùng System.Text.Json |

> ⚠️ **Lệch phiên bản package**: một số gói `Microsoft.Extensions.*` dùng `10.0.x` trong khi EF Core dùng `8.0.30` (Infrastructure/Api) và `8.0.20` (Application). Nên đồng bộ để tránh `NU1605`/`MSB3277`.

---

## 3. Cấu trúc Solution & Phân tầng

```
Base code be.sln
├── Domain          (class library)  — Entities, Enums, BaseEntity
├── Application     (class library)  — DTO, interface, Service, Helper, Settings
├── Infrastructure  (class library)  — EF DbContext, Migrations, Repository, Email, DI
└── Api             (web, startup)   — Controllers, Program.cs, appsettings
```

**Quan hệ tham chiếu (Dependency Rule):**

```
Domain  ◄──  Application  ◄──  Infrastructure  ◄──  Api
```

| Tầng | Trách nhiệm | Thành phần chính |
|------|-------------|------------------|
| **Domain** | Mô hình nghiệp vụ, không phụ thuộc tầng nào | `User`, `Role`, `UserRole`, `AuthSession`, `RefreshToken`, `BaseEntity`, enum |
| **Application** | Use case, hợp đồng (interface), DTO, mapping, helper | `IUserService`/`UserService`, `IRoleService`/`RoleService`, `IJwtTokenService`, `IRedisService`, `IRepository<T>`, `IUnitOfWork`, DTO, `HashPass`, `DeviceInfoHelper` |
| **Infrastructure** | Hiện thực hạ tầng (DB, repo, email, cache) | `AppDbContext`, configurations, `Repository<T>`, `UnitOfWork`, `SmtpEmailService`, `RedisService`, `DependencyInjection` |
| **Api** | Giao tiếp HTTP, DI/startup, middleware pipeline | `BaseController`, `UserController`, `RoleController`, `Program.cs` |

DI được gom 2 nơi:
- `Application/DependencyInjection.cs` → `AddApplication()` (service nghiệp vụ)
- `Infrastructure/DependencyInjection.cs` → `AddInfrastructure(config)` (DbContext, repository, UoW, email, redis)

---

## 4. Sơ đồ kiến trúc

```
                       ┌──────────────────────────────────────────────┐
         HTTP request  │                  API (Api)                    │
        ──────────────►│  Swagger · CORS · ForwardedHeaders · Health   │
                       │  Authentication(JWT) ─► Authorization         │
                       │  Controllers (BaseController: [Authorize])     │
                       └───────────────────────┬──────────────────────┘
                                               │  gọi interface
                       ┌───────────────────────▼──────────────────────┐
                       │              APPLICATION                       │
                       │  UserService · RoleService · JwtTokenService   │
                       │  IRepository<T> · IUnitOfWork · IRedisService  │
                       │  DTO · HashPass · DeviceInfo                   │
                       └───────────────────────┬──────────────────────┘
                                               │  interface
                       ┌───────────────────────▼──────────────────────┐
                       │             INFRASTRUCTURE                     │
                       │  Repository<T> · UnitOfWork · AppDbContext     │
                       │  SmtpEmailService · RedisService/NullRedis     │
                       │  EF Migrations · Fluent Configurations         │
                       └───────┬─────────────────────────┬─────────────┘
                               │                         │
                       ┌───────▼────────┐        ┌────────▼──────────┐
                       │  SQL Server    │        │  Redis (optional) │
                       └────────────────┘        └───────────────────┘
                                               ┌───────────────────┐
                                               │  SMTP (Mailtrap)  │
                                               └───────────────────┘
                       ┌──────────────────────────────────────────────┐
                       │               DOMAIN                          │
                       │  Entities · Enums · BaseEntity                │
                       └──────────────────────────────────────────────┘
```

---

## 5. Pipeline xử lý request (`Api/Program.cs`)

```
Env.Load()                     ← nạp .env (DotNetEnv)
Jwt:Secret ← JWT_SECRET_KEY
Email:Password ← EMAIL_PASSWORD

Services:
  JwtSettings  (bind section "Jwt", ValidateDataAnnotations)
  Authentication: JWT Bearer (custom events OnTokenValidated/OnChallenge/OnForbidden)
  Authorization
  Controllers
  JwtTokenService (Singleton)
  SwaggerGen (+ Bearer security)
  CORS: AllowAnyOrigin/AnyMethod/AnyHeader
  AddInfrastructure(config)   → DbContext, repos, UoW, email, redis
  ForwardedHeaders

Middleware order:
  UseSwagger / SwaggerUI
  MapGet("/health")
  UseForwardedHeaders
  UseCors
  UseHttpsRedirection
  UseAuthentication
  UseAuthorization
  MapControllers
```

**Điểm đáng chú ý**
- Response lỗi xác thực được chuẩn hoá về `TResponse` qua `OnChallenge` (401) / `OnForbidden` (403).
- `OnTokenValidated` **truy vấn lại DB** kiểm tra session mỗi request (status, `RevokedAt`, `ExpiresAt`, `AbsoluteExpiresAt`, `TokenVersion`). Đúng bảo mật nhưng tốn 1 query/request — có thể tối ưu bằng Redis.
- Swagger đang **bật ở mọi môi trường** và CORS `AllowAnyOrigin` — cần siết khi production.

---

## 6. Luồng xác thực & Refresh Token

### 6.1. Access Token (JWT)
`JwtTokenService.GenerateAccessToken(user, roles, tokenVersion, sessionId)`:

| Claim | Ý nghĩa |
|-------|---------|
| `sub` | UserId |
| `jti` | Id token |
| `sid` (`CustomClaimTypes.SessionId`) | Gắn với AuthSession |
| `tv` (`CustomClaimTypes.TokenVersion`) | Chống dùng token cũ sau khi session bị thu hồi |
| `ClaimTypes.Role` | Danh sách role code |

Thuật toán: `HMACSHA256`, `Issuer`/`Audience` từ `JwtSettings`, hết hạn `ExpirationMinutes`.

### 6.2. Session theo thiết bị (`AuthSession`)
- 1 user ↔ nhiều session (theo `DeviceId`/`UserAgent`).
- Lưu `Status` (Active/Revoked/Expired), `TokenVersion`, `ExpiresAt` (trượt), `AbsoluteExpiresAt` (tối đa), `RevokedReason`.
- Mỗi lần login tăng `TokenVersion` → vô hiệu token cũ.

### 6.3. Refresh Token rotation + reuse detection
`RefreshToken` lưu **hash SHA-256** (không lưu raw), có `FamilyId`, `UsedAt`, `RevokedAt`, `ReplacedById`.

```
RefreshTokenAsync:
  BEGIN TRANSACTION
  TryMarkAsUsedAsync(id)            (UPDATE ... WHERE UsedAt IS NULL → atomic)
    ├─ affected == 1 → happy path:
    │     update session (LastUsedAt, ExpiresAt, UA, IP)
    │     tạo refresh token mới (cùng FamilyId)
    │     đánh dấu token cũ UsedAt + ReplacedById
    │     COMMIT
    └─ affected == 0:
          nếu token đã UsedAt → REFRESH TOKEN REUSE:
             thu hồi session + toàn bộ refresh token còn hiệu lực, COMMIT
          ngược lại → ROLLBACK (không hợp lệ/đã dùng)
  COMMIT / ROLLBACK
```

Các API liên quan: `login`, `logout`, `refresh-token`, `LogoutAllSessions`, `RevokeSession`, `GetMySessions`, `GetAllSessions`.

---

## 7. Domain Model / Database Schema

`BaseEntity`: `Id (Guid, client-gen)`, `CreatedAt`, `UpdatedAt`.

```
Users
  Id, Name, Email(U), PhoneNumber, Password, Address, Avatar, IsDeleted,
  TenantId?, SecurityStamp, CreatedAt, UpdatedAt

Roles
  Id, Name, Code(U), CreatedAt, UpdatedAt

UserRoles            (User N─N Role)
  Id, UserId → Users, RoleId → Roles

AuthSessions
  Id, UserId → Users, TenantId?, DeviceId?, DeviceName, UserAgent?, IpAddress,
  Status(enum→string), LastUsedAt, ExpiresAt, AbsoluteExpiresAt,
  TokenVersion, RevokedAt?, RevokedReason?
  Index: (UserId, Status), (UserId, DeviceId), (ExpiresAt)
  FK User (Cascade)

RefreshTokens
  Id, SessionId → AuthSessions, TokenHash(U, fixed 64), FamilyId, ReplacedById?,
  ExpiresAt, UsedAt?, RevokedAt?, RevokedReason?
  Index: TokenHash(U), FamilyId, (SessionId, UsedAt, RevokedAt)
  FK Session (Cascade), FK ReplacedBy (Restrict)
```

Fluent Configurations: `UserConfiguration`, `RoleConfiguration`, `UserRoleConfiguration`, `AuthSessionConfiguration`, `RefreshTokenConfiguration`, load qua `ApplyConfigurationsFromAssembly`.

Migration hiện có: `InitialCreate`, `add1`, `refreshtoken`, `updateUserSession`, `AddAuthSessionsAndRefreshTokens`, `TenMigration`, `TenMigratio3`.

---

## 8. Repository & Unit of Work

- **`Repository<T>`** (generic): `GetById(AsNoTracking)`, `Create`, `CreateRange`, `Update`, `Delete`, `Any`, `Count`, `GetList(predicate, skip, take, orderBy, descending)`.
  - Mỗi thao tác ghi **tự gọi `SaveChangesAsync`**.
  - Repository chuyên biệt: `UserRepository` (search + `GetByEmailAsync`), `UserRoleRepository`, `AuthSessionRepository`, `RefreshTokenRepository` (dùng `ExecuteUpdateAsync` cho thao tác atomic), `RolesRepository`.
- **`UnitOfWork`**: `SaveChangesAsync`, `BeginTransactionAsync`, `CommitAsync`, `RollbackAsync`, `IAsyncDisposable`.
  - Dùng transaction cho luồng nhiều bước: `CreateAsync` (user + userRole), `RefreshTokenAsync`, `LogoutAllSessionAsync`, `UpdateAsync`.
  - `SaveChanges` trong repository **join** transaction đang mở trên cùng `DbContext` (scoped) → atomic.

---

## 9. Chuẩn Response

Mọi endpoint trả `TResponse` / `TResponse<T>` (`Application/DTOs/EForm/TResponse.cs`):

```json
{
  "code": 200,
  "success": true,
  "message": "Success",
  "data": { },
  "metaData": { "page": 1, "pageSize": 10, "total": 42 }
}
```

Controller trả `Ok(TResponse)`, nên **HTTP status luôn 200**, mã lỗi nằm trong `code` (trừ 401/403 do middleware auth).

---

## 10. Cấu hình

### 10.1. appsettings
```jsonc
{
  "ConnectionStrings": {
    "DefaultConnection": "Data Source=localhost\\SQLEXPRESS;Initial Catalog=HighSchools;...",
    "Redis": "localhost:6379,password=...,abortConnect=false"
  },
  "Jwt": { "Issuer": "base", "Audience": "base", "ExpirationMinutes": 60,
           "RefreshTokenExpirationDays": 7, "AbsoluteRefreshTokenExpirationDays": 30 },
  "Email": { "Host": "...", "Port": 587, "Username": "...", "UseStartTls": true, "Timeout": 30000 }
}
```

### 10.2. Bí mật qua biến môi trường (`.env` + DotNetEnv)
- `JWT_SECRET_KEY` → `Jwt:Secret`
- `EMAIL_PASSWORD` → `Email:Password`

> `JwtSettings.SectionName = "Jwt"`. Lưu ý `appsettings.json` **không chứa `Secret`** — bắt buộc phải có env, nếu không JWT không ký được.

### 10.3. Môi trường chạy
`launchSettings.json`: profile `https` → `https://localhost:7151`, `http://localhost:5156`, mở Swagger.

---

## 11. API Endpoints hiện có

**UserController** — `api/User`
| Method | Route | Auth | Mô tả |
|--------|-------|------|-------|
| GET | `/api/User` | ✔ | Danh sách + phân trang/tìm kiếm |
| GET | `/api/User/{id}` | ✔ | Chi tiết |
| POST | `/api/User` | ✔ | Tạo user (+ gán role) |
| PUT | `/api/User/{id}` | ✔ | Cập nhật |
| DELETE | `/api/User/{id}` | ✔ | Xoá |
| POST | `/api/User/login` | ẩn danh | Đăng nhập |
| POST | `/api/User/logout` | ✔ | Đăng xuất phiên hiện tại |
| POST | `/api/User/refresh-token` | ẩn danh | Làm mới access token |
| POST | `/api/User/LogoutAllSessions` | ✔ | Thu hồi tất cả phiên |
| GET | `/api/User/GetAllSessions` | ✔ | Tất cả phiên |
| GET | `/api/User/GetMySessions` | ✔ | Phiên của tôi |
| POST | `/api/User/RevokeSession` | ✔ | Thu hồi 1 phiên |
| POST | `/api/User/TestSendEmail` | ẩn danh | Test SMTP |

**RoleController** — `api/Role`: `GET /`, `GET /{id}`, `POST /`, `PUT /{id}`, `DELETE /{id}` (đều yêu cầu auth).

**Khác**: `GET /health` → `{ status, timestamp }`.

---

## 12. Hạ tầng phụ trợ

### 12.1. Redis (`Application/Services/RedisService.cs`)
- API: String, JSON, Cache-aside (`GetOrSetAsync`), Counter, Hash, List (queue), Set, Debug (SCAN).
- **Graceful degradation**: bọc `RedisException` → log warning + trả default, **không làm vỡ request**.
- `GetOrSetAsync`: lock in-process (`SemaphoreSlim`) + double-check chống stampede, timeout 10s.
- **`NullRedisService`**: fallback no-op khi chưa cấu hình Redis (DI không lỗi).
- **Trạng thái: CHƯA được inject/ sử dụng ở tầng nghiệp vụ.**

### 12.2. Email (`Infrastructure/Email/SmtpEmailService.cs`)
- MailKit, cấu hình `EmailSettings`, hỗ trợ SSL/STARTTLS tuỳ `Port`/`UseStartTls`. Log lỗi khi gửi thất bại.

---

## 13. Điểm cần lưu ý / Nợ kỹ thuật

| # | Vấn đề | Đề xuất |
|---|--------|---------|
| 1 | `Serilog` có package nhưng **chưa wire** trong `Program.cs` | Thêm `UseSerilog` + sink (Console/File) để log tập trung |
| 2 | Redis chưa tích hợp | Cache `GetList/GetById`, session check, dùng distributed lock khi scale |
| 3 | `OnTokenValidated` query DB mỗi request | Cache session (Redis) hoặc short-TTL memory cache |
| 4 | Response luôn HTTP 200 | Cân nhắc map `TResponse.Code` → HTTP status chuẩn |
| 5 | `TResponse.FailResponse` trong service nuốt lỗi, thiếu log ở vài chỗ | Đồng bộ logging `LogError` |
| 6 | Swagger + CORS `AllowAnyOrigin` mở toàn bộ | Giới hạn theo môi trường/domain |
| 7 | Bí mật & connection string trong `appsettings.json` | Dùng User Secrets / Vault / env cho production |
| 8 | Lệch phiên bản package (`10.0.x` vs `8.0.x`) | Đồng bộ version EF & Extensions |
| 9 | `Npgsql` còn tham chiếu nhưng DB thực tế là SQL Server | Gỡ package không dùng |
| 10 | RBAC mới ở mức **role-based** (`ClaimTypes.Role`), chưa có bảng Permission | Nếu cần fine-grained, implement theo `KienTruc.md` |

---

## 14. Chạy dự án (tóm tắt)

```bash
dotnet restore
dotnet ef database update --project Infrastructure --startup-project Api   # tạo DB từ migrations
dotnet run --project Api
```

- Swagger: `https://localhost:7151/swagger`
- Health: `https://localhost:7151/health`

> Chi tiết migration & vận hành xem `Doc/README.md`. Thiết kế RBAC mong muốn xem `Doc/KienTruc.md`.
