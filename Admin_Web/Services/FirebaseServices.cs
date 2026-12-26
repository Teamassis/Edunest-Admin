using EduNestAdmin.Models;
using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;

namespace EduNestAdmin.Services
{
    public class FirebaseService
    {
        private readonly FirestoreDb _firestore;
        private readonly FirebaseApp _firebaseApp;
        private readonly FirebaseAuth _firebaseAuth;
        private readonly string _projectId;
        private readonly bool _cloudinaryConfigured;
        private readonly bool _webApiKeyConfigured;

        // =========================================================
        // CONSTRUCTOR
        // =========================================================

        public FirebaseService(IConfiguration configuration)
        {
            var projectId = configuration["Firebase:ProjectId"];
            var credentialPath = configuration["Firebase:CredentialFilePath"];

            if (string.IsNullOrWhiteSpace(projectId))
                throw new InvalidOperationException("Firebase ProjectId is missing from appsettings.json.");

            if (string.IsNullOrWhiteSpace(credentialPath))
                throw new InvalidOperationException("Firebase CredentialFilePath is missing from appsettings.json.");

            var fullCredentialPath = Path.IsPathRooted(credentialPath)
                ? credentialPath
                : Path.Combine(Directory.GetCurrentDirectory(), credentialPath);

            if (!File.Exists(fullCredentialPath))
                throw new FileNotFoundException("Firebase credential file was not found.", fullCredentialPath);

            _projectId = projectId;
            _webApiKeyConfigured = !string.IsNullOrWhiteSpace(configuration["Firebase:WebApiKey"]);
            _cloudinaryConfigured =
                !string.IsNullOrWhiteSpace(configuration["Cloudinary:CloudName"]) &&
                !string.IsNullOrWhiteSpace(configuration["Cloudinary:ApiKey"]) &&
                !string.IsNullOrWhiteSpace(configuration["Cloudinary:ApiSecret"]);

            var credential = GoogleCredential.FromFile(fullCredentialPath);

            // Guard against duplicate FirebaseApp creation in the same process.
            _firebaseApp = FirebaseApp.DefaultInstance ?? FirebaseApp.Create(new AppOptions
            {
                Credential = credential,
                ProjectId = projectId
            });

            _firebaseAuth = FirebaseAuth.GetAuth(_firebaseApp);

            _firestore = new FirestoreDbBuilder
            {
                ProjectId = projectId,
                Credential = credential
            }.Build();
        }

        public FirestoreDb Firestore => _firestore;
        public FirebaseAuth Auth => _firebaseAuth;
        public string ProjectId => _projectId;
        public bool IsWebApiKeyConfigured => _webApiKeyConfigured;
        public bool IsCloudinaryConfigured => _cloudinaryConfigured;

        // =========================================================
        // HELPERS
        // =========================================================

        private static string GetString(Dictionary<string, object> data, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (data.TryGetValue(key, out var val) && val != null)
                {
                    var str = val.ToString()?.Trim();
                    if (!string.IsNullOrEmpty(str)) return str;
                }
            }
            return "";
        }

