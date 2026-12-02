using Microsoft.Data.Sqlite;

namespace Library;

public interface IDatabase
{
    int Run(string sql, params object[] args);
    List<object[]> Query(string sql, params object[] args);
}

public class SqliteDatabase(string connectionString) : IDatabase
{
    public int Run(string sql, params object[] args)
    {
        using var c = new SqliteConnection(connectionString);
        c.Open();
        using var cmd = Command(c, sql, args);
        return cmd.ExecuteNonQuery();
    }

    public List<object[]> Query(string sql, params object[] args)
    {
        using var c = new SqliteConnection(connectionString);
        c.Open();
        using var cmd = Command(c, sql, args);
        using var r = cmd.ExecuteReader();
        var rows = new List<object[]>();
        while (r.Read()) { var row = new object[r.FieldCount]; r.GetValues(row); rows.Add(row); }
        return rows;
    }

    private static SqliteCommand Command(SqliteConnection c, string sql, object[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("@" + i, args[i]);
        return cmd;
    }
}

static class Sql
{
    public static int Int(object o) => (int)(long)o;
    public static int? IntOrNull(object o) => o is DBNull ? null : (int)(long)o;
    public static string? Str(object o) => o is DBNull ? null : o.ToString();
}

static class SqlWrite
{
    public static bool Try(IDatabase db, string sql, params object[] args)
    {
        try { db.Run(sql, args); return true; }
        catch (SqliteException e) when (e.SqliteErrorCode == 19) { return false; }
    }
}

public interface IUserRepository
{
    UserAccount? GetById(int id);
    UserAccount? FindByCredentials(string email, string passwordHash);
    bool PasswordMatches(int id, string passwordHash);
    List<UserAccount> GetAll();
    int Count();
    bool Add(string email, string passwordHash, string fullName, Role role);
    bool UpdateEmail(int id, string email);
    bool ChangePassword(int id, string oldHash, string newHash);
    void UpdateRole(int id, Role role);
}

public class SqliteUserRepository(IDatabase db) : IUserRepository
{
    private const string Select = "SELECT UserID, Email, FullName, Role FROM \"User\"";

    private static UserAccount Map(object[] r) =>
        UserAccount.Create(Sql.Int(r[0]), (string)r[1], Sql.Str(r[2]) ?? "", (Role)(long)r[3]);

    public UserAccount? GetById(int id) =>
        db.Query(Select + " WHERE UserID=@0", id).Select(Map).FirstOrDefault();

    public UserAccount? FindByCredentials(string email, string passwordHash) =>
        db.Query(Select + " WHERE Email=@0 AND PasswordHash=@1", email, passwordHash).Select(Map).FirstOrDefault();

    public bool PasswordMatches(int id, string passwordHash) =>
        db.Query("SELECT 1 FROM \"User\" WHERE UserID=@0 AND PasswordHash=@1", id, passwordHash).Count > 0;

    public List<UserAccount> GetAll() =>
        db.Query(Select + " ORDER BY Email").Select(Map).ToList();

    public int Count() => Sql.Int(db.Query("SELECT COUNT(*) FROM \"User\"")[0][0]);

    public bool Add(string email, string passwordHash, string fullName, Role role) =>
        SqlWrite.Try(db, "INSERT INTO \"User\" (Email, PasswordHash, FullName, Role) VALUES (@0, @1, @2, @3)",
                     email, passwordHash, fullName, (int)role);

    public bool UpdateEmail(int id, string email) =>
        SqlWrite.Try(db, "UPDATE \"User\" SET Email=@0 WHERE UserID=@1", email, id);

    public bool ChangePassword(int id, string oldHash, string newHash) =>
        db.Run("UPDATE \"User\" SET PasswordHash=@0 WHERE UserID=@1 AND PasswordHash=@2", newHash, id, oldHash) > 0;

    public void UpdateRole(int id, Role role) =>
        db.Run("UPDATE \"User\" SET Role=@0 WHERE UserID=@1", (int)role, id);
}

public interface IBookRepository
{
    List<Book> GetAll();
    void Add(Book book);
    void Update(Book book);
    int? FindAvailableIdByTitle(string title);
    List<string> SearchAvailableTitles(string text, int limit);
}

public class SqliteBookRepository(IDatabase db) : IBookRepository
{
    public List<Book> GetAll() =>
        db.Query("SELECT BookID, Title, Author, PublishedYear FROM Book ORDER BY Title")
          .Select(r => new Book(Sql.Int(r[0]), (string)r[1], (string)r[2], Sql.IntOrNull(r[3])))
          .ToList();

    public void Add(Book b) =>
        db.Run("INSERT INTO Book (Title, Author, PublishedYear) VALUES (@0, @1, @2)",
               b.Title, b.Author, (object?)b.Year ?? DBNull.Value);

    public void Update(Book b) =>
        db.Run("UPDATE Book SET Title=@0, Author=@1, PublishedYear=@2 WHERE BookID=@3",
               b.Title, b.Author, (object?)b.Year ?? DBNull.Value, b.Id);

