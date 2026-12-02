namespace Library;

public class SessionAuth(IUserRepository users)
{
    private const string Key = "uid";
    public UserAccount? Get(HttpContext c)
    {
        var id = c.Session.GetInt32(Key);
        return id is null ? null : users.GetById(id.Value);
    }
    public void SignIn(HttpContext c, UserAccount user) => c.Session.SetInt32(Key, user.Id);
    public void SignOut(HttpContext c)
    {
        c.Session.Clear();
        c.Response.Cookies.Delete(".AspNetCore.Session");
    }
}

public static class HttpContextExtensions
{
    public static UserAccount Me(this HttpContext c) => (UserAccount)c.Items["user"]!;

    public static string Text(this HttpContext c, string field) => c.Request.Form[field].ToString();

    public static int? Number(this HttpContext c, string field) =>
        int.TryParse(c.Request.Form[field], out var n) ? n : (int?)null;

    public static Role? RoleField(this HttpContext c, string field) =>
        Enum.TryParse<Role>(c.Text(field), out var r) && Enum.IsDefined(r) ? r : (Role?)null;
}

public static class Routes
{
    private static RouteGroupBuilder Secured(this WebApplication app, Func<UserAccount, bool> isAllowed)
    {
        var group = app.MapGroup("");
        group.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var user = http.RequestServices.GetRequiredService<SessionAuth>().Get(http);
            if (user is null) return Results.Redirect("/login.html");
            if (!isAllowed(user)) return Views.Message("Neturite teisės.");
            http.Items["user"] = user;
            return await next(ctx);
        });
        return group;
    }

    public static void MapLibrary(this WebApplication app)
    {
        MapLogin(app);
        MapUserRoutes(app.Secured(_ => true));
        MapManagerRoutes(app.Secured(u => u.CanManageBooks));
        MapAdminRoutes(app.Secured(u => u.CanManageUsers));
    }

    private static void MapLogin(WebApplication app)
    {
        app.MapGet("/", () => Results.Redirect("/login.html"));

        app.MapPost("/login", (HttpContext c, AccountService accounts, SessionAuth auth) =>
        {
            var user = accounts.Login(c.Text("email"), c.Text("password"));
            if (user is null)
                return Results.Content("<p>Neteisingas el. paštas arba slaptažodis.</p><a href='/login.html'>Bandyti dar kartą</a>",
                                       "text/html; charset=utf-8");
            auth.SignIn(c, user);
            return Results.Redirect("/home.html");
        });

        app.MapGet("/logout", (HttpContext c, SessionAuth auth) =>
        {
            auth.SignOut(c);
            return Results.Redirect("/login.html");
        });
    }

    private static void MapUserRoutes(RouteGroupBuilder g)
    {
        g.MapGet("/home.html", (HttpContext c) => Views.Home(c.Me()));
        g.MapGet("/account.html", () => Views.Template("account.html"));
        g.MapGet("/borrow.html", () => Views.Template("borrow.html"));
        g.MapPost("/borrow", (HttpContext c, LoanService loans) =>
            Views.Reply(loans.Borrow(c.Me(), c.Text("book"), c.Text("period"))));

        g.MapGet("/borrow/suggest", (HttpContext c, LoanService loans) =>
            Results.Json(loans.SuggestBooks(c.Request.Query["q"].ToString())));

        g.MapGet("/return.html", (HttpContext c, LoanService loans) =>
            Views.ReturnPage(loans.OpenLoans(c.Me())));

        g.MapPost("/return", (HttpContext c, LoanService loans) =>
        {
            if (c.Number("book_id") is int bookId) loans.Return(c.Me(), bookId);
            return Results.Redirect("/return.html");
        });

        g.MapGet("/lost.html", (HttpContext c, LostReportService reports) =>
            Views.LostForm(reports.ReportableLoans(c.Me())));

        g.MapPost("/lost", (HttpContext c, LostReportService reports) =>
            Views.Reply(reports.Report(c.Me(), c.Number("book_id") ?? 0, c.Text("lost_date"), c.Text("details"))));

        g.MapPost("/account/email", (HttpContext c, AccountService accounts) =>
            Views.Reply(accounts.ChangeEmail(c.Me(), c.Text("password"), c.Text("email"))));

        g.MapPost("/account/password", (HttpContext c, AccountService accounts) =>
            Views.Reply(accounts.ChangePassword(c.Me(), c.Text("old_password"), c.Text("new_password"), c.Text("repeat_password"))));
    }

    private static void MapManagerRoutes(RouteGroupBuilder g)
    {
        g.MapGet("/books", (BookService books) => Views.BooksPage(books.All()));

        g.MapPost("/books/add", (HttpContext c, BookService books) =>
            Views.Reply(books.Add(c.Text("title"), c.Text("author"), c.Number("year")), "/books", "/books"));

        g.MapPost("/books/edit", (HttpContext c, BookService books) =>
            Views.Reply(books.Update(c.Number("id") ?? 0, c.Text("title"), c.Text("author"), c.Number("year")), "/books", "/books"));

        g.MapGet("/loans", (LoanService loans) => Views.LoansPage(loans.All()));

        g.MapGet("/lost-reports", (LostReportService reports) => Views.LostReportsPage(reports.All()));

        g.MapPost("/lost-reports/decide", (HttpContext c, LostReportService reports) =>
            Views.Reply(reports.Decide(c.Number("id") ?? 0, approve: c.Text("status") == "1"),
                        "/lost-reports", "/lost-reports"));
    }

    private static void MapAdminRoutes(RouteGroupBuilder g)
    {
        g.MapGet("/admin/users", (HttpContext c, UserAdminService admin) =>
            Views.UsersPage(admin.All(), c.Me().Id));

        g.MapPost("/admin/users/add", (HttpContext c, UserAdminService admin) =>
        {
            if (c.RoleField("role") is not Role role) return Views.Message("Neteisinga rolė.", "/admin/users");
            return Views.Reply(admin.Create(c.Text("email"), c.Text("full_name"), c.Text("password"), role),
                               "/admin/users", "/admin/users");
        });

        g.MapPost("/admin/users/role", (HttpContext c, UserAdminService admin) =>
        {
            if (c.RoleField("role") is not Role role || c.Number("id") is not int id)
                return Views.Message("Neteisinga rolė.", "/admin/users");
            return Views.Reply(admin.ChangeRole(c.Me(), id, role), "/admin/users", "/admin/users");
        });
    }
}
