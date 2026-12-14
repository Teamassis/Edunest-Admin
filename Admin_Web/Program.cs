using EduNestAdmin.Services;

var builder = WebApplication.CreateBuilder(args);

// Register Firebase Service
builder.Services.AddSingleton<FirebaseService>();
builder.Services.AddSingleton<ReportFlaggingService>();
builder.Services.AddHostedService<ReportHistoryCleanupService>();

// MVC
builder.Services.AddControllersWithViews();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}");

app.Run();