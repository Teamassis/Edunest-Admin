using System.Security.Claims;
using EduNestAdmin.Filters;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

// Core services
builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<FirebaseService>();
builder.Services.AddSingleton<ReportFlaggingService>();
builder.Services.AddScoped<AdminAuthService>();
builder.Services.AddScoped<AdminShellDataFilter>();

// Cookie Authentication backed by live Firebase Auth custom claims + Firestore admins/{uid}
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.Cookie.Name = "EduNestAdmin.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var uid = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(uid))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }

                var authService = context.HttpContext.RequestServices.GetRequiredService<AdminAuthService>();
                var validation = await authService.ValidateAdminSessionAsync(uid);

                if (!validation.IsValid)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }

                // Refresh role/name/email claims immediately if they changed in Firebase Auth / Firestore.
                var currentRole = context.Principal?.FindFirstValue(ClaimTypes.Role);
                var currentName = context.Principal?.FindFirstValue(ClaimTypes.Name);
                var currentEmail = context.Principal?.FindFirstValue(ClaimTypes.Email);

                if (!string.Equals(currentRole, validation.Role, StringComparison.Ordinal) ||
                    !string.Equals(currentName, validation.Name, StringComparison.Ordinal) ||
                    !string.Equals(currentEmail, validation.Email, StringComparison.Ordinal))
                {
                    var claims = new List<Claim>
                    {
                        new(ClaimTypes.NameIdentifier, validation.Uid),
                        new(ClaimTypes.Email, validation.Email),
                        new(ClaimTypes.Name, validation.Name),
                        new(ClaimTypes.Role, validation.Role)
                    };
                    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                    context.ReplacePrincipal(new ClaimsPrincipal(identity));
                    context.ShouldRenew = true;
                }
            },

            // Return a genuine HTTP 403 Forbidden (not a 302 redirect to a 200 OK page)
            OnRedirectToAccessDenied = context =>
            {
                var isAjax = string.Equals(
                    context.Request.Headers["X-Requested-With"],
                    "XMLHttpRequest",
                    StringComparison.OrdinalIgnoreCase) ||
                    context.Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);

                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                if (isAjax)
                {
                    return context.Response.WriteAsJsonAsync(new { error = "Forbidden: insufficient administrator privileges." });
                }

                context.Request.Path = "/Account/AccessDenied";
                return Task.CompletedTask;
            }
        };
    });

// Role-based Authorization Policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminPolicy", policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(AdminRoles.Admin, AdminRoles.SuperAdmin));

    options.AddPolicy("SuperAdminPolicy", policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(AdminRoles.SuperAdmin));
});

// MVC + shell badge filter
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.AddService<AdminShellDataFilter>();
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Render AccessDenied view inline when OnRedirectToAccessDenied rewrote status to 403
app.Use(async (context, next) =>
{
    await next();
    if (context.Response.StatusCode == StatusCodes.Status403Forbidden &&
        !context.Response.HasStarted &&
        context.Request.Path == "/Account/AccessDenied")
    {
        context.Response.ContentType = "text/html; charset=utf-8";
        var html = """
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8" />
                <meta name="viewport" content="width=device-width, initial-scale=1.0" />
                <title>403 Access Denied — EduNest Admin</title>
                <link rel="stylesheet" href="/css/edunest.css" />
            </head>
            <body class="en-auth-body" style="display:flex;align-items:center;justify-content:center;padding:24px;">
                <div class="en-auth-card" style="text-align:center;max-width:460px;">
                    <div style="width:56px;height:56px;border-radius:14px;background:#FDEDED;color:#D32F2F;display:inline-flex;align-items:center;justify-content:center;margin-bottom:16px;font-weight:800;font-size:20px;">403</div>
                    <h1>Access Denied</h1>
                    <p class="en-auth-sub" style="margin-bottom:20px;">Your administrator account does not have permission to access this resource. Super Admin privileges are required.</p>
                    <a href="/Dashboard" class="en-btn en-btn-primary" style="display:inline-flex;">Return to Dashboard</a>
                </div>
            </body>
            </html>
            """;
        await context.Response.WriteAsync(html);
    }
});

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}");

app.Run();
