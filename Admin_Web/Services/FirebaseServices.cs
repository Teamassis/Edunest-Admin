using EduNestAdmin.Models;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;

namespace EduNestAdmin.Services
{
    public class FirebaseService
    {
        private readonly FirestoreDb _firestore;

        // =========================================================
        // CONSTRUCTOR
        // =========================================================

        public FirebaseService(IConfiguration configuration)
        {
            var projectId =
                configuration["Firebase:ProjectId"];

            var credentialPath =
                configuration["Firebase:CredentialFilePath"];

            if (string.IsNullOrWhiteSpace(projectId))
            {
                throw new Exception(
                    "Firebase ProjectId is missing from appsettings.json.");
            }

            if (string.IsNullOrWhiteSpace(credentialPath))
            {
                throw new Exception(
                    "Firebase CredentialFilePath is missing from appsettings.json.");
            }

            var fullCredentialPath =
                Path.Combine(
                    Directory.GetCurrentDirectory(),
                    credentialPath);

            if (!File.Exists(fullCredentialPath))
            {
                throw new FileNotFoundException(
                    "Firebase credential file was not found.",
                    fullCredentialPath);
            }

            Environment.SetEnvironmentVariable(
                "GOOGLE_APPLICATION_CREDENTIALS",
                fullCredentialPath);

            if (FirebaseAdmin.FirebaseApp.DefaultInstance == null)
            {
                FirebaseAdmin.FirebaseApp.Create(new FirebaseAdmin.AppOptions
                {
                    Credential = GoogleCredential.GetApplicationDefault(),
                    ProjectId = projectId
                });
            }

            _firestore =
                new FirestoreDbBuilder
                {
                    ProjectId = projectId
                }.Build();
        }

        public FirestoreDb Firestore =>
            _firestore;

        // =========================================================
        // DASHBOARD COUNTS
        // =========================================================

        public async Task<int> GetUserCount()
        {
            var snapshot =
                await _firestore
                    .Collection("users")
                    .GetSnapshotAsync();

            return snapshot.Count;
        }

        public async Task<int> GetPostCount()
        {
            var snapshot =
                await _firestore
                    .Collection("posts")
                    .GetSnapshotAsync();

            return snapshot.Count;
        }

        public async Task<int> GetLibraryCount()
        {
            var snapshot =
                await _firestore
                    .Collection("library")
                    .GetSnapshotAsync();

            return snapshot.Count;
        }

        // =========================================================
        // USERS
        // =========================================================

        private static UserViewModel MapUser(
            DocumentSnapshot document)
        {
            var data =
                document.ToDictionary();

            int followersCount = 0;

            if (data.TryGetValue(
                    "followers",
                    out var followersObj) &&
                followersObj is System.Collections.ICollection followersList)
            {
                followersCount = followersList.Count;
            }

            string profileImageUrl = GetStringField(
                data,
                "profileImage",
                "profileImageUrl",
                "profilePic",
                "profilePicture",
                "profileUrl",
                "photoUrl",
                "photoURL",
                "photo",
                "avatar",
                "avatarUrl",
                "imageUrl",
                "image",
                "imgUrl",
                "profile_image",
                "photo_url",
                "avatar_url",
                "image_url");

            string department = GetStringField(
                data,
                "department",
                "Department",
                "major",
                "Major",
                "faculty",
                "Faculty");

            return new UserViewModel
            {
                Uid =
                    data.TryGetValue(
                        "uid",
                        out var uidObj)
                        ? uidObj?.ToString() ?? document.Id
                        : document.Id,

                Name =
                    data.TryGetValue(
                        "name",
                        out var nameObj)
                        ? nameObj?.ToString() ?? ""
                        : "",

                Email =
                    data.TryGetValue(
                        "email",
                        out var emailObj)
                        ? emailObj?.ToString() ?? ""
                        : "",

                Department = department,

                ProfileImageUrl = profileImageUrl,

                FollowersCount = followersCount
            };
        }

        public async Task<List<UserViewModel>> GetUsers()
        {
            QuerySnapshot snapshot =
                await _firestore
                    .Collection("users")
                    .GetSnapshotAsync();

            return snapshot.Documents
                .Where(d => d.Exists)
                .Select(MapUser)
                .OrderBy(u => u.Name)
                .ToList();
        }

        public async Task<UserViewModel?> GetUser(
            string uid)
        {
            DocumentSnapshot snapshot =
                await _firestore
                    .Collection("users")
                    .Document(uid)
                    .GetSnapshotAsync();

            if (!snapshot.Exists)
            {
                return null;
            }

            return MapUser(snapshot);
        }

        public async Task<List<UserViewModel>> SearchUsers(
            string keyword)
        {
            var users = await GetUsers();

            if (string.IsNullOrWhiteSpace(keyword))
            {
                return users;
            }

            keyword = keyword.Trim().ToLower();

            return users
                .Where(u =>
                    u.Name.ToLower().Contains(keyword) ||
                    u.Email.ToLower().Contains(keyword))
                .ToList();
        }

        public async Task UpdateUser(
            UserViewModel model)
        {
            DocumentReference document =
                _firestore
                    .Collection("users")
                    .Document(model.Uid);

            await document.SetAsync(
                new Dictionary<string, object>
                {
                    { "name", model.Name ?? "" },
                    { "email", model.Email ?? "" }
                },
                SetOptions.MergeAll);
        }

        public async Task DeleteUser(
            string uid)
        {
            DocumentReference document =
                _firestore
                    .Collection("users")
                    .Document(uid);

            await document.DeleteAsync();
        }

        // =========================================================
        // FAQ
        // =========================================================

        private static string GetFaqText(
            Dictionary<string, object> data,
            string camelCaseField,
            string pascalCaseField)
        {
            if (data.TryGetValue(camelCaseField, out var value) ||
                data.TryGetValue(pascalCaseField, out value))
            {
                return value?.ToString() ?? "";
            }

            return "";
        }

