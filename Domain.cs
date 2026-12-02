namespace Library;

public enum Role { User = 0, Manager = 1, Admin = 2 }

public static class RoleExtensions
{
    public static string Label(this Role role) => role switch
    {
        Role.Admin => "Administratorius",
        Role.Manager => "Vadybininkas",
        _ => "Naudotojas"
    };
}

public abstract class UserAccount
{
    public int Id { get; }
    public string Email { get; }
    public string FullName { get; }

    protected UserAccount(int id, string email, string fullName)
    {
        if (!IsValidEmail(email)) throw new ArgumentException("Neteisingas el. paštas.");
        Id = id;
        Email = email;
        FullName = fullName ?? "";
    }

    public abstract Role Role { get; }
    public string RoleName => Role.Label();
    public virtual bool CanManageBooks => false;
    public virtual bool CanManageUsers => false;

    public static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && email.Contains('@');

    public static UserAccount Create(int id, string email, string fullName, Role role) => role switch
    {
        Role.Admin => new Admin(id, email, fullName),
        Role.Manager => new Manager(id, email, fullName),
        _ => new RegularUser(id, email, fullName)
    };
}

public class RegularUser(int id, string email, string fullName) : UserAccount(id, email, fullName)
{
    public override Role Role => Role.User;
}

public class Manager(int id, string email, string fullName) : UserAccount(id, email, fullName)
{
    public override Role Role => Role.Manager;
    public override bool CanManageBooks => true;
}

public class Admin(int id, string email, string fullName) : Manager(id, email, fullName)
{
    public override Role Role => Role.Admin;
    public override bool CanManageUsers => true;
}

public class Book
{
    public int Id { get; }
    public string Title { get; }
    public string Author { get; }
    public int? Year { get; }

    public Book(int id, string title, string author, int? year)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Pavadinimas privalomas.");
        if (string.IsNullOrWhiteSpace(author)) throw new ArgumentException("Autorius privalomas.");
        if (year is { } y && (y < 0 || y > DateTime.Now.Year)) throw new ArgumentException("Neteisingi metai.");
        Id = id;
        Title = title.Trim();
        Author = author.Trim();
        Year = year;
    }
}

public enum ReportStatus { Pending = 0, Approved = 1, Rejected = 2 }

public class LostReport
{
    public int Id { get; }
    public int LoanId { get; }
    public DateOnly LostDate { get; }
    public string Details { get; }
    public ReportStatus Status { get; private set; }

    public LostReport(int id, int loanId, DateOnly lostDate, string details, ReportStatus status = ReportStatus.Pending)
    {
        Id = id;
        LoanId = loanId;
        LostDate = lostDate;
        Details = details ?? "";
        Status = status;
    }

    public void Approve() => Decide(ReportStatus.Approved);
    public void Reject() => Decide(ReportStatus.Rejected);

    private void Decide(ReportStatus newStatus)
    {
        if (Status != ReportStatus.Pending) throw new InvalidOperationException("Paraiška jau išnagrinėta.");
        Status = newStatus;
    }
}

public interface ILoanPolicy
{
    string Key { get; }
    DateOnly DueDate(DateOnly borrowedOn);
}

public class StandardLoanPolicy : ILoanPolicy
{
    public string Key => "14";
    public DateOnly DueDate(DateOnly borrowedOn) => borrowedOn.AddDays(14);
}

public class ExtendedLoanPolicy : ILoanPolicy
{
    public string Key => "28";
    public DateOnly DueDate(DateOnly borrowedOn) => borrowedOn.AddDays(28);
}

public record LoanInfo(int LoanId, int BookId, string UserEmail, string BookTitle,
                       string BorrowedAt, string DueDate, string? ReturnedAt);

public record LostReportInfo(LostReport Report, string UserEmail, string BookTitle);
