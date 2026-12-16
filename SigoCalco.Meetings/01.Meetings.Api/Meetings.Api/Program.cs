using Meetings.Infrastructure.Persistence.Extensions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Meetings.Infrastructure.Persistence.Services;
using Microsoft.AspNetCore.Authorization;
using Meetings.Application.Interfaces;
using Microsoft.IdentityModel.Tokens;
using Meetings.Application.Services;
using Google.Cloud.SecretManager.V1;
using Microsoft.AspNetCore.Mvc;
using Meetings.Api.Responses;
using Meetings.Api.Security;
using Microsoft.OpenApi;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsEnvironment("QA") || builder.Environment.IsProduction())
{
    var projectId = builder.Configuration["SecretManager:ProjectId"]
        ?? throw new InvalidOperationException("No se encontró SecretManager:ProjectId.");

    var secretId = builder.Configuration["SecretManager:SecretId"]
        ?? throw new InvalidOperationException("No se encontró SecretManager:SecretId.");

    var client = await SecretManagerServiceClient.CreateAsync();

    var secretVersionName = new SecretVersionName(projectId, secretId, "latest");

    var response = await client.AccessSecretVersionAsync(secretVersionName);

    using var stream = new MemoryStream(response.Payload.Data.ToByteArray());

    builder.Configuration.AddJsonStream(stream);
}

const string CorsPolicy = "SigoCalcoCorsPolicy";

if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false)
        .AddUserSecrets<Program>(optional: true).AddEnvironmentVariables();
}

builder.Services.AddCors(options =>
{
    var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

    if (allowedOrigins.Any(origin => string.IsNullOrWhiteSpace(origin) || origin.Contains('*') || !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || !string.Equals(origin, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)))
        throw new InvalidOperationException("Cors:AllowedOrigins debe contener orígenes HTTP/HTTPS completos, sin comodines, rutas, credenciales ni barra final.");

    options.AddPolicy(CorsPolicy, policy => policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod());
});

builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = _ => new BadRequestObjectResult(ApiResponse.Failure("Solicitud inválida: revise los campos obligatorios, sus tipos y el formato JSON."));
    options.SuppressMapClientErrors = true;
});

builder.Services.AddOpenApi();

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        In = ParameterLocation.Header, Description = "JWT emitido por SigoCalco.Authentication."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<MeetingsExceptionHandler>();

builder.Services.AddHttpContextAccessor();

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<ITemplateApplication, TemplateApplication>();
builder.Services.AddScoped<IPermissionApplication, PermissionApplication>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAdministrationHandler>();
builder.Services.AddScoped<IActaApplication, ActaApplication>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<MeetingNotificationComposer>();

builder.Services.AddSingleton(provider => provider.GetRequiredService<IConfiguration>().GetSection("Smtp").Get<SmtpOptions>() ?? new());

builder.Services.AddScoped<IMeetingNotificationSender>(provider =>
{
    var options = provider.GetRequiredService<SmtpOptions>();
    return options.Enabled ? new SmtpNotificationSender(options) : new SimulatedNotificationSender();
});

builder.Services.AddScoped<IMeetingsIdentity, MeetingsIdentityAccessor>();
builder.Services.AddSingleton<ISectionContentValidator, FormSectionValidator>();
builder.Services.AddSingleton<ISectionContentValidator, TextSectionValidator>();
builder.Services.AddSingleton<ISectionContentValidator, SubtitleSectionValidator>();
builder.Services.AddSingleton<ISectionContentValidator, TableSectionValidator>();
builder.Services.AddSingleton<ISectionContentValidator, ListSectionValidator>();
builder.Services.AddSingleton<ISectionContentValidator, HeaderSectionValidator>();
builder.Services.AddSingleton<ISectionContentValidator, SignatureSectionValidator>();
builder.Services.AddSingleton<SectionJsonValidator>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    var secret = builder.Configuration["Jwt:Secret"];

    var issuer = builder.Configuration["Jwt:Issuer"];

    var audience = builder.Configuration["Jwt:Audience"];

    if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 || string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
        throw new InvalidOperationException("Configure Jwt:Secret (mínimo 32 bytes), Jwt:Issuer y Jwt:Audience externamente.");

    options.MapInboundClaims = false;

    options.Events = new JwtBearerEvents
    {
        OnChallenge = async context =>
        {
            context.HandleResponse();

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;

            context.Response.Headers.WWWAuthenticate = "Bearer";

            await context.Response.WriteAsJsonAsync(ApiResponse.Failure("Se requiere un JWT válido y vigente."));
        },

        OnForbidden = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return context.Response.WriteAsJsonAsync(ApiResponse.Failure("No tiene permiso para realizar esta operación."));
        }
    };

    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = issuer,

        ValidateAudience = true, ValidAudience = audience,

        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),

        ValidateLifetime = true, RequireExpirationTime = true, RequireSignedTokens = true,

        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],

        ClockSkew = TimeSpan.Zero, NameClaimType = "userLogin", RoleClaimType = "nameRole"
    };
});

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).ValidateOnStart();

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    options.AddPolicy(PermissionAdministrationRequirement.Policy, policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionAdministrationRequirement()));
});

var app = builder.Build();

if (builder.Configuration["retry-notification"] is { } notificationKey)
{
    if (!long.TryParse(notificationKey, out var notificationId) || notificationId <= 0)
        throw new InvalidOperationException("retry-notification requiere un identificador positivo.");

    using var scope = app.Services.CreateScope();

    try
    {
        var result = await scope.ServiceProvider.GetRequiredService<IMeetingNotificationService>().RetryAsync(notificationId, CancellationToken.None);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(ApiResponse.Success(result), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Environment.ExitCode = result.State is "ERROR" or "INCIERTO" or "PROCESANDO" ? 1 : 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex is Meetings.Domain.Exceptions.MeetingsRequestException request ? request.Message : "No se pudo recuperar la notificación. Revise MySQL y la configuración local.");
        Environment.ExitCode = 1;
    }

    await app.DisposeAsync();
    return;
}

if (builder.Configuration["retry-meeting"] is { } retryId)
{
    if (!int.TryParse(retryId, out var meetingId) || meetingId <= 0) throw new InvalidOperationException("retry-meeting requiere un identificador positivo.");

    using var scope = app.Services.CreateScope();

    try
    {
        var result = await scope.ServiceProvider.GetRequiredService<IMeetingIntegrationService>().SynchronizeAsync(meetingId, CancellationToken.None);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(ApiResponse.Success(result), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Environment.ExitCode = result.State == "ERROR" ? 1 : 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex is Meetings.Domain.Exceptions.MeetingsRequestException request ? request.Message : "No se pudo recuperar la integración. Revise configuración y disponibilidad de MySQL.");
        Environment.ExitCode = 1;
    }

    await app.DisposeAsync();
    return;
}

app.UseExceptionHandler();

app.UseStatusCodePages(async context =>
{
    var status = context.HttpContext.Response.StatusCode;
    var message = status switch
    {
        404 => "No se encontró el recurso solicitado.",
        405 => "El método HTTP no está permitido para este recurso.",
        415 => "Utilice el tipo de contenido application/json.",
        _ => "No se pudo completar la solicitud."
    };
    await context.HttpContext.Response.WriteAsJsonAsync(ApiResponse.Failure(message));
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapOpenApi().RequireAuthorization();
}

if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseRouting();

app.UseCors(CorsPolicy);

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program { }
