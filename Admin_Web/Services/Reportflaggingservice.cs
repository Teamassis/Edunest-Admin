
using System;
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

        private static readonly TimeZoneInfo CambodiaTimeZone = ResolveCambodiaTimeZone();

        private readonly FirestoreDb _firestore;
        private readonly ILogger<ReportFlaggingService> _logger;

        private readonly SemaphoreSlim[] _targetLocks = Enumerable
            .Range(0, 64)
            .Select(_ => new SemaphoreSlim(1, 1))
            .ToArray();

        private readonly SemaphoreSlim[] _userHistoryLocks = Enumerable
            .Range(0, 64)
            .Select(_ => new SemaphoreSlim(1, 1))
            .ToArray();

        private readonly SemaphoreSlim _thresholdLock = new(1, 1);
        private int? _cachedThreshold;
        private DateTime _thresholdCachedAtUtc = DateTime.MinValue;
        private static readonly TimeSpan ThresholdCacheDuration = TimeSpan.FromSeconds(15);

        public ReportFlaggingService(
            FirebaseService firebaseService,
            ILogger<ReportFlaggingService> logger)
        {
            _firestore = firebaseService.Firestore;
            _logger = logger;
        }

        // =========================================================
        // TIMEZONE & CALENDAR YEAR HELPERS (1/1 - 31/12)
        // =========================================================

        public static TimeZoneInfo GetCambodiaTimeZone() => CambodiaTimeZone;

        private static TimeZoneInfo ResolveCambodiaTimeZone()
        {
            foreach (string id in new[] { "Asia/Phnom_Penh", "SE Asia Standard Time" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }

            return TimeZoneInfo.CreateCustomTimeZone(
                "Cambodia",
                TimeSpan.FromHours(7),
                "Cambodia Standard Time",
                "Cambodia Standard Time");
        }

        public static DateTime ToCambodiaTime(DateTime utcDateTime)
        {
            DateTime utc = utcDateTime.Kind == DateTimeKind.Utc
                ? utcDateTime
                : DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, CambodiaTimeZone);
        }

        private static Timestamp GetYearStartTimestampUtc(int calendarYear)
        {
            DateTime localStart = new DateTime(calendarYear, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
            DateTime utcStart = TimeZoneInfo.ConvertTimeToUtc(localStart, CambodiaTimeZone);
            return Timestamp.FromDateTime(utcStart);
        }

        private static Timestamp GetNextYearStartTimestampUtc(int calendarYear)
        {
            DateTime localNextStart = new DateTime(calendarYear + 1, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
            DateTime utcNextStart = TimeZoneInfo.ConvertTimeToUtc(localNextStart, CambodiaTimeZone);
            return Timestamp.FromDateTime(utcNextStart);
        }

        private static bool IsSummaryExpiredForCalendarYear(DocumentSnapshot doc, int currentCambodiaYear, DateTime nowUtc)
        {
            if (doc.ContainsField("cycleYear"))
            {
                int storedYear = ReadInt(doc, "cycleYear", 0);
                if (storedYear > 0 && storedYear < currentCambodiaYear)
                    return true;
            }

            if (doc.TryGetValue("nextClearAt", out Timestamp clearTs) &&
                clearTs.ToDateTime() <= nowUtc)
            {
                return true;
            }

            if (doc.TryGetValue("lastReportedAt", out Timestamp lastTs) &&
                ToCambodiaTime(lastTs.ToDateTime()).Year < currentCambodiaYear)
            {
                return true;
            }

            if (doc.TryGetValue("cycleStartedAt", out Timestamp startTs) &&
                ToCambodiaTime(startTs.ToDateTime()).Year < currentCambodiaYear)
            {
                return true;
            }

            return false;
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

            await EvaluateAllActiveReportsAsync();
        }

        // =========================================================
        // REAL-TIME FIRESTORE LISTENER FOR DIRECT FLUTTER REPORTS
        // =========================================================

        public async Task RunRealtimeReportListenerAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                FirestoreChangeListener? listener = null;
                try
                {
                    listener = _firestore.Collection(ReportsCollection).Listen(async (snapshot, ct) =>
                    {
                        try
                        {
                            var candidates = new List<ReportModel>();
                            foreach (DocumentChange change in snapshot.Changes)
                            {
                                if (change.ChangeType == DocumentChange.Type.Removed)
                                    continue;

                                ReportModel? model = ExtractReportFromSnapshot(change.Document);
                                if (model == null)
                                    continue;

                                bool needsSync = model.SyncedToHistory != true;
                                bool isActive = ModerationConstants.ActiveReportStatuses.Contains(model.Status);

                                if (needsSync || isActive)
                                {
                                    candidates.Add(model);
                                }
                            }

                            if (candidates.Count > 0)
                            {
                                await ProcessReportsForHistoryAndAutoActionAsync(candidates);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Error processing Firestore report snapshot change.");
                        }
                    }, stoppingToken);

                    await listener.ListenerTask;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Firestore reports listener disconnected. Reconnecting in 5 seconds...");
                }
                finally
                {
                    if (listener != null)
                    {
                        try
                        {
                            await listener.StopAsync(CancellationToken.None);
                        }
                        catch
                        {
                            // Ignore cleanup errors on already-faulted listener
                        }
                    }
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        public async Task<bool> ProcessReportsForHistoryAndAutoActionAsync(IList<ReportModel> reports)
        {
            if (reports == null || reports.Count == 0)
                return false;

            await SyncReportsToHistoryAsync(reports);
            return await EvaluateActiveReportsFromListAsync(reports);
        }

        public async Task<bool> EvaluateAllActiveReportsAsync()
        {
            QuerySnapshot snapshot = await _firestore.Collection(ReportsCollection).GetSnapshotAsync();
            var activeReports = new List<ReportModel>();

            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                ReportModel? model = ExtractReportFromSnapshot(doc);
                if (model != null && ModerationConstants.ActiveReportStatuses.Contains(model.Status))
                {
                    activeReports.Add(model);
                }
            }

            if (activeReports.Count == 0)
                return false;

            await SyncReportsToHistoryAsync(activeReports);
            return await EvaluateActiveReportsFromListAsync(activeReports);
        }

        public async Task<bool> EvaluateActiveReportsFromListAsync(IEnumerable<ReportModel> reports)
        {
            var distinctTargets = reports
                .Where(r => !string.IsNullOrEmpty(r.TargetId) &&
                            ModerationConstants.AllowedTargetTypes.Contains(r.TargetType) &&
                            ModerationConstants.ActiveReportStatuses.Contains(r.Status))
                .GroupBy(r => (r.TargetType, r.TargetId))
                .Select(g => g.First())
                .ToList();

            bool anyActionApplied = false;
            foreach (ReportModel targetReport in distinctTargets)
            {
                if (await CheckAndApplyAutoActionAsync(targetReport))
                {
                    anyActionApplied = true;
                }
            }

            return anyActionApplied;
        }

        public ReportModel? ExtractReportFromSnapshot(DocumentSnapshot doc)
        {
            if (!doc.Exists)
                return null;

            string[] authorAliases = { "reportedUserId", "reportedUid", "targetUid", "authorId", "userId" };

            try
            {
                ReportModel model = doc.ConvertTo<ReportModel>();
                model.TargetType = ModerationConstants.Normalize(model.TargetType);

                // Ignore unsupported target types (e.g., legacy comment reports)
                if (!ModerationConstants.AllowedTargetTypes.Contains(model.TargetType))
                    return null;

                model.Status = string.IsNullOrWhiteSpace(model.Status)
                    ? ModerationConstants.StatusPending
                    : ModerationConstants.Normalize(model.Status);

                if (string.IsNullOrWhiteSpace(model.ReporterId))
                {
                    foreach (string alias in new[] { "reportedBy", "reporterUid" })
                    {
                        if (doc.TryGetValue(alias, out string val) && !string.IsNullOrWhiteSpace(val))
                        {
                            model.ReporterId = val.Trim();
                            break;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(model.TargetAuthorId))
                {
                    foreach (string alias in authorAliases)
                    {
                        if (doc.TryGetValue(alias, out string val) && !string.IsNullOrWhiteSpace(val))
                        {
                            model.TargetAuthorId = val.Trim();
                            break;
                        }
                    }
                }

                if (model.CreatedAt.ToDateTime() <= DateTime.UnixEpoch)
                {
                    model.CreatedAt = doc.CreateTime ?? Timestamp.GetCurrentTimestamp();
                }

                return model;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Skipping malformed report document {DocId}.", doc.Id);
                return null;
            }
        }

        // =========================================================
        // SUBMIT REPORT & AUTO-FLAGGING
        // =========================================================

        public async Task<bool> SubmitReportAsync(ReportModel report)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));

            report.ReporterId = (report.ReporterId ?? string.Empty).Trim();
            report.TargetId = (report.TargetId ?? string.Empty).Trim();
            report.TargetType = ModerationConstants.Normalize(report.TargetType);
            report.TargetAuthorId = string.IsNullOrWhiteSpace(report.TargetAuthorId) ? null : report.TargetAuthorId.Trim();
            report.Reason = (report.Reason ?? string.Empty).Trim();
            report.Description = (report.Description ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(report.ReporterId))
                throw new ArgumentException("ReporterId is required.", nameof(report));

            if (string.IsNullOrEmpty(report.TargetId))
                throw new ArgumentException("TargetId is required.", nameof(report));

            if (!ModerationConstants.AllowedTargetTypes.Contains(report.TargetType))
                throw new ArgumentException("TargetType must be 'post' or 'account'.", nameof(report));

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

            SemaphoreSlim targetLock = GetTargetLock(report.TargetId, report.TargetType);
            await targetLock.WaitAsync();
            try
            {
                QuerySnapshot duplicateSnapshot = await _firestore.Collection(ReportsCollection)
                    .WhereEqualTo("reporterId", report.ReporterId)
                    .WhereEqualTo("targetId", report.TargetId)
                    .GetSnapshotAsync();

                bool hasDuplicate = duplicateSnapshot.Documents.Any(doc =>
                {
                    string docType = doc.TryGetValue("targetType", out string tt)
                        ? ModerationConstants.Normalize(tt)
                        : string.Empty;
                    if (docType != report.TargetType)
                        return false;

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
                report.SyncedToHistory = false;

                DocumentReference addedDoc = await _firestore.Collection(ReportsCollection).AddAsync(report);
                report.Id = addedDoc.Id;

                string? historyEntryId = null;
                if (!string.IsNullOrEmpty(report.TargetAuthorId))
                {
                    historyEntryId = await RecordReportHistoryAsync(report.TargetAuthorId, report);
                }

                await CheckAndApplyAutoActionCoreAsync(report, historyEntryId);
                return true;
            }
            finally
            {
                targetLock.Release();
            }
        }

        public async Task<int> GetDistinctReporterCountAsync(string targetId, string targetType)
        {
            string normalizedType = ModerationConstants.Normalize(targetType);
            QuerySnapshot snapshot = await _firestore.Collection(ReportsCollection)
                .WhereEqualTo("targetId", targetId)
                .GetSnapshotAsync();

            var distinctReporters = new HashSet<string>(StringComparer.Ordinal);
            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                string docType = doc.TryGetValue("targetType", out string tt)
                    ? ModerationConstants.Normalize(tt)
                    : string.Empty;
                if (docType != normalizedType)
                    continue;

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

        public async Task<bool> CheckAndApplyAutoActionAsync(ReportModel report, string? historyEntryId = null)
        {
            string targetType = ModerationConstants.Normalize(report.TargetType);
            if (!ModerationConstants.AllowedTargetTypes.Contains(targetType))
                return false;

            SemaphoreSlim targetLock = GetTargetLock(report.TargetId, targetType);
            await targetLock.WaitAsync();
            try
            {
                return await CheckAndApplyAutoActionCoreAsync(report, historyEntryId);
            }
            finally
            {
                targetLock.Release();
            }
        }

        private async Task<bool> CheckAndApplyAutoActionCoreAsync(ReportModel report, string? historyEntryId = null)
        {
            string targetType = ModerationConstants.Normalize(report.TargetType);
            if (!ModerationConstants.AllowedTargetTypes.Contains(targetType))
                return false;

            int threshold = await GetReportThresholdAsync();
            int reporterCount = await GetDistinctReporterCountAsync(report.TargetId, targetType);

            if (reporterCount < threshold)
                return false;

            string? authorUid = await ResolveAccountUidAsync(report);
            authorUid = await EnsureTargetReportsSyncedToHistoryAsync(report.TargetId, targetType, authorUid);

            if (targetType == ModerationConstants.TargetPost)
            {
                bool deleted = await DeletePostAsync(report.TargetId);
                if (deleted)
                {
                    await MarkTargetReportsStatusAsync(report.TargetId, targetType, ModerationConstants.StatusResolved, onlyActive: true);
                    await UpdateTargetHistoryActionTakenAsync(authorUid, report.TargetId, targetType, historyEntryId, "Auto-deleted post");

                    if (!string.IsNullOrEmpty(authorUid))
                    {
                        await SendUserNotificationAsync(
                            uid: authorUid,
                            title: "Post Removed",
                            message: $"Your post was automatically deleted after receiving {threshold} or more reports from users.",
                            type: "post_deleted",
                            targetId: report.TargetId);
                    }

                    return true;
                }
            }
            else if (targetType == ModerationConstants.TargetAccount && !string.IsNullOrEmpty(authorUid))
            {
                bool changed = false;
                DocumentSnapshot userDoc = await _firestore.Collection(UsersCollection).Document(authorUid).GetSnapshotAsync();
                if (userDoc.Exists)
                {
                    string currentStatus = userDoc.TryGetValue("accountStatus", out string s)
                        ? ModerationConstants.Normalize(s)
                        : ModerationConstants.AccountActive;

                    if (currentStatus != ModerationConstants.AccountDisabled &&
                        currentStatus != ModerationConstants.AccountDeleted)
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

                        await UpdateTargetHistoryActionTakenAsync(authorUid, report.TargetId, targetType, historyEntryId, "Auto-disabled account");
                        changed = true;
                    }
                }

                int updatedPending = await MarkPendingTargetReportsReviewedAsync(report.TargetId, targetType);
                if (updatedPending > 0 && !changed)
                {
                    await UpdateTargetHistoryActionTakenAsync(authorUid, report.TargetId, targetType, historyEntryId, "Auto-disabled account");
                    changed = true;
                }

                return changed;
            }

            return false;
        }

        private async Task<string?> EnsureTargetReportsSyncedToHistoryAsync(
            string targetId,
            string targetType,
            string? knownAuthorUid)
        {
            QuerySnapshot snap = await _firestore.Collection(ReportsCollection)
                .WhereEqualTo("targetId", targetId)
                .GetSnapshotAsync();

            var targetReports = new List<ReportModel>();
            foreach (DocumentSnapshot doc in snap.Documents)
            {
                ReportModel? model = ExtractReportFromSnapshot(doc);
                if (model != null && model.TargetType == targetType)
                {
                    targetReports.Add(model);
                }
            }

            if (targetReports.Count == 0)
                return knownAuthorUid;

            string? authorUid = !string.IsNullOrEmpty(knownAuthorUid)
                ? knownAuthorUid
                : targetReports.Select(r => r.TargetAuthorId).FirstOrDefault(u => !string.IsNullOrEmpty(u));

            if (string.IsNullOrEmpty(authorUid) && targetType == ModerationConstants.TargetAccount)
                authorUid = targetId;

            if (string.IsNullOrEmpty(authorUid))
                return null;

            foreach (var r in targetReports)
            {
                if (string.IsNullOrEmpty(r.TargetAuthorId))
                {
                    r.TargetAuthorId = authorUid;
                }
            }

            await SyncReportsToHistoryAsync(targetReports);
            return authorUid;
        }

        // =========================================================
        // REPORTED USER HISTORY & ANNUAL RESET (1/1 - 31/12)
        // =========================================================

        public async Task BatchResolveMissingAuthorsAsync(IList<ReportModel> reports)
        {
            var targetsToResolve = reports
                .Where(r => string.IsNullOrEmpty(r.TargetAuthorId) &&
                            r.TargetType == ModerationConstants.TargetPost &&
                            r.SyncedToHistory != true)
                .ToList();

            if (targetsToResolve.Count == 0)
                return;

            var docRefs = targetsToResolve
                .Select(r => r.TargetId)
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.Ordinal)
                .Select(id => _firestore.Collection(PostsCollection).Document(id))
                .ToList();

            if (docRefs.Count == 0)
                return;

            var authorByPostId = new Dictionary<string, string?>(StringComparer.Ordinal);
            IList<DocumentSnapshot> snapshots = await _firestore.GetAllSnapshotsAsync(docRefs);
            foreach (DocumentSnapshot snap in snapshots)
            {
                if (snap.Exists)
                {
                    authorByPostId[snap.Id] = ExtractAuthorUid(snap);
                }
            }

            foreach (var r in targetsToResolve)
            {
                if (authorByPostId.TryGetValue(r.TargetId, out string? uid) && !string.IsNullOrEmpty(uid))
                {
                    r.TargetAuthorId = uid;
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

        public async Task SyncReportsToHistoryAsync(
            IList<ReportModel> reports,
            Dictionary<string, DocumentSnapshot>? userCache = null,
            bool forceResync = false)
        {
            int currentCambodiaYear = ToCambodiaTime(DateTime.UtcNow).Year;
            userCache ??= new Dictionary<string, DocumentSnapshot>();

            var expiredYearReportIds = new List<string>();
            var pendingSync = new List<ReportModel>();

            foreach (ReportModel r in reports)
            {
                if (string.IsNullOrEmpty(r.Id))
                    continue;

                if (!ModerationConstants.AllowedTargetTypes.Contains(r.TargetType))
                    continue;

                if (!forceResync && r.SyncedToHistory == true)
                    continue;

                DateTime createdUtc = r.CreatedAt.ToDateTime();
                if (createdUtc > DateTime.UnixEpoch && ToCambodiaTime(createdUtc).Year < currentCambodiaYear)
                {
                    if (r.SyncedToHistory != true)
                        expiredYearReportIds.Add(r.Id);
                    continue;
                }

                pendingSync.Add(r);
            }

            if (expiredYearReportIds.Count > 0)
            {
                await MarkReportsSyncedFlagBatchAsync(expiredYearReportIds);
            }

            if (pendingSync.Count == 0)
                return;

            await BatchResolveMissingAuthorsAsync(pendingSync);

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

            if (unresolvableReportIds.Count > 0)
            {
                await MarkReportsSyncedFlagBatchAsync(unresolvableReportIds);
            }
        }

        private async Task MarkReportsSyncedFlagBatchAsync(List<string> reportIds)
        {
            for (int i = 0; i < reportIds.Count; i += FirestoreBatchChunkSize)
            {
                WriteBatch batch = _firestore.StartBatch();
                foreach (string id in reportIds.Skip(i).Take(FirestoreBatchChunkSize))
                {
                    batch.Update(_firestore.Collection(ReportsCollection).Document(id), "syncedToHistory", true);
                }
                await batch.CommitAsync();
            }
        }

        private async Task<string?> RecordReportHistoryAsync(
            string uid,
            ReportModel report,
            string actionTaken = "Recorded",
            Dictionary<string, DocumentSnapshot>? userCache = null)
        {
            SemaphoreSlim userLock = GetUserHistoryLock(uid);
            await userLock.WaitAsync();
            try
            {
                Timestamp now = Timestamp.GetCurrentTimestamp();
                DateTime nowUtc = now.ToDateTime();
                Timestamp reportTimestamp = report.CreatedAt.ToDateTime() > DateTime.UnixEpoch
                    ? report.CreatedAt
                    : now;
                DateTime reportUtc = reportTimestamp.ToDateTime();

                int currentCambodiaYear = ToCambodiaTime(nowUtc).Year;
                int reportCambodiaYear = ToCambodiaTime(reportUtc).Year;

                if (reportCambodiaYear < currentCambodiaYear)
                {
                    await MarkReportSyncedAsync(report.Id, uid);
                    report.SyncedToHistory = true;
                    return null;
                }

                DocumentReference summaryRef = _firestore.Collection(ReportedUsersCollection).Document(uid);
                DocumentReference entryRef = !string.IsNullOrEmpty(report.Id)
                    ? summaryRef.Collection(HistorySubcollection).Document(report.Id)
                    : summaryRef.Collection(HistorySubcollection).Document();

                DocumentSnapshot summarySnap = await summaryRef.GetSnapshotAsync();
                bool startNewCycle = !summarySnap.Exists;

                if (summarySnap.Exists && IsSummaryExpiredForCalendarYear(summarySnap, currentCambodiaYear, nowUtc))
                {
                    await ClearAccountHistoryAsync(uid);
                    startNewCycle = true;
                }
                else if (!string.IsNullOrEmpty(report.Id))
                {
                    DocumentSnapshot existingEntry = await entryRef.GetSnapshotAsync();
                    if (existingEntry.Exists)
                    {
                        await MarkReportSyncedAsync(report.Id, uid);
                        report.SyncedToHistory = true;
                        return entryRef.Id;
                    }
                }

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
                int accountCount = 0;

                // Annual cycle always spans 01/01/YYYY - 31/12/YYYY (clears on 01/01/(YYYY+1))
                Timestamp cycleStartedAt = GetYearStartTimestampUtc(reportCambodiaYear);
                Timestamp nextClearAt = GetNextYearStartTimestampUtc(reportCambodiaYear);
                Timestamp lastReportedAt = reportTimestamp;

                if (!startNewCycle && summarySnap.Exists)
                {
                    total = ReadInt(summarySnap, "totalReportsInYear");
                    postCount = ReadInt(summarySnap, "postReportsCount");
                    accountCount = ReadInt(summarySnap, "accountReportsCount");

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
                    { "accountReportsCount", accountCount },
                    { "lastReportedAt", lastReportedAt },
                    { "cycleYear", reportCambodiaYear },
                    { "cycleStartedAt", cycleStartedAt },
                    { "nextClearAt", nextClearAt }
                }, SetOptions.MergeAll);

                await entryRef.SetAsync(new Dictionary<string, object>
                {
                    { "reportId", report.Id ?? string.Empty },
                    { "targetType", ModerationConstants.Normalize(report.TargetType) },
                    { "targetId", report.TargetId },
                    { "reporterId", report.ReporterId },
                    { "reason", report.Reason },
                    { "description", report.Description },
                    { "actionTaken", actionTaken },
                    { "createdAt", reportTimestamp }
                });

                await MarkReportSyncedAsync(report.Id, uid);
                report.SyncedToHistory = true;
                return entryRef.Id;
            }
            finally
            {
                userLock.Release();
            }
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

        private async Task UpdateTargetHistoryActionTakenAsync(
            string? uid,
            string targetId,
            string targetType,
            string? historyEntryId,
            string actionTaken)
        {
            if (string.IsNullOrEmpty(uid))
                return;

            try
            {
                CollectionReference historyCol = _firestore
                    .Collection(ReportedUsersCollection)
                    .Document(uid)
                    .Collection(HistorySubcollection);

                QuerySnapshot snap = await historyCol
                    .WhereEqualTo("targetId", targetId)
                    .GetSnapshotAsync();

                var docsToUpdate = snap.Documents.Where(d =>
                {
                    string t = d.TryGetValue("targetType", out string rawType)
                        ? ModerationConstants.Normalize(rawType)
                        : string.Empty;
                    return t == targetType;
                }).ToList();

                if (docsToUpdate.Count > 0)
                {
                    for (int i = 0; i < docsToUpdate.Count; i += FirestoreBatchChunkSize)
                    {
                        WriteBatch batch = _firestore.StartBatch();
                        foreach (DocumentSnapshot doc in docsToUpdate.Skip(i).Take(FirestoreBatchChunkSize))
                        {
                            batch.Update(doc.Reference, "actionTaken", actionTaken);
                        }
                        await batch.CommitAsync();
                    }
                }
                else if (!string.IsNullOrEmpty(historyEntryId))
                {
                    await historyCol.Document(historyEntryId).UpdateAsync("actionTaken", actionTaken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not update actionTaken on history entries for user {Uid} / target {TargetId}.", uid, targetId);
            }
        }

        public async Task<int> ClearExpiredReportHistoriesAsync()
        {
            DateTime nowUtc = DateTime.UtcNow;
            int currentCambodiaYear = ToCambodiaTime(nowUtc).Year;

            QuerySnapshot snapshot = await _firestore
                .Collection(ReportedUsersCollection)
                .GetSnapshotAsync();

            var expiredUids = new List<string>();
            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                if (!doc.Exists)
                    continue;

                if (IsSummaryExpiredForCalendarYear(doc, currentCambodiaYear, nowUtc))
                {
                    expiredUids.Add(doc.Id);
                }
            }

            if (expiredUids.Count > 0)
            {
                await Task.WhenAll(expiredUids.Select(ClearAccountHistoryAsync));
            }

            return expiredUids.Count;
        }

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
            int currentCambodiaYear = ToCambodiaTime(nowUtc).Year;
            var activeDocs = new List<DocumentSnapshot>();
            var expiredUids = new List<string>();

            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                if (!doc.Exists)
                    continue;

                if (IsSummaryExpiredForCalendarYear(doc, currentCambodiaYear, nowUtc))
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
                            TargetType = h.TryGetValue("targetType", out string tType) ? ModerationConstants.Normalize(tType) : string.Empty,
                            TargetId = h.TryGetValue("targetId", out string tId) ? tId : string.Empty,
                            ReporterId = h.TryGetValue("reporterId", out string repId) ? repId : string.Empty,
                            Reason = h.TryGetValue("reason", out string reason) ? reason : string.Empty,
                            Description = h.TryGetValue("description", out string desc) ? desc : string.Empty,
                            ActionTaken = h.TryGetValue("actionTaken", out string act) ? act : string.Empty,
                            CreatedAt = h.TryGetValue("createdAt", out Timestamp cTs) ? cTs.ToDateTime() : DateTime.MinValue
                        })
                        .Where(e => ModerationConstants.AllowedTargetTypes.Contains(e.TargetType))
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

                int postCount = ReadInt(doc, "postReportsCount");
                int accountCount = ReadInt(doc, "accountReportsCount");
                int totalInYear = ReadInt(doc, "totalReportsInYear");

                DateTime? lastReportedAt = doc.TryGetValue("lastReportedAt", out Timestamp lastTs) ? lastTs.ToDateTime() : null;
                DateTime? cycleStartedAt = doc.TryGetValue("cycleStartedAt", out Timestamp startTs) ? startTs.ToDateTime() : null;
                DateTime? nextClearAt = doc.TryGetValue("nextClearAt", out Timestamp nextTs) ? nextTs.ToDateTime() : null;

                if (!doc.ContainsField("cycleYear"))
                {
                    int refYear = lastReportedAt.HasValue
                        ? ToCambodiaTime(lastReportedAt.Value).Year
                        : currentCambodiaYear;
                    cycleStartedAt = GetYearStartTimestampUtc(refYear).ToDateTime();
                    nextClearAt = GetNextYearStartTimestampUtc(refYear).ToDateTime();
                }

                entriesByUid.TryGetValue(doc.Id, out var entries);

                items.Add(new ReportedAccountHistoryItem
                {
                    Uid = uid,
                    UserName = userName,
                    UserEmail = userEmail,
                    AccountStatus = accountStatus,
                    TotalReportsInYear = totalInYear,
                    PostReportsCount = postCount,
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
                    var (warnTitle, warnMessage, warnType, warnTargetId, warnPostId) =
                        await BuildWarningNotificationDetailsAsync(uid, reportId);

                    await SendUserNotificationAsync(
                        uid: uid,
                        title: warnTitle,
                        message: warnMessage,
                        type: warnType,
                        targetId: warnTargetId,
                        postId: warnPostId);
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
            string? knownAuthorUid = null)
        {
            if (string.IsNullOrWhiteSpace(targetId))
                throw new ArgumentException("TargetId is required.", nameof(targetId));

            string normalizedType = ModerationConstants.Normalize(targetType);
            if (normalizedType != ModerationConstants.TargetPost)
                return false;

            string? authorUid = !string.IsNullOrWhiteSpace(knownAuthorUid)
                ? knownAuthorUid
                : await ResolveAccountUidAsync(targetId, normalizedType);

            await EnsureTargetReportsSyncedToHistoryAsync(targetId, normalizedType, authorUid);

            bool deleted = await DeletePostAsync(targetId);

            await MarkTargetReportsStatusAsync(targetId, normalizedType, ModerationConstants.StatusResolved, onlyActive: true);

            if (deleted && !string.IsNullOrEmpty(authorUid))
            {
                await SendUserNotificationAsync(
                    uid: authorUid,
                    title: "Post Removed",
                    message: "Your post was removed by an admin for violating community standards.",
                    type: "post_deleted",
                    targetId: targetId);
            }

            return deleted;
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
                .GetSnapshotAsync();

            var docsToUpdate = snap.Documents.Where(doc =>
            {
                string docType = doc.TryGetValue("targetType", out string tt)
                    ? ModerationConstants.Normalize(tt)
                    : string.Empty;
                if (docType != normalizedType)
                    return false;

                string status = doc.TryGetValue("status", out string s)
                    ? ModerationConstants.Normalize(s)
                    : ModerationConstants.StatusPending;

                if (status == newStatus)
                    return false;

                if (!onlyActive)
                    return true;

                return ModerationConstants.ActiveReportStatuses.Contains(status);
            }).ToList();

            await UpdateStatusInBatchesAsync(docsToUpdate, newStatus);
        }

        private async Task<int> MarkPendingTargetReportsReviewedAsync(string targetId, string targetType)
        {
            string normalizedType = ModerationConstants.Normalize(targetType);
            QuerySnapshot snap = await _firestore.Collection(ReportsCollection)
                .WhereEqualTo("targetId", targetId)
                .GetSnapshotAsync();

            var pendingDocs = snap.Documents.Where(doc =>
            {
                string docType = doc.TryGetValue("targetType", out string tt)
                    ? ModerationConstants.Normalize(tt)
                    : string.Empty;
                if (docType != normalizedType)
                    return false;

                string status = doc.TryGetValue("status", out string s)
                    ? ModerationConstants.Normalize(s)
                    : ModerationConstants.StatusPending;

                return status == ModerationConstants.StatusPending;
            }).ToList();

            await UpdateStatusInBatchesAsync(pendingDocs, ModerationConstants.StatusReviewed);
            return pendingDocs.Count;
        }

        private async Task MarkAuthorReportsResolvedAsync(string authorUid)
        {
            QuerySnapshot snap = await _firestore.Collection(ReportsCollection)
                .WhereEqualTo("targetAuthorId", authorUid)
                .GetSnapshotAsync();

            var activeDocs = snap.Documents.Where(doc =>
            {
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

        private async Task<(string Title, string Message, string Type, string TargetId, string? PostId)>
            BuildWarningNotificationDetailsAsync(string uid, string? reportId)
        {
            string targetType = ModerationConstants.TargetAccount;
            string targetId = uid;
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

                    if (reportSnap.TryGetValue("reason", out string rawReason) && !string.IsNullOrWhiteSpace(rawReason))
                        reason = rawReason.Trim();
                }
            }

            string reasonSuffix = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" (Reason: {reason})";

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

                return ("Post Warning", message, "post_warning", targetId, targetId);
            }

            string accountMessage = string.IsNullOrWhiteSpace(reason)
                ? "Your account received a warning from the admin due to reported activity."
                : $"Your account received a warning from the admin due to a report{reasonSuffix}.";

            return ("Account Warning", accountMessage, "account_warning", uid, null);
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
            string? postId = null)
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

            await docRef.SetAsync(data);
        }

        public async Task<string?> ResolveAccountUidAsync(ReportModel report)
        {
            if (!string.IsNullOrEmpty(report.TargetAuthorId))
                return report.TargetAuthorId;

            string targetType = ModerationConstants.Normalize(report.TargetType);
            if (targetType == ModerationConstants.TargetAccount)
                return report.TargetId;

            if (targetType == ModerationConstants.TargetPost)
            {
                try
                {
                    DocumentSnapshot postDoc = await _firestore.Collection(PostsCollection)
                        .Document(report.TargetId).GetSnapshotAsync();

                    return postDoc.Exists ? ExtractAuthorUid(postDoc) : null;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed resolving author UID for post/{TargetId}.", report.TargetId);
                }
            }

            return null;
        }

        public Task<string?> ResolveAccountUidAsync(string targetId, string targetType)
        {
            var stub = new ReportModel
            {
                TargetId = targetId,
                TargetType = targetType
            };
            return ResolveAccountUidAsync(stub);
        }

        public async Task BatchPopulateContentPreviewsAsync(
            IList<ReportCaseViewModel> cases,
            Dictionary<string, DocumentSnapshot> userDocCache)
        {
            if (cases.Count == 0)
                return;

            var postRefs = cases
                .Where(c => c.TargetType == ModerationConstants.TargetPost && !string.IsNullOrEmpty(c.TargetId))
                .Select(c => c.TargetId)
                .Distinct(StringComparer.Ordinal)
                .Select(id => _firestore.Collection(PostsCollection).Document(id))
                .ToList();

            var postById = new Dictionary<string, DocumentSnapshot>(StringComparer.Ordinal);
            if (postRefs.Count > 0)
            {
                IList<DocumentSnapshot> snaps = await _firestore.GetAllSnapshotsAsync(postRefs);
                foreach (var snap in snaps)
                {
                    postById[snap.Id] = snap;
                }
            }

            foreach (var c in cases)
            {
                if (c.TargetType == ModerationConstants.TargetPost)
                {
                    if (postById.TryGetValue(c.TargetId, out var postSnap) && postSnap.Exists)
                    {
                        PopulatePreviewFromPost(c.Content, postSnap);
                        if (string.IsNullOrEmpty(c.AccountUid))
                            c.AccountUid = ExtractAuthorUid(postSnap);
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

        private static void PopulatePreviewFromPost(ReportedContentPreview preview, DocumentSnapshot doc)
        {
            preview.ContentExists = true;
            preview.Title = ExtractStringField(doc, "title", "subject", "headline");
            preview.Text = ExtractStringField(doc, "content", "text", "caption", "description", "body", "detail");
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

        private SemaphoreSlim GetTargetLock(string targetId, string targetType)
        {
            int hash = HashCode.Combine(targetId, ModerationConstants.Normalize(targetType));
            int index = (hash & int.MaxValue) % _targetLocks.Length;
            return _targetLocks[index];
        }

        private SemaphoreSlim GetUserHistoryLock(string uid)
        {
            int hash = StringComparer.Ordinal.GetHashCode(uid);
            int index = (hash & int.MaxValue) % _userHistoryLocks.Length;
            return _userHistoryLocks[index];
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
}