        public async Task<List<FaqItem>> GetFaqs()
        {
            QuerySnapshot snapshot =
                await _firestore
                    .Collection("faqs")
                    .GetSnapshotAsync();

            var result = new List<FaqItem>();

            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                if (!document.Exists)
                {
                    continue;
                }

                var data = document.ToDictionary();

                result.Add(new FaqItem
                {
                    Id = document.Id,
                    question = GetFaqText(data, "question", "Question"),
                    answer = GetFaqText(data, "answer", "Answer"),

                    CreatedAt =
                        data.TryGetValue("createdAt", out var cObj) &&
                        cObj is Timestamp ts
                            ? ts.ToDateTime()
                            : DateTime.MinValue
                });
            }

            return result
                .OrderBy(f => f.CreatedAt)
                .ToList();
        }

        public async Task<string> CreateFaq(
            FaqItem model)
        {
            DocumentReference document =
                await _firestore
                    .Collection("faqs")
                    .AddAsync(new Dictionary<string, object>
                    {
                        { "question", model.question.Trim() },
                        { "answer", model.answer.Trim() },
                        { "createdAt", Timestamp.GetCurrentTimestamp() }
                    });

            return document.Id;
        }

        public async Task DeleteFaq(
            string id)
        {
            await _firestore
                .Collection("faqs")
                .Document(id)
                .DeleteAsync();
        }

        // =========================================================
        // DYNAMIC LIBRARY SETTINGS (Generations & Document Types)
        // Stored in Firestore: library_settings/config
        // =========================================================

        private DocumentReference LibrarySettingsDoc =>
            _firestore.Collection("library_settings").Document("config");

        public async Task<(List<string> Generations, List<string> DocumentTypes)> GetLibrarySettingsAsync()
        {
            DocumentSnapshot snapshot = await LibrarySettingsDoc.GetSnapshotAsync();

            if (!snapshot.Exists)
            {
                var initialGenerations = new List<string>
                {
                    "Gen 18", "Gen 19", "Gen 20", "Gen 21"
                };

                var initialDocTypes = new List<string>
                {
                    "Textbook/Slide", "Thesis Book", "Thesis Slide", "Proposal",
                    "Individual HW", "Group HW", "Midterm Exam", "Final Exam"
                };

                await LibrarySettingsDoc.SetAsync(new Dictionary<string, object>
                {
                    { "generations", initialGenerations },
                    { "docTypes", initialDocTypes },
                    { "updatedAt", Timestamp.GetCurrentTimestamp() }
                });

                return (initialGenerations, initialDocTypes);
            }

            var data = snapshot.ToDictionary();

            List<string> ReadStringList(string key)
            {
                if (!data.TryGetValue(key, out var obj) || obj is not IEnumerable<object> rawList)
                    return new List<string>();

                return rawList
                    .Select(x => x?.ToString()?.Trim() ?? "")
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            return (ReadStringList("generations"), ReadStringList("docTypes"));
        }

        public async Task AddLibrarySettingItemAsync(string settingField, string value)
        {
            value = value?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(value)) return;
            if (settingField == "generations" &&
                value.Equals("All Generations", StringComparison.OrdinalIgnoreCase)) return;

            var (gens, types) = await GetLibrarySettingsAsync();
            var list = settingField == "generations" ? gens : types;

            if (list.Any(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)))
                return;

            list.Add(value);

