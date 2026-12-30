using System;
using System.Collections.Generic;
using System.Linq;
using GymManagement.Models;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace GymManagement.Services;

public sealed class StudentRecord
{
    public ObjectId Id { get; }
    public Student Student { get; }

    public StudentRecord(ObjectId id, Student student)
    {
        Id = id;
        Student = student;
    }
}

public interface IStudentDatabaseService
{
    string ConfigFilePath { get; }
    string DatabaseName { get; }
    string? ConfigurationError { get; }

    List<StudentRecord> GetAll();
    StudentRecord Add(Student student);
    void Update(ObjectId id, Student student);
    void UpdateMany(IEnumerable<StudentRecord> records);
    void Delete(ObjectId id);
    List<StudentRecord> ReplaceAll(IEnumerable<Student> students);
    Student? FindByPhoneNumber(string phoneNumber);
}

internal sealed class StudentDocument
{
    [BsonId]
    public ObjectId Id { get; set; }

    [BsonElement("LastName")]
    public string LastName { get; set; } = string.Empty;

    [BsonElement("FirstName")]
    public string FirstName { get; set; } = string.Empty;

    [BsonElement("PhoneNumber")]
    public string PhoneNumber { get; set; } = string.Empty;

    [BsonElement("ExpiredDay")]
    public DateTime ExpiredDay { get; set; }

    [BsonElement("LastRegisterDate")]
    public DateTime LastRegisterDate { get; set; }

    public static StudentDocument FromStudent(Student student)
    {
        return new StudentDocument
        {
            LastName = student.LastName ?? string.Empty,
            FirstName = student.FirstName ?? string.Empty,
            PhoneNumber = student.PhoneNumber ?? string.Empty,
            ExpiredDay = ToStorageDate(student.ExpiredDay),
            LastRegisterDate = ToStorageDate(student.LastRegisterDate)
        };
    }

    public Student ToStudent()
    {
        return new Student(
            LastName,
            FirstName,
            PhoneNumber,
            FromStorageDate(ExpiredDay),
            FromStorageDate(LastRegisterDate));
    }

    // MongoDB lưu DateTime dạng UTC. Lưu nửa đêm UTC để giữ nguyên ngày theo lịch,
    // tránh bị lùi/tiến 1 ngày khi đọc lại theo múi giờ địa phương.
    private static DateTime ToStorageDate(DateTime date)
        => DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);

    // Tương thích dữ liệu cũ từng lưu nửa đêm giờ địa phương dưới dạng UTC:
    // khi đó TimeOfDay khác 0 nên quy đổi về giờ địa phương để lấy đúng ngày.
    private static DateTime FromStorageDate(DateTime value)
    {
        if (value.TimeOfDay == TimeSpan.Zero)
            return DateTime.SpecifyKind(value.Date, DateTimeKind.Unspecified);

        DateTime utcValue = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        return DateTime.SpecifyKind(utcValue.ToLocalTime().Date, DateTimeKind.Unspecified);
    }
}

/// <summary>
/// Lưu trữ học viên trên MongoDB Atlas. ID do MongoDB quản lý dưới dạng ObjectId (_id)
/// và không nằm trong model Student, UI hay Excel.
/// </summary>
public sealed class MongoStudentDatabaseService : IStudentDatabaseService
{
    public const string CollectionName = "Students";

    private static readonly object ClientLock = new();
    private static string? _cachedConnectionString;
    private static IMongoClient? _cachedClient;

    private readonly IMongoClient? _client;
    private readonly IMongoCollection<StudentDocument>? _students;

    public string ConfigFilePath { get; }
    public string DatabaseName { get; }
    public string? ConfigurationError { get; }

    public MongoStudentDatabaseService()
    {
        ConfigFilePath = MongoDatabaseSettings.ConfigFilePath;
        DatabaseName = MongoDatabaseSettings.DefaultDatabaseName;

        try
        {
            var config = MongoDatabaseSettings.Load();
            if (!string.IsNullOrWhiteSpace(config.DatabaseName))
                DatabaseName = config.DatabaseName.Trim();

            string? validationError = MongoDatabaseSettings.Validate(config);
            if (validationError != null)
            {
                ConfigurationError = $"{validationError} Hãy sửa file {ConfigFilePath} rồi khởi động lại ứng dụng.";
                return;
            }

            _client = GetClient(config.ConnectionString.Trim());
            _students = _client
                .GetDatabase(DatabaseName)
                .GetCollection<StudentDocument>(CollectionName);
        }
        catch (Exception ex)
        {
            ConfigurationError = $"Không đọc được file cấu hình MongoDB Atlas ({ConfigFilePath}): {ex.Message}";
        }
    }

    private static IMongoClient GetClient(string connectionString)
    {
        lock (ClientLock)
        {
            if (_cachedClient != null &&
                string.Equals(_cachedConnectionString, connectionString, StringComparison.Ordinal))
            {
                return _cachedClient;
            }

            var settings = MongoClientSettings.FromConnectionString(connectionString);
            settings.ApplicationName = "GymManagement";
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
            settings.ConnectTimeout = TimeSpan.FromSeconds(5);

            _cachedClient = new MongoClient(settings);
            _cachedConnectionString = connectionString;
            return _cachedClient;
        }
    }

