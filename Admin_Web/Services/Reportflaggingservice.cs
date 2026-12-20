using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Google.Cloud.Firestore;
using EduNestAdmin.Models;

namespace EduNestAdmin.Services
{
    public class ReportFlaggingService
    {
        private readonly FirestoreDb _firestore;
        private const int ReportThreshold = 5;

        public ReportFlaggingService(FirebaseService firebaseService)
        {
            _firestore = firebaseService.Firestore;
        }

        /// <summary>
        /// Call this whenever a user submits a new report from the app.
        /// The app should include targetAuthorId (the post/comment's
        /// author uid) whenever targetType is "post" or "comment", so
        /// no extra lookup is needed later.
        /// </summary>
        public async Task SubmitReportAsync(ReportModel report)
        {
            report.Status = "pending";
            report.CreatedAt = Timestamp.GetCurrentTimestamp();

            await _firestore.Collection("reports").AddAsync(report);

            await CheckAndFlagAccountAsync(report);
        }

        /// <summary>
        /// Counts how many DIFFERENT users have reported the same target
        /// (same targetId + targetType).
        /// </summary>
        public async Task<int> GetDistinctReporterCountAsync(string targetId, string targetType)
        {
            Query reportsQuery = _firestore.Collection("reports")
                .WhereEqualTo("targetId", targetId)
                .WhereEqualTo("targetType", targetType);

            QuerySnapshot snapshot = await reportsQuery.GetSnapshotAsync();

            var distinctReporters = new HashSet<string>();
            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                if (doc.TryGetValue("reporterId", out string reporterId) &&
                    !string.IsNullOrEmpty(reporterId))
                {
                    distinctReporters.Add(reporterId);
                }
            }

            return distinctReporters.Count;
        }

        /// <summary>
        /// Auto-flag: once ReportThreshold distinct reporters is reached,
        /// the related account is moved into "pending" automatically.
        /// </summary>
        public async Task CheckAndFlagAccountAsync(ReportModel report)
        {
            int reporterCount = await GetDistinctReporterCountAsync(report.TargetId, report.TargetType);
            if (reporterCount < ReportThreshold)
                return;

            string? accountUid = await ResolveAccountUidAsync(report);
            if (string.IsNullOrEmpty(accountUid))
                return;

            await SetAccountStatusAsync(accountUid, "pending");
        }

        /// <summary>
        /// Finds the account (uid) a report ultimately points to.
        /// Preference order:
        /// 1) report.TargetAuthorId, if the app already supplied it (fast, no query)
        /// 2) targetType "account" -> targetId IS the uid already
        /// 3) targetType "post"/"comment" without TargetAuthorId -> best-effort
        ///    fallback lookup (older reports only; see GetContentAuthorUidAsync)
        /// </summary>
        public async Task<string?> ResolveAccountUidAsync(ReportModel report)
        {
            if (!string.IsNullOrEmpty(report.TargetAuthorId))
                return report.TargetAuthorId;

            if (report.TargetType == "account")
                return report.TargetId;

            return await GetContentAuthorUidAsync(report.TargetId, report.TargetType);
        }

        /// <summary>
        /// Overload for places that only have targetId/targetType on hand
        /// (no TargetAuthorId available) — e.g. the admin Reports list
        /// when iterating saved reports.
        /// </summary>
        public Task<string?> ResolveAccountUidAsync(string targetId, string targetType)
        {
            var stub = new ReportModel { TargetId = targetId, TargetType = targetType };
            return ResolveAccountUidAsync(stub);
        }

        /// <summary>
        /// Admin manual action: set a user's account status directly to
        /// "disabled", "warning", or "normal" (also used internally for
        /// the auto "pending" flag above).
        /// </summary>
        public async Task SetAccountStatusAsync(string uid, string status)
        {
            await _firestore.Collection("users").Document(uid)
                .UpdateAsync("accountStatus", status);
        }

        /// <summary>
        /// FALLBACK ONLY — used for reports saved before targetAuthorId
        /// existed. Requires a Firestore Collection Group index on
        /// "comments"/"id" for the comment branch; if that index is
        /// missing or still building, this safely returns null instead
        /// of crashing the whole Reports page.
        /// </summary>
        private async Task<string?> GetContentAuthorUidAsync(string targetId, string targetType)
        {
            try
            {
                if (targetType == "post")
                {
                    DocumentSnapshot postDoc = await _firestore.Collection("posts")
                        .Document(targetId).GetSnapshotAsync();

                    if (postDoc.Exists && postDoc.TryGetValue("authorId", out string postAuthorId))
                        return postAuthorId;

                    return null;
                }

                if (targetType == "comment")
                {
                    Query commentQuery = _firestore.CollectionGroup("comments")
                        .WhereEqualTo("id", targetId)
                        .Limit(1);

                    QuerySnapshot commentSnapshot = await commentQuery.GetSnapshotAsync();
                    foreach (DocumentSnapshot commentDoc in commentSnapshot.Documents)
                    {
                        if (commentDoc.TryGetValue("authorId", out string commentAuthorId))
                            return commentAuthorId;
                    }
                }

                return null;
            }
            catch (Exception)
            {
                // Missing/building Firestore index, or any other lookup
                // failure — don't take down the whole page for it.
                return null;
            }
        }
    }
