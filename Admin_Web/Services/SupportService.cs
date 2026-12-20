using EduNestAdmin.Models;
using Google.Cloud.Firestore;

namespace EduNestAdmin.Services
{
    public class SupportService
    {
        private readonly FirestoreDb _firestore;

        public SupportService(FirebaseService firebase)
        {
            _firestore = firebase.Firestore;
        }

        public async Task<SupportDashboardViewModel> GetDashboardAsync(
            string? status = null,
            string? category = null,
            string? priority = null,
            string? search = null)
        {
            var snapshot = await _firestore.Collection("supportTickets").GetSnapshotAsync();
            var tickets = new List<SupportTicketViewModel>();

            foreach (var document in snapshot.Documents.Where(d => d.Exists))
            {
                tickets.Add(await MapTicketAsync(document));
            }

            var allTickets = tickets;
            var filteredTickets = tickets
                .Where(t => string.IsNullOrWhiteSpace(status) ||
                            t.Status.Equals(status, StringComparison.OrdinalIgnoreCase))
                .Where(t => string.IsNullOrWhiteSpace(category) ||
                            t.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                .Where(t => string.IsNullOrWhiteSpace(priority) ||
                            t.Priority.Equals(priority, StringComparison.OrdinalIgnoreCase))
                .Where(t => string.IsNullOrWhiteSpace(search) ||
                            t.UserName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            t.UserEmail.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            t.TicketId.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            t.Subject.Contains(search, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt ?? DateTime.MinValue)
                .ToList();

            return new SupportDashboardViewModel
            {
                TotalTickets = snapshot.Count,
                NewTickets = allTickets.Count(t => t.UnreadByAdmin),
                OpenTickets = allTickets.Count(t => t.Status == "open"),
                InProgressTickets = allTickets.Count(t => t.Status == "in_progress"),
                WaitingForUserTickets = allTickets.Count(t => t.Status == "waiting_for_user"),
                ResolvedTickets = allTickets.Count(t => t.Status == "resolved"),
                Tickets = filteredTickets
            };
        }

        public async Task<(SupportTicketViewModel Ticket, List<SupportMessageViewModel> Messages)>
            GetTicketAsync(string ticketId)
        {
            var document = await _firestore.Collection("supportTickets").Document(ticketId).GetSnapshotAsync();
            if (!document.Exists)
            {
                throw new KeyNotFoundException("Support ticket was not found.");
            }

            var ticket = await MapTicketAsync(document);
            var messages = await GetMessagesAsync(
                _firestore.Collection("supportTickets").Document(ticketId).Collection("messages"));
            await _firestore.Collection("supportTickets").Document(ticketId)
                .UpdateAsync("unreadByAdmin", false);
            return (ticket, messages);
        }

        public async Task<List<SupportMessageViewModel>> GetInternalNotesAsync(string ticketId)
        {
            return await GetMessagesAsync(
                _firestore.Collection("supportTickets").Document(ticketId).Collection("internalNotes"));
        }

        public async Task<string> AddReplyAsync(
            string ticketId,
            string adminUid,
            string adminName,
            string message,
            string? status,
            string? priority,
            string? assignedAdminId,
            string? assignedAdminName)
        {
            var ticketRef = _firestore.Collection("supportTickets").Document(ticketId);
            var ticket = await ticketRef.GetSnapshotAsync();
            if (!ticket.Exists)
            {
                throw new KeyNotFoundException("Support ticket was not found.");
            }

            var messageRef = ticketRef.Collection("messages").Document();
            var now = Timestamp.GetCurrentTimestamp();
            await messageRef.SetAsync(new Dictionary<string, object>
            {
                ["messageId"] = messageRef.Id,
                ["senderId"] = adminUid,
                ["senderRole"] = "admin",
                ["message"] = message,
                ["imageUrls"] = new List<string>(),
                ["createdAt"] = now,
                ["read"] = false
            });

            var updates = new Dictionary<string, object>
            {
                ["lastMessage"] = message,
                ["lastMessageAt"] = now,
                ["updatedAt"] = now,
                ["unreadByUser"] = true,
                ["unreadByAdmin"] = false
            };
            if (!string.IsNullOrWhiteSpace(status)) updates["status"] = status;
            if (!string.IsNullOrWhiteSpace(priority)) updates["priority"] = priority;
            if (assignedAdminId != null)
            {
                updates["assignedAdminId"] = assignedAdminId;
                updates["assignedAdminName"] = assignedAdminName ?? adminName;
            }
            await ticketRef.UpdateAsync(updates);

           var ticketData = ticket.ToDictionary();
var userId = ticketData.TryGetValue("userId", out var userIdValue)
    ? userIdValue?.ToString()
    : null;
if (!string.IsNullOrWhiteSpace(userId))
{
    var notificationRef = _firestore.Collection("notifications").Document();
    await notificationRef.SetAsync(new Dictionary<string, object>
    {
        ["id"] = notificationRef.Id,
        ["receiverId"] = userId,          // must match the app's query
        ["senderId"] = adminUid,
        ["senderName"] = "EduNest Support",
        ["type"] = "support_reply",
        ["title"] = "Support Team Replied",
        ["body"] = "Our support team has replied to your support request.",
        ["message"] = "Our support team has replied to your support request.",
        ["ticketId"] = ticketId,
        ["postId"] = ticketId,
        ["isRead"] = false,
        ["createdAt"] = now
    });
}

await AddAuditAsync(adminUid, adminName, "support_reply", ticketId,
    new { status, priority, assignedAdminId });

            return messageRef.Id;
        }

        public async Task AddInternalNoteAsync(
            string ticketId,
            string adminUid,
            string adminName,
            string note)
        {
            var ticketRef = _firestore.Collection("supportTickets").Document(ticketId);
            if (!(await ticketRef.GetSnapshotAsync()).Exists)
            {
                throw new KeyNotFoundException("Support ticket was not found.");
            }

            var noteRef = ticketRef.Collection("internalNotes").Document();
            await noteRef.SetAsync(new Dictionary<string, object>
            {
                ["note"] = note,
                ["senderId"] = adminUid,
                ["senderRole"] = "admin",
                ["senderName"] = adminName,
                ["createdAt"] = Timestamp.GetCurrentTimestamp()
            });
            await AddAuditAsync(adminUid, adminName, "support_internal_note", ticketId, null);
        }

        public async Task UpdateTicketAsync(
            string ticketId,
            string adminUid,
            string adminName,
            string? status,
            string? priority,
            string? assignedAdminId,
            string? assignedAdminName)
        {
            var ticketRef = _firestore.Collection("supportTickets").Document(ticketId);
            var snapshot = await ticketRef.GetSnapshotAsync();
            if (!snapshot.Exists)
            {
                throw new KeyNotFoundException("Support ticket was not found.");
            }

            var updates = new Dictionary<string, object>
            {
                ["updatedAt"] = Timestamp.GetCurrentTimestamp()
            };
            if (!string.IsNullOrWhiteSpace(status)) updates["status"] = status;
            if (!string.IsNullOrWhiteSpace(priority)) updates["priority"] = priority;
            if (assignedAdminId != null)
            {
                updates["assignedAdminId"] = assignedAdminId;
                updates["assignedAdminName"] = assignedAdminName ?? adminName;
            }

            await ticketRef.UpdateAsync(updates);
            await AddAuditAsync(adminUid, adminName, "support_ticket_update", ticketId,
                new { status, priority, assignedAdminId });
        }

        private async Task<SupportTicketViewModel> MapTicketAsync(DocumentSnapshot document)
        {
            var data = document.ToDictionary();
            var ticket = new SupportTicketViewModel
            {
                Id = document.Id,
                TicketId = GetString(data, "ticketId", document.Id),
                UserId = GetString(data, "userId"),
                Subject = GetString(data, "subject"),
                Category = GetString(data, "category"),
                Status = GetString(data, "status", "open"),
                Priority = GetString(data, "priority", "normal"),
                LastMessage = GetString(data, "lastMessage"),
                UnreadByAdmin = data.TryGetValue("unreadByAdmin", out var unread) &&
                                unread is bool unreadValue && unreadValue,
                AssignedAdminId = data.TryGetValue("assignedAdminId", out var adminId)
                    ? adminId?.ToString()
                    : null,
                AssignedAdminName = data.TryGetValue("assignedAdminName", out var adminName)
                    ? adminName?.ToString()
                    : null,
                CreatedAt = GetDate(data, "createdAt"),
                UpdatedAt = GetDate(data, "updatedAt")
            };

            if (!string.IsNullOrWhiteSpace(ticket.UserId))
            {
                var user = await _firestore.Collection("users").Document(ticket.UserId).GetSnapshotAsync();
                if (user.Exists)
                {
                    var userData = user.ToDictionary();
                    ticket.UserName = GetString(userData, "name", "Unknown user");
                    ticket.UserEmail = GetString(userData, "email");
                    ticket.ProfileImageUrl = GetString(
                        userData,
                        "profileImage",
                        GetString(userData, "profileImageUrl", GetString(userData, "photoUrl")));
                }
            }
            return ticket;
        }

        private static async Task<List<SupportMessageViewModel>> GetMessagesAsync(
            CollectionReference collection)
        {
            var snapshot = await collection.OrderBy("createdAt").GetSnapshotAsync();
            return snapshot.Documents.Where(d => d.Exists).Select(document =>
            {
                var data = document.ToDictionary();
                var urls = data.TryGetValue("imageUrls", out var images) &&
                           images is IEnumerable<object> imageList
                    ? imageList.Select(x => x?.ToString()).Where(x => x != null).Cast<string>().ToList()
                    : new List<string>();
                return new SupportMessageViewModel
                {
                    Id = document.Id,
                    SenderId = GetString(data, "senderId"),
                    SenderRole = GetString(data, "senderRole", "user"),
                    Message = GetString(data, "message", GetString(data, "note")),
                    ImageUrls = urls,
                    Read = data.TryGetValue("read", out var read) &&
                           read is bool readValue && readValue,
                    CreatedAt = GetDate(data, "createdAt")
                };
            }).ToList();
        }

        private async Task AddAuditAsync(
            string adminUid,
            string adminName,
            string action,
            string ticketId,
            object? details)
        {
            await _firestore.Collection("adminAuditLogs").AddAsync(new Dictionary<string, object>
            {
                ["adminUid"] = adminUid,
                ["adminName"] = adminName,
                ["action"] = action,
                ["ticketId"] = ticketId,
                ["details"] = details?.ToString() ?? "",
                ["createdAt"] = Timestamp.GetCurrentTimestamp()
            });
        }

        private static string GetString(
            IReadOnlyDictionary<string, object> data,
            string field,
            string fallback = "")
        {
            return data.TryGetValue(field, out var value)
                ? value?.ToString() ?? fallback
                : fallback;
        }

        private static DateTime? GetDate(
            IReadOnlyDictionary<string, object> data,
            string field)
        {
            if (!data.TryGetValue(field, out var value))
            {
                return null;
            }

            return value switch
            {
                Timestamp timestamp => timestamp.ToDateTime(),
                DateTime dateTime => dateTime,
                _ => null
            };
        }
    }
}
