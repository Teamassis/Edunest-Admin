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
        // USERS  (NEW)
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
        // FAQ  (NEW)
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
        // SUBJECT / LIBRARY
        // =========================================================

        public async Task<List<LibraryViewModel>> GetLibraries()
        {
            var result =
                new List<LibraryViewModel>();


            CollectionReference collection =
                _firestore.Collection("library");


            QuerySnapshot snapshot =
                await collection.GetSnapshotAsync();


            foreach (DocumentSnapshot document
                     in snapshot.Documents)
            {
                if (!document.Exists)
                {
                    continue;
                }


                var data =
                    document.ToDictionary();


                var library =
                    new LibraryViewModel
                    {
                        Id = document.Id,

                        Category =
                            data.TryGetValue(
                                "Category",
                                out var categoryObj)
                                ? categoryObj?.ToString() ?? ""
                                : "",

                        Image =
                            data.TryGetValue(
                                "Image",
                                out var imageObj)
                                ? imageObj?.ToString() ?? ""
                                : ""
                    };


                result.Add(library);
            }


            return result;
        }


        public async Task<LibraryViewModel?> GetLibrary(
            string id)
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


            var data =
                snapshot.ToDictionary();


            return new LibraryViewModel
            {
                Id = snapshot.Id,

                Category =
                    data.TryGetValue(
                        "Category",
                        out var categoryObj)
                        ? categoryObj?.ToString() ?? ""
                        : "",

                Image =
                    data.TryGetValue(
                        "Image",
                        out var imageObj)
                        ? imageObj?.ToString() ?? ""
                        : ""
            };
        }


        public async Task<string> CreateLibrary(
            LibraryViewModel model)
        {
            CollectionReference collection =
                _firestore.Collection("library");


            DocumentReference document =
                await collection.AddAsync(
                    new Dictionary<string, object>
                    {
                        {
                            "Category",
                            model.Category
                        },
                        {
                            "Image",
                            model.Image ?? ""
                        },
                        {
                            "createdAt",
                            Timestamp.GetCurrentTimestamp()
                        },
                        {
                            "updatedAt",
                            Timestamp.GetCurrentTimestamp()
                        }
                    });


            return document.Id;
        }


        public async Task UpdateLibrary(
            LibraryViewModel model)
        {
            DocumentReference document =
                _firestore
                    .Collection("library")
                    .Document(model.Id);


            await document.SetAsync(
                new Dictionary<string, object>
                {
                    {
                        "Category",
                        model.Category
                    },
                    {
                        "Image",
                        model.Image ?? ""
                    },
                    {
                        "updatedAt",
                        Timestamp.GetCurrentTimestamp()
                    }
                },
                SetOptions.MergeAll);
        }


        public async Task DeleteLibrary(
            string id)
        {
            DocumentReference document =
                _firestore
                    .Collection("library")
                    .Document(id);


            await document.DeleteAsync();
        }


        // =========================================================
        // LESSONS
        // =========================================================

        public async Task<List<LessonViewModel>> GetLessons(
            string subjectId)
        {
            var result =
                new List<LessonViewModel>();


            CollectionReference lessons =
                _firestore
                    .Collection("library")
                    .Document(subjectId)
                    .Collection("Lessons");


            QuerySnapshot snapshot =
                await lessons.GetSnapshotAsync();


            foreach (DocumentSnapshot document
                     in snapshot.Documents)
            {
                if (!document.Exists)
                {
                    continue;
                }


                var data =
                    document.ToDictionary();


                var lesson =
                    new LessonViewModel
                    {
                        Id = document.Id,

                        // ------------------------------------------
                        // TITLE (existing field)
                        //
                        // Old documents saved before this field
                        // existed simply won't have "Title" in
                        // Firestore, so this falls back to "".
                        // ------------------------------------------
                        Title =
                            data.TryGetValue(
                                "Title",
                                out var titleObj)
                                ? titleObj?.ToString() ?? ""
                                : "",

                        Generation =
                            data.TryGetValue(
                                "Generation",
                                out var generationObj)
                                ? generationObj?.ToString() ?? ""
                                : "",

                        Type =
                            data.TryGetValue(
                                "Type",
                                out var typeObj)
                                ? typeObj?.ToString() ?? ""
                                : "",

                        LessonType =
                            data.TryGetValue(
                                "LessonType",
                                out var lessonTypeObj)
                                ? lessonTypeObj?.ToString() ?? "Image"
                                : "Image",

                        // ------------------------------------------
                        // NEW: Author (optional, may not exist on
                        // documents created before this update).
                        // ------------------------------------------
                        Author =
                            data.TryGetValue(
                                "Author",
                                out var authorObj)
                                ? authorObj?.ToString()
                                : null,

                        // ------------------------------------------
                        // NEW: FileSizeBytes (optional; only set for
                        // documents uploaded after this update).
                        // Firestore returns numeric fields as long.
                        // ------------------------------------------
                        FileSizeBytes =
                            data.TryGetValue(
                                "FileSizeBytes",
                                out var sizeObj) &&
                            sizeObj is long sizeLong
                                ? sizeLong
                                : null,

                        // ------------------------------------------
                        // NEW: CreatedAt, read back from the
                        // "createdAt" Firestore Timestamp that was
                        // already being saved on create.
                        // ------------------------------------------
                        CreatedAt =
                            data.TryGetValue(
                                "createdAt",
                                out var createdAtObj) &&
                            createdAtObj is Timestamp createdAtTs
                                ? createdAtTs.ToDateTime()
                                : null
                    };


                string detail =
                    data.TryGetValue(
                        "Detail",
                        out var detailObj)
                        ? detailObj?.ToString() ?? ""
                        : "";


                if (lesson.LessonType == "Text")
                {
                    lesson.DetailText = detail;
                }
                else
                {
                    lesson.ExistingDetailUrl = detail;
                }


                // All images of an Image lesson.
                if (data.TryGetValue("ImageUrls", out var imagesObj) &&
                    imagesObj is IEnumerable<object> images)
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


        // Non-image lessons get an empty list, which clears old images.
        private static List<string> GetImageUrlsToSave(
            LessonViewModel model)
        {
            return model.LessonType == "Image"
                ? model.ExistingImageUrls
                : new List<string>();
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


            var data = new Dictionary<string, object>
            {
                {
                    "Title",
                    model.Title ?? ""
                },

                {
                    "Generation",
                    model.Generation
                },

                {
                    "Type",
                    model.Type
                },

                {
                    "LessonType",
                    model.LessonType
                },

                {
                    "Detail",
                    model.DetailText
                        ?? model.ExistingDetailUrl
                        ?? ""
                },

                {
                    "createdAt",
                    Timestamp.GetCurrentTimestamp()
                },

                {
                    "updatedAt",
                    Timestamp.GetCurrentTimestamp()
                }
            };

            // Save every image, not only the first one in "Detail".
            data["ImageUrls"] = GetImageUrlsToSave(model);

            // NEW: only write these when actually provided, so we
            // don't clutter Firestore with empty fields.
            if (!string.IsNullOrWhiteSpace(model.Author))
            {
                data["Author"] = model.Author;
            }

            if (model.FileSizeBytes.HasValue)
            {
                data["FileSizeBytes"] = model.FileSizeBytes.Value;
            }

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


            var data = new Dictionary<string, object>
            {
                {
                    "Title",
                    model.Title ?? ""
                },

                {
                    "Generation",
                    model.Generation
                },

                {
                    "Type",
                    model.Type
                },

                {
                    "LessonType",
                    model.LessonType
                },

                {
                    "Detail",
                    model.DetailText
                        ?? model.ExistingDetailUrl
                        ?? ""
                },

                {
                    "updatedAt",
                    Timestamp.GetCurrentTimestamp()
                }
            };

            // Save every image, not only the first one in "Detail".
            data["ImageUrls"] = GetImageUrlsToSave(model);

            // NEW
            if (!string.IsNullOrWhiteSpace(model.Author))
            {
                data["Author"] = model.Author;
            }

            if (model.FileSizeBytes.HasValue)
            {
                data["FileSizeBytes"] = model.FileSizeBytes.Value;
            }

            await document.SetAsync(data, SetOptions.MergeAll);
        }


        // =========================================================
        // RENAME LESSON FIELD  (Generation / Type)
        // Fixes typos across all lessons in one subject, e.g.
        // "Slided" -> "Slide".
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

            WriteBatch batch = _firestore.StartBatch();

            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                batch.Update(
                    document.Reference,
                    new Dictionary<string, object>
                    {
                        { fieldName, newValue },
                        { "updatedAt", Timestamp.GetCurrentTimestamp() }
                    });
            }

            await batch.CommitAsync();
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
    }
}