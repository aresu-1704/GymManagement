using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GymManagement.Models;
using Microsoft.Data.Sqlite;

namespace GymManagement.Services;

public class SqliteDatabaseService
{
    private const string DateFormat = "yyyy-MM-dd";

    private readonly string _filePath;

    public string FilePath => _filePath;

    /// <summary>
    /// True nếu file CSDL chưa tồn tại trước khi dịch vụ này khởi tạo.
    /// Dùng để tự động nhập dữ liệu từ file Excel cũ ở lần chạy đầu tiên.
    /// </summary>
    public bool WasNewlyCreated { get; }

    public SqliteDatabaseService(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Đường dẫn CSDL SQLite không hợp lệ.", nameof(filePath));

        _filePath = Path.GetFullPath(filePath);

        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        WasNewlyCreated = !File.Exists(_filePath);
        Initialize();
    }

    private SqliteConnection OpenConnection()
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = _filePath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };

        var connection = new SqliteConnection(builder.ConnectionString);
        connection.Open();
        return connection;
    }

    private void Initialize()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Students (
                Id TEXT PRIMARY KEY NOT NULL,
                LastName TEXT NOT NULL,
                FirstName TEXT NOT NULL,
                PhoneNumber TEXT NOT NULL DEFAULT '',
                ExpiredDay TEXT NOT NULL,
                LastRegisterDate TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    public List<Student> GetAllStudents()
    {
        var students = new List<Student>();

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, LastName, FirstName, PhoneNumber, ExpiredDay, LastRegisterDate
            FROM Students;
            """;

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            string idText = reader.GetString(0);
            if (!Guid.TryParse(idText, out var id) || id == Guid.Empty)
                id = Guid.NewGuid();

            string lastName = reader.GetString(1);
            string firstName = reader.GetString(2);
            if (string.IsNullOrWhiteSpace(firstName))
                continue;

            string phoneNumber = reader.GetString(3);
            DateTime expiredDay = ParseDate(reader.GetString(4), DateTime.Today);
            DateTime lastRegisterDate = ParseDate(reader.GetString(5), DateTime.Today);

            try
            {
                students.Add(new Student(
                    id,
                    lastName,
                    firstName,
                    phoneNumber,
                    expiredDay,
                    lastRegisterDate));
            }
            catch
            {
                // Bỏ qua bản ghi lỗi để không làm hỏng toàn bộ danh sách
            }
        }

        return students;
    }

    public void AddStudent(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        BindStudentParameters(command, student);
        command.CommandText = """
            INSERT INTO Students (Id, LastName, FirstName, PhoneNumber, ExpiredDay, LastRegisterDate)
            VALUES (@Id, @LastName, @FirstName, @PhoneNumber, @ExpiredDay, @LastRegisterDate);
            """;
        command.ExecuteNonQuery();
    }

    public void UpdateStudent(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        BindStudentParameters(command, student);
        command.CommandText = """
            UPDATE Students
            SET LastName = @LastName,
                FirstName = @FirstName,
                PhoneNumber = @PhoneNumber,
                ExpiredDay = @ExpiredDay,
                LastRegisterDate = @LastRegisterDate
            WHERE Id = @Id;
            """;

        int affected = command.ExecuteNonQuery();
        if (affected == 0)
            throw new InvalidOperationException("Không tìm thấy học viên trong CSDL.");
    }

    public void DeleteStudent(Guid id)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Students WHERE Id = @Id;";
        command.Parameters.AddWithValue("@Id", id.ToString());

        int affected = command.ExecuteNonQuery();
        if (affected == 0)
            throw new InvalidOperationException("Không tìm thấy học viên trong CSDL.");
    }

    /// <summary>
    /// Ghi đè toàn bộ danh sách học viên (dùng khi import Excel hoặc chuyển thư mục lưu CSDL).
    /// </summary>
    public void ReplaceAll(IEnumerable<Student> students)
    {
        ArgumentNullException.ThrowIfNull(students);

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM Students;";
            deleteCommand.ExecuteNonQuery();
        }

        foreach (var student in students)
        {
            using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            BindStudentParameters(insertCommand, student);
            insertCommand.CommandText = """
                INSERT INTO Students (Id, LastName, FirstName, PhoneNumber, ExpiredDay, LastRegisterDate)
                VALUES (@Id, @LastName, @FirstName, @PhoneNumber, @ExpiredDay, @LastRegisterDate);
                """;
            insertCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void BindStudentParameters(SqliteCommand command, Student student)
    {
        command.Parameters.AddWithValue("@Id", student.Id.ToString());
        command.Parameters.AddWithValue("@LastName", student.LastName ?? string.Empty);
        command.Parameters.AddWithValue("@FirstName", student.FirstName ?? string.Empty);
        command.Parameters.AddWithValue("@PhoneNumber", student.PhoneNumber ?? string.Empty);
        command.Parameters.AddWithValue("@ExpiredDay", student.ExpiredDay.ToString(DateFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@LastRegisterDate", student.LastRegisterDate.ToString(DateFormat, CultureInfo.InvariantCulture));
    }

    private static DateTime ParseDate(string? text, DateTime fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback.Date;

        string trimmed = text.Trim();
        string[] formats = { DateFormat, "dd/MM/yyyy", "d/M/yyyy" };
        if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return exact.Date;

        if (DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return parsed.Date;

        return fallback.Date;
    }
}
