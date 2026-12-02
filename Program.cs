using Library;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession();

builder.Services.AddSingleton<IDatabase>(new SqliteDatabase("Data Source=library_db.db;Foreign Keys=True"));
builder.Services.AddSingleton<IUserRepository, SqliteUserRepository>();
builder.Services.AddSingleton<IBookRepository, SqliteBookRepository>();
builder.Services.AddSingleton<ILoanRepository, SqliteLoanRepository>();
builder.Services.AddSingleton<ILostReportRepository, SqliteLostReportRepository>();

// first one is default
builder.Services.AddSingleton<ILoanPolicy, StandardLoanPolicy>();
builder.Services.AddSingleton<ILoanPolicy, ExtendedLoanPolicy>();

builder.Services.AddSingleton<IPasswordHasher, Sha256PasswordHasher>();
builder.Services.AddSingleton<AccountService>();
builder.Services.AddSingleton<UserAdminService>();
builder.Services.AddSingleton<BookService>();
builder.Services.AddSingleton<LoanService>();
builder.Services.AddSingleton<LostReportService>();
builder.Services.AddSingleton<SessionAuth>();
builder.Services.AddSingleton<DbSeeder>();

var app = builder.Build();
app.UseSession();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    await next();
});

app.Services.GetRequiredService<DbSeeder>().Run();
app.MapLibrary();

app.UseStaticFiles();
app.Run();
