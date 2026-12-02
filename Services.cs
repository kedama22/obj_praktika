using System.Security.Cryptography;
using System.Text;

namespace Library;

public record Result(bool Ok, string Message)
{
    public static Result Success(string message) => new(true, message);
    public static Result Fail(string message) => new(false, message);
}

public interface IPasswordHasher
{
    string Hash(string password);
}

public class Sha256PasswordHasher : IPasswordHasher
{
    public string Hash(string password) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
}

public class AccountService(IUserRepository users, IPasswordHasher hasher)
{
    public UserAccount? Login(string email, string password) =>
        users.FindByCredentials(email, hasher.Hash(password));

    public Result ChangeEmail(UserAccount user, string password, string newEmail)
    {
        if (!users.PasswordMatches(user.Id, hasher.Hash(password))) return Result.Fail("Neteisingas slaptažodis.");
        if (!UserAccount.IsValidEmail(newEmail)) return Result.Fail("Neteisingas el. paštas.");
        return users.UpdateEmail(user.Id, newEmail)
            ? Result.Success("El. paštas pakeistas.")
            : Result.Fail("Šis el. paštas jau naudojamas.");
    }

    public Result ChangePassword(UserAccount user, string oldPassword, string newPassword, string repeat)
    {
        if (string.IsNullOrEmpty(newPassword)) return Result.Fail("Slaptažodis negali būti tuščias.");
        if (newPassword != repeat) return Result.Fail("Slaptažodžiai nesutampa.");
        return users.ChangePassword(user.Id, hasher.Hash(oldPassword), hasher.Hash(newPassword))
            ? Result.Success("Slaptažodis pakeistas.")
            : Result.Fail("Neteisingas dabartinis slaptažodis.");
    }
}

public class UserAdminService(IUserRepository users, IPasswordHasher hasher)
{
    public List<UserAccount> All() => users.GetAll();

    public Result Create(string email, string fullName, string password, Role role)
    {
        if (!UserAccount.IsValidEmail(email)) return Result.Fail("Neteisingas el. paštas.");
        if (string.IsNullOrEmpty(password)) return Result.Fail("Slaptažodis negali būti tuščias.");
        return users.Add(email, hasher.Hash(password), fullName, role)
            ? Result.Success("Naudotojas sukurtas.")
            : Result.Fail("Šis el. paštas jau naudojamas.");
    }

    public Result ChangeRole(UserAccount actor, int userId, Role role)
    {
        if (actor.Id == userId) return Result.Fail("Savo rolės keisti negalima.");
        users.UpdateRole(userId, role);
        return Result.Success("Rolė pakeista.");
    }
}

public class BookService(IBookRepository books)
{
    public List<Book> All() => books.GetAll();

    public Result Add(string title, string author, int? year) =>
        Save(0, title, author, year, books.Add);

    public Result Update(int id, string title, string author, int? year) =>
        Save(id, title, author, year, books.Update);

    private static Result Save(int id, string title, string author, int? year, Action<Book> write)
    {
        try
        {
            write(new Book(id, title, author, year));
            return Result.Success("Knyga išsaugota.");
        }
        catch (ArgumentException e) { return Result.Fail(e.Message); }
    }
}

public class LoanService(ILoanRepository loans, IBookRepository books, IEnumerable<ILoanPolicy> policies)
{
    public List<LoanInfo> All() => loans.GetAll();
    public List<LoanInfo> OpenLoans(UserAccount user) => loans.GetOpenFor(user.Id);

    public List<string> SuggestBooks(string typed) =>
        string.IsNullOrWhiteSpace(typed) ? new List<string>() : books.SearchAvailableTitles(typed.Trim(), 8);

    public Result Borrow(UserAccount user, string title, string period)
    {
        var policy = policies.FirstOrDefault(p => p.Key == period) ?? policies.First();
        var bookId = books.FindAvailableIdByTitle(title);
        if (bookId is null) return Result.Fail("Knyga nerasta arba jau pasiskolinta.");

        loans.Add(user.Id, bookId.Value, policy.DueDate(DateOnly.FromDateTime(DateTime.Today)));
        return Result.Success("Knyga pasiskolinta.");
    }

    public void Return(UserAccount user, int bookId) => loans.MarkReturned(user.Id, bookId);
}

public class LostReportService(ILostReportRepository reports, ILoanRepository loans)
{
    public List<LostReportInfo> All() => reports.GetAll();
    public List<LoanInfo> ReportableLoans(UserAccount user) => loans.GetReportableFor(user.Id);

    public Result Report(UserAccount user, int loanId, string lostDate, string details)
    {
        if (!loans.IsOpenLoanOf(loanId, user.Id)) return Result.Fail("Skolinimas nerastas.");
        if (!DateOnly.TryParse(lostDate, out var date)) return Result.Fail("Neteisinga data.");

        reports.Add(new LostReport(0, loanId, date, details));
        return Result.Success("Paraiška pateikta.");
    }

    public Result Decide(int reportId, bool approve)
    {
        var report = reports.Get(reportId);
        if (report is null) return Result.Fail("Paraiška nerasta.");
        try
        {
            if (approve) report.Approve(); else report.Reject();
        }
        catch (InvalidOperationException e) { return Result.Fail(e.Message); }

        reports.SaveStatus(report);
        return Result.Success("Paraiška išnagrinėta.");
    }
}

public class DbSeeder(IUserRepository users, IPasswordHasher hasher)
{
    public void Run()
    {
        if (users.Count() > 0) return;
        users.Add("admin@test.lt",   hasher.Hash("admin123"),   "Test Admin",   Role.Admin);
        users.Add("manager@test.lt", hasher.Hash("manager123"), "Test Manager", Role.Manager);
        users.Add("test@test.lt",    hasher.Hash("test123"),    "Test User",    Role.User);
    }
}