            await LibrarySettingsDoc.SetAsync(new Dictionary<string, object>
            {
                { settingField, list },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            }, SetOptions.MergeAll);
        }

        public async Task EnsureLibrarySettingValuesAsync(string? generation, string? docType)
        {
            var (gens, types) = await GetLibrarySettingsAsync();
            bool changed = false;

            var cleanGen = generation?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(cleanGen) &&
                !cleanGen.Equals("All Generations", StringComparison.OrdinalIgnoreCase) &&
                !gens.Any(x => x.Equals(cleanGen, StringComparison.OrdinalIgnoreCase)))
            {
                gens.Add(cleanGen);
                changed = true;
            }

            var cleanType = docType?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(cleanType) &&
                !types.Any(x => x.Equals(cleanType, StringComparison.OrdinalIgnoreCase)))
            {
                types.Add(cleanType);
                changed = true;
            }

            if (changed)
            {
                await LibrarySettingsDoc.SetAsync(new Dictionary<string, object>
                {
                    { "generations", gens },
                    { "docTypes", types },
                    { "updatedAt", Timestamp.GetCurrentTimestamp() }
                }, SetOptions.MergeAll);
            }
        }

        public async Task DeleteLibrarySettingItemAsync(string settingField, string value)
        {
            value = value?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(value)) return;

            var (gens, types) = await GetLibrarySettingsAsync();
            var list = settingField == "generations" ? gens : types;

            int removed = list.RemoveAll(x => x.Equals(value, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) return;

            await LibrarySettingsDoc.SetAsync(new Dictionary<string, object>
            {
                { settingField, list },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            }, SetOptions.MergeAll);
        }

        public async Task RenameLibrarySettingItemAsync(
            string settingField,
            string oldValue,
            string newValue)
        {
            oldValue = oldValue?.Trim() ?? "";
            newValue = newValue?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(oldValue) ||
                string.IsNullOrWhiteSpace(newValue) ||
                oldValue == newValue)
            {
                return;
            }

            // 1. Rename inside library_settings/config
            var (gens, types) = await GetLibrarySettingsAsync();
            var list = settingField == "generations" ? gens : types;

            int idx = list.FindIndex(x => x.Equals(oldValue, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                if (list.Any(x => x.Equals(newValue, StringComparison.OrdinalIgnoreCase)))
                    list.RemoveAt(idx);
                else
                    list[idx] = newValue;
            }
            else if (!list.Any(x => x.Equals(newValue, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(newValue);
            }

            await LibrarySettingsDoc.SetAsync(new Dictionary<string, object>
            {
                { settingField, list },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            }, SetOptions.MergeAll);

            // 2. Update all matching lessons across every department
            string lessonPascalField = settingField == "generations" ? "Generation" : "Type";
            string lessonCamelField = settingField == "generations" ? "generation" : "docType";

            var libraries = await GetLibraries();
            foreach (var lib in libraries)
            {
                if (string.IsNullOrWhiteSpace(lib.Id)) continue;

                CollectionReference lessons = _firestore
                    .Collection("library")
                    .Document(lib.Id)
                    .Collection("Lessons");

                QuerySnapshot snapshot = await lessons
                    .WhereEqualTo(lessonPascalField, oldValue)
                    .GetSnapshotAsync();

                if (snapshot.Count == 0) continue;

                foreach (var chunk in snapshot.Documents.Chunk(400))
                {
                    WriteBatch batch = _firestore.StartBatch();
                    foreach (DocumentSnapshot doc in chunk)
                    {
                        batch.Update(doc.Reference, new Dictionary<string, object>
                        {
                            { lessonPascalField, newValue },
                            { lessonCamelField, newValue },
                            { "updatedAt", Timestamp.GetCurrentTimestamp() }
                        });
                    }
                    await batch.CommitAsync();
                }
            }
        }

        // =========================================================
        // SUBJECT / LIBRARY
        // =========================================================

        public async Task<List<LibraryViewModel>> GetLibraries()
        {
            var result = new List<LibraryViewModel>();

            CollectionReference collection =
                _firestore.Collection("library");

            QuerySnapshot snapshot =
                await collection.GetSnapshotAsync();

            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                if (!document.Exists)
                {
                    continue;
                }

                var data = document.ToDictionary();

                result.Add(new LibraryViewModel
                {
                    Id = document.Id,
                    Category = GetStringField(data, "Category", "department", "Department"),
                    Image = GetStringField(data, "Image", "image", "imageUrl")
                });
            }

            return result;
        }

        public async Task<LibraryViewModel?> GetLibrary(string id)
        {
            DocumentReference document =
                _firestore
                    .Collection("library")
                    .Document(id);

            DocumentSnapshot snapshot =
                await document.GetSnapshotAsync();

            if (!snapshot.Exists)
            {
                return null;
            }

            var data = snapshot.ToDictionary();

            return new LibraryViewModel
            {
                Id = snapshot.Id,
                Category = GetStringField(data, "Category", "department", "Department"),
                Image = GetStringField(data, "Image", "image", "imageUrl")
            };
        }

        public async Task<string> CreateLibrary(LibraryViewModel model)
        {
            CollectionReference collection =
                _firestore.Collection("library");

            DocumentReference document =
                await collection.AddAsync(
                    new Dictionary<string, object>
                    {
                        { "Category", model.Category },
                        { "department", model.Category },
                        { "Image", model.Image ?? "" },
                        { "createdAt", Timestamp.GetCurrentTimestamp() },
                        { "updatedAt", Timestamp.GetCurrentTimestamp() }
                    });

            return document.Id;
        }

        public async Task UpdateLibrary(LibraryViewModel model)
        {
            DocumentReference document =
                _firestore
                    .Collection("library")
                    .Document(model.Id ?? "");

            await document.SetAsync(
                new Dictionary<string, object>
                {
                    { "Category", model.Category },
                    { "department", model.Category },
                    { "Image", model.Image ?? "" },
                    { "updatedAt", Timestamp.GetCurrentTimestamp() }
                },
                SetOptions.MergeAll);
        }

        public async Task DeleteLibrary(string id)
        {
            DocumentReference libraryDoc =
                _firestore
                    .Collection("library")
                    .Document(id);

            // Clean up all Lessons in the subcollection before deleting the parent document
            CollectionReference lessons = libraryDoc.Collection("Lessons");
            while (true)
            {
                QuerySnapshot snapshot = await lessons.Limit(400).GetSnapshotAsync();
                if (snapshot.Count == 0)
                {
                    break;
                }

                WriteBatch batch = _firestore.StartBatch();
                foreach (DocumentSnapshot doc in snapshot.Documents)
                {
                    batch.Delete(doc.Reference);
                }
                await batch.CommitAsync();
            }

            await libraryDoc.DeleteAsync();
        }

        // =========================================================
        // LESSONS
        // =========================================================

        public async Task<List<LessonViewModel>> GetLessons(string subjectId)
        {
            var result = new List<LessonViewModel>();

            CollectionReference lessons =
                _firestore
                    .Collection("library")
                    .Document(subjectId)
                    .Collection("Lessons");

            QuerySnapshot snapshot =
                await lessons.GetSnapshotAsync();

            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                if (!document.Exists)
                {
                    continue;
                }

                var data = document.ToDictionary();

                long? fileSizeBytes = null;
                if (data.TryGetValue("FileSizeBytes", out var sizeObj) && sizeObj != null)
                {
                    if (sizeObj is long l) fileSizeBytes = l;
                    else if (sizeObj is int i) fileSizeBytes = i;
                    else if (sizeObj is double d) fileSizeBytes = (long)d;
                }

                var authorVal = GetStringField(data, "Author", "authorOrGroup", "author");
                var lessonTypeVal = GetStringField(data, "LessonType", "lessonType");

                var lesson = new LessonViewModel
                {
                    Id = document.Id,
                    Title = GetStringField(data, "Title", "title"),
                    SubjectName = GetStringField(data, "SubjectName", "subjectName"),
                    Department = GetStringField(data, "Department", "department"),
                    Generation = GetStringField(data, "Generation", "generation"),
                    Type = GetStringField(data, "Type", "docType"),
                    LessonType = string.IsNullOrWhiteSpace(lessonTypeVal) ? "Image" : lessonTypeVal,
                    Author = string.IsNullOrWhiteSpace(authorVal) ? null : authorVal,
                    FileSizeBytes = fileSizeBytes,
                    CreatedAt =
                        data.TryGetValue("createdAt", out var createdAtObj) &&
                        createdAtObj is Timestamp createdAtTs
                            ? createdAtTs.ToDateTime()
                            : document.CreateTime?.ToDateTime()
                };

                string detail = GetStringField(data, "Detail", "fileUrl");

                if (string.Equals(lesson.LessonType, "Text", StringComparison.OrdinalIgnoreCase))
                {
                    lesson.DetailText = detail;
                }
                else
                {
                    lesson.ExistingDetailUrl = detail;
                }

                object? imagesObj = null;
                if (!data.TryGetValue("ImageUrls", out imagesObj))
                {
                    data.TryGetValue("attachments", out imagesObj);
                }

                if (imagesObj is IEnumerable<object> images)
                {
                    lesson.ExistingImageUrls = images
                        .Select(x => x?.ToString() ?? "")
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .ToList();
                }

                result.Add(lesson);
            }

            return result;
        }

        private static List<string> GetImageUrlsToSave(LessonViewModel model)
        {
            return string.Equals(model.LessonType, "Image", StringComparison.OrdinalIgnoreCase)
                ? (model.ExistingImageUrls ?? new List<string>())
                : new List<string>();
        }

        private static Dictionary<string, object> BuildLessonPayload(
            LessonViewModel model,
            bool isCreate)
        {
            string title = model.Title?.Trim() ?? "";
            string subjectName = model.SubjectName?.Trim() ?? "";
            string department = model.Department?.Trim() ?? "";
            string generation = model.Generation?.Trim() ?? "";
            string docType = model.Type?.Trim() ?? "";
            string lessonType = model.LessonType?.Trim() ?? "PDF";
            string detail = model.DetailText ?? model.ExistingDetailUrl ?? "";
            string fileUrl = string.Equals(lessonType, "Text", StringComparison.OrdinalIgnoreCase)
                ? ""
                : (model.ExistingDetailUrl ?? model.DetailText ?? "");
            var imageUrls = GetImageUrlsToSave(model);

            var data = new Dictionary<string, object>
            {
                // PascalCase (Admin Web & backward compatibility)
                { "Title", title },
                { "SubjectName", subjectName },
                { "Department", department },
                { "Generation", generation },
                { "Type", docType },
                { "LessonType", lessonType },
                { "Detail", detail },
                { "ImageUrls", imageUrls },

                // camelCase (Flutter User App sync)
                { "title", title },
                { "subjectName", subjectName },
                { "department", department },
                { "generation", generation },
                { "docType", docType },
                { "lessonType", lessonType },
                { "fileUrl", fileUrl },
                { "attachments", imageUrls },

                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            };

            if (isCreate)
            {
                data["createdAt"] = Timestamp.GetCurrentTimestamp();
            }

            if (!string.IsNullOrWhiteSpace(model.Author))
            {
                string author = model.Author.Trim();
                data["Author"] = author;
                data["authorOrGroup"] = author;
            }
            else if (!isCreate)
            {
                data["Author"] = FieldValue.Delete;
                data["authorOrGroup"] = FieldValue.Delete;
            }

            if (model.FileSizeBytes.HasValue)
            {
                data["FileSizeBytes"] = model.FileSizeBytes.Value;
            }
            else if (!isCreate)
            {
                data["FileSizeBytes"] = FieldValue.Delete;
            }

            return data;
        }

        // =========================================================
        // CREATE LESSON
        // =========================================================

        public async Task CreateLesson(
            string subjectId,
            LessonViewModel model)
        {
            CollectionReference lessons =
                _firestore
                    .Collection("library")
                    .Document(subjectId)
                    .Collection("Lessons");

            var data = BuildLessonPayload(model, isCreate: true);
            await lessons.AddAsync(data);
        }

        // =========================================================
        // UPDATE LESSON
        // =========================================================

        public async Task UpdateLesson(
            string subjectId,
            LessonViewModel model)
        {
            DocumentReference document =
                _firestore
                    .Collection("library")
                    .Document(subjectId)
                    .Collection("Lessons")
                    .Document(model.Id ?? "");

            var data = BuildLessonPayload(model, isCreate: false);
            await document.SetAsync(data, SetOptions.MergeAll);
        }

        // =========================================================
        // RENAME LESSON FIELD  (Generation / Type)
        // =========================================================

        public async Task RenameLessonField(
            string subjectId,
            string fieldName,
            string oldValue,
            string newValue)
        {
            if (fieldName != "Generation" && fieldName != "Type")
            {
                throw new ArgumentException(
                    "Only Generation or Type can be renamed.");
            }

            string syncedCamelField = fieldName == "Generation" ? "generation" : "docType";

            CollectionReference lessons =
                _firestore
                    .Collection("library")
                    .Document(subjectId)
                    .Collection("Lessons");

            QuerySnapshot snapshot =
                await lessons
                    .WhereEqualTo(fieldName, oldValue)
                    .GetSnapshotAsync();

            if (snapshot.Count == 0)
            {
                return;
            }

            foreach (var chunk in snapshot.Documents.Chunk(400))
            {
                WriteBatch batch = _firestore.StartBatch();

                foreach (DocumentSnapshot document in chunk)
                {
                    batch.Update(
                        document.Reference,
                        new Dictionary<string, object>
                        {
                            { fieldName, newValue },
                            { syncedCamelField, newValue },
                            { "updatedAt", Timestamp.GetCurrentTimestamp() }
                        });
                }

                await batch.CommitAsync();
            }
        }

        // =========================================================
        // DELETE LESSON
        // =========================================================

        public async Task DeleteLesson(
            string subjectId,
            string lessonId)
        {
            DocumentReference document =
                _firestore
                    .Collection("library")
                    .Document(subjectId)
                    .Collection("Lessons")
                    .Document(lessonId);

            await document.DeleteAsync();
        }

        // =========================================================
        // ADMIN TO-DO LIST TELEMETRY (PRIVACY-PRESERVING)
        // Only reads usage timestamps, completion booleans, and
        // due dates. Never reads or exposes user task content.
        // =========================================================

        private static readonly string[] TodoCollectionNames =
        {
            "todos",
            "todo",
            "tasks",
            "todo_lists",
            "todoList",
            "todo_list",
            "todo_items"
        };

        private sealed class TodoTelemetryRecord
        {
            public string UserId { get; init; } = "";
            public string UserName { get; init; } = "";
            public string UserEmail { get; init; } = "";
            public string UserDepartment { get; init; } = "";
            public string UserProfileImageUrl { get; init; } = "";
            public string UserInitials { get; init; } = "?";
            public string SourceCollection { get; init; } = "";

            public bool IsCompleted { get; init; }
            public DateTime? DueDateUtc { get; init; }
            public DateTime CreatedAtUtc { get; init; }
            public DateTime? UpdatedAtUtc { get; init; }
            public DateTime? CompletedAtUtc { get; init; }

            public DateTime LastActivityUtc
            {
                get
                {
                    var latest = CreatedAtUtc;
                    if (UpdatedAtUtc.HasValue && UpdatedAtUtc.Value > latest)
                        latest = UpdatedAtUtc.Value;
                    if (CompletedAtUtc.HasValue && CompletedAtUtc.Value > latest)
                        latest = CompletedAtUtc.Value;
                    return latest;
                }
            }
        }

        public async Task<TodoViewModel> GetTodoDashboardData()
        {
            var users = await GetUsers();
            var userByUid = users
                .Where(u => !string.IsNullOrWhiteSpace(u.Uid))
                .GroupBy(u => u.Uid)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var userByEmail = users
                .Where(u => !string.IsNullOrWhiteSpace(u.Email))
                .GroupBy(u => u.Email.Trim())
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var detectedSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var records = new List<TodoTelemetryRecord>();

            void CollectSnapshot(QuerySnapshot? snapshot, string fallbackSource)
            {
                if (snapshot == null) return;
                foreach (var doc in snapshot.Documents)
                {
                    if (!doc.Exists || !seenPaths.Add(doc.Reference.Path))
                    {
                        continue;
                    }

                    var rec = MapTodoTelemetry(doc, userByUid, userByEmail, fallbackSource);
                    detectedSources.Add(rec.SourceCollection);
                    records.Add(rec);
                }
            }

            foreach (var colName in TodoCollectionNames)
            {
                try
                {
                    var groupSnapshot = await _firestore.CollectionGroup(colName).GetSnapshotAsync();
                    CollectSnapshot(groupSnapshot, colName);
                }
                catch
                {
                    try
                    {
                        var rootSnapshot = await _firestore.Collection(colName).GetSnapshotAsync();
                        CollectSnapshot(rootSnapshot, colName);
                    }
                    catch
                    {
                        // Collection does not exist or cannot be read; continue gracefully
                    }
                }
            }

            var recordsByUser = records
                .Where(r => !string.IsNullOrWhiteSpace(r.UserId))
                .GroupBy(r => r.UserId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            var nowUtc = DateTime.UtcNow;
            var userSummaries = new List<UserTodoSummaryViewModel>();

            foreach (var user in users)
            {
                recordsByUser.TryGetValue(user.Uid, out var userRecords);
                userRecords ??= new List<TodoTelemetryRecord>();

                userSummaries.Add(BuildUserTelemetrySummary(
                    user.Uid,
                    user.Name,
                    user.Email,
                    user.Department,
                    user.ProfileImageUrl,
                    user.Initials,
                    userRecords,
                    nowUtc));
            }

            foreach (var kvp in recordsByUser)
            {
                if (userByUid.ContainsKey(kvp.Key))
                {
                    continue;
                }

                var first = kvp.Value.First();
                userSummaries.Add(BuildUserTelemetrySummary(
                    kvp.Key,
                    first.UserName,
                    first.UserEmail,
                    first.UserDepartment,
                    first.UserProfileImageUrl,
                    first.UserInitials,
                    kvp.Value,
                    nowUtc));
            }

            userSummaries = userSummaries
                .OrderByDescending(u => u.HasUsedTodo)
                .ThenByDescending(u => u.ActiveDaysLast30Days)
                .ThenByDescending(u => u.LastActivityAt ?? DateTime.MinValue)
                .ThenBy(u => u.Name)
                .ToList();

            var activeUsers = userSummaries.Where(u => u.HasUsedTodo).ToList();
            int totalOnTime = activeUsers.Sum(u => u.OnTimeCompletedCount);
            int totalLate = activeUsers.Sum(u => u.LateCompletedCount);
            int totalOverdue = activeUsers.Sum(u => u.OverdueCount);
            int totalEvaluatedScheduled = totalOnTime + totalLate + totalOverdue;

            int overallAdherence = totalEvaluatedScheduled > 0
                ? (int)Math.Round(totalOnTime * 100.0 / totalEvaluatedScheduled)
                : (activeUsers.Sum(u => u.UpcomingOnTrackCount) > 0 ? 100 : 0);

            var availableDepartments = userSummaries
                .Select(u => u.Department?.Trim() ?? "")
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d)
                .ToList();

            var departmentInsights = userSummaries
                .Where(u => !string.IsNullOrWhiteSpace(u.Department))
                .GroupBy(u => u.Department.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var activeInDept = g.Where(u => u.HasUsedTodo).ToList();
                    int dOnTime = activeInDept.Sum(u => u.OnTimeCompletedCount);
                    int dEval = dOnTime + activeInDept.Sum(u => u.LateCompletedCount + u.OverdueCount);
                    int dAdh = dEval > 0
                        ? (int)Math.Round(dOnTime * 100.0 / dEval)
                        : (activeInDept.Sum(u => u.UpcomingOnTrackCount) > 0 ? 100 : 0);

                    return new DepartmentTodoInsight
                    {
                        Department = g.First().Department.Trim(),
                        TotalAccounts = g.Count(),
                        ActiveAccounts = activeInDept.Count,
                        RegularAccounts = activeInDept.Count(u => u.RegularityStatus == "Regular"),
                        AdherencePercent = dAdh
                    };
                })
                .OrderByDescending(d => d.ActiveAccounts)
                .ThenByDescending(d => d.AdherencePercent)
                .ToList();

            var topConsistentUsers = activeUsers
                .Where(u => u.TotalTasks >= 1)
                .OrderByDescending(u => u.ScheduleAdherencePercent ?? u.CompletionPercent)
                .ThenByDescending(u => u.CurrentStreakDays)
                .ThenByDescending(u => u.ActiveDaysLast30Days)
                .ThenByDescending(u => u.CompletedTasks)
                .Take(5)
                .ToList();

            return new TodoViewModel
            {
                TotalUsers = userSummaries.Count,
                ActiveTodoUsers = activeUsers.Count,
                RegularUsersCount = activeUsers.Count(u => u.RegularityStatus == "Regular"),
                OccasionalUsersCount = activeUsers.Count(u => u.RegularityStatus == "Occasional"),
                InactiveUsersCount = activeUsers.Count(u => u.RegularityStatus == "Inactive"),
                AtRiskUsersCount = activeUsers.Count(u => u.IsAtRisk),
                TopStreakDays = activeUsers.Count > 0 ? activeUsers.Max(u => u.CurrentStreakDays) : 0,
                ScheduleCompliantUsersCount = activeUsers.Count(u =>
                    u.ScheduleStatus is "Respects Schedule" or "On Track" or "Mostly On Time"),
                ScheduleNeedsAttentionUsersCount = activeUsers.Count(u => u.ScheduleStatus == "Needs Attention"),
                OverallScheduleAdherencePercent = overallAdherence,
                TotalTasksCount = activeUsers.Sum(u => u.TotalTasks),
                CompletedTasksCount = activeUsers.Sum(u => u.CompletedTasks),
                OverdueTasksCount = totalOverdue,
                AvailableDepartments = availableDepartments,
                DepartmentInsights = departmentInsights,
                TopConsistentUsers = topConsistentUsers,
                UserSummaries = userSummaries,
                DataSourceSummary = detectedSources.Count > 0
                    ? $"Privacy-Protected · {string.Join(", ", detectedSources.OrderBy(s => s))}"
                    : "Privacy-Protected · Usage & Schedule Telemetry Only"
            };
        }

        private static DateTime NormalizeDueDeadlineUtc(DateTime dueUtc)
        {
            if (dueUtc.Hour == 0 && dueUtc.Minute == 0 && dueUtc.Second == 0)
            {
                return dueUtc.Date.AddDays(1).AddSeconds(-1);
            }
            return dueUtc;
        }

        private static (int CurrentStreak, int LongestStreak) CalculateStreaks(
            HashSet<DateOnly> activityDays,
            DateOnly todayLocal)
        {
            if (activityDays.Count == 0)
            {
                return (0, 0);
            }

            var sorted = activityDays.OrderBy(d => d).ToList();
            int longest = 1;
            int run = 1;

            for (int i = 1; i < sorted.Count; i++)
            {
                if (sorted[i] == sorted[i - 1].AddDays(1))
                {
                    run++;
                    if (run > longest) longest = run;
                }
                else
                {
                    run = 1;
                }
            }

            int current = 0;
            var cursor = activityDays.Contains(todayLocal)
                ? todayLocal
                : (activityDays.Contains(todayLocal.AddDays(-1)) ? todayLocal.AddDays(-1) : default);

            if (cursor != default)
            {
                while (activityDays.Contains(cursor))
                {
                    current++;
                    cursor = cursor.AddDays(-1);
                }
            }

            return (current, longest);
        }

        private static UserTodoSummaryViewModel BuildUserTelemetrySummary(
            string uid,
            string name,
            string email,
            string department,
            string profileImageUrl,
            string initials,
            List<TodoTelemetryRecord> records,
            DateTime nowUtc)
        {
            var weeklyPoints = BuildDailyPerformancePoints(records, nowUtc, 7);
            var monthlyPoints = BuildDailyPerformancePoints(records, nowUtc, 30);

            if (records.Count == 0)
            {
                return new UserTodoSummaryViewModel
                {
                    Uid = uid,
                    Name = string.IsNullOrWhiteSpace(name) ? uid : name,
                    Email = email ?? "",
                    Department = department ?? "",
                    ProfileImageUrl = profileImageUrl ?? "",
                    Initials = string.IsNullOrWhiteSpace(initials) ? "?" : initials,
                    RegularityStatus = "Never Used",
                    ScheduleStatus = "No Schedule",
                    WeeklyPerformance = weeklyPoints,
                    MonthlyPerformance = monthlyPoints
                };
            }

            var activityDays = new HashSet<DateOnly>();
            var cutoff7d = nowUtc.AddDays(-7);
            var cutoff30d = nowUtc.AddDays(-30);
            var activeDays7d = new HashSet<DateOnly>();
            var activeDays30d = new HashSet<DateOnly>();

            void AddActivityTimestamp(DateTime? dtUtc)
            {
                if (!dtUtc.HasValue) return;
                var localDate = DateOnly.FromDateTime(dtUtc.Value.ToLocalTime());
                activityDays.Add(localDate);
                if (dtUtc.Value >= cutoff7d) activeDays7d.Add(localDate);
                if (dtUtc.Value >= cutoff30d) activeDays30d.Add(localDate);
            }

            int completed = 0;
            int pending = 0;
            int scheduled = 0;
            int unscheduled = 0;
            int onTimeCompleted = 0;
            int lateCompleted = 0;
            int overdue = 0;
            int upcomingOnTrack = 0;

            foreach (var r in records)
            {
                AddActivityTimestamp(r.CreatedAtUtc);
                AddActivityTimestamp(r.UpdatedAtUtc);
                AddActivityTimestamp(r.CompletedAtUtc);

                if (r.IsCompleted) completed++;
                else pending++;

                if (!r.DueDateUtc.HasValue)
                {
                    unscheduled++;
                    continue;
                }

                scheduled++;
                var deadlineUtc = NormalizeDueDeadlineUtc(r.DueDateUtc.Value);

                if (r.IsCompleted)
                {
                    var finishedAt = r.CompletedAtUtc ?? r.UpdatedAtUtc ?? r.CreatedAtUtc;
                    if (finishedAt <= deadlineUtc) onTimeCompleted++;
                    else lateCompleted++;
                }
                else
                {
                    if (deadlineUtc < nowUtc) overdue++;
                    else upcomingOnTrack++;
                }
            }

            var firstActivity = records.Min(r => r.CreatedAtUtc);
            var lastActivity = records.Max(r => r.LastActivityUtc);
            double daysSinceLast = (nowUtc - lastActivity).TotalDays;

            string regularityStatus;
            if (daysSinceLast > 30)
            {
                regularityStatus = "Inactive";
            }
            else if (activeDays30d.Count >= 3 && daysSinceLast <= 7)
            {
                regularityStatus = "Regular";
            }
            else if (activeDays30d.Count >= 5 && daysSinceLast <= 14)
            {
                regularityStatus = "Regular";
            }
            else
            {
                regularityStatus = "Occasional";
            }

            int evaluatedScheduled = onTimeCompleted + lateCompleted + overdue;
            int? adherencePercent = null;
            string scheduleStatus;

            if (scheduled == 0)
            {
                scheduleStatus = "No Schedule";
            }
            else if (evaluatedScheduled == 0)
            {
                adherencePercent = 100;
                scheduleStatus = "On Track";
            }
            else
            {
                adherencePercent = (int)Math.Round(onTimeCompleted * 100.0 / evaluatedScheduled);
                if (adherencePercent >= 80 && overdue == 0)
                {
                    scheduleStatus = "Respects Schedule";
                }
                else if (adherencePercent >= 60 && overdue <= 1)
                {
                    scheduleStatus = "Mostly On Time";
                }
                else
                {
                    scheduleStatus = "Needs Attention";
                }
            }

            var todayLocal = DateOnly.FromDateTime(nowUtc.ToLocalTime());
            var (currentStreak, longestStreak) = CalculateStreaks(activityDays, todayLocal);
            int daysSinceInt = Math.Max(0, (int)Math.Floor(daysSinceLast));

            bool isAtRisk = false;
            string riskReason = "";
            if (overdue >= 2 || scheduleStatus == "Needs Attention")
            {
                isAtRisk = true;
                riskReason = overdue > 0
                    ? $"{overdue} overdue task(s)"
                    : "Low schedule adherence";
            }
            else if (daysSinceInt >= 14)
            {
                isAtRisk = true;
                riskReason = $"Inactive {daysSinceInt}d";
            }

            return new UserTodoSummaryViewModel
            {
                Uid = uid,
                Name = string.IsNullOrWhiteSpace(name) ? uid : name,
                Email = email ?? "",
                Department = department ?? "",
                ProfileImageUrl = profileImageUrl ?? "",
                Initials = string.IsNullOrWhiteSpace(initials) ? "?" : initials,
                TotalTasks = records.Count,
                CompletedTasks = completed,
                PendingTasks = pending,
                ActiveDaysLast7Days = activeDays7d.Count,
                ActiveDaysLast30Days = activeDays30d.Count,
                TotalActiveDays = activityDays.Count,
                CurrentStreakDays = currentStreak,
                LongestStreakDays = longestStreak,
                DaysSinceLastActivity = daysSinceInt,
                FirstActivityAt = firstActivity,
                LastActivityAt = lastActivity,
                RegularityStatus = regularityStatus,
                IsAtRisk = isAtRisk,
                RiskReason = riskReason,
                ScheduledTasksCount = scheduled,
                UnscheduledTasksCount = unscheduled,
                OnTimeCompletedCount = onTimeCompleted,
                LateCompletedCount = lateCompleted,
                OverdueCount = overdue,
                UpcomingOnTrackCount = upcomingOnTrack,
                ScheduleAdherencePercent = adherencePercent,
                ScheduleStatus = scheduleStatus,
                WeeklyPerformance = weeklyPoints,
                MonthlyPerformance = monthlyPoints
            };
        }

        private static List<DailyPerformancePoint> BuildDailyPerformancePoints(
            List<TodoTelemetryRecord> records,
            DateTime nowUtc,
            int dayCount)
        {
            var todayLocal = nowUtc.ToLocalTime().Date;
            var points = new List<DailyPerformancePoint>(dayCount);

            for (int offset = -(dayCount - 1); offset <= 0; offset++)
            {
                var dayLocal = todayLocal.AddDays(offset);
                int dayOnTime = 0;
                int dayLateOrOverdue = 0;
                int dayTasks = 0;

                foreach (var r in records)
                {
                    bool hasDueThisDay = r.DueDateUtc.HasValue &&
                        r.DueDateUtc.Value.ToLocalTime().Date == dayLocal;
                    bool hadActivityThisDay =
                        r.CreatedAtUtc.ToLocalTime().Date == dayLocal ||
                        (r.UpdatedAtUtc.HasValue && r.UpdatedAtUtc.Value.ToLocalTime().Date == dayLocal) ||
                        (r.CompletedAtUtc.HasValue && r.CompletedAtUtc.Value.ToLocalTime().Date == dayLocal);

                    if (hasDueThisDay)
                    {
                        dayTasks++;
                        var deadlineUtc = NormalizeDueDeadlineUtc(r.DueDateUtc!.Value);
                        if (r.IsCompleted)
                        {
                            var finishedAt = r.CompletedAtUtc ?? r.UpdatedAtUtc ?? r.CreatedAtUtc;
                            if (finishedAt <= deadlineUtc) dayOnTime++;
                            else dayLateOrOverdue++;
                        }
                        else
                        {
                            if (deadlineUtc < nowUtc) dayLateOrOverdue++;
                            else dayOnTime++;
                        }
                    }
                    else if (hadActivityThisDay)
                    {
                        dayTasks++;
                        dayOnTime++;
                    }
                }

                int evalTotal = dayOnTime + dayLateOrOverdue;
                int score = evalTotal > 0
                    ? (int)Math.Round(dayOnTime * 100.0 / evalTotal)
                    : 0;

                points.Add(new DailyPerformancePoint
                {
                    DayLabel = dayCount <= 7
                        ? dayLocal.ToString("ddd", System.Globalization.CultureInfo.InvariantCulture)
                        : dayLocal.ToString("MM/dd", System.Globalization.CultureInfo.InvariantCulture),
                    FullDateLabel = dayLocal.ToString("MMM dd, yyyy", System.Globalization.CultureInfo.InvariantCulture),
                    ScorePercent = score,
                    TasksCount = dayTasks,
                    OnTimeCount = dayOnTime,
                    LateOrOverdueCount = dayLateOrOverdue
                });
            }

            return points;
        }

        private static TodoTelemetryRecord MapTodoTelemetry(
            DocumentSnapshot doc,
            Dictionary<string, UserViewModel> userByUid,
            Dictionary<string, UserViewModel> userByEmail,
            string fallbackSource)
        {
            var data = doc.ToDictionary();

            string rawStatus = GetStringField(data, "status", "Status");
            bool isCompleted = GetBoolField(data, "isCompleted", "completed", "isDone", "done", "is_completed", "is_done");
            if (!isCompleted && !string.IsNullOrWhiteSpace(rawStatus))
            {
                var normStatus = rawStatus.Trim().ToLowerInvariant();
                isCompleted = normStatus is "completed" or "done" or "finished" or "true";
            }

            string userId = GetStringField(data, "userId", "uid", "authorId", "ownerId", "userUid", "createdById", "user_id");
            var parentDoc = doc.Reference.Parent.Parent;
            if (string.IsNullOrWhiteSpace(userId) &&
                parentDoc != null &&
                parentDoc.Parent.Id.Equals("users", StringComparison.OrdinalIgnoreCase))
            {
                userId = parentDoc.Id;
            }

            string emailFromDoc = GetStringField(data, "userEmail", "email", "Email");
            string nameFromDoc = GetStringField(data, "userName", "authorName", "ownerName", "name");

            UserViewModel? matchedUser = null;
            if (!string.IsNullOrWhiteSpace(userId))
            {
                userByUid.TryGetValue(userId, out matchedUser);
            }
            if (matchedUser == null && !string.IsNullOrWhiteSpace(emailFromDoc))
            {
                userByEmail.TryGetValue(emailFromDoc.Trim(), out matchedUser);
                if (matchedUser != null && string.IsNullOrWhiteSpace(userId))
                {
                    userId = matchedUser.Uid;
                }
            }

            string? resolvedName = matchedUser?.Name;
            if (string.IsNullOrWhiteSpace(resolvedName))
            {
                resolvedName = !string.IsNullOrWhiteSpace(nameFromDoc)
                    ? nameFromDoc
                    : (!string.IsNullOrWhiteSpace(userId) ? $"User ({userId[..Math.Min(6, userId.Length)]})" : "Unknown User");
            }

            string? resolvedEmail = matchedUser?.Email;
            if (string.IsNullOrWhiteSpace(resolvedEmail))
            {
                resolvedEmail = emailFromDoc;
            }

            string initials = matchedUser?.Initials ??
                (string.IsNullOrWhiteSpace(resolvedName)
                    ? "?"
                    : resolvedName.Trim()[..Math.Min(2, resolvedName.Trim().Length)].ToUpperInvariant());

            DateTime createdAtUtc = ToUtc(GetDateField(data, "createdAt", "created_at", "timestamp", "createdDate")
                ?? doc.CreateTime?.ToDateTime()
                ?? DateTime.UtcNow);

            DateTime? updatedAtUtc = ToNullableUtc(GetDateField(data, "updatedAt", "updated_at")
                ?? doc.UpdateTime?.ToDateTime());

            DateTime? completedAtUtc = ToNullableUtc(GetDateField(data, "completedAt", "completed_at", "finishedAt"));
            DateTime? dueDateUtc = ToNullableUtc(GetDateField(
                data,
                "dueDate",
                "due_date",
                "deadline",
                "targetDate",
                "scheduledAt",
                "scheduleDate",
                "remindAt",
                "date"));

            string sourceCol = parentDoc != null && parentDoc.Parent.Id.Equals("users", StringComparison.OrdinalIgnoreCase)
                ? $"users/{{uid}}/{doc.Reference.Parent.Id}"
                : doc.Reference.Parent.Id;

            return new TodoTelemetryRecord
            {
                UserId = userId,
                UserName = resolvedName,
                UserEmail = resolvedEmail ?? "",
                UserDepartment = matchedUser?.Department ?? "",
                UserProfileImageUrl = matchedUser?.ProfileImageUrl ?? "",
                UserInitials = initials,
                SourceCollection = string.IsNullOrWhiteSpace(sourceCol) ? fallbackSource : sourceCol,
                IsCompleted = isCompleted,
                DueDateUtc = dueDateUtc,
                CreatedAtUtc = createdAtUtc,
                UpdatedAtUtc = updatedAtUtc,
                CompletedAtUtc = completedAtUtc
            };
        }

        private static DateTime ToUtc(DateTime dt) =>
            dt.Kind == DateTimeKind.Utc
                ? dt
                : (dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : dt.ToUniversalTime());

        private static DateTime? ToNullableUtc(DateTime? dt) =>
            dt.HasValue ? ToUtc(dt.Value) : null;

        private static string GetStringField(Dictionary<string, object> data, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (data.TryGetValue(key, out var val) && val != null)
                {
                    var text = val.ToString()?.Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        return text;
                    }
                }
            }
            return "";
        }

        private static bool GetBoolField(Dictionary<string, object> data, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (!data.TryGetValue(key, out var val) || val == null)
                {
                    continue;
                }

                if (val is bool b) return b;
                if (val is long l) return l != 0;
                if (bool.TryParse(val.ToString(), out var parsed)) return parsed;
            }
            return false;
        }

        private static DateTime? GetDateField(Dictionary<string, object> data, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (!data.TryGetValue(key, out var val) || val == null)
                {
                    continue;
                }

                if (val is Timestamp ts) return ts.ToDateTime();
                if (val is DateTime dt) return dt;
                if (val is long ms)
                {
                    return ms > 10_000_000_000L
                        ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime
                        : DateTimeOffset.FromUnixTimeSeconds(ms).UtcDateTime;
                }
                if (DateTime.TryParse(val.ToString(), out var parsed)) return parsed;
            }
            return null;
        }
    }
}