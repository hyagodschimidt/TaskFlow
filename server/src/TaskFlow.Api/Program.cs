using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using System.Security.Claims;
using System.Text;
using TaskFlow.Api.Authentication;
using TaskFlow.Api.Middlewares;
using TaskFlow.Application.Interfaces.Authentication;
using TaskFlow.Application.Interfaces.Persistence;
using TaskFlow.Application.Interfaces.Repositories;
using TaskFlow.Application.Interfaces.Security;
using TaskFlow.Application.Interfaces.UseCases;
using TaskFlow.Application.UseCases.AppUsers;
using TaskFlow.Application.UseCases.Authentication;
using TaskFlow.Application.UseCases.Companies;
using TaskFlow.Application.UseCases.Tasks;
using TaskFlow.Application.Validators.Users;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Persistence.Repositories;
using TaskFlow.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);


builder.Services.AddOpenApi();
builder.Services.AddControllers();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Place your JWT token here, it's not necessary write bearer.",
    });
    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtSettings>>((options, jwtSettings) =>
    {
        var settings = jwtSettings.Value;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.Audience,
            ValidateLifetime = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(settings.Key)),
            ValidateIssuerSigningKey = true
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userIdClaim = context.Principal?
                    .FindFirst(ClaimTypes.NameIdentifier);
                if (!int.TryParse(userIdClaim?.Value, out int userId))
                {
                    context.Fail("Invalid user ID in token.");
                    return;
                }
                var tokenVersionClaim = context.Principal?
                    .FindFirst("TokenVersion");
                if (!int.TryParse(tokenVersionClaim?.Value, out int tokenVersion))
                {
                    context.Fail("Invalid token version in token.");
                    return;
                }

                var repository = context.HttpContext.RequestServices
                    .GetRequiredService<IAppUserRepository>();

                var user = await repository.GetByIdAsync(userId);

                if (user == null || user.TokenVersion != tokenVersion)
                {
                    context.Fail("Token version mismatch.");
                    return;
                }

                return;
            }
        };
    });

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();
builder.Services.AddAuthorization();
builder.Services
    .AddOptions<JwtSettings>()
    .Bind(builder.Configuration.GetSection("Jwt"))
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.Key), "JWT key must be configured.")
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.Issuer), "JWT issuer must be configured.")
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.Audience), "JWT audience must be configured.")
    .Validate(settings => settings.ExpiresMinutes > 0, "JWT expiry minutes must be greater than zero.")
    .ValidateOnStart();

builder.Services.AddHttpContextAccessor();
builder.Services.AddValidatorsFromAssemblyContaining<CreateAppUserRequestValidator>();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddScoped<ILoginUseCase, LoginUseCase>();
builder.Services.AddScoped<ICreateCompanyUseCase, CreateCompanyUseCase>();
builder.Services.AddScoped<ICreateAppUserUseCase, CreateAppUserUseCase>();
builder.Services.AddScoped<IAppUserRepository, AppUserRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<ITaskItemRepository, TaskItemRepository>();
builder.Services.AddScoped<ICompanyRepository, CompanyRepository>();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ITokenGenerator, JwtTokenGenerator>();
builder.Services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();
builder.Services.AddScoped<ICreateTaskItemUseCase, CreateTaskItemUseCase>();
builder.Services.AddScoped<IGetTaskItemByIdUseCase, GetTaskItemByIdUseCase>();
builder.Services.AddScoped<IStartTaskUseCase, StartTaskUseCase>();
builder.Services.AddScoped<ICompleteTaskItemUseCase, CompleteTaskItemUseCase>();
builder.Services.AddScoped<IGetTaskItemsUseCase, GetTaskItemsUseCase>();
builder.Services.AddScoped<IGetAppUsersUseCase, GetAppUsersUseCase>();
builder.Services.AddScoped<IChangeRoleUseCase, ChangeRoleUseCase>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlerMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();