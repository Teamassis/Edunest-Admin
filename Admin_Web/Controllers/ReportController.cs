using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Google.Cloud.Firestore;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class ReportsController : Controller
    {
        private readonly ReportFlaggingService _reportFlaggingService;
        private readonly FirebaseService _firebaseService;

        public ReportsController(ReportFlaggingService reportFlaggingService, FirebaseService firebaseService)
        {
            _reportFlaggingService = reportFlaggingService;
            _firebaseService = firebaseService;
        }

        // GET: /Reports  -> the "User Support Reports & Inquiries" page
        public async Task<IActionResult> Index()
        {
            QuerySnapshot snapshot = await _firebaseService.Firestore
                .Collection("reports")
                .OrderByDescending("createdAt")
                .GetSnapshotAsync();

            var reports = snapshot.Documents
                .Select(d => d.ConvertTo<ReportModel>())
                .ToList();

            var rows = new System.Collections.Generic.List<ReportRowViewModel>();

            foreach (var report in reports)
            {
                int reporterCount = await _reportFlaggingService
                    .GetDistinctReporterCountAsync(report.TargetId, report.TargetType);

                string? accountUid = await _reportFlaggingService
                    .ResolveAccountUidAsync(report);

                string accountStatus = "normal";
                if (!string.IsNullOrEmpty(accountUid))
                {
                    DocumentSnapshot userDoc = await _firebaseService.Firestore
                        .Collection("users").Document(accountUid).GetSnapshotAsync();

                    if (userDoc.Exists && userDoc.TryGetValue("accountStatus", out string s))
                        accountStatus = s;
                }

                rows.Add(new ReportRowViewModel
                {
                    Report = report,
                    ReporterCount = reporterCount,
                    AccountUid = accountUid,
                    AccountStatus = accountStatus
                });
            }

            return View(rows);
        }

        // POST: called from the Flutter app when a user reports a post/comment/account
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] ReportModel report)
        {
            await _reportFlaggingService.SubmitReportAsync(report);
            return Ok();
        }

        // POST: admin marks a single report as reviewed/resolved
        [HttpPost]
        public async Task<IActionResult> UpdateStatus(string reportId, string status)
        {
            await _firebaseService.Firestore.Collection("reports").Document(reportId)
                .UpdateAsync("status", status);

            return RedirectToAction("Index");
        }

        // POST: admin sets the account's status directly:
        // "disabled", "warning", or "normal"
        [HttpPost]
        public async Task<IActionResult> UpdateAccountStatus(string uid, string status)
        {
            await _reportFlaggingService.SetAccountStatusAsync(uid, status);
            return RedirectToAction("Index");
        }
    }
}