        private static DateTime? GetDateTime(Dictionary<string, object> data, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (!data.TryGetValue(key, out var val) || val == null) continue;
                if (val is Timestamp ts) return ts.ToDateTime();
                if (val is DateTime dt) return dt;
                if (val is string s && DateTime.TryParse(s, out var parsed)) return parsed;
            }
            return null;
        }

        private static bool GetBool(Dictionary<string, object> data, string key, bool fallback = false)
        {
            if (data.TryGetValue(key, out var val) && val is bool b) return b;
            return fallback;
        }

        private static int GetInt(Dictionary<string, object> data, string key, int fallback = 0)
        {
            if (!data.TryGetValue(key, out var val) || val == null) return fallback;
            return val switch
            {
                long l => (int)l,
                int i => i,
                double d => (int)d,
                _ => int.TryParse(val.ToString(), out var p) ? p : fallback
            };
        }

        private static List<string> GetStringList(Dictionary<string, object> data, string key)
        {
            if (data.TryGetValue(key, out var val) && val is IEnumerable<object> items)
            {
                return items
                    .Select(x => x?.ToString() ?? "")
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
            }
            return new List<string>();
        }

        public async Task<bool> CheckFirestoreHealthAsync()
        {
            try
            {
                await _firestore.Collection("library").Limit(1).GetSnapshotAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }

        // =========================================================
        // DASHBOARD COUNTS
        // =========================================================

        public async Task<int> GetUserCount()
        {
            var snapshot = await _firestore.Collection("users").GetSnapshotAsync();
            return snapshot.Count;
        }

        public async Task<int> GetPostCount()
        {
            var snapshot = await _firestore.Collection("posts").GetSnapshotAsync();
            return snapshot.Count;
        }

        public async Task<int> GetLibraryCount()
        {
            var snapshot = await _firestore.Collection("library").GetSnapshotAsync();
            return snapshot.Count;
        }

        // =========================================================
        // USERS
        // =========================================================

        private static UserViewModel MapUser(DocumentSnapshot document)
        {
            var data = document.ToDictionary();

            int followersCount = 0;
            if (data.TryGetValue("followers", out var followersObj) &&
                followersObj is System.Collections.ICollection followersList)
            {
                followersCount = followersList.Count;
            }

            int followingCount = 0;
            if (data.TryGetValue("following", out var followingObj) &&
                followingObj is System.Collections.ICollection followingList)
            {
                followingCount = followingList.Count;
            }

            var role = GetString(data, "role");
            var accountStatus = GetString(data, "accountStatus");

            return new UserViewModel
            {
                Uid = GetString(data, "uid") is { Length: > 0 } u ? u : document.Id,
                Name = GetString(data, "name"),
                Email = GetString(data, "email"),
                PhotoUrl = GetString(data, "profileImageUrl", "photoUrl"),
                Major = GetString(data, "major", "department"),
                University = GetString(data, "university"),
                Year = GetString(data, "years", "year"),
                Semester = GetString(data, "semester"),
                PhoneNumber = GetString(data, "phoneNumber", "phone"),
                Bio = GetString(data, "bio"),
                Role = string.IsNullOrEmpty(role) ? AdminRoles.User : role,
                AccountStatus = string.IsNullOrEmpty(accountStatus) ? "active" : accountStatus,
                IsSuspended = GetBool(data, "isSuspended"),
                SuspensionReason = GetString(data, "suspensionReason") is { Length: > 0 } r ? r : null,
                SuspendedAt = GetDateTime(data, "suspendedAt"),
                SuspendedUntil = GetDateTime(data, "suspendedUntil"),
                CreatedAt = GetDateTime(data, "createdAt"),
                FollowersCount = followersCount,
                FollowingCount = followingCount
            };
        }

        public async Task<List<UserViewModel>> GetUsers()
        {
            QuerySnapshot snapshot = await _firestore.Collection("users").GetSnapshotAsync();

            return snapshot.Documents
                .Where(d => d.Exists)
                .Select(MapUser)
                .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public async Task<UserViewModel?> GetUser(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return null;

            DocumentSnapshot snapshot = await _firestore.Collection("users").Document(uid).GetSnapshotAsync();
            if (!snapshot.Exists) return null;

            return MapUser(snapshot);
        }

        public async Task<List<UserViewModel>> SearchUsers(string keyword)
        {
            var users = await GetUsers();
            if (string.IsNullOrWhiteSpace(keyword)) return users;

            keyword = keyword.Trim().ToLowerInvariant();
            return users
                .Where(u =>
                    u.Name.ToLowerInvariant().Contains(keyword) ||
                    u.Email.ToLowerInvariant().Contains(keyword) ||
                    u.Major.ToLowerInvariant().Contains(keyword))
                .ToList();
        }

        public async Task UpdateUser(UserViewModel model)
        {
            DocumentReference document = _firestore.Collection("users").Document(model.Uid);
            await document.SetAsync(
                new Dictionary<string, object>
                {
                    { "name", model.Name ?? "" },
                    { "email", model.Email ?? "" }
                },
                SetOptions.MergeAll);
        }

        public async Task SetUserSuspensionAsync(string uid, bool suspend, string? reason = null, DateTime? suspendedUntil = null)
        {
            var doc = _firestore.Collection("users").Document(uid);

            if (suspend)
            {
                var updates = new Dictionary<string, object>
                {
                    { "isSuspended", true },
                    { "accountStatus", "suspended" },
                    { "suspensionReason", string.IsNullOrWhiteSpace(reason) ? "Violation of EduNest community guidelines." : reason.Trim() },
                    { "suspendedAt", Timestamp.GetCurrentTimestamp() }
                };

                if (suspendedUntil.HasValue)
                {
                    updates["suspendedUntil"] = Timestamp.FromDateTime(DateTime.SpecifyKind(suspendedUntil.Value, DateTimeKind.Utc));
                }
                else
                {
                    updates["suspendedUntil"] = FieldValue.Delete;
                }

                await doc.UpdateAsync(updates);
            }
            else
            {
                await doc.UpdateAsync(new Dictionary<string, object>
                {
                    { "isSuspended", false },
                    { "accountStatus", "active" },
                    { "suspensionReason", FieldValue.Delete },
                    { "suspendedAt", FieldValue.Delete },
                    { "suspendedUntil", FieldValue.Delete }
                });
            }
        }

        public async Task DeleteUser(string uid)
        {
            await _firestore.Collection("users").Document(uid).DeleteAsync();
        }

        // =========================================================
        // POSTS & COMMENTS MODERATION
        // =========================================================

        private static PostCommentViewModel MapComment(Dictionary<string, object> map)
        {
            var replies = new List<PostCommentViewModel>();
            if (map.TryGetValue("replies", out var rawReplies) && rawReplies is IEnumerable<object> replyItems)
            {
                foreach (var item in replyItems)
                {
                    if (item is Dictionary<string, object> replyMap)
                    {
                        replies.Add(MapComment(replyMap));
                    }
                }
            }

            var reactionsCount = 0;
            if (map.TryGetValue("reactions", out var rawReactions) && rawReactions is System.Collections.ICollection col)
            {
                reactionsCount = col.Count;
            }

            return new PostCommentViewModel
            {
                Id = GetString(map, "id"),
                PostId = GetString(map, "postId"),
                UserId = GetString(map, "userId"),
                UserName = GetString(map, "userName") is { Length: > 0 } n ? n : "Student",
                UserImageUrl = GetString(map, "userimgurl") is { Length: > 0 } ui ? ui : null,
                ImageUrl = GetString(map, "imgurl") is { Length: > 0 } img ? img : null,
                Text = GetString(map, "text"),
                Timestamp = GetDateTime(map, "timestamp"),
                ReactionsCount = reactionsCount,
                Replies = replies
            };
        }

        private static int CountCommentsRecursive(IEnumerable<PostCommentViewModel> comments)
        {
            var total = 0;
            foreach (var c in comments)
            {
                total += 1 + CountCommentsRecursive(c.Replies);
            }
            return total;
        }

        public async Task<List<PostModerationViewModel>> GetPostsAsync(
            Dictionary<string, UserViewModel>? userLookup = null,
            Dictionary<string, int>? reportCounts = null)
        {
            var snapshot = await _firestore.Collection("posts").GetSnapshotAsync();
            var results = new List<PostModerationViewModel>();

            foreach (var doc in snapshot.Documents)
            {
                if (!doc.Exists) continue;
                results.Add(MapPost(doc, userLookup, reportCounts));
            }

            return results
                .OrderByDescending(p => p.Timestamp ?? DateTime.MinValue)
                .ToList();
        }

        public async Task<PostModerationViewModel?> GetPostAsync(string postId)
        {
            if (string.IsNullOrWhiteSpace(postId)) return null;

            var doc = await _firestore.Collection("posts").Document(postId).GetSnapshotAsync();
            if (!doc.Exists) return null;

            var userId = doc.TryGetValue("userId", out string uid) ? uid : "";
            var userLookup = new Dictionary<string, UserViewModel>();
            if (!string.IsNullOrEmpty(userId))
            {
                var author = await GetUser(userId);
                if (author != null) userLookup[userId] = author;
            }

            var reportSnap = await _firestore.Collection("reports")
                .WhereEqualTo("targetType", "post")
                .WhereEqualTo("targetId", postId)
                .GetSnapshotAsync();

            var reportCounts = new Dictionary<string, int> { [postId] = reportSnap.Count };
            return MapPost(doc, userLookup, reportCounts);
        }

        private static PostModerationViewModel MapPost(
            DocumentSnapshot doc,
            Dictionary<string, UserViewModel>? userLookup,
            Dictionary<string, int>? reportCounts)
        {
            var data = doc.ToDictionary();
            var id = GetString(data, "id") is { Length: > 0 } pid ? pid : doc.Id;
            var userId = GetString(data, "userId", "authorId");

            var imageUrls = GetStringList(data, "imageUrls");
            if (imageUrls.Count == 0)
            {
                var singleImg = GetString(data, "imageUrl");
                if (!string.IsNullOrWhiteSpace(singleImg)) imageUrls.Add(singleImg);
            }

            var videoUrl = GetString(data, "videoUrl") is { Length: > 0 } v ? v : null;
            var videoThumb = GetString(data, "videoThumbnailUrl") is { Length: > 0 } vt ? vt : null;
            var mediaType = GetString(data, "mediaType");
            if (string.IsNullOrEmpty(mediaType))
            {
                mediaType = videoUrl != null ? "video" : (imageUrls.Count > 0 ? "image" : "text");
            }

            var comments = new List<PostCommentViewModel>();
            if (data.TryGetValue("comments", out var rawComments) && rawComments is IEnumerable<object> commentItems)
            {
                foreach (var item in commentItems)
                {
                    if (item is Dictionary<string, object> cm)
                    {
                        comments.Add(MapComment(cm));
                    }
                }
            }

            var likesCount = 0;
            if (data.TryGetValue("likes", out var likesObj) && likesObj is System.Collections.ICollection likesCol)
            {
                likesCount = likesCol.Count;
            }

            var authorName = GetString(data, "name", "userName");
            var authorEmail = "";
            var authorPhoto = "";
            if (userLookup != null && userLookup.TryGetValue(userId, out var user))
            {
                if (string.IsNullOrEmpty(authorName)) authorName = user.Name;
                authorEmail = user.Email;
                authorPhoto = user.PhotoUrl;
            }

            return new PostModerationViewModel
            {
                Id = doc.Id,
                UserId = userId,
                AuthorName = string.IsNullOrEmpty(authorName) ? "Unknown Student" : authorName,
                AuthorEmail = authorEmail,
                AuthorPhotoUrl = authorPhoto,
                Text = GetString(data, "text"),
                ImageUrls = imageUrls,
                VideoUrl = videoUrl,
                VideoThumbnailUrl = videoThumb,
                MediaType = mediaType.ToLowerInvariant(),
                Privacy = GetString(data, "privacy") is { Length: > 0 } priv ? priv : "public",
                Timestamp = GetDateTime(data, "timestamp", "createdAt"),
                LikesCount = likesCount,
                CommentsCount = CountCommentsRecursive(comments),
                ShareCount = GetInt(data, "shareCount"),
                ReportCount = reportCounts != null && (reportCounts.TryGetValue(doc.Id, out var rc) || reportCounts.TryGetValue(id, out rc)) ? rc : 0,
                IsDeleted = GetBool(data, "isDeleted"),
                DeletedAt = GetDateTime(data, "deletedAt"),
                DeletedBy = GetString(data, "deletedBy") is { Length: > 0 } db ? db : null,
                Comments = comments
            };
        }

        public async Task SoftDeletePostAsync(string postId, string adminUid)
        {
            await _firestore.Collection("posts").Document(postId).UpdateAsync(new Dictionary<string, object>
            {
                { "isDeleted", true },
                { "deletedAt", Timestamp.GetCurrentTimestamp() },
                { "deletedBy", adminUid }
            });
        }

        public async Task RestorePostAsync(string postId)
        {
            await _firestore.Collection("posts").Document(postId).UpdateAsync(new Dictionary<string, object>
            {
                { "isDeleted", false },
                { "deletedAt", FieldValue.Delete },
                { "deletedBy", FieldValue.Delete }
            });
        }

        public async Task DeletePostPermanentlyAsync(string postId)
        {
            await _firestore.Collection("posts").Document(postId).DeleteAsync();
        }

        public async Task<bool> DeleteCommentFromPostAsync(string postId, string commentId)
        {
            var docRef = _firestore.Collection("posts").Document(postId);
            var snapshot = await docRef.GetSnapshotAsync();
            if (!snapshot.Exists) return false;

            var data = snapshot.ToDictionary();
            if (!data.TryGetValue("comments", out var rawComments) || rawComments is not IEnumerable<object> commentItems)
                return false;

            bool removed = false;
            var updatedComments = RemoveCommentRecursive(commentItems, commentId, ref removed);
            if (!removed) return false;

            await docRef.UpdateAsync("comments", updatedComments);
            return true;
        }

        private static List<object> RemoveCommentRecursive(IEnumerable<object> items, string targetId, ref bool removed)
        {
            var result = new List<object>();
            foreach (var item in items)
            {
                if (item is not Dictionary<string, object> map)
                {
                    result.Add(item);
                    continue;
                }

                var id = GetString(map, "id");
                if (string.Equals(id, targetId, StringComparison.Ordinal))
                {
                    removed = true;
                    continue;
                }

                if (map.TryGetValue("replies", out var rawReplies) && rawReplies is IEnumerable<object> replyItems)
                {
                    map["replies"] = RemoveCommentRecursive(replyItems, targetId, ref removed);
                }

                result.Add(map);
            }
            return result;
        }

        // =========================================================
        // REPORTS SUMMARY
        // =========================================================

        public async Task<List<ReportModel>> GetAllReportsAsync()
        {
            QuerySnapshot snapshot = await _firestore
                .Collection("reports")
                .OrderByDescending("createdAt")
                .GetSnapshotAsync();

            return snapshot.Documents
                .Where(d => d.Exists)
                .Select(d => d.ConvertTo<ReportModel>())
                .ToList();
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
            QuerySnapshot snapshot = await _firestore.Collection("faqs").GetSnapshotAsync();
            var result = new List<FaqItem>();

            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                if (!document.Exists) continue;
                var data = document.ToDictionary();

                result.Add(new FaqItem
                {
                    Id = document.Id,
                    question = GetFaqText(data, "question", "Question"),
                    answer = GetFaqText(data, "answer", "Answer"),
                    CreatedAt = data.TryGetValue("createdAt", out var cObj) && cObj is Timestamp ts
                        ? ts.ToDateTime()
                        : DateTime.MinValue
                });
            }

            return result.OrderBy(f => f.CreatedAt).ToList();
        }

        public async Task<string> CreateFaq(FaqItem model)
        {
            DocumentReference document = await _firestore.Collection("faqs").AddAsync(new Dictionary<string, object>
            {
                { "question", model.question.Trim() },
                { "answer", model.answer.Trim() },
                { "createdAt", Timestamp.GetCurrentTimestamp() }
            });
            return document.Id;
        }

        public async Task UpdateFaq(string id, string question, string answer)
        {
            await _firestore.Collection("faqs").Document(id).SetAsync(new Dictionary<string, object>
            {
                { "question", question.Trim() },
                { "answer", answer.Trim() },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            }, SetOptions.MergeAll);
        }

        public async Task DeleteFaq(string id)
        {
            await _firestore.Collection("faqs").Document(id).DeleteAsync();
        }

        // =========================================================
        // NOTIFICATIONS (matches Flutter Notification.toMap schema)
        // =========================================================

        public async Task SendNotificationAsync(
            string receiverId,
            string senderId,
            string type,
            string title,
            string message,
            string? postId = null,
            string? commentId = null)
        {
            var docRef = _firestore.Collection("notifications").Document();
            await docRef.SetAsync(new Dictionary<string, object?>
            {
                { "id", docRef.Id },
                { "receiverId", receiverId },
                { "senderId", senderId },
                { "type", type },
                { "title", title.Trim() },
                { "message", message.Trim() },
                { "postId", postId },
                { "commentId", commentId },
                { "isRead", false },
                { "senderProfileImageurl", null },
                { "createdAt", Timestamp.GetCurrentTimestamp() }
            });
        }

        public async Task<int> SendBulkNotificationsAsync(
            IEnumerable<string> receiverIds,
            string senderId,
            string type,
            string title,
            string message)
        {
            var distinctIds = receiverIds
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            if (distinctIds.Count == 0) return 0;

            var now = Timestamp.GetCurrentTimestamp();
            const int batchLimit = 400;

            for (int i = 0; i < distinctIds.Count; i += batchLimit)
            {
                var batch = _firestore.StartBatch();
                var chunk = distinctIds.Skip(i).Take(batchLimit);
                foreach (var receiverId in chunk)
                {
                    var docRef = _firestore.Collection("notifications").Document();
                    batch.Set(docRef, new Dictionary<string, object?>
                    {
                        { "id", docRef.Id },
                        { "receiverId", receiverId },
                        { "senderId", senderId },
                        { "type", type },
                        { "title", title.Trim() },
                        { "message", message.Trim() },
                        { "postId", null },
                        { "commentId", null },
                        { "isRead", false },
                        { "senderProfileImageurl", null },
                        { "createdAt", now }
                    });
                }
                await batch.CommitAsync();
            }

            return distinctIds.Count;
        }

        public async Task<(List<NotificationHistoryGroup> Groups, int TotalSent)> GetAnnouncementHistoryAsync()
        {
            var snapshot = await _firestore.Collection("notifications").GetSnapshotAsync();
            var adminTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "announcement", "admin_announcement", "reminder", "warning", "info", "support_reply"
            };

            var relevant = snapshot.Documents
                .Where(d => d.Exists)
                .Select(d => d.ToDictionary())
                .Where(d => adminTypes.Contains(GetString(d, "type")))
                .Select(d => new
                {
                    Title = GetString(d, "title"),
                    Message = GetString(d, "message"),
                    Type = GetString(d, "type"),
                    SenderId = GetString(d, "senderId"),
                    IsRead = GetBool(d, "isRead"),
                    CreatedAt = GetDateTime(d, "createdAt")
                })
                .ToList();

            var groups = relevant
                .GroupBy(n => new
                {
                    n.Title,
                    n.Message,
                    n.Type,
                    n.SenderId,
                    MinuteBucket = n.CreatedAt.HasValue
                        ? n.CreatedAt.Value.ToString("yyyyMMddHHmm")
                        : "unknown"
                })
                .Select(g => new NotificationHistoryGroup
                {
                    Title = g.Key.Title,
                    Message = g.Key.Message,
                    Type = g.Key.Type,
                    SenderId = g.Key.SenderId,
                    RecipientCount = g.Count(),
                    ReadCount = g.Count(x => x.IsRead),
                    SentAt = g.Max(x => x.CreatedAt)
                })
                .OrderByDescending(g => g.SentAt ?? DateTime.MinValue)
                .Take(30)
                .ToList();

            return (groups, relevant.Count);
        }

        // =========================================================
        // USER SUPPORT TICKETS (Firestore: supportTickets + messages)
        // =========================================================

        public async Task<List<SupportTicketViewModel>> GetSupportTicketsAsync()
        {
            var snapshot = await _firestore.Collection("supportTickets").GetSnapshotAsync();
            var tickets = new List<SupportTicketViewModel>();

            foreach (var doc in snapshot.Documents)
            {
                if (!doc.Exists) continue;
                tickets.Add(MapSupportTicket(doc));
            }

            return tickets
                .OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt ?? DateTime.MinValue)
                .ToList();
        }

        public async Task<SupportTicketViewModel?> GetSupportTicketAsync(string ticketId)
        {
            if (string.IsNullOrWhiteSpace(ticketId)) return null;

            var docRef = _firestore.Collection("supportTickets").Document(ticketId);
            var snapshot = await docRef.GetSnapshotAsync();
            if (!snapshot.Exists) return null;

            var ticket = MapSupportTicket(snapshot);

            var msgSnap = await docRef.Collection("messages").GetSnapshotAsync();
            ticket.Messages = msgSnap.Documents
                .Where(d => d.Exists)
                .Select(d =>
                {
                    var m = d.ToDictionary();
                    return new SupportMessageViewModel
                    {
                        Id = d.Id,
                        SenderId = GetString(m, "senderId"),
                        SenderName = GetString(m, "senderName") is { Length: > 0 } sn ? sn : "User",
                        SenderRole = GetString(m, "senderRole") is { Length: > 0 } sr ? sr : "student",
                        Body = GetString(m, "body", "message", "text"),
                        CreatedAt = GetDateTime(m, "createdAt", "timestamp")
                    };
                })
                .OrderBy(m => m.CreatedAt ?? DateTime.MinValue)
                .ToList();

            return ticket;
        }

        private static SupportTicketViewModel MapSupportTicket(DocumentSnapshot doc)
        {
            var data = doc.ToDictionary();
            return new SupportTicketViewModel
            {
                Id = doc.Id,
                StudentUid = GetString(data, "studentUid", "userId"),
                StudentName = GetString(data, "studentName", "userName") is { Length: > 0 } n ? n : "Student",
                StudentEmail = GetString(data, "studentEmail", "email"),
                Subject = GetString(data, "subject", "title") is { Length: > 0 } s ? s : "Support Request",
                Category = GetString(data, "category") is { Length: > 0 } c ? c : "General",
                Status = GetString(data, "status") is { Length: > 0 } st ? st.ToLowerInvariant() : "open",
                Priority = GetString(data, "priority") is { Length: > 0 } p ? p.ToLowerInvariant() : "normal",
                LastMessagePreview = GetString(data, "lastMessage", "description", "message"),
                AssignedAdminName = GetString(data, "assignedAdminName") is { Length: > 0 } a ? a : null,
                CreatedAt = GetDateTime(data, "createdAt"),
                UpdatedAt = GetDateTime(data, "updatedAt")
            };
        }

        public async Task ReplySupportTicketAsync(
            string ticketId,
            string adminUid,
            string adminName,
            string replyBody,
            string? newStatus = null)
        {
            var docRef = _firestore.Collection("supportTickets").Document(ticketId);
            var snapshot = await docRef.GetSnapshotAsync();
            if (!snapshot.Exists)
                throw new KeyNotFoundException("Support ticket not found.");

            var ticket = MapSupportTicket(snapshot);
            var now = Timestamp.GetCurrentTimestamp();

            await docRef.Collection("messages").AddAsync(new Dictionary<string, object>
            {
                { "senderId", adminUid },
                { "senderName", adminName },
                { "senderRole", "admin" },
                { "body", replyBody.Trim() },
                { "createdAt", now }
            });

            var updates = new Dictionary<string, object>
            {
                { "lastMessage", replyBody.Trim().Length > 140 ? replyBody.Trim()[..140] + "…" : replyBody.Trim() },
                { "assignedAdminId", adminUid },
                { "assignedAdminName", adminName },
                { "updatedAt", now }
            };

            if (!string.IsNullOrWhiteSpace(newStatus))
            {
                updates["status"] = newStatus.ToLowerInvariant();
            }
            else if (ticket.Status == "open")
            {
                updates["status"] = "in_progress";
            }

            await docRef.UpdateAsync(updates);

            if (!string.IsNullOrWhiteSpace(ticket.StudentUid))
            {
                await SendNotificationAsync(
                    receiverId: ticket.StudentUid,
                    senderId: adminName,
                    type: "support_reply",
                    title: $"Support reply: {ticket.Subject}",
                    message: replyBody.Trim().Length > 200 ? replyBody.Trim()[..200] + "…" : replyBody.Trim());
            }
        }

        public async Task UpdateSupportTicketAsync(string ticketId, string? status, string? priority, string adminName)
        {
            var updates = new Dictionary<string, object>
            {
                { "updatedAt", Timestamp.GetCurrentTimestamp() },
                { "assignedAdminName", adminName }
            };

            if (!string.IsNullOrWhiteSpace(status)) updates["status"] = status.ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(priority)) updates["priority"] = priority.ToLowerInvariant();

            await _firestore.Collection("supportTickets").Document(ticketId).UpdateAsync(updates);
        }

        // =========================================================
        // CHAT SUMMARY (privacy-protected counts only)
        // =========================================================

        public async Task<ChatViewModel> GetChatSummaryAsync()
        {
            var snapshot = await _firestore.Collection("chats").GetSnapshotAsync();
            var cutoff = DateTime.UtcNow.AddDays(-7);

            int groups = 0;
            int active7 = 0;

            foreach (var doc in snapshot.Documents)
            {
                if (!doc.Exists) continue;
                var data = doc.ToDictionary();
                if (GetBool(data, "isGroup") || GetString(data, "type").Equals("group", StringComparison.OrdinalIgnoreCase))
                {
                    groups++;
                }

                var lastTime = GetDateTime(data, "lastMessageTime", "updatedAt", "timestamp");
                if (lastTime.HasValue && lastTime.Value.ToUniversalTime() >= cutoff)
                {
                    active7++;
                }
            }

            var reports = await _firestore.Collection("reports")
                .WhereEqualTo("targetType", "chat")
                .GetSnapshotAsync();

            return new ChatViewModel
            {
                TotalConversations = snapshot.Count,
                GroupChats = groups,
                DirectChats = Math.Max(0, snapshot.Count - groups),
                ChatsActiveLast7Days = active7,
                ChatReportsCount = reports.Count
            };
        }

        // =========================================================
        // TODO ANALYTICS (strictly privacy-protected: NO titles/text!)
        // =========================================================

        public async Task<TodoViewModel> GetTodoAnalyticsAsync()
        {
            var usersSnapshot = await _firestore.Collection("users").GetSnapshotAsync();
            var totalStudents = usersSnapshot.Count;

            var model = new TodoViewModel
            {
                TotalStudents = totalStudents
            };

            var timeOfDayCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var repeatCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var durationCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var today = DateTime.UtcNow.Date;
            var dayCounts = new Dictionary<DateTime, int>();
            for (int i = 13; i >= 0; i--)
            {
                dayCounts[today.AddDays(-i)] = 0;
            }

            // Use Select projection so private fields like "title" are NEVER even fetched from Firestore.
            var todosSnapshot = await _firestore.CollectionGroup("todos")
                .Select("date", "done", "hasReminder", "timeOfDay", "repeat", "duration", "subTasks")
                .GetSnapshotAsync();

            var activeUsers = new HashSet<string>();

            foreach (var doc in todosSnapshot.Documents)
            {
                if (!doc.Exists) continue;
                var data = doc.ToDictionary();

                var userDocRef = doc.Reference.Parent?.Parent;
                if (userDocRef != null) activeUsers.Add(userDocRef.Id);

                model.TotalTasks++;
                if (GetBool(data, "done")) model.CompletedTasks++;
                if (GetBool(data, "hasReminder")) model.TasksWithReminders++;

                var tod = GetString(data, "timeOfDay");
                if (string.IsNullOrEmpty(tod)) tod = "Unspecified";
                timeOfDayCounts[tod] = timeOfDayCounts.GetValueOrDefault(tod) + 1;

                var rep = GetString(data, "repeat");
                if (string.IsNullOrEmpty(rep)) rep = "None";
                repeatCounts[rep] = repeatCounts.GetValueOrDefault(rep) + 1;

                var dur = GetString(data, "duration");
                if (string.IsNullOrEmpty(dur)) dur = "Unspecified";
                durationCounts[dur] = durationCounts.GetValueOrDefault(dur) + 1;

                var taskDate = GetDateTime(data, "date");
                if (taskDate.HasValue)
                {
                    var d = taskDate.Value.Date;
                    if (dayCounts.ContainsKey(d)) dayCounts[d]++;
                }

                // Count only boolean completion state of subtasks, never reading titles.
                if (data.TryGetValue("subTasks", out var rawSubs) && rawSubs is IEnumerable<object> subs)
                {
                    foreach (var s in subs)
                    {
                        if (s is Dictionary<string, object> subMap)
                        {
                            model.TotalSubTasks++;
                            if (GetBool(subMap, "done")) model.CompletedSubTasks++;
                        }
                    }
                }
            }

            model.ActivePlannerUsers = activeUsers.Count;
            model.TimeOfDayDistribution = ToBuckets(timeOfDayCounts, model.TotalTasks);
            model.RepeatDistribution = ToBuckets(repeatCounts, model.TotalTasks);
            model.DurationDistribution = ToBuckets(durationCounts, model.TotalTasks);

            var maxDay = Math.Max(1, dayCounts.Values.DefaultIfEmpty(0).Max());
            model.Last14DaysActivity = dayCounts
                .OrderBy(kv => kv.Key)
                .Select(kv => new ChartBucket
                {
                    Label = kv.Key.ToString("MMM d"),
                    Count = kv.Value,
                    Percent = (int)Math.Round(kv.Value * 100.0 / maxDay)
                })
                .ToList();

            return model;
        }

        private static List<ChartBucket> ToBuckets(Dictionary<string, int> counts, int total)
        {
            var denom = Math.Max(1, total);
            return counts
                .OrderByDescending(kv => kv.Value)
                .Select(kv => new ChartBucket
                {
                    Label = kv.Key,
                    Count = kv.Value,
                    Percent = (int)Math.Round(kv.Value * 100.0 / denom)
                })
                .ToList();
        }

        // =========================================================
        // PLATFORM SETTINGS (Firestore: systemSettings/platform)
        // =========================================================

        public async Task<PlatformSettingsViewModel> GetPlatformSettingsAsync()
        {
            var model = new PlatformSettingsViewModel
            {
                FirebaseProjectId = _projectId,
                FirebaseAuthInitialized = _firebaseAuth != null,
                FirebaseWebApiConfigured = _webApiKeyConfigured,
                CloudinaryConfigured = _cloudinaryConfigured
            };

            try
            {
                var doc = await _firestore.Collection("systemSettings").Document("platform").GetSnapshotAsync();
                model.FirestoreConnected = true;

                if (doc.Exists)
                {
                    var data = doc.ToDictionary();
                    model.ReportAutoFlagThreshold = Math.Clamp(GetInt(data, "reportAutoFlagThreshold", 5), 2, 50);
                    model.SupportContactEmail = GetString(data, "supportContactEmail") is { Length: > 0 } e ? e : "support@edunest.edu";
                    model.AnnouncementSenderLabel = GetString(data, "announcementSenderLabel") is { Length: > 0 } s ? s : "EduNest Admin";
                    model.DefaultSuspensionReason = GetString(data, "defaultSuspensionReason") is { Length: > 0 } r ? r : "Violation of EduNest community guidelines.";
                    model.MaintenanceBannerEnabled = GetBool(data, "maintenanceBannerEnabled");
                    model.MaintenanceBannerText = GetString(data, "maintenanceBannerText");
                    model.UpdatedAt = GetDateTime(data, "updatedAt");
                    model.UpdatedByName = GetString(data, "updatedByName");
                }
            }
            catch
            {
                model.FirestoreConnected = false;
            }

            return model;
        }

        public async Task SavePlatformSettingsAsync(PlatformSettingsViewModel model, string actorUid, string actorName)
        {
            await _firestore.Collection("systemSettings").Document("platform").SetAsync(new Dictionary<string, object>
            {
                { "reportAutoFlagThreshold", Math.Clamp(model.ReportAutoFlagThreshold, 2, 50) },
                { "supportContactEmail", (model.SupportContactEmail ?? "").Trim() },
                { "announcementSenderLabel", string.IsNullOrWhiteSpace(model.AnnouncementSenderLabel) ? "EduNest Admin" : model.AnnouncementSenderLabel.Trim() },
                { "defaultSuspensionReason", (model.DefaultSuspensionReason ?? "").Trim() },
                { "maintenanceBannerEnabled", model.MaintenanceBannerEnabled },
                { "maintenanceBannerText", (model.MaintenanceBannerText ?? "").Trim() },
                { "updatedAt", Timestamp.GetCurrentTimestamp() },
                { "updatedByUid", actorUid },
                { "updatedByName", actorName }
            }, SetOptions.MergeAll);
        }

        // =========================================================
        // SUBJECT / LIBRARY
        // =========================================================

        public async Task<List<LibraryViewModel>> GetLibraries()
        {
            var result = new List<LibraryViewModel>();
            QuerySnapshot snapshot = await _firestore.Collection("library").GetSnapshotAsync();

            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                if (!document.Exists) continue;
                var data = document.ToDictionary();

                result.Add(new LibraryViewModel
                {
                    Id = document.Id,
                    Category = data.TryGetValue("Category", out var categoryObj) ? categoryObj?.ToString() ?? "" : "",
                    Image = data.TryGetValue("Image", out var imageObj) ? imageObj?.ToString() ?? "" : ""
                });
            }

            return result;
        }

        public async Task<LibraryViewModel?> GetLibrary(string id)
        {
            DocumentSnapshot snapshot = await _firestore.Collection("library").Document(id).GetSnapshotAsync();
            if (!snapshot.Exists) return null;

            var data = snapshot.ToDictionary();
            return new LibraryViewModel
            {
                Id = snapshot.Id,
                Category = data.TryGetValue("Category", out var categoryObj) ? categoryObj?.ToString() ?? "" : "",
                Image = data.TryGetValue("Image", out var imageObj) ? imageObj?.ToString() ?? "" : ""
            };
        }

        public async Task<string> CreateLibrary(LibraryViewModel model)
        {
            DocumentReference document = await _firestore.Collection("library").AddAsync(new Dictionary<string, object>
            {
                { "Category", model.Category },
                { "Image", model.Image ?? "" },
                { "createdAt", Timestamp.GetCurrentTimestamp() },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            });
            return document.Id;
        }

        public async Task UpdateLibrary(LibraryViewModel model)
        {
            await _firestore.Collection("library").Document(model.Id).SetAsync(new Dictionary<string, object>
            {
                { "Category", model.Category },
                { "Image", model.Image ?? "" },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            }, SetOptions.MergeAll);
        }

        public async Task DeleteLibrary(string id)
        {
            await _firestore.Collection("library").Document(id).DeleteAsync();
        }

        // =========================================================
        // LESSONS (preserves library/{subjectId}/Lessons structure)
        // =========================================================

        public async Task<List<LessonViewModel>> GetLessons(string subjectId)
        {
            var result = new List<LessonViewModel>();
            QuerySnapshot snapshot = await _firestore
                .Collection("library")
                .Document(subjectId)
                .Collection("Lessons")
                .GetSnapshotAsync();

            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                if (!document.Exists) continue;
                var data = document.ToDictionary();

                var lesson = new LessonViewModel
                {
                    Id = document.Id,
                    Title = data.TryGetValue("Title", out var titleObj) ? titleObj?.ToString() ?? "" : "",
                    Generation = data.TryGetValue("Generation", out var generationObj) ? generationObj?.ToString() ?? "" : "",
                    Type = data.TryGetValue("Type", out var typeObj) ? typeObj?.ToString() ?? "" : "",
                    LessonType = data.TryGetValue("LessonType", out var lessonTypeObj) ? lessonTypeObj?.ToString() ?? "Image" : "Image",
                    Author = data.TryGetValue("Author", out var authorObj) ? authorObj?.ToString() : null,
                    FileSizeBytes = data.TryGetValue("FileSizeBytes", out var sizeObj) && sizeObj is long sizeLong ? sizeLong : null,
                    CreatedAt = data.TryGetValue("createdAt", out var createdAtObj) && createdAtObj is Timestamp createdAtTs
                        ? createdAtTs.ToDateTime()
                        : null
                };

                string detail = data.TryGetValue("Detail", out var detailObj) ? detailObj?.ToString() ?? "" : "";
                if (lesson.LessonType == "Text")
                    lesson.DetailText = detail;
                else
                    lesson.ExistingDetailUrl = detail;

                if (data.TryGetValue("ImageUrls", out var imagesObj) && imagesObj is IEnumerable<object> images)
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

        private static List<string> GetImageUrlsToSave(LessonViewModel model) =>
            model.LessonType == "Image" ? model.ExistingImageUrls : new List<string>();

        public async Task CreateLesson(string subjectId, LessonViewModel model)
        {
            CollectionReference lessons = _firestore
                .Collection("library")
                .Document(subjectId)
                .Collection("Lessons");

            var data = new Dictionary<string, object>
            {
                { "Title", model.Title ?? "" },
                { "Generation", model.Generation ?? "" },
                { "Type", model.Type ?? "" },
                { "LessonType", model.LessonType ?? "Image" },
                { "Detail", model.DetailText ?? model.ExistingDetailUrl ?? "" },
                { "createdAt", Timestamp.GetCurrentTimestamp() },
                { "updatedAt", Timestamp.GetCurrentTimestamp() },
                { "ImageUrls", GetImageUrlsToSave(model) }
            };

            if (!string.IsNullOrWhiteSpace(model.Author))
                data["Author"] = model.Author;

            if (model.FileSizeBytes.HasValue)
                data["FileSizeBytes"] = model.FileSizeBytes.Value;

            await lessons.AddAsync(data);
        }

        public async Task UpdateLesson(string subjectId, LessonViewModel model)
        {
            DocumentReference document = _firestore
                .Collection("library")
                .Document(subjectId)
                .Collection("Lessons")
                .Document(model.Id ?? "");

            var data = new Dictionary<string, object>
            {
                { "Title", model.Title ?? "" },
                { "Generation", model.Generation ?? "" },
                { "Type", model.Type ?? "" },
                { "LessonType", model.LessonType ?? "Image" },
                { "Detail", model.DetailText ?? model.ExistingDetailUrl ?? "" },
                { "updatedAt", Timestamp.GetCurrentTimestamp() },
                { "ImageUrls", GetImageUrlsToSave(model) }
            };

            if (!string.IsNullOrWhiteSpace(model.Author))
                data["Author"] = model.Author;

            if (model.FileSizeBytes.HasValue)
                data["FileSizeBytes"] = model.FileSizeBytes.Value;

            await document.SetAsync(data, SetOptions.MergeAll);
        }

        public async Task RenameLessonField(string subjectId, string fieldName, string oldValue, string newValue)
        {
            if (fieldName != "Generation" && fieldName != "Type")
                throw new ArgumentException("Only Generation or Type can be renamed.");

            CollectionReference lessons = _firestore
                .Collection("library")
                .Document(subjectId)
                .Collection("Lessons");

            QuerySnapshot snapshot = await lessons.WhereEqualTo(fieldName, oldValue).GetSnapshotAsync();
            if (snapshot.Count == 0) return;

            WriteBatch batch = _firestore.StartBatch();
            foreach (DocumentSnapshot document in snapshot.Documents)
            {
                batch.Update(document.Reference, new Dictionary<string, object>
                {
                    { fieldName, newValue },
                    { "updatedAt", Timestamp.GetCurrentTimestamp() }
                });
            }

            await batch.CommitAsync();
        }

        public async Task DeleteLesson(string subjectId, string lessonId)
        {
            await _firestore
                .Collection("library")
                .Document(subjectId)
                .Collection("Lessons")
                .Document(lessonId)
                .DeleteAsync();
        }
    }
}