    public int? FindAvailableIdByTitle(string title)
    {
        var rows = db.Query(@"SELECT BookID FROM Book
                              WHERE Title LIKE @0
                                AND BookID NOT IN (SELECT BookID FROM Loan WHERE ReturnedAt IS NULL)
                              LIMIT 1", "%" + title + "%");
        return rows.Count == 0 ? (int?)null : Sql.Int(rows[0][0]);
    }

    public List<string> SearchAvailableTitles(string text, int limit) =>
        db.Query(@"SELECT DISTINCT Title FROM Book
                   WHERE Title LIKE @0
                     AND BookID NOT IN (SELECT BookID FROM Loan WHERE ReturnedAt IS NULL)
                   ORDER BY Title LIMIT @1", "%" + text + "%", limit)
          .Select(r => (string)r[0])
          .ToList();
}

public interface ILoanRepository
{
    List<LoanInfo> GetAll();
    List<LoanInfo> GetOpenFor(int userId);
    List<LoanInfo> GetReportableFor(int userId);
    bool IsOpenLoanOf(int loanId, int userId);
    void Add(int userId, int bookId, DateOnly dueDate);
    void MarkReturned(int userId, int bookId);
}

public class SqliteLoanRepository(IDatabase db) : ILoanRepository
{
    private const string Select = @"SELECT l.LoanID, l.BookID, u.Email, b.Title, l.BorrowedAt, l.DueDate, l.ReturnedAt
                                    FROM Loan l JOIN ""User"" u ON u.UserID = l.UserID
                                                JOIN Book b ON b.BookID = l.BookID";

    private static LoanInfo Map(object[] r) =>
        new(Sql.Int(r[0]), Sql.Int(r[1]), (string)r[2], (string)r[3],
            Sql.Str(r[4]) ?? "", Sql.Str(r[5]) ?? "", Sql.Str(r[6]));

    public List<LoanInfo> GetAll() =>
        db.Query(Select + " ORDER BY l.LoanID DESC").Select(Map).ToList();

    public List<LoanInfo> GetOpenFor(int userId) =>
        db.Query(Select + @" WHERE l.UserID=@0 AND l.ReturnedAt IS NULL
                               AND l.LoanID NOT IN (SELECT LoanID FROM LostReport WHERE Status=1)", userId)
          .Select(Map).ToList();

    public List<LoanInfo> GetReportableFor(int userId) =>
        db.Query(Select + @" WHERE l.UserID=@0 AND l.ReturnedAt IS NULL
                               AND l.LoanID NOT IN (SELECT LoanID FROM LostReport WHERE Status IN (0,1))", userId)
          .Select(Map).ToList();

    public bool IsOpenLoanOf(int loanId, int userId) =>
        db.Query("SELECT 1 FROM Loan WHERE LoanID=@0 AND UserID=@1 AND ReturnedAt IS NULL", loanId, userId).Count > 0;

    public void Add(int userId, int bookId, DateOnly dueDate) =>
        db.Run("INSERT INTO Loan (UserID, BookID, DueDate) VALUES (@0, @1, @2)",
               userId, bookId, dueDate.ToString("yyyy-MM-dd"));

    public void MarkReturned(int userId, int bookId) =>
        db.Run("UPDATE Loan SET ReturnedAt=date('now') WHERE BookID=@0 AND UserID=@1 AND ReturnedAt IS NULL",
               bookId, userId);
}

public interface ILostReportRepository
{
    List<LostReportInfo> GetAll();
    LostReport? Get(int id);
    void Add(LostReport report);
    void SaveStatus(LostReport report);
}

public class SqliteLostReportRepository(IDatabase db) : ILostReportRepository
{
    private static LostReport Map(object[] r) =>
        new(Sql.Int(r[0]), Sql.Int(r[1]), DateOnly.Parse(Sql.Str(r[2])!), Sql.Str(r[3]) ?? "", (ReportStatus)(long)r[4]);

    public List<LostReportInfo> GetAll() =>
        db.Query(@"SELECT r.ReportID, r.LoanID, r.LostDate, r.Details, r.Status, u.Email, b.Title
                   FROM LostReport r JOIN Loan l ON l.LoanID = r.LoanID
                                     JOIN ""User"" u ON u.UserID = l.UserID
                                     JOIN Book b ON b.BookID = l.BookID
                   ORDER BY r.ReportID DESC")
          .Select(r => new LostReportInfo(Map(r), (string)r[5], (string)r[6]))
          .ToList();

    public LostReport? Get(int id) =>
        db.Query("SELECT ReportID, LoanID, LostDate, Details, Status FROM LostReport WHERE ReportID=@0", id)
          .Select(Map).FirstOrDefault();

    public void Add(LostReport r) =>
        db.Run("INSERT INTO LostReport (LoanID, LostDate, Details) VALUES (@0, @1, @2)",
               r.LoanId, r.LostDate.ToString("yyyy-MM-dd"), r.Details);

    public void SaveStatus(LostReport r) =>
        db.Run("UPDATE LostReport SET Status=@0 WHERE ReportID=@1 AND Status=0", (int)r.Status, r.Id);
}
