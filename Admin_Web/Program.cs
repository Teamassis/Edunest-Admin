using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

// Register Firebase Service
builder.Services.AddSingleton<FirebaseService>();
builder.Services.AddSingleton<ReportFlaggingService>();
<<<<<<< HEAD
builder.Services.AddSingleton<ChatService>();
=======
builder.Services.AddSingleton<AdminAuthService>();
builder.Services.AddSingleton<SupportService>();
builder.Services.AddHttpClient();
builder.Services.AddHostedService<ReportHistoryCleanupService>();
>>>>>>> 5718e9728ba137e6a5ce11a6fffeb9ac586518d0

// MVC
builder.Services.AddControllersWithViews();
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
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

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}");

app.Run();