=======
 : DateTime.MinValue
                        })
                        .OrderByDescending(e => e.CreatedAt)
                        .ToList();

                    return (doc.Id, list);
                });

                var historyResults = await Task.WhenAll(historyTasks);
                foreach (var (docId, list) in historyResults)
                {
                    entriesByUid[docId] = list;
                }
            }

            var items = new List<ReportedAccountHistoryItem>();
            foreach (DocumentSnapshot doc in activeDocs)
            {
                string uid = doc.TryGetValue("uid", out string storedUid) && !string.IsNullOrEmpty(storedUid)
                    ? storedUid
                    : doc.Id;

                string userName = doc.TryGetValue("userName", out string storedName) ? storedName : string.Empty;
                string userEmail = doc.TryGetValue("userEmail", out string storedEmail) ? storedEmail : string.Empty;
                string accountStatus = doc.TryGetValue("accountStatus", out string storedStatus)
                    ? ModerationConstants.Normalize(storedStatus)
                    : ModerationConstants.AccountActive;

                if (cachedUsers.TryGetValue(uid, out var userSnap))
                {
                    if (!userSnap.Exists)
                    {
                        accountStatus = ModerationConstants.AccountDeleted;
                    }
                    else
                    {
                        if (userSnap.TryGetValue("name", out string liveName) && !string.IsNullOrEmpty(liveName))
                            userName = liveName;
                        if (userSnap.TryGetValue("email", out string liveEmail) && !string.IsNullOrEmpty(liveEmail))
                            userEmail = liveEmail;

                        accountStatus = userSnap.TryGetValue("accountStatus", out string liveStatus)
                            ? ModerationConstants.Normalize(liveStatus)
                            : ModerationConstants.AccountActive;
                    }
                }

                int totalInYear = ReadInt(doc, "totalReportsInYear");
                int postCount = ReadInt(doc, "postReportsCount");
                int commentCount = ReadInt(doc, "commentReportsCount");
                int accountCount = ReadInt(doc, "accountReportsCount");

                DateTime? lastReportedAt = doc.TryGetValue("lastReportedAt", out Timestamp lastTs) ? lastTs.ToDateTime() : null;
                DateTime? cycleStartedAt = doc.TryGetValue("cycleStartedAt", out Timestamp startTs) ? startTs.ToDateTime() : null;
                DateTime? nextClearAt = doc.TryGetValue("nextClearAt", out Timestamp nextTs) ? nextTs.ToDateTime() : null;

                entriesByUid.TryGetValue(doc.Id, out var entries);

                items.Add(new ReportedAccountHistoryItem
                {
                    Uid = uid,
                    UserName = userName,
                    UserEmail = userEmail,
                    AccountStatus = accountStatus,
                    TotalReportsInYear = totalInYear,
                    PostReportsCount = postCount,
                    CommentReportsCount = commentCount,
                    AccountReportsCount = accountCount,
                    LastReportedAt = lastReportedAt,
                    CycleStartedAt = cycleStartedAt,
                    NextClearAt = nextClearAt,
                    IsFrequentlyReported = totalInYear >= threshold,
                    HistoryEntries = entries ?? new List<ReportedAccountHistoryEntry>()
                });
            }

            return items
                .OrderByDescending(i => i.TotalReportsInYear)
                .ThenByDescending(i => i.LastReportedAt ?? DateTime.MinValue)
                .ToList();
        }

        // =========================================================
        // ADMIN MODERATION ACTIONS
        // =========================================================

        public async Task UpdateReportStatusAsync(string reportId, string status)
        {
            if (string.IsNullOrWhiteSpace(reportId))
                throw new ArgumentException("ReportId is required.", nameof(reportId));

            string normalizedStatus = ModerationConstants.Normalize(status);
            if (!ModerationConstants.AllowedReportStatuses.Contains(normalizedStatus))
                throw new ArgumentException("Invalid report status.", nameof(status));

            DocumentReference docRef = _firestore.Collection(ReportsCollection).Document(reportId);
            DocumentSnapshot snap = await docRef.GetSnapshotAsync();
            if (!snap.Exists)
                return;

            // When resolving or dismissing, close all active reports pointing to the same target.
            if ((normalizedStatus == ModerationConstants.StatusResolved ||
                 normalizedStatus == ModerationConstants.StatusDismissed) &&
                snap.TryGetValue("targetId", out string targetId) &&
                snap.TryGetValue("targetType", out string targetType) &&
                !string.IsNullOrEmpty(targetId) &&
                !string.IsNullOrEmpty(targetType))
            {
                await MarkTargetReportsStatusAsync(targetId, targetType, normalizedStatus, onlyActive: true);
            }

            await docRef.UpdateAsync("status", normalizedStatus);
        }

        /// <summary>
        /// Admin កំណត់ស្ថានភាព Account៖ "disabled", "warning" (ផ្ញើ Notification ប៉ុណ្ណោះ), ឬ "active"
        /// </summary>
        public async Task SetAccountStatusAsync(
            string uid,
            string status,
            bool sendNotification = true,
            string? reportId = null,
            bool resolveRelatedReports = true)
        {
            if (string.IsNullOrWhiteSpace(uid))
                throw new ArgumentException("Uid is required.", nameof(uid));

            string normalizedStatus = ModerationConstants.Normalize(status);
            if (!ModerationConstants.AllowedAccountStatuses.Contains(normalizedStatus))
                throw new ArgumentException("Invalid account status.", nameof(status));

            DocumentReference userRef = _firestore.Collection(UsersCollection).Document(uid);
            DocumentSnapshot snap = await userRef.GetSnapshotAsync();

            if (normalizedStatus != ModerationConstants.AccountWarning)
            {
                if (snap.Exists)
                {
                    await userRef.UpdateAsync("accountStatus", normalizedStatus);
                }

                await SyncReportedUserAccountStatusAsync(uid, normalizedStatus);
            }

            if (sendNotification && snap.Exists)
            {
                if (normalizedStatus == ModerationConstants.AccountActive)
                {
                    await SendUserNotificationAsync(
                        uid,
                        "Account Restored",
                        "Your account has been reviewed by an admin and restored to active.",
                        "account_active",
                        uid);
                }
                else if (normalizedStatus == ModerationConstants.AccountWarning)
                {
                    var (warnTitle, warnMessage, warnType, warnTargetId, warnPostId, warnCommentId) =
                        await BuildWarningNotificationDetailsAsync(uid, reportId);

                    await SendUserNotificationAsync(
                        uid: uid,
                        title: warnTitle,
                        message: warnMessage,
                        type: warnType,
                        targetId: warnTargetId,
                        postId: warnPostId,
                        commentId: warnCommentId);
                }
                else if (normalizedStatus == ModerationConstants.AccountDisabled)
                {
                    await SendUserNotificationAsync(
                        uid,
                        "Account Disabled",
                        "Your account has been disabled by an admin due to repeated violations or reports.",
                        "account_disabled",
                        uid);
                }
            }

            if (resolveRelatedReports)
            {
                await MarkTargetReportsStatusAsync(uid, ModerationConstants.TargetAccount, ModerationConstants.StatusResolved, onlyActive: true);
                if (!string.IsNullOrWhiteSpace(reportId))
                {
                    await MarkSpecificReportResolvedAsync(reportId);
                }
            }
        }

        /// <summary>
        /// Admin សម្រេចចិត្តលុប Account ចោលជាស្ថាពរ (Firestore + Firebase Authentication)
        /// </summary>
        public async Task DeleteAccountAsync(string uid, string? reportId = null)
        {
            if (string.IsNullOrWhiteSpace(uid))
                throw new ArgumentException("Uid is required.", nameof(uid));

            DocumentReference userRef = _firestore.Collection(UsersCollection).Document(uid);
            DocumentSnapshot snap = await userRef.GetSnapshotAsync();
            if (snap.Exists)
            {
                await userRef.DeleteAsync();
            }

            await SyncReportedUserAccountStatusAsync(uid, ModerationConstants.AccountDeleted);

            // លុបចេញពី Firebase Authentication ផងដែរ (មិនឱ្យបង្ក error ប្រសិនបើមិនមានក្នុង Auth)
            if (FirebaseApp.DefaultInstance != null)
            {
                try
                {
                    await FirebaseAuth.DefaultInstance.DeleteUserAsync(uid);
                }
                catch (FirebaseAuthException ex) when (ex.AuthErrorCode == AuthErrorCode.UserNotFound)
                {
                    _logger.LogInformation("Firebase Auth user {Uid} was already absent.", uid);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to delete Firebase Auth user {Uid}.", uid);
                }
            }

            await MarkTargetReportsStatusAsync(uid, ModerationConstants.TargetAccount, ModerationConstants.StatusResolved, onlyActive: true);
            await MarkAuthorReportsResolvedAsync(uid);

            if (!string.IsNullOrWhiteSpace(reportId))
            {
                await MarkSpecificReportResolvedAsync(reportId);
            }
        }

        // =========================================================
        // CONTENT DELETION & AUTHOR RESOLUTION HELPERS
        // =========================================================

        public async Task<bool> DeleteReportedContentAsync(
            string targetId,
            string targetType,
            string? parentPostId = null,
            string? knownAuthorUid = null)
        {
            if (string.IsNullOrWhiteSpace(targetId))
                throw new ArgumentException("TargetId is required.", nameof(targetId));

            string normalizedType = ModerationConstants.Normalize(targetType);
            string? authorUid = !string.IsNullOrWhiteSpace(knownAuthorUid)
                ? knownAuthorUid
                : await ResolveAccountUidAsync(targetId, normalizedType, parentPostId);

            bool deleted = false;
            if (normalizedType == ModerationConstants.TargetPost)
            {
                deleted = await DeletePostAsync(targetId);
            }
            else if (normalizedType == ModerationConstants.TargetComment)
            {
                deleted = await DeleteCommentAsync(targetId, parentPostId);
            }

            // Close all active reports on this content target regardless of whether it was already removed
            await MarkTargetReportsStatusAsync(targetId, normalizedType, ModerationConstants.StatusResolved, onlyActive: true);

            if (deleted && !string.IsNullOrEmpty(authorUid))
            {
                string title = normalizedType == ModerationConstants.TargetPost ? "Post Removed" : "Comment Removed";
                string msg = normalizedType == ModerationConstants.TargetPost
                    ? "Your post was removed by an admin for violating community standards."
                    : "Your comment was removed by an admin for violating community standards.";

                await SendUserNotificationAsync(
                    uid: authorUid,
                    title: title,
                    message: msg,
                    type: normalizedType == ModerationConstants.TargetPost ? "post_deleted" : "comment_deleted",
                    targetId: targetId);
            }

            return deleted;
        }

        private async Task<bool> DeleteCommentAsync(string commentId, string? parentPostId)
        {
            if (!string.IsNullOrEmpty(parentPostId))
            {
                DocumentReference docRef = _firestore.Collection(PostsCollection)
                    .Document(parentPostId)
                    .Collection("comments")
                    .Document(commentId);

                DocumentSnapshot snap = await docRef.GetSnapshotAsync();
                if (snap.Exists)
                {
                    await docRef.DeleteAsync();
                    InvalidateCommentGroupCache();
                    return true;
                }
            }

            DocumentReference rootCommentRef = _firestore.Collection("comments").Document(commentId);
            DocumentSnapshot rootSnap = await rootCommentRef.GetSnapshotAsync();
            if (rootSnap.Exists)
            {
                await rootCommentRef.DeleteAsync();
                InvalidateCommentGroupCache();
                return true;
            }

            try
            {
                Query commentQuery = _firestore.CollectionGroup("comments")
                    .WhereEqualTo("id", commentId)
                    .Limit(1);

                QuerySnapshot commentSnapshot = await commentQuery.GetSnapshotAsync();
                foreach (DocumentSnapshot commentDoc in commentSnapshot.Documents)
                {
                    await commentDoc.Reference.DeleteAsync();
                    InvalidateCommentGroupCache();
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "CollectionGroup comment deletion fallback failed for comment {CommentId}.", commentId);
            }

            // Final fallback: locate document by ID across CollectionGroup("comments")
            var cache = await GetOrLoadCommentGroupCacheAsync();
            if (cache.TryGetValue(commentId, out DocumentSnapshot? foundSnap) && foundSnap.Exists)
            {
                await foundSnap.Reference.DeleteAsync();
                InvalidateCommentGroupCache();
                return true;
            }

            return false;
        }

        private async Task<bool> DeletePostAsync(string postId)
        {
            DocumentReference postRef = _firestore.Collection(PostsCollection).Document(postId);
            DocumentSnapshot postSnap = await postRef.GetSnapshotAsync();
            if (!postSnap.Exists)
                return false;

            await DeleteCollectionInBatchesAsync(postRef.Collection("comments"));
            await postRef.DeleteAsync();
            return true;
        }

        private async Task DeleteCollectionInBatchesAsync(CollectionReference collection)
        {
            while (true)
            {
                QuerySnapshot snap = await collection.Limit(FirestoreBatchChunkSize).GetSnapshotAsync();
                if (snap.Count == 0)
                    break;

                WriteBatch batch = _firestore.StartBatch();
                foreach (DocumentSnapshot doc in snap.Documents)
                {
                    batch.Delete(doc.Reference);
                }
                await batch.CommitAsync();

                if (snap.Count < FirestoreBatchChunkSize)
                    break;
            }
        }

        private async Task MarkTargetReportsStatusAsync(string targetId, string targetType, string newStatus, bool onlyActive = false)
        {
            string normalizedType = ModerationConstants.Normalize(targetType);
            QuerySnapshot snap = await _firestore.Collection(ReportsCollection)
                .WhereEqualTo("targetId", targetId)
                .WhereEqualTo("targetType", normalizedType)
                .GetSnapshotAsync();

            var docsToUpdate = snap.Documents.Where(doc =>
            {
                if (!onlyActive)
                    return true;

                string status = doc.TryGetValue("status", out string s)
                    ? ModerationConstants.Normalize(s)
                    : ModerationConstants.StatusPending;
                return ModerationConstants.ActiveReportStatuses.Contains(status);
            }).ToList();

            await UpdateStatusInBatchesAsync(docsToUpdate, newStatus);
        }

        private async Task MarkAuthorReportsResolvedAsync(string authorUid)
        {
            QuerySnapshot snap = await _firestore.Collection(ReportsCollection)
                .WhereEqualTo("targetAuthorId", authorUid)
                .GetSnapshotAsync();

            var activeDocs = snap.Documents.Where(doc =>
            {using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EduNestAdmin.Models;
using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Cloud.Firestore;
using Microsoft.Extensions.Logging;

namespace EduNestAdmin.Services
{
    public class ReportFlaggingService
    {
        private const string ReportsCollection = "reports";
        private const string UsersCollection = "users";
        private const string PostsCollection = "posts";
        private const string NotificationsCollection = "notifications";
        private const string SettingsCollection = "settings";
        private const string ModerationSettingsDocId = "moderation";
        private const string ReportedUsersCollection = "reported_users";
        private const string HistorySubcollection = "history";
        private const int FirestoreBatchChunkSize = 450;

        private readonly FirestoreDb _firestore;
        private readonly ILogger<ReportFlaggingService> _logger;

        // Striped locks to prevent concurrent duplicate report submissions per target+reporter
        private readonly SemaphoreSlim[] _submitLocks = Enumerable
            .Range(0, 64)
            .Select(_ => new SemaphoreSlim(1, 1))
            .ToArray();

        private readonly SemaphoreSlim _thresholdLock = new(1, 1);
        private int? _cachedThreshold;
        private DateTime _thresholdCachedAtUtc = DateTime.MinValue;
        private static readonly TimeSpan ThresholdCacheDuration = TimeSpan.FromSeconds(15);

        private readonly SemaphoreSlim _commentGroupLock = new(1, 1);
        private Dictionary<string, DocumentSnapshot>? _commentGroupCache;
        private DateTime _commentGroupCachedAtUtc = DateTime.MinValue;
        private static readonly TimeSpan CommentGroupCacheDuration = TimeSpan.FromMinutes(2);

        public ReportFlaggingService(
            FirebaseService firebaseService,
            ILogger<ReportFlaggingService> logger)
        {
            _firestore = firebaseService.Firestore;
            _logger = logger;
        }

        // =========================================================
        // DYNAMIC REPORT THRESHOLD SETTINGS
        // =========================================================

        public async Task<int> GetReportThresholdAsync()
        {
            if (_cachedThreshold.HasValue &&
                DateTime.UtcNow - _thresholdCachedAtUtc < ThresholdCacheDuration)
            {
                return _cachedThreshold.Value;
            }

            await _thresholdLock.WaitAsync();
            try
            {
                if (_cachedThreshold.HasValue &&
                    DateTime.UtcNow - _thresholdCachedAtUtc < ThresholdCacheDuration)
                {
                    return _cachedThreshold.Value;
                }

                DocumentSnapshot snap = await _firestore
                    .Collection(SettingsCollection)
                    .Document(ModerationSettingsDocId)
                    .GetSnapshotAsync();

                int threshold = ModerationConstants.DefaultReportThreshold;
                if (snap.Exists)
                {
                    int stored = ReadInt(snap, "reportThreshold", ModerationConstants.DefaultReportThreshold);
                    if (stored >= ModerationConstants.MinReportThreshold &&
                        stored <= ModerationConstants.MaxReportThreshold)
                    {
                        threshold = stored;
                    }
                }

                _cachedThreshold = threshold;
                _thresholdCachedAtUtc = DateTime.UtcNow;
                return threshold;
            }
            finally
            {
                _thresholdLock.Release();
            }
        }

        public async Task SetReportThresholdAsync(int threshold, string updatedBy = "Admin")
        {
            if (threshold < ModerationConstants.MinReportThreshold ||
                threshold > ModerationConstants.MaxReportThreshold)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(threshold),
                    $"ReportThreshold must be between {ModerationConstants.MinReportThreshold} and {ModerationConstants.MaxReportThreshold}.");
            }

            DocumentReference docRef = _firestore
                .Collection(SettingsCollection)
                .Document(ModerationSettingsDocId);

            await docRef.SetAsync(new Dictionary<string, object>
            {
                { "reportThreshold", threshold },
                { "updatedAt", Timestamp.GetCurrentTimestamp() },
                { "updatedBy", string.IsNullOrWhiteSpace(updatedBy) ? "Admin" : updatedBy }
            }, SetOptions.MergeAll);

            await _thresholdLock.WaitAsync();
            try
            {
                _cachedThreshold = threshold;
                _thresholdCachedAtUtc = DateTime.UtcNow;
            }
            finally
            {
                _thresholdLock.Release();
            }
        }

        // =========================================================
        // SUBMIT REPORT & AUTO-FLAGGING
        // =========================================================

        /// <summary>
        /// ទទួល Report ថ្មីពី Flutter App, កត់ត្រាចូល History ប្រចាំឆ្នាំរបស់ Account រួចពិនិត្យចំនួនអ្នក Report។
        /// ត្រឡប់ false ប្រសិនបើជា Report ស្ទួន។
        /// </summary>
        public async Task<bool> SubmitReportAsync(ReportModel report)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));

            report.ReporterId = (report.ReporterId ?? string.Empty).Trim();
            report.TargetId = (report.TargetId ?? string.Empty).Trim();
            report.TargetType = ModerationConstants.Normalize(report.TargetType);
            report.ParentPostId = string.IsNullOrWhiteSpace(report.ParentPostId) ? null : report.ParentPostId.Trim();
            report.TargetAuthorId = string.IsNullOrWhiteSpace(report.TargetAuthorId) ? null : report.TargetAuthorId.Trim();
            report.Reason = (report.Reason ?? string.Empty).Trim();
            report.Description = (report.Description ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(report.ReporterId))
                throw new ArgumentException("ReporterId is required.", nameof(report));

            if (string.IsNullOrEmpty(report.TargetId))
                throw new ArgumentException("TargetId is required.", nameof(report));

            if (!ModerationConstants.AllowedTargetTypes.Contains(report.TargetType))
                throw new ArgumentException("TargetType must be 'post', 'comment', or 'account'.", nameof(report));

            // Resolve author UID upfront so it stays preserved even if the post/comment is auto-deleted later.
            string? resolvedAuthorUid = await ResolveAccountUidAsync(report);
            if (!string.IsNullOrEmpty(resolvedAuthorUid))
            {
                report.TargetAuthorId = resolvedAuthorUid;
            }

            if ((report.TargetType == ModerationConstants.TargetAccount &&
                 string.Equals(report.ReporterId, report.TargetId, StringComparison.Ordinal)) ||
                (!string.IsNullOrEmpty(report.TargetAuthorId) &&
                 string.Equals(report.ReporterId, report.TargetAuthorId, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("Users cannot report themselves or their own content.");
            }

            SemaphoreSlim submitLock = GetSubmitLock(report.ReporterId, report.TargetId, report.TargetType);
            await submitLock.WaitAsync();
            try
            {
                // ការពារកុំឱ្យ User ម្នាក់ Report លើ Target ដដែលស្ទួនគ្នា
                QuerySnapshot duplicateSnapshot = await _firestore.Collection(ReportsCollection)
                    .WhereEqualTo("reporterId", report.ReporterId)
                    .WhereEqualTo("targetId", report.TargetId)
                    .WhereEqualTo("targetType", report.TargetType)
                    .GetSnapshotAsync();

                bool hasDuplicate = duplicateSnapshot.Documents.Any(doc =>
                {
                    if (report.TargetType != ModerationConstants.TargetAccount)
                        return true;

                    string existingStatus = doc.TryGetValue("status", out string s)
                        ? ModerationConstants.Normalize(s)
                        : ModerationConstants.StatusPending;

                    return ModerationConstants.ActiveReportStatuses.Contains(existingStatus);
                });

                if (hasDuplicate)
                    return false;

                report.Status = ModerationConstants.StatusPending;
                report.CreatedAt = Timestamp.GetCurrentTimestamp();
                report.SyncedToHistory = !string.IsNullOrEmpty(report.TargetAuthorId);

                DocumentReference addedDoc = await _firestore.Collection(ReportsCollection).AddAsync(report);
                report.Id = addedDoc.Id;

                string? historyEntryId = null;
                if (!string.IsNullOrEmpty(report.TargetAuthorId))
                {
                    historyEntryId = await RecordReportHistoryAsync(report.TargetAuthorId, report);
                }

                await CheckAndApplyAutoActionAsync(report, historyEntryId);
                return true;
            }
            finally
            {
                submitLock.Release();
            }
        }

        /// <summary>
        /// រាប់ចំនួន User ខុសៗគ្នាដែលកំពុងមាន Report សកម្ម (pending / reviewed) លើ targetId + targetType ដូចគ្នា។
        /// </summary>
        public async Task<int> GetDistinctReporterCountAsync(string targetId, string targetType)
        {
            string normalizedType = ModerationConstants.Normalize(targetType);
            QuerySnapshot snapshot = await _firestore.Collection(ReportsCollection)
                .WhereEqualTo("targetId", targetId)
                .WhereEqualTo("targetType", normalizedType)
                .GetSnapshotAsync();

            var distinctReporters = new HashSet<string>(StringComparer.Ordinal);
            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                string status = doc.TryGetValue("status", out string s)
                    ? ModerationConstants.Normalize(s)
                    : ModerationConstants.StatusPending;

                if (!ModerationConstants.ActiveReportStatuses.Contains(status))
                    continue;

                if (doc.TryGetValue("reporterId", out string reporterId) &&
                    !string.IsNullOrEmpty(reporterId))
                {
                    distinctReporters.Add(reporterId);
                }
            }

            return distinctReporters.Count;
        }

        /// <summary>
        /// ពិនិត្យលក្ខខណ្ឌគ្រប់ ReportThreshold ដែល Admin បានកំណត់៖
        /// - comment / post -> លុបចោលដោយស្វ័យប្រវត្តិ + ផ្ញើ Notification
        /// - account -> Disable ជាមុនសិន + ទុកឱ្យ Admin ពិនិត្យ + ផ្ញើ Notification
        /// </summary>
        public async Task CheckAndApplyAutoActionAsync(ReportModel report, string? historyEntryId = null)
        {
            string targetType = ModerationConstants.Normalize(report.TargetType);
            int threshold = await GetReportThresholdAsync();
            int reporterCount = await GetDistinctReporterCountAsync(report.TargetId, targetType);

            if (reporterCount < threshold)
                return;

            string? authorUid = await ResolveAccountUidAsync(report);

            if (targetType == ModerationConstants.TargetComment)
            {
                bool deleted = await DeleteCommentAsync(report.TargetId, report.ParentPostId);
                if (deleted)
                {
                    await MarkTargetReportsStatusAsync(report.TargetId, targetType, ModerationConstants.StatusResolved, onlyActive: true);
                    await UpdateHistoryActionTakenAsync(authorUid, historyEntryId, "Auto-deleted comment");

                    if (!string.IsNullOrEmpty(authorUid))
                    {
                        await SendUserNotificationAsync(
                            uid: authorUid,
                            title: "Comment Removed",
                            message: $"Your comment was automatically deleted after receiving {threshold} or more reports from users.",
                            type: "comment_deleted",
                            targetId: report.TargetId);
                    }
                }
            }
            else if (targetType == ModerationConstants.TargetPost)
            {
                bool deleted = await DeletePostAsync(report.TargetId);
                if (deleted)
                {
                    await MarkTargetReportsStatusAsync(report.TargetId, targetType, ModerationConstants.StatusResolved, onlyActive: true);
                    await UpdateHistoryActionTakenAsync(authorUid, historyEntryId, "Auto-deleted post");

                    if (!string.IsNullOrEmpty(authorUid))
                    {
                        await SendUserNotificationAsync(
                            uid: authorUid,
                            title: "Post Removed",
                            message: $"Your post was automatically deleted after receiving {threshold} or more reports from users.",
                            type: "post_deleted",
                            targetId: report.TargetId);
                    }
                }
            }
            else if (targetType == ModerationConstants.TargetAccount && !string.IsNullOrEmpty(authorUid))
            {
                DocumentSnapshot userDoc = await _firestore.Collection(UsersCollection).Document(authorUid).GetSnapshotAsync();
                if (userDoc.Exists)
                {
                    string currentStatus = userDoc.TryGetValue("accountStatus", out string s)
                        ? ModerationConstants.Normalize(s)
                        : ModerationConstants.AccountActive;

                    if (currentStatus != ModerationConstants.AccountDisabled)
                    {
                        await SetAccountStatusAsync(
                            authorUid,
                            ModerationConstants.AccountDisabled,
                            sendNotification: false,
                            resolveRelatedReports: false);

                        await SendUserNotificationAsync(
                            uid: authorUid,
                            title: "Account Disabled",
                            message: "Your account has been temporarily disabled after receiving multiple reports. An admin will review your account.",
                            type: "account_disabled",
                            targetId: authorUid);
                    }
                }

                await UpdateHistoryActionTakenAsync(authorUid, historyEntryId, "Auto-disabled account");
                await MarkTargetReportsStatusAsync(report.TargetId, targetType, ModerationConstants.StatusReviewed, onlyActive: true);
            }
        }

        // =========================================================
        // REPORTED USER HISTORY & 1-YEAR AUTO-CLEAR
        // =========================================================

        /// <summary>
        /// បំពេញ TargetAuthorId ដោយ Batch/Parallel សម្រាប់ Report ដែលខ្វះ author UID (កាត់បន្ថយការហៅ Firestore ម្ដង ១)។
        /// </summary>
        public async Task BatchResolveMissingAuthorsAsync(
            IList<ReportModel> reports,
            bool allowFullCommentScan = false)
        {
            var targetsToResolve = reports
                .Where(r => string.IsNullOrEmpty(r.TargetAuthorId) &&
                            r.TargetType != ModerationConstants.TargetAccount &&
                            (allowFullCommentScan || r.SyncedToHistory != true))
                .ToList();

            if (targetsToResolve.Count == 0)
                return;

            var docRefs = new List<DocumentReference>();
            var seenPaths = new HashSet<string>(StringComparer.Ordinal);

            void AddRef(DocumentReference docRef)
            {
                if (seenPaths.Add(docRef.Path))
                    docRefs.Add(docRef);
            }

            foreach (var r in targetsToResolve)
            {
                if (r.TargetType == ModerationConstants.TargetPost && !string.IsNullOrEmpty(r.TargetId))
                {
                    AddRef(_firestore.Collection(PostsCollection).Document(r.TargetId));
                }
                else if (r.TargetType == ModerationConstants.TargetComment && !string.IsNullOrEmpty(r.TargetId))
                {
                    if (!string.IsNullOrEmpty(r.ParentPostId))
                    {
                        AddRef(_firestore.Collection(PostsCollection)
                            .Document(r.ParentPostId)
                            .Collection("comments")
                            .Document(r.TargetId));
                    }
                    AddRef(_firestore.Collection("comments").Document(r.TargetId));
                }
            }

            var authorByPath = new Dictionary<string, string?>(StringComparer.Ordinal);
            if (docRefs.Count > 0)
            {
                IList<DocumentSnapshot> snapshots = await _firestore.GetAllSnapshotsAsync(docRefs);
                foreach (DocumentSnapshot snap in snapshots)
                {
                    if (snap.Exists)
                    {
                        authorByPath[snap.Reference.Path] = ExtractAuthorUid(snap);
                    }
                }
            }

            var unresolvedCommentIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in targetsToResolve)
            {
                if (r.TargetType == ModerationConstants.TargetPost)
                {
                    string path = _firestore.Collection(PostsCollection).Document(r.TargetId).Path;
                    if (authorByPath.TryGetValue(path, out string? uid) && !string.IsNullOrEmpty(uid))
                        r.TargetAuthorId = uid;
                }
                else if (r.TargetType == ModerationConstants.TargetComment)
                {
                    string? found = null;
                    if (!string.IsNullOrEmpty(r.ParentPostId))
                    {
                        string directPath = _firestore.Collection(PostsCollection)
                            .Document(r.ParentPostId)
                            .Collection("comments")
                            .Document(r.TargetId).Path;
                        authorByPath.TryGetValue(directPath, out found);
                    }

                    if (string.IsNullOrEmpty(found))
                    {
                        string rootPath = _firestore.Collection("comments").Document(r.TargetId).Path;
                        authorByPath.TryGetValue(rootPath, out found);
                    }

                    if (!string.IsNullOrEmpty(found))
                        r.TargetAuthorId = found;
                    else
                        unresolvedCommentIds.Add(r.TargetId);
                }
            }

            if (unresolvedCommentIds.Count > 0)
            {
                var commentAuthorCache = new Dictionary<string, string?>(StringComparer.Ordinal);
                if (allowFullCommentScan)
                {
                    await PopulateCommentAuthorCacheAsync(commentAuthorCache);
                }
                else
                {
                    var tasks = unresolvedCommentIds.Select(async commentId =>
                    {
                        try
                        {
                            QuerySnapshot qSnap = await _firestore.CollectionGroup("comments")
                                .WhereEqualTo("id", commentId)
                                .Limit(1)
                                .GetSnapshotAsync();
                            foreach (DocumentSnapshot cDoc in qSnap.Documents)
                            {
                                string? uid = ExtractAuthorUid(cDoc);
                                if (!string.IsNullOrEmpty(uid))
                                    return (commentId, uid);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogDebug(ex, "CollectionGroup WhereEqualTo('id') lookup unavailable for comment {CommentId}.", commentId);
                        }
                        return (commentId, (string?)null);
                    });

                    var results = await Task.WhenAll(tasks);
                    foreach (var (cid, uid) in results)
                    {
                        if (!string.IsNullOrEmpty(uid))
                            commentAuthorCache[cid] = uid;
                    }
                }

                foreach (var r in targetsToResolve)
                {
                    if (string.IsNullOrEmpty(r.TargetAuthorId) &&
                        r.TargetType == ModerationConstants.TargetComment &&
                        commentAuthorCache.TryGetValue(r.TargetId, out string? uid) &&
                        !string.IsNullOrEmpty(uid))
                    {
                        r.TargetAuthorId = uid;
                    }
                }
            }
        }

        public async Task BatchFetchUsersAsync(
            IEnumerable<string> uids,
            Dictionary<string, DocumentSnapshot> userCache)
        {
            var missingRefs = uids
                .Where(uid => !string.IsNullOrWhiteSpace(uid) && !userCache.ContainsKey(uid))
                .Distinct(StringComparer.Ordinal)
                .Select(uid => _firestore.Collection(UsersCollection).Document(uid))
                .ToList();

            if (missingRefs.Count == 0)
                return;

            IList<DocumentSnapshot> snapshots = await _firestore.GetAllSnapshotsAsync(missingRefs);
            foreach (DocumentSnapshot snap in snapshots)
            {
                userCache[snap.Id] = snap;
            }
        }

        /// <summary>
        /// ធ្វើសមកាលកម្ម Report ដែលមានស្រាប់ (ឬផ្ញើផ្ទាល់ពី Flutter ចូល Firestore) ចូលទៅក្នុង reported_users history ដោយស្វ័យប្រវត្តិ។
        /// </summary>
        public async Task SyncReportsToHistoryAsync(
            IList<ReportModel> reports,
            Dictionary<string, DocumentSnapshot>? userCache = null,
            bool allowFullCommentScan = false)
        {
            DateTime cutoffUtc = DateTime.UtcNow.AddYears(-ModerationConstants.HistoryRetentionYears);
            userCache ??= new Dictionary<string, DocumentSnapshot>();

            var pendingSync = reports
                .Where(r => !string.IsNullOrEmpty(r.Id) &&
                            (allowFullCommentScan || r.SyncedToHistory != true) &&
                            (r.CreatedAt.ToDateTime() <= DateTime.UnixEpoch || r.CreatedAt.ToDateTime() > cutoffUtc))
                .ToList();

            if (pendingSync.Count == 0)
                return;

            await BatchResolveMissingAuthorsAsync(pendingSync, allowFullCommentScan);

            var resolvedUids = pendingSync
                .Select(r => r.TargetType == ModerationConstants.TargetAccount && string.IsNullOrEmpty(r.TargetAuthorId)
                    ? r.TargetId
                    : r.TargetAuthorId)
                .Where(uid => !string.IsNullOrEmpty(uid))
                .Cast<string>();

            await BatchFetchUsersAsync(resolvedUids, userCache);

            var unresolvableReportIds = new List<string>();
            foreach (ReportModel report in pendingSync)
            {
                string? authorUid = !string.IsNullOrEmpty(report.TargetAuthorId)
                    ? report.TargetAuthorId
                    : (report.TargetType == ModerationConstants.TargetAccount ? report.TargetId : null);

                if (string.IsNullOrEmpty(authorUid))
                {
                    if (!string.IsNullOrEmpty(report.Id) && report.SyncedToHistory != true)
                        unresolvableReportIds.Add(report.Id);
                    continue;
                }

                report.TargetAuthorId = authorUid;

                string actionTaken = ModerationConstants.Normalize(report.Status) switch
                {
                    ModerationConstants.StatusResolved => "Resolved",
                    ModerationConstants.StatusDismissed => "Dismissed",
                    ModerationConstants.StatusReviewed => "In Progress",
                    _ => "Recorded"
                };

                await RecordReportHistoryAsync(authorUid, report, actionTaken, userCache);
            }

            // Mark unresolvable reports as synced so future page loads don't repeatedly re-query deleted content
            if (unresolvableReportIds.Count > 0)
            {
                for (int i = 0; i < unresolvableReportIds.Count; i += FirestoreBatchChunkSize)
                {
                    WriteBatch batch = _firestore.StartBatch();
                    foreach (string id in unresolvableReportIds.Skip(i).Take(FirestoreBatchChunkSize))
                    {
                        batch.Update(_firestore.Collection(ReportsCollection).Document(id), "syncedToHistory", true);
                    }
                    await batch.CommitAsync();
                }
            }
        }

        private async Task<string?> RecordReportHistoryAsync(
            string uid,
            ReportModel report,
            string actionTaken = "Recorded",
            Dictionary<string, DocumentSnapshot>? userCache = null)
        {
            DocumentReference summaryRef = _firestore.Collection(ReportedUsersCollection).Document(uid);
            DocumentReference entryRef = !string.IsNullOrEmpty(report.Id)
                ? summaryRef.Collection(HistorySubcollection).Document(report.Id)
                : summaryRef.Collection(HistorySubcollection).Document();

            if (!string.IsNullOrEmpty(report.Id))
            {
                DocumentSnapshot existingEntry = await entryRef.GetSnapshotAsync();
                if (existingEntry.Exists)
                {
                    await MarkReportSyncedAsync(report.Id, uid);
                    return entryRef.Id;
                }
            }

            DocumentSnapshot summarySnap = await summaryRef.GetSnapshotAsync();

            Timestamp now = Timestamp.GetCurrentTimestamp();
            DateTime nowUtc = now.ToDateTime();
            Timestamp reportTimestamp = report.CreatedAt.ToDateTime() > DateTime.UnixEpoch
                ? report.CreatedAt
                : now;
            DateTime reportUtc = reportTimestamp.ToDateTime();

            bool startNewCycle = !summarySnap.Exists;
            if (summarySnap.Exists &&
                summarySnap.TryGetValue("nextClearAt", out Timestamp existingClearAt) &&
                existingClearAt.ToDateTime() <= nowUtc)
            {
                await ClearAccountHistoryAsync(uid);
                startNewCycle = true;
            }

            // Read latest user profile metadata snapshot if available
            string userName = string.Empty;
            string userEmail = string.Empty;
            string accountStatus = ModerationConstants.AccountActive;

            DocumentSnapshot? userSnap = null;
            if (userCache != null && userCache.TryGetValue(uid, out var cachedUser))
            {
                userSnap = cachedUser;
            }
            else
            {
                userSnap = await _firestore.Collection(UsersCollection).Document(uid).GetSnapshotAsync();
                if (userCache != null)
                {
                    userCache[uid] = userSnap;
                }
            }

            if (userSnap.Exists)
            {
                userName = userSnap.TryGetValue("name", out string n) ? n : string.Empty;
                userEmail = userSnap.TryGetValue("email", out string e) ? e : string.Empty;
                accountStatus = userSnap.TryGetValue("accountStatus", out string st)
                    ? ModerationConstants.Normalize(st)
                    : ModerationConstants.AccountActive;
            }
            else
            {
                accountStatus = ModerationConstants.AccountDeleted;
            }

            int total = 0;
            int postCount = 0;
            int commentCount = 0;
            int accountCount = 0;
            Timestamp cycleStartedAt = reportTimestamp;
            Timestamp lastReportedAt = reportTimestamp;
            Timestamp nextClearAt = Timestamp.FromDateTime(reportUtc.AddYears(ModerationConstants.HistoryRetentionYears));

            if (!startNewCycle && summarySnap.Exists)
            {
                total = ReadInt(summarySnap, "totalReportsInYear");
                postCount = ReadInt(summarySnap, "postReportsCount");
                commentCount = ReadInt(summarySnap, "commentReportsCount");
                accountCount = ReadInt(summarySnap, "accountReportsCount");

                if (summarySnap.TryGetValue("cycleStartedAt", out Timestamp existingStart))
                {
                    cycleStartedAt = reportUtc < existingStart.ToDateTime() ? reportTimestamp : existingStart;
                    nextClearAt = Timestamp.FromDateTime(cycleStartedAt.ToDateTime().AddYears(ModerationConstants.HistoryRetentionYears));
                }
                else if (summarySnap.TryGetValue("nextClearAt", out Timestamp existingNext))
                {
                    nextClearAt = existingNext;
                }

                if (summarySnap.TryGetValue("lastReportedAt", out Timestamp existingLast) &&
                    existingLast.ToDateTime() > reportUtc)
                {
                    lastReportedAt = existingLast;
                }
            }

            total++;
            switch (ModerationConstants.Normalize(report.TargetType))
            {
                case ModerationConstants.TargetPost:
                    postCount++;
                    break;
                case ModerationConstants.TargetComment:
                    commentCount++;
                    break;
                case ModerationConstants.TargetAccount:
                    accountCount++;
                    break;
            }

            await summaryRef.SetAsync(new Dictionary<string, object>
            {
                { "uid", uid },
                { "userName", userName },
                { "userEmail", userEmail },
                { "accountStatus", accountStatus },
                { "totalReportsInYear", total },
                { "postReportsCount", postCount },
                { "commentReportsCount", commentCount },
                { "accountReportsCount", accountCount },
                { "lastReportedAt", lastReportedAt },
                { "cycleStartedAt", cycleStartedAt },
                { "nextClearAt", nextClearAt }
            }, SetOptions.MergeAll);

            await entryRef.SetAsync(new Dictionary<string, object>
            {
                { "reportId", report.Id ?? string.Empty },
                { "targetType", ModerationConstants.Normalize(report.TargetType) },
                { "targetId", report.TargetId },
                { "parentPostId", report.ParentPostId ?? string.Empty },
                { "reporterId", report.ReporterId },
                { "reason", report.Reason },
                { "description", report.Description },
                { "actionTaken", actionTaken },
                { "createdAt", reportTimestamp }
            });

            await MarkReportSyncedAsync(report.Id, uid);
            return entryRef.Id;
        }

        private async Task MarkReportSyncedAsync(string? reportId, string authorUid)
        {
            if (string.IsNullOrEmpty(reportId))
                return;

            try
            {
                await _firestore.Collection(ReportsCollection).Document(reportId).UpdateAsync(new Dictionary<string, object>
                {
                    { "syncedToHistory", true },
                    { "targetAuthorId", authorUid }
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not mark report {ReportId} as synced.", reportId);
            }
        }

        private async Task UpdateHistoryActionTakenAsync(string? uid, string? historyEntryId, string actionTaken)
        {
            if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(historyEntryId))
                return;

            try
            {
                DocumentReference entryRef = _firestore
                    .Collection(ReportedUsersCollection)
                    .Document(uid)
                    .Collection(HistorySubcollection)
                    .Document(historyEntryId);

                await entryRef.UpdateAsync("actionTaken", actionTaken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not update actionTaken on history entry {EntryId} for user {Uid}.", historyEntryId, uid);
            }
        }

        /// <summary>
        /// លុបប្រវត្តិ Report ដែលមានអាយុគ្រប់ ១ ឆ្នាំចោលដោយស្វ័យប្រវត្តិ។
        /// </summary>
        public async Task<int> ClearExpiredReportHistoriesAsync()
        {
            Timestamp now = Timestamp.GetCurrentTimestamp();
            QuerySnapshot expiredSnap = await _firestore
                .Collection(ReportedUsersCollection)
                .WhereLessThanOrEqualTo("nextClearAt", now)
                .GetSnapshotAsync();

            int clearedCount = 0;
            foreach (DocumentSnapshot doc in expiredSnap.Documents)
            {
                await ClearAccountHistoryAsync(doc.Id);
                clearedCount++;
            }

            return clearedCount;
        }

        /// <summary>
        /// Clear ប្រវត្តិ Report ទាំងអស់របស់ Account មួយចោល (រក្សាស្ថានភាព Account ក្នុង users collection ដដែល)។
        /// </summary>
        public async Task ClearAccountHistoryAsync(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid))
                return;

            DocumentReference summaryRef = _firestore.Collection(ReportedUsersCollection).Document(uid);
            await DeleteCollectionInBatchesAsync(summaryRef.Collection(HistorySubcollection));
            await summaryRef.DeleteAsync();
        }

        public async Task<List<ReportedAccountHistoryItem>> GetReportedAccountsHistoryAsync(
            int threshold,
            bool includeHistoryEntries = true,
            Dictionary<string, DocumentSnapshot>? cachedUsers = null,
            QuerySnapshot? prefetchedReportedUsersSnap = null)
        {
            QuerySnapshot snapshot = prefetchedReportedUsersSnap ?? await _firestore
                .Collection(ReportedUsersCollection)
                .GetSnapshotAsync();

            DateTime nowUtc = DateTime.UtcNow;
            var activeDocs = new List<DocumentSnapshot>();
            var expiredUids = new List<string>();

            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                if (!doc.Exists)
                    continue;

                if (doc.TryGetValue("nextClearAt", out Timestamp clearTs) &&
                    clearTs.ToDateTime() <= nowUtc)
                {
                    expiredUids.Add(doc.Id);
                    continue;
                }

                activeDocs.Add(doc);
            }

            if (expiredUids.Count > 0)
            {
                await Task.WhenAll(expiredUids.Select(ClearAccountHistoryAsync));
            }

            if (activeDocs.Count == 0)
                return new List<ReportedAccountHistoryItem>();

            cachedUsers ??= new Dictionary<string, DocumentSnapshot>();

            var allUids = activeDocs.Select(doc =>
                doc.TryGetValue("uid", out string storedUid) && !string.IsNullOrEmpty(storedUid)
                    ? storedUid
                    : doc.Id);

            await BatchFetchUsersAsync(allUids, cachedUsers);

            // Only fetch 'history' subcollections when the History tab is actually open, and fetch in parallel
            var entriesByUid = new Dictionary<string, List<ReportedAccountHistoryEntry>>(StringComparer.Ordinal);
            if (includeHistoryEntries)
            {
                var historyTasks = activeDocs.Select(async doc =>
                {
                    QuerySnapshot historySnap = await doc.Reference
                        .Collection(HistorySubcollection)
                        .GetSnapshotAsync();

                    var list = historySnap.Documents
                        .Select(h => new ReportedAccountHistoryEntry
                        {
                            Id = h.Id,
                            ReportId = h.TryGetValue("reportId", out string rId) ? rId : string.Empty,
                            TargetType = h.TryGetValue("targetType", out string tType) ? tType : string.Empty,
                            TargetId = h.TryGetValue("targetId", out string tId) ? tId : string.Empty,
                            ParentPostId = h.TryGetValue("parentPostId", out string pId) && !string.IsNullOrEmpty(pId) ? pId : null,
                            ReporterId = h.TryGetValue("reporterId", out string repId) ? repId : string.Empty,
                            Reason = h.TryGetValue("reason", out string reason) ? reason : string.Empty,
                            Description = h.TryGetValue("description", out string desc) ? desc : string.Empty,
                            ActionTaken = h.TryGetValue("actionTaken", out string act) ? act : string.Empty,
                            CreatedAt = h.TryGetValue("createdAt", out Timestamp cTs) ? cTs.ToDateTime()
                string status = doc.TryGetValue("status", out string s)
                    ? ModerationConstants.Normalize(s)
                    : ModerationConstants.StatusPending;
                return ModerationConstants.ActiveReportStatuses.Contains(status);
            }).ToList();

            await UpdateStatusInBatchesAsync(activeDocs, ModerationConstants.StatusResolved);
        }

        private async Task MarkSpecificReportResolvedAsync(string reportId)
        {
            DocumentReference reportRef = _firestore.Collection(ReportsCollection).Document(reportId);
            DocumentSnapshot reportSnap = await reportRef.GetSnapshotAsync();
            if (reportSnap.Exists)
            {
                await reportRef.UpdateAsync("status", ModerationConstants.StatusResolved);
            }
        }

        private async Task UpdateStatusInBatchesAsync(List<DocumentSnapshot> docs, string newStatus)
        {
            if (docs.Count == 0)
                return;

            for (int i = 0; i < docs.Count; i += FirestoreBatchChunkSize)
            {
                WriteBatch batch = _firestore.StartBatch();
                foreach (DocumentSnapshot doc in docs.Skip(i).Take(FirestoreBatchChunkSize))
                {
                    batch.Update(doc.Reference, "status", newStatus);
                }
                await batch.CommitAsync();
            }
        }

        private async Task SyncReportedUserAccountStatusAsync(string uid, string newStatus)
        {
            DocumentReference summaryRef = _firestore.Collection(ReportedUsersCollection).Document(uid);
            DocumentSnapshot summarySnap = await summaryRef.GetSnapshotAsync();
            if (summarySnap.Exists)
            {
                await summaryRef.UpdateAsync("accountStatus", newStatus);
            }
        }

        private async Task<(string Title, string Message, string Type, string TargetId, string? PostId, string? CommentId)>
            BuildWarningNotificationDetailsAsync(string uid, string? reportId)
        {
            string targetType = ModerationConstants.TargetAccount;
            string targetId = uid;
            string? parentPostId = null;
            string reason = string.Empty;

            if (!string.IsNullOrWhiteSpace(reportId))
            {
                DocumentSnapshot reportSnap = await _firestore
                    .Collection(ReportsCollection)
                    .Document(reportId)
                    .GetSnapshotAsync();

                if (reportSnap.Exists)
                {
                    if (reportSnap.TryGetValue("targetType", out string rawType) && !string.IsNullOrWhiteSpace(rawType))
                        targetType = ModerationConstants.Normalize(rawType);

                    if (reportSnap.TryGetValue("targetId", out string rawTargetId) && !string.IsNullOrWhiteSpace(rawTargetId))
                        targetId = rawTargetId.Trim();

                    if (reportSnap.TryGetValue("parentPostId", out string rawParentPostId) && !string.IsNullOrWhiteSpace(rawParentPostId))
                        parentPostId = rawParentPostId.Trim();

                    if (reportSnap.TryGetValue("reason", out string rawReason) && !string.IsNullOrWhiteSpace(rawReason))
                        reason = rawReason.Trim();
                }
            }

            string reasonSuffix = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" (Reason: {reason})";

            if (targetType == ModerationConstants.TargetComment)
            {
                string commentText = string.Empty;
                DocumentSnapshot? commentDoc = null;

                if (!string.IsNullOrEmpty(parentPostId))
                {
                    var snap = await _firestore.Collection(PostsCollection)
                        .Document(parentPostId)
                        .Collection("comments")
                        .Document(targetId)
                        .GetSnapshotAsync();
                    if (snap.Exists)
                        commentDoc = snap;
                }

                if (commentDoc == null)
                {
                    var rootSnap = await _firestore.Collection("comments").Document(targetId).GetSnapshotAsync();
                    if (rootSnap.Exists)
                        commentDoc = rootSnap;
                }

                if (commentDoc == null)
                {
                    var cache = await GetOrLoadCommentGroupCacheAsync();
                    cache.TryGetValue(targetId, out commentDoc);
                }

                if (commentDoc != null && commentDoc.Exists)
                {
                    commentText = ExtractStringField(commentDoc, "text", "comment", "content", "message", "body", "caption", "description");
                    var parentPostRef = commentDoc.Reference.Parent?.Parent;
                    if (string.IsNullOrEmpty(parentPostId) &&
                        parentPostRef != null &&
                        parentPostRef.Parent.Id == PostsCollection)
                    {
                        parentPostId = parentPostRef.Id;
                    }
                }

                string snippet = TruncateSnippet(commentText, 80);
                string message = string.IsNullOrEmpty(snippet)
                    ? $"Your comment received a warning from the admin due to a report{reasonSuffix}."
                    : $"Your comment (\"{snippet}\") received a warning from the admin due to a report{reasonSuffix}.";

                return ("Comment Warning", message, "comment_warning", targetId, parentPostId, targetId);
            }

            if (targetType == ModerationConstants.TargetPost)
            {
                string postSnippet = string.Empty;
                DocumentSnapshot postDoc = await _firestore.Collection(PostsCollection).Document(targetId).GetSnapshotAsync();
                if (postDoc.Exists)
                {
                    string rawText = ExtractStringField(postDoc, "title", "content", "text", "caption", "description", "body");
                    postSnippet = TruncateSnippet(rawText, 80);
                }

                string message = string.IsNullOrEmpty(postSnippet)
                    ? $"Your post received a warning from the admin due to a report{reasonSuffix}."
                    : $"Your post (\"{postSnippet}\") received a warning from the admin due to a report{reasonSuffix}.";

                return ("Post Warning", message, "post_warning", targetId, targetId, null);
            }

            string accountMessage = string.IsNullOrWhiteSpace(reason)
                ? "Your account received a warning from the admin due to reported activity."
                : $"Your account received a warning from the admin due to a report{reasonSuffix}.";

            return ("Account Warning", accountMessage, "account_warning", uid, null, null);
        }

        private static string TruncateSnippet(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            string cleaned = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return cleaned.Length <= maxLength ? cleaned : cleaned[..maxLength] + "...";
        }

        private async Task SendUserNotificationAsync(
            string uid,
            string title,
            string message,
            string type,
            string targetId,
            string? postId = null,
            string? commentId = null)
        {
            DocumentReference docRef = _firestore.Collection(NotificationsCollection).Document();
            var data = new Dictionary<string, object>
            {
                { "id", docRef.Id },
                { "receiverId", uid },
                { "senderId", "admin" },
                { "userId", uid },
                { "title", title },
                { "message", message },
                { "type", type },
                { "targetId", targetId },
                { "isRead", false },
                { "senderProfileImageurl", string.Empty },
                { "createdAt", Timestamp.GetCurrentTimestamp() }
            };

            if (!string.IsNullOrWhiteSpace(postId))
            {
                data["postId"] = postId;
            }

            if (!string.IsNullOrWhiteSpace(commentId))
            {
                data["commentId"] = commentId;
            }

            await docRef.SetAsync(data);
        }

        public Task<string?> ResolveAccountUidAsync(ReportModel report) =>
            ResolveAccountUidAsync(report, null);

        public async Task<string?> ResolveAccountUidAsync(
            ReportModel report,
            Dictionary<string, string?>? commentAuthorCache)
        {
            if (!string.IsNullOrEmpty(report.TargetAuthorId))
                return report.TargetAuthorId;

            string targetType = ModerationConstants.Normalize(report.TargetType);
            if (targetType == ModerationConstants.TargetAccount)
                return report.TargetId;

            return await GetContentAuthorUidAsync(report.TargetId, targetType, report.ParentPostId, commentAuthorCache);
        }

        public Task<string?> ResolveAccountUidAsync(string targetId, string targetType, string? parentPostId = null)
        {
            var stub = new ReportModel
            {
                TargetId = targetId,
                TargetType = targetType,
                ParentPostId = parentPostId
            };
            return ResolveAccountUidAsync(stub, null);
        }

        private async Task<string?> GetContentAuthorUidAsync(
            string targetId,
            string targetType,
            string? parentPostId,
            Dictionary<string, string?>? commentAuthorCache)
        {
            try
            {
                if (targetType == ModerationConstants.TargetPost)
                {
                    DocumentSnapshot postDoc = await _firestore.Collection(PostsCollection)
                        .Document(targetId).GetSnapshotAsync();

                    return postDoc.Exists ? ExtractAuthorUid(postDoc) : null;
                }

                if (targetType == ModerationConstants.TargetComment)
                {
                    if (!string.IsNullOrEmpty(parentPostId))
                    {
                        DocumentSnapshot directComment = await _firestore.Collection(PostsCollection)
                            .Document(parentPostId)
                            .Collection("comments")
                            .Document(targetId)
                            .GetSnapshotAsync();

                        if (directComment.Exists)
                        {
                            string? uid = ExtractAuthorUid(directComment);
                            if (!string.IsNullOrEmpty(uid))
                                return uid;
                        }
                    }

                    // Check root "comments" collection in case comments are stored at root level
                    DocumentSnapshot rootComment = await _firestore.Collection("comments")
                        .Document(targetId)
                        .GetSnapshotAsync();

                    if (rootComment.Exists)
                    {
                        string? uid = ExtractAuthorUid(rootComment);
                        if (!string.IsNullOrEmpty(uid))
                            return uid;
                    }

                    // Fallback to CollectionGroup query on field "id"
                    try
                    {
                        Query commentQuery = _firestore.CollectionGroup("comments")
                            .WhereEqualTo("id", targetId)
                            .Limit(1);

                        QuerySnapshot commentSnapshot = await commentQuery.GetSnapshotAsync();
                        foreach (DocumentSnapshot commentDoc in commentSnapshot.Documents)
                        {
                            string? uid = ExtractAuthorUid(commentDoc);
                            if (!string.IsNullOrEmpty(uid))
                                return uid;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "CollectionGroup WhereEqualTo('id') lookup unavailable for comment {CommentId}.", targetId);
                    }

                    // Final fallback: scan CollectionGroup("comments") once per request/sync to match by Document ID
                    if (commentAuthorCache != null)
                    {
                        if (!commentAuthorCache.ContainsKey("__loaded__"))
                        {
                            await PopulateCommentAuthorCacheAsync(commentAuthorCache);
                        }

                        if (commentAuthorCache.TryGetValue(targetId, out string? cachedUid))
                            return cachedUid;
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed resolving author UID for {TargetType}/{TargetId}.", targetType, targetId);
                return null;
            }
        }

        private async Task PopulateCommentAuthorCacheAsync(Dictionary<string, string?> cache)
        {
            cache["__loaded__"] = null;
            try
            {
                QuerySnapshot groupSnap = await _firestore.CollectionGroup("comments").GetSnapshotAsync();
                foreach (DocumentSnapshot doc in groupSnap.Documents)
                {
                    if (!doc.Exists)
                        continue;

                    string? authorUid = ExtractAuthorUid(doc);
                    if (string.IsNullOrEmpty(authorUid))
                        continue;

                    cache[doc.Id] = authorUid;
                    if (doc.TryGetValue("id", out string idField) && !string.IsNullOrEmpty(idField))
                    {
                        cache[idField] = authorUid;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to scan CollectionGroup('comments') for author resolution.");
            }
        }

        public async Task BatchPopulateContentPreviewsAsync(
            IList<ReportCaseViewModel> cases,
            Dictionary<string, DocumentSnapshot> userDocCache)
        {
            if (cases.Count == 0)
                return;

            var docRefs = new List<DocumentReference>();
            var seenPaths = new HashSet<string>(StringComparer.Ordinal);

            void AddRef(DocumentReference docRef)
            {
                if (seenPaths.Add(docRef.Path))
                    docRefs.Add(docRef);
            }

            foreach (var c in cases)
            {
                if (c.TargetType == ModerationConstants.TargetPost && !string.IsNullOrEmpty(c.TargetId))
                {
                    AddRef(_firestore.Collection(PostsCollection).Document(c.TargetId));
                }
                else if (c.TargetType == ModerationConstants.TargetComment && !string.IsNullOrEmpty(c.TargetId))
                {
                    if (!string.IsNullOrEmpty(c.ParentPostId))
                    {
                        AddRef(_firestore.Collection(PostsCollection).Document(c.ParentPostId));
                        AddRef(_firestore.Collection(PostsCollection)
                            .Document(c.ParentPostId)
                            .Collection("comments")
                            .Document(c.TargetId));
                    }
                    AddRef(_firestore.Collection("comments").Document(c.TargetId));
                }
            }

            var docByPath = new Dictionary<string, DocumentSnapshot>(StringComparer.Ordinal);
            if (docRefs.Count > 0)
            {
                IList<DocumentSnapshot> snaps = await _firestore.GetAllSnapshotsAsync(docRefs);
                foreach (var snap in snaps)
                {
                    docByPath[snap.Reference.Path] = snap;
                }
            }

            foreach (var c in cases)
            {
                if (c.TargetType == ModerationConstants.TargetPost)
                {
                    string path = _firestore.Collection(PostsCollection).Document(c.TargetId).Path;
                    if (docByPath.TryGetValue(path, out var postSnap) && postSnap.Exists)
                    {
                        PopulatePreviewFromPost(c.Content, postSnap);
                        if (string.IsNullOrEmpty(c.AccountUid))
                            c.AccountUid = ExtractAuthorUid(postSnap);
                    }
                }
                else if (c.TargetType == ModerationConstants.TargetComment)
                {
                    DocumentSnapshot? commentSnap = null;
                    if (!string.IsNullOrEmpty(c.ParentPostId))
                    {
                        string directPath = _firestore.Collection(PostsCollection)
                            .Document(c.ParentPostId)
                            .Collection("comments")
                            .Document(c.TargetId).Path;
                        docByPath.TryGetValue(directPath, out commentSnap);

                        string parentPostPath = _firestore.Collection(PostsCollection).Document(c.ParentPostId).Path;
                        if (docByPath.TryGetValue(parentPostPath, out var parentPostSnap) && parentPostSnap.Exists)
                        {
                            c.Content.ParentPostText = ExtractStringField(parentPostSnap, "content", "text", "caption", "description", "title", "body");
                            c.Content.ParentPostImageUrl = ExtractImageUrls(parentPostSnap).FirstOrDefault() ?? string.Empty;
                        }
                    }

                    if (commentSnap == null || !commentSnap.Exists)
                    {
                        string rootPath = _firestore.Collection("comments").Document(c.TargetId).Path;
                        docByPath.TryGetValue(rootPath, out commentSnap);
                    }

                    if (commentSnap != null && commentSnap.Exists)
                    {
                        PopulatePreviewFromComment(c.Content, commentSnap);
                        if (string.IsNullOrEmpty(c.AccountUid))
                            c.AccountUid = ExtractAuthorUid(commentSnap);
                    }
                }
                else if (c.TargetType == ModerationConstants.TargetAccount)
                {
                    if (userDocCache.TryGetValue(c.TargetId, out var userSnap) && userSnap.Exists)
                    {
                        c.Content.ContentExists = true;
                        c.Content.Title = ExtractStringField(userSnap, "name", "username", "displayName");
                        c.Content.Text = ExtractStringField(userSnap, "bio", "about", "department", "Department", "major", "email");
                        c.Content.ImageUrls = ExtractImageUrls(userSnap);
                    }
                }
            }
        }

        public async Task<object> ResolveSingleCommentPreviewAsync(string commentId, string? parentPostId = null)
        {
            if (string.IsNullOrWhiteSpace(commentId))
                return new { found = false };

            DocumentSnapshot? commentDoc = null;
            if (!string.IsNullOrWhiteSpace(parentPostId))
            {
                var snap = await _firestore.Collection(PostsCollection)
                    .Document(parentPostId)
                    .Collection("comments")
                    .Document(commentId)
                    .GetSnapshotAsync();
                if (snap.Exists)
                    commentDoc = snap;
            }

            if (commentDoc == null)
            {
                var rootSnap = await _firestore.Collection("comments").Document(commentId).GetSnapshotAsync();
                if (rootSnap.Exists)
                    commentDoc = rootSnap;
            }

            if (commentDoc == null)
            {
                var cache = await GetOrLoadCommentGroupCacheAsync();
                cache.TryGetValue(commentId, out commentDoc);
            }

            if (commentDoc == null || !commentDoc.Exists)
                return new { found = false };

            var preview = new ReportedContentPreview();
            PopulatePreviewFromComment(preview, commentDoc);

            // Also resolve parent post if the comment lives under posts/{postId}/comments/{commentId}
            var parentPostRef = commentDoc.Reference.Parent?.Parent;
            string resolvedParentPostId = parentPostId ?? string.Empty;
            if (parentPostRef != null &&
                parentPostRef.Parent.Id == PostsCollection)
            {
                resolvedParentPostId = parentPostRef.Id;
                var postSnap = await parentPostRef.GetSnapshotAsync();
                if (postSnap.Exists)
                {
                    preview.ParentPostText = ExtractStringField(postSnap, "content", "text", "caption", "description", "title", "body");
                    preview.ParentPostImageUrl = ExtractImageUrls(postSnap).FirstOrDefault() ?? string.Empty;
                }
            }

            string? authorUid = ExtractAuthorUid(commentDoc);
            string authorName = string.Empty;
            string authorEmail = string.Empty;
            string authorStatus = ModerationConstants.AccountActive;

            if (!string.IsNullOrEmpty(authorUid))
            {
                var userSnap = await _firestore.Collection(UsersCollection).Document(authorUid).GetSnapshotAsync();
                if (!userSnap.Exists)
                {
                    authorStatus = ModerationConstants.AccountDeleted;
                }
                else
                {
                    authorName = ExtractStringField(userSnap, "name", "username", "displayName");
                    authorEmail = ExtractStringField(userSnap, "email");
                    authorStatus = userSnap.TryGetValue("accountStatus", out string s) && !string.IsNullOrEmpty(s)
                        ? ModerationConstants.Normalize(s)
                        : ModerationConstants.AccountActive;
                }
            }

            return new
            {
                found = true,
                text = preview.Text,
                imageUrls = preview.ImageUrls,
                parentPostId = resolvedParentPostId,
                parentPostText = preview.ParentPostText,
                parentPostImageUrl = preview.ParentPostImageUrl,
                authorUid = authorUid ?? string.Empty,
                authorName,
                authorEmail,
                authorStatus
            };
        }

        private async Task<Dictionary<string, DocumentSnapshot>> GetOrLoadCommentGroupCacheAsync()
        {
            if (_commentGroupCache != null &&
                DateTime.UtcNow - _commentGroupCachedAtUtc < CommentGroupCacheDuration)
            {
                return _commentGroupCache;
            }

            await _commentGroupLock.WaitAsync();
            try
            {
                if (_commentGroupCache != null &&
                    DateTime.UtcNow - _commentGroupCachedAtUtc < CommentGroupCacheDuration)
                {
                    return _commentGroupCache;
                }

                var dict = new Dictionary<string, DocumentSnapshot>(StringComparer.Ordinal);
                try
                {
                    QuerySnapshot groupSnap = await _firestore.CollectionGroup("comments").GetSnapshotAsync();
                    foreach (DocumentSnapshot doc in groupSnap.Documents)
                    {
                        if (!doc.Exists)
                            continue;

                        dict[doc.Id] = doc;
                        if (doc.TryGetValue("id", out string idField) && !string.IsNullOrEmpty(idField))
                        {
                            dict[idField] = doc;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Unable to load CollectionGroup('comments') cache.");
                }

                _commentGroupCache = dict;
                _commentGroupCachedAtUtc = DateTime.UtcNow;
                return _commentGroupCache;
            }
            finally
            {
                _commentGroupLock.Release();
            }
        }

        private void InvalidateCommentGroupCache()
        {
            _commentGroupCache = null;
            _commentGroupCachedAtUtc = DateTime.MinValue;
        }

        private static void PopulatePreviewFromPost(ReportedContentPreview preview, DocumentSnapshot doc)
        {
            preview.ContentExists = true;
            preview.Title = ExtractStringField(doc, "title", "subject", "headline");
            preview.Text = ExtractStringField(doc, "content", "text", "caption", "description", "body", "detail");
            preview.ImageUrls = ExtractImageUrls(doc);
            if (doc.TryGetValue("createdAt", out Timestamp ts))
                preview.ContentCreatedAt = ts.ToDateTime();
        }

        private static void PopulatePreviewFromComment(ReportedContentPreview preview, DocumentSnapshot doc)
        {
            preview.ContentExists = true;
            preview.Text = ExtractStringField(doc, "text", "comment", "content", "message", "body", "caption", "description");
            preview.ImageUrls = ExtractImageUrls(doc);
            if (doc.TryGetValue("createdAt", out Timestamp ts))
                preview.ContentCreatedAt = ts.ToDateTime();
        }

        private static string ExtractStringField(DocumentSnapshot doc, params string[] fields)
        {
            var data = doc.ToDictionary();
            foreach (string field in fields)
            {
                if (data.TryGetValue(field, out var val) && val != null)
                {
                    string str = val.ToString()?.Trim() ?? string.Empty;
                    if (!string.IsNullOrEmpty(str))
                        return str;
                }
            }
            return string.Empty;
        }

        private static List<string> ExtractImageUrls(DocumentSnapshot doc)
        {
            var urls = new List<string>();
            var data = doc.ToDictionary();

            string[] arrayFields = { "imageUrls", "images", "mediaUrls", "attachments", "photos" };
            foreach (string field in arrayFields)
            {
                if (data.TryGetValue(field, out var arrObj) && arrObj is IEnumerable<object> items)
                {
                    foreach (var item in items)
                    {
                        string? url = item?.ToString()?.Trim();
                        if (!string.IsNullOrEmpty(url) && !urls.Contains(url))
                            urls.Add(url);
                    }
                }
            }

            string[] singleFields =
            {
                "imageUrl", "image", "imgUrl", "photoUrl", "photoURL",
                "mediaUrl", "attachmentUrl", "thumbnailUrl", "profileImage",
                "profileImageUrl", "avatarUrl"
            };
            foreach (string field in singleFields)
            {
                if (data.TryGetValue(field, out var val) && val != null)
                {
                    string url = val.ToString()?.Trim() ?? string.Empty;
                    if (!string.IsNullOrEmpty(url) && !urls.Contains(url))
                        urls.Add(url);
                }
            }

            return urls;
        }

        private static string? ExtractAuthorUid(DocumentSnapshot doc)
        {
            string[] candidateFields = { "authorId", "userId", "uid", "ownerId", "userUid", "createdById", "user_id" };
            foreach (string field in candidateFields)
            {
                if (doc.TryGetValue(field, out string value) && !string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }
            return null;
        }

        private SemaphoreSlim GetSubmitLock(string reporterId, string targetId, string targetType)
        {
            int hash = HashCode.Combine(reporterId, targetId, targetType);
            int index = (hash & int.MaxValue) % _submitLocks.Length;
            return _submitLocks[index];
        }

        private static int ReadInt(DocumentSnapshot doc, string field, int fallback = 0)
        {
            if (!doc.ContainsField(field))
                return fallback;

            object raw = doc.GetValue<object>(field);
            return raw switch
            {
                int i => i,
                long l => (int)l,
                double d => (int)d,
                _ => fallback
            };
        }
    }
>>>>>>> 157dc781041b6af001c70477013b4f23f859c2d0
}