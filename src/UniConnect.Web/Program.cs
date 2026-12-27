using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Matching;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;
using UniConnect.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Database (PostgreSQL via Npgsql) and ASP.NET Core Identity
// ---------------------------------------------------------------------------
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=****;Database=uniconnect;Username=postgres;Password=postgres";

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql =>
        npgsql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName)));

builder.Services.AddIdentity<Student, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders()
    .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName);

// Reset links expire after 15 minutes unless "PasswordReset:LinkMinutes" says otherwise.
builder.Services.Configure<PasswordResetTokenProviderOptions>(options =>
    options.TokenLifespan = TimeSpan.FromMinutes(
        builder.Configuration.GetValue<double>("PasswordReset:LinkMinutes", PasswordResetTokenProviderOptions.DefaultMinutes)));

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

// ---------------------------------------------------------------------------
// MVC + services (controllers stay thin; business rules live in services)
// ---------------------------------------------------------------------------
builder.Services.AddControllersWithViews(options =>
{
    // Every POST/PUT/DELETE must carry a valid antiforgery token.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});

builder.Services.AddSingleton<MatchingService>();
builder.Services.AddScoped<GroupMembershipService>();
builder.Services.AddScoped<ConnectionService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<BrowseService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<IEmailService, EmailService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseResponseCompression();
app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// Apply migrations, ensure roles and seed the demo dataset on startup.
if (builder.Configuration.GetValue("Seed:Enabled", true))
{
    try
    {
        await DbSeeder.SeedAsync(
            app.Services,
            builder.Configuration["Seed:StudentPassword"],
            builder.Configuration["Seed:AdminPassword"]);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Database migration or seeding failed. Check the PostgreSQL connection string and that the server is running.");
        throw;
    }
}

app.Run();

/// <summary>Exposed so integration tests can reference the web entry point if needed.</summary>
public partial class Program
{
}
