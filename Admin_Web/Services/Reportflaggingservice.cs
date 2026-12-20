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
}