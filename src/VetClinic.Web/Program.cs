using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.WebEncoders;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Mcp;
using Microsoft.AspNetCore.Authorization;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;
using VetClinic.Web.Services.Assistant;
using System.Threading.RateLimiting;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

// Database: SQL Server LocalDB (EF Core Code First).
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<VetClinicDbContext>(options => options.UseSqlServer(connectionString));

// Identity with roles (Admin, Veterinarian, Member). Strong policy for all normal accounts;
// the Admin account required by the assignment is created by DbSeeder (see Data/DbSeeder.cs).
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<VetClinicDbContext>()
    .AddErrorDescriber<TurkishIdentityErrorDescriber>()
    .AddDefaultTokenProviders();

// Login cookie: where to send users who are not logged in or not allowed to see a page.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});

// Write Turkish characters (ç, ğ, ı, ö, ş, ü) as they are in the HTML instead of &#x...; codes.
// HTML-special characters such as < > " & are still encoded, so this does not weaken XSS protection.
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

// Application services (business rules shared by MVC pages, the REST API and the MCP tools).
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<PetService>();
// Pet photos are stored outside wwwroot and served only through PetsController.Photo.
builder.Services.AddSingleton(new PetPhotoStore(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "pet-photos")));
builder.Services.AddScoped<VaccinationService>();
builder.Services.AddScoped<AppointmentService>();
builder.Services.AddScoped<AccessTokenService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ConfirmationStore>();
builder.Services.AddScoped<BookingConfirmation>();
builder.Services.AddScoped<AssistantService>();
builder.Services.AddHttpClient<IAssistantModel, LocalModel>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(45);
    client.MaxResponseContentBufferSize = 65536;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false, UseCookies = false, UseProxy = false
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("assistant", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 24, Window = TimeSpan.FromMinutes(1) }));
});

// REST API and MCP use personal access tokens ("Authorization: Bearer vc_..."), not the login cookie.
builder.Services.AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(ApiTokenAuthenticationHandler.SchemeName, null);

// MCP server (Model Context Protocol) at /mcp: tools in Mcp/VetClinicMcpTools.cs.
// Stateless HTTP: every request is independent and carries its own access token.
builder.Services.AddHttpContextAccessor();
builder.Services.AddMcpServer(options => options.ServerInfo = new() { Name = "veteriner-klinigi", Version = "1.0.0" })
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<VetClinicMcpTools>();

builder.Services.AddControllersWithViews(options =>
{
    // Turkish messages for values that cannot be converted (e.g. letters in a number field).
    var messages = options.ModelBindingMessageProvider;
    messages.SetValueMustNotBeNullAccessor(_ => "Bu alan zorunludur.");
    messages.SetAttemptedValueIsInvalidAccessor((value, _) => $"'{value}' geçerli bir değer değil.");
    messages.SetValueIsInvalidAccessor(value => $"'{value}' geçerli bir değer değil.");
    messages.SetValueMustBeANumberAccessor(_ => "Bu alan bir sayı olmalıdır.");
    messages.SetMissingBindRequiredValueAccessor(_ => "Bu alan zorunludur.");
    messages.SetMissingKeyOrValueAccessor(() => "Bu alan zorunludur.");
    messages.SetUnknownValueIsInvalidAccessor(_ => "Geçersiz değer.");
    messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"'{value}' geçerli bir değer değil.");
    messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Geçersiz değer.");
    messages.SetNonPropertyValueMustBeANumberAccessor(() => "Bu alan bir sayı olmalıdır.");
})
// REST API: enum values are written as text ("Pending") instead of numbers.
.AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Seed roles, the Admin account and the clinic's basic data (safe to run on every start).
using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// nosniff, no framing by other sites, limited referrer (see Infrastructure/SecurityHeadersMiddleware.cs).
app.UseMiddleware<SecurityHeadersMiddleware>();

// A page that answers with an empty error status (for example 404 for a missing record or a record
// of another owner) shows a readable page in the site layout instead of the browser's own error
// screen. The status code itself is kept. The REST API and the MCP endpoint are left unchanged.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/mcp"),
    pages => pages.UseStatusCodePagesWithReExecute("/Home/ErrorStatus", "?code={0}"));

app.UseHttpsRedirection();

// Form values (numbers, dates) are always read in one fixed format, so "4.5" means 4.5 on every
// computer. Turkish formatting for display is done explicitly (see Infrastructure/Display.cs).
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture),
    SupportedCultures = [CultureInfo.InvariantCulture],
    SupportedUICultures = [CultureInfo.InvariantCulture]
});

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();

// MCP endpoint: only requests with a valid personal access token (401 otherwise).
app.MapMcp("/mcp")
    .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = ApiTokenAuthenticationHandler.SchemeName });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
