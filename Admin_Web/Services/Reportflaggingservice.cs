using Google.Cloud.Firestore;
using EduNestAdmin.Models;

namespace EduNestAdmin.Services
{
    public class ReportFlaggingService
    {
        private readonly FirestoreDb _firestore;
        private readonly FirebaseService _firebaseService;
        private const int DefaultReportThreshold = 5;

        public ReportFlaggingService(FirebaseService firebaseService)
        {
            _firebaseService = firebaseService;
            _firestore = firebaseService.Firestore;
        }

        public async Task<int> GetReportThresholdAsync()
        {
            try
            {
                var doc = await _firestore.Collection("systemSettings").Document("platform").GetSnapshotAsync();
                if (doc.Exists && doc.TryGetValue("reportAutoFlagThreshold", out long threshold))
                {
                    return (int)Math.Clamp(threshold, 2, 50);
                }
            }
            catch
            {
                // Fall back to default threshold if settings document isn't present.
            }
            return DefaultReportThreshold;
        }

        public async Task SubmitReportAsync(ReportModel report)
        {
            report.Status = "pending";
            report.CreatedAt = Timestamp.GetCurrentTimestamp();

            await _firestore.Collection("reports").AddAsync(report);
            await CheckAndFlagAccountAsync(report);
        }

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

        public async Task CheckAndFlagAccountAsync(ReportModel report)
        {
            int threshold = await GetReportThresholdAsync();
            int reporterCount = await GetDistinctReporterCountAsync(report.TargetId, report.TargetType);
            if (reporterCount < threshold) return;

            string? accountUid = await ResolveAccountUidAsync(report);
            if (string.IsNullOrEmpty(accountUid)) return;

            await SetAccountStatusAsync(accountUid, "pending");
        }

        public async Task<string?> ResolveAccountUidAsync(ReportModel report)
        {
            if (!string.IsNullOrEmpty(report.TargetAuthorId))
                return report.TargetAuthorId;

            if (report.TargetType == "account")
                return report.TargetId;

            return await GetContentAuthorUidAsync(report.TargetId, report.TargetType);
        }

        public Task<string?> ResolveAccountUidAsync(string targetId, string targetType)
        {
            var stub = new ReportModel { TargetId = targetId, TargetType = targetType };
            return ResolveAccountUidAsync(stub);
        }

        public async Task SetAccountStatusAsync(string uid, string status)
        {
            var normalized = (status ?? "normal").Trim().ToLowerInvariant();
            if (normalized == "suspended")
            {
                await _firebaseService.SetUserSuspensionAsync(uid, true);
                return;
            }

            var updates = new Dictionary<string, object>
            {
                { "accountStatus", normalized }
            };

            if (normalized is "normal" or "active")
            {
                updates["isSuspended"] = false;
            }

            await _firestore.Collection("users").Document(uid).UpdateAsync(updates);
        }

        private async Task<string?> GetContentAuthorUidAsync(string targetId, string targetType)
        {
            try
            {
                if (targetType == "post")
                {
                    DocumentSnapshot postDoc = await _firestore.Collection("posts")
                        .Document(targetId).GetSnapshotAsync();

                    if (postDoc.Exists)
                    {
                        if (postDoc.TryGetValue("userId", out string userId) && !string.IsNullOrEmpty(userId))
                            return userId;
                        if (postDoc.TryGetValue("authorId", out string postAuthorId) && !string.IsNullOrEmpty(postAuthorId))
                            return postAuthorId;
                    }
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
                        if (commentDoc.TryGetValue("userId", out string userId) && !string.IsNullOrEmpty(userId))
                            return userId;
                        if (commentDoc.TryGetValue("authorId", out string commentAuthorId) && !string.IsNullOrEmpty(commentAuthorId))
                            return commentAuthorId;
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }
    }
}
