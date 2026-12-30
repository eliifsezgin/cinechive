using System.Globalization;
using System.Security.Claims;
using Cinechive.Data;
using Cinechive.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// MVC + tüm POST isteklerinde otomatik antiforgery doğrulaması (global filtre)
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

// ADO.NET katmanı: DbHelper connection string'i IConfiguration'dan (DI) alır
builder.Services.AddSingleton<DbHelper>();
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<FilmRepository>();
builder.Services.AddScoped<DirectorRepository>();
builder.Services.AddScoped<GenreRepository>();
builder.Services.AddScoped<DiaryRepository>();
builder.Services.AddScoped<WatchlistRepository>();
builder.Services.AddScoped<LikeRepository>();
builder.Services.AddScoped<StatsRepository>();
builder.Services.AddScoped<ListRepository>();
builder.Services.AddScoped<SocialRepository>();
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddScoped<DataSeeder>();
builder.Services.AddSingleton<PosterStorage>();
// TMDB afiş araması/indirmesi: anahtar "Tmdb:ApiKey" (User Secrets önerilir). Boşsa özellik kapalı kalır.
// RemoveAllLoggers: HttpClient'ın istek adresi/başlık logları kapatılır; api_key veya Bearer token log'a düşmez.
builder.Services.AddHttpClient<TmdbClient>().RemoveAllLoggers();
builder.Services.AddScoped<PosterFetchService>();
builder.Services.AddScoped<InsightRepository>();
builder.Services.AddScoped<NotificationRepository>();
builder.Services.AddScoped<RecommendationRepository>();
builder.Services.AddScoped<SearchRepository>();
builder.Services.AddScoped<MatchRepository>();
builder.Services.AddScoped<PartyRepository>();
builder.Services.AddScoped<ChatRepository>();
builder.Services.AddScoped<MemoryRepository>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<TmdbFilmInfoService>();
builder.Services.AddScoped<TmdbMatchService>();

// Afiş yükleme sınırı: 2 MB dosya + form alanları için küçük pay (PosterStorage.MaxRequestBytes).
// Asıl 2 MB kontrolü PosterStorage.ValidateUploadAsync'te yapılır ve kullanıcıya mesaj gösterilir.
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes;
});
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = PosterStorage.MaxRequestBytes;
});

// Cookie Authentication (ASP.NET Core Identity KULLANILMIYOR)
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.Cookie.Name = "Cinechive.Auth";
        options.Cookie.HttpOnly = true;                               // JavaScript cookie'yi okuyamaz
        options.Cookie.SameSite = SameSiteMode.Lax;                   // CSRF'e karşı ek katman
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // localhost HTTP'de de çalışır
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        options.SlidingExpiration = true;

        // Her istekte: kullanıcı hâlâ aktif mi ve rolü değişmedi mi? Değilse oturum düşürülür.
        options.Events.OnValidatePrincipal = async context =>
        {
            int userId = context.Principal?.GetUserId() ?? 0;
            var repo = context.HttpContext.RequestServices.GetRequiredService<UserRepository>();
            var state = userId > 0 ? await repo.GetAuthStateAsync(userId) : null;
            string? cookieRole = context.Principal?.FindFirstValue(ClaimTypes.Role);

            if (state == null || !state.Value.IsActive || state.Value.RoleName != cookieRole)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// Türkçe arayüz: tarih/sayı biçimleri tr-TR
var trCulture = new CultureInfo("tr-TR");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(trCulture),
    SupportedCultures = new[] { trCulture },
    SupportedUICultures = new[] { trCulture }
});

// Özel hata sayfaları: yakalanmayan hatalar /Home/Error'a, 403/404 vb. /Home/StatusCode'a yönlenir.
// Teknik ayrıntı kullanıcıya gösterilmez.
app.UseExceptionHandler("/Home/Error");
app.UseStatusCodePagesWithReExecute("/Home/StatusCode", "?code={0}");
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// Admin Area rotası önce tanımlanır
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "member",
    pattern: "u/{username}",
    defaults: new { controller = "Members", action = "Profile" });

app.MapControllerRoute(
    name: "match",
    pattern: "eslesme/{username}",
    defaults: new { controller = "Match", action = "With" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// Açılışta rol/admin kontrolü (DataSeeder)
using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
    await seeder.SeedAsync();
}

app.Run();