    private IMongoCollection<StudentDocument> GetCollection()
    {
        if (_students == null)
        {
            throw new InvalidOperationException(
                ConfigurationError ?? "Chưa cấu hình kết nối MongoDB Atlas.");
        }

        return _students;
    }

    public List<StudentRecord> GetAll()
    {
        var collection = GetCollection();
        try
        {
            var documents = collection
                .Find(FilterDefinition<StudentDocument>.Empty)
                .ToList();

            var records = new List<StudentRecord>();
            foreach (var document in documents)
            {
                try
                {
                    records.Add(new StudentRecord(document.Id, document.ToStudent()));
                }
                catch
                {
                    // Bỏ qua bản ghi lỗi để không làm hỏng toàn bộ danh sách
                }
            }

            return records;
        }
        catch (MongoException ex)
        {
            throw new InvalidOperationException(
                $"Không thể đọc dữ liệu từ MongoDB Atlas: {ex.Message}", ex);
        }
    }

    public StudentRecord Add(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);
        var collection = GetCollection();

        var document = StudentDocument.FromStudent(student);
        document.Id = ObjectId.GenerateNewId();

        try
        {
            collection.InsertOne(document);
        }
        catch (MongoException ex)
        {
            throw new InvalidOperationException(
                $"Không thể thêm học viên vào MongoDB Atlas: {ex.Message}", ex);
        }

        return new StudentRecord(document.Id, student);
    }

    public void Update(ObjectId id, Student student)
    {
        ArgumentNullException.ThrowIfNull(student);
        var collection = GetCollection();

        var document = StudentDocument.FromStudent(student);
        document.Id = id;

        ReplaceOneResult result;
        try
        {
            result = collection.ReplaceOne(d => d.Id == id, document);
        }
        catch (MongoException ex)
        {
            throw new InvalidOperationException(
                $"Không thể cập nhật học viên trên MongoDB Atlas: {ex.Message}", ex);
        }

        if (result.MatchedCount == 0)
            throw new InvalidOperationException("Không tìm thấy học viên trong CSDL.");
    }

    public void UpdateMany(IEnumerable<StudentRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var collection = GetCollection();
        var list = records.ToList();
        if (list.Count == 0)
            return;

        var models = new List<WriteModel<StudentDocument>>(list.Count);
        foreach (var record in list)
        {
            var document = StudentDocument.FromStudent(record.Student);
            document.Id = record.Id;
            models.Add(new ReplaceOneModel<StudentDocument>(
                Builders<StudentDocument>.Filter.Eq(d => d.Id, record.Id),
                document));
        }

        try
        {
            using var session = _client!.StartSession();
            session.StartTransaction();
            try
            {
                collection.BulkWrite(session, models, new BulkWriteOptions { IsOrdered = true });
                session.CommitTransaction();
            }
            catch
            {
                try
                {
                    session.AbortTransaction();
                }
                catch
                {
                    // Bỏ qua lỗi hủy transaction
                }

                throw;
            }
        }
        catch (MongoException ex)
        {
            throw new InvalidOperationException(
                $"Không thể cập nhật danh sách học viên trên MongoDB Atlas: {ex.Message}", ex);
        }
    }

    public void Delete(ObjectId id)
    {
        var collection = GetCollection();

        DeleteResult result;
        try
        {
            result = collection.DeleteOne(d => d.Id == id);
        }
        catch (MongoException ex)
        {
            throw new InvalidOperationException(
                $"Không thể xóa học viên trên MongoDB Atlas: {ex.Message}", ex);
        }

        if (result.DeletedCount == 0)
            throw new InvalidOperationException("Không tìm thấy học viên trong CSDL.");
    }

    public List<StudentRecord> ReplaceAll(IEnumerable<Student> students)
    {
        ArgumentNullException.ThrowIfNull(students);
        var collection = GetCollection();
        var list = students.ToList();

        var documents = list
            .Select(student =>
            {
                var document = StudentDocument.FromStudent(student);
                document.Id = ObjectId.GenerateNewId();
                return document;
            })
            .ToList();

        try
        {
            using var session = _client!.StartSession();
            session.StartTransaction();
            try
            {
                collection.DeleteMany(session, FilterDefinition<StudentDocument>.Empty);
                if (documents.Count > 0)
                    collection.InsertMany(session, documents);
                session.CommitTransaction();
            }
            catch
            {
                try
                {
                    session.AbortTransaction();
                }
                catch
                {
                    // Bỏ qua lỗi hủy transaction
                }

                throw;
            }
        }
        catch (MongoException ex)
        {
            throw new InvalidOperationException(
                $"Không thể ghi dữ liệu vào MongoDB Atlas: {ex.Message}", ex);
        }

        var records = new List<StudentRecord>(list.Count);
        for (int i = 0; i < list.Count; i++)
            records.Add(new StudentRecord(documents[i].Id, list[i]));

        return records;
    }

    public Student? FindByPhoneNumber(string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
            return null;

        var collection = GetCollection();
        string normalizedPhone = phoneNumber.Trim();

        try
        {
            var document = collection
                .Find(d => d.PhoneNumber == normalizedPhone)
                .FirstOrDefault();

            if (document == null)
                return null;

            try
            {
                return document.ToStudent();
            }
            catch
            {
                return null;
            }
        }
        catch (MongoException ex)
        {
            throw new InvalidOperationException(
                $"Không thể đọc dữ liệu từ MongoDB Atlas: {ex.Message}", ex);
        }
    }
}
