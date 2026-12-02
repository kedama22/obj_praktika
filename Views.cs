using System.Net;
using System.Text.RegularExpressions;

namespace Library;

public static class Views
{
    // helpers
    private static string H(object? o) => WebUtility.HtmlEncode(o?.ToString() ?? "");
    private static string Cell(string? s) => s is null ? "—" : H(s);
    private static IResult Send(string html) => Results.Content(html, "text/html; charset=utf-8");

    public static IResult Message(string text, string back = "/home.html") =>
        Send($"<p>{H(text)}</p><p><a href='{back}'>Atgal</a></p>");

    public static IResult Reply(Result r, string back = "/home.html", string? redirectOnSuccess = null) =>
        r.Ok && redirectOnSuccess is not null ? Results.Redirect(redirectOnSuccess) : Message(r.Message, back);

    private static string RoleSelect(string name, Role selected)
    {
        var s = $"<select name='{name}'>";
        foreach (var r in Enum.GetValues<Role>())
            s += $"<option value='{(int)r}'{(r == selected ? " selected" : "")}>{r.Label()}</option>";
        return s + "</select>";
    }

    private static IResult Page(string title, string body) => Send($@"<!DOCTYPE html>
<html lang='lt'><head><meta charset='UTF-8'>
<meta name='viewport' content='width=device-width, initial-scale=1'>
<link rel='stylesheet' href='/css/style.css'><title>{title}</title>
<style>
 .row{{display:flex;gap:8px;margin-bottom:10px;flex-wrap:wrap;align-items:center}}
 .row input,.row select{{padding:8px;font:inherit;flex:1;min-width:120px}}
 .row .btn{{width:auto;padding:9px 16px}}
 .loans form{{display:inline}}
</style></head><body>
<header class='site-header'><div class='inner'>
 <a class='brand' href='/home.html'>Mano biblioteka</a>
 <nav><a href='/home.html'>Pagrindinis</a><a href='/account.html'>Paskyra</a><a href='/logout'>Atsijungti</a></nav>
</div></header>
<main class='page'><section class='login-card wide'>
 <a class='back' href='/home.html'>&larr; Atgal į pagrindinį</a>
 <h1>{title}</h1>{body}
</section></main>
<footer class='site-footer'><div class='inner'><span>&copy; 2026 Saulė Gradeckaitė PI25</span></div></footer>
</body></html>");

    // template file handling
    public static IResult Template(string fileName) => Send(File.ReadAllText($"Templates/{fileName}"));

    public static IResult Home(UserAccount user)
    {
        static string Card(string href, string title, string text) =>
            $"<a class=\"action\" href=\"{href}\"><strong>{title}</strong><span>{text}</span></a>\n";

        var extra = "";
        if (user.CanManageBooks)
            extra += Card("/books", "Knygų valdymas", "Pridėkite arba redaguokite knygas.")
                   + Card("/loans", "Visi skolinimai", "Peržiūrėkite visų naudotojų skolinimus.")
                   + Card("/lost-reports", "Pamestų knygų paraiškos", "Patvirtinkite arba atmeskite paraiškas.");
        if (user.CanManageUsers)
            extra += Card("/admin/users", "Naudotojai", "Sukurkite naudotojus ir keiskite jų roles.");

        const string marker = "<a class=\"action\" href=\"account.html\">";
        var html = File.ReadAllText("Templates/home.html").Replace(marker, extra + marker);
        return Send(html);
    }

    public static IResult ReturnPage(List<LoanInfo> loans)
    {
        var rows = "";
        foreach (var l in loans)
            rows += $@"<tr><td>{H(l.BookTitle)}</td><td>{H(l.DueDate)}</td><td>
            <form action='/return' method='post'><input type='hidden' name='book_id' value='{l.BookId}'>
            <button type='submit' class='btn small'>Grąžinti</button></form></td></tr>";

        var html = File.ReadAllText("Templates/return.html");
        html = Regex.Replace(html, "<tbody>.*?</tbody>", _ => "<tbody>" + rows + "</tbody>", RegexOptions.Singleline);
        return Send(html);
    }

    public static IResult LostForm(List<LoanInfo> loans)
    {
        var options = "";
        foreach (var l in loans)
            options += $"<option value='{l.LoanId}'>{H(l.BookTitle)}</option>";

        var html = File.ReadAllText("Templates/lost.html");
        html = Regex.Replace(html, @"<!-- Parinktis.*?-->\s*(<option value=""\d+"">[^<]*</option>\s*)+",
                             _ => options, RegexOptions.Singleline);
        return Send(html);
    }

    public static IResult BooksPage(List<Book> books)
    {
        var body = @"<h2 class='section-title' style='border-top:0;padding-top:0;margin-top:20px'>Nauja knyga</h2>
        <form class='row' action='/books/add' method='post'>
          <input name='title' placeholder='Pavadinimas' required>
          <input name='author' placeholder='Autorius' required>
          <input name='year' type='number' placeholder='Metai'>
          <button class='btn' type='submit'>Pridėti</button>
        </form>
        <h2 class='section-title'>Esamos knygos</h2>";

        foreach (var b in books)
            body += $@"<form class='row' action='/books/edit' method='post'>
          <input type='hidden' name='id' value='{b.Id}'>
          <input name='title' value='{H(b.Title)}' required>
          <input name='author' value='{H(b.Author)}' required>
          <input name='year' type='number' value='{H(b.Year)}'>
          <button class='btn' type='submit'>Išsaugoti</button></form>";

        return Page("Knygų valdymas", body);
    }

    public static IResult LoansPage(List<LoanInfo> loans)
    {
        var rows = "";
        foreach (var l in loans)
            rows += $"<tr><td>{H(l.UserEmail)}</td><td>{H(l.BookTitle)}</td><td>{H(l.BorrowedAt)}</td><td>{H(l.DueDate)}</td><td>{Cell(l.ReturnedAt)}</td></tr>";

        return Page("Visi skolinimai", $@"<div class='table-wrap'><table class='loans'>
        <thead><tr><th>Naudotojas</th><th>Knyga</th><th>Pasiskolinta</th><th>Grąžinti iki</th><th>Grąžinta</th></tr></thead>
        <tbody>{rows}</tbody></table></div>");
    }

    public static IResult LostReportsPage(List<LostReportInfo> reports)
    {
        var rows = "";
        foreach (var info in reports)
        {
            var r = info.Report;
            var action = r.Status switch
            {
                ReportStatus.Pending => $@"<form action='/lost-reports/decide' method='post'>
                   <input type='hidden' name='id' value='{r.Id}'>
                   <button class='btn small' name='status' value='1'>Patvirtinti</button>
                   <button class='btn small' name='status' value='2'>Atmesti</button></form>",
                ReportStatus.Approved => "Patvirtinta",
                _ => "Atmesta"
            };
            rows += $"<tr><td>{H(info.UserEmail)}</td><td>{H(info.BookTitle)}</td><td>{H(r.LostDate.ToString("yyyy-MM-dd"))}</td><td>{H(r.Details)}</td><td>{action}</td></tr>";
        }

        return Page("Pamestų knygų paraiškos", $@"<div class='table-wrap'><table class='loans'>
        <thead><tr><th>Naudotojas</th><th>Knyga</th><th>Data</th><th>Aplinkybės</th><th>Būsena</th></tr></thead>
        <tbody>{rows}</tbody></table></div>");
    }

    public static IResult UsersPage(List<UserAccount> users, int currentUserId)
    {
        var body = $@"<h2 class='section-title' style='border-top:0;padding-top:0;margin-top:20px'>Naujas naudotojas</h2>
        <form class='row' action='/admin/users/add' method='post'>
          <input name='email' type='email' placeholder='El. paštas' required>
          <input name='full_name' placeholder='Vardas, pavardė'>
          <input name='password' type='password' placeholder='Slaptažodis' required>
          {RoleSelect("role", Role.User)}
          <button class='btn' type='submit'>Sukurti</button>
        </form>
        <h2 class='section-title'>Esami naudotojai</h2>";

        foreach (var u in users)
            body += u.Id == currentUserId
                ? $"<div class='row'><span style='flex:1'>{H(u.Email)}</span><span>{u.RoleName} (jūs)</span></div>"
                : $@"<form class='row' action='/admin/users/role' method='post'>
                  <input type='hidden' name='id' value='{u.Id}'>
                  <span style='flex:1'>{H(u.Email)}</span>{RoleSelect("role", u.Role)}
                  <button class='btn' type='submit'>Keisti</button></form>";

        return Page("Naudotojai", body);
    }
}
