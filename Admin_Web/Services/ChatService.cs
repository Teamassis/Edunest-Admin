using System.Globalization;
using EduNestAdmin.Models;
using Google.Cloud.Firestore;

namespace EduNestAdmin.Services
{
    // Chat usage statistics. Reuses the FirestoreDb from FirebaseService.
    //
    // PRIVACY: only the fields "participants", "lastMessageTime", "isGroup",
    // "timestamp", "createdAt" and "type" are requested from Firestore
    // (field projection), so message text, media and sender ids are never
    // downloaded by this service.
    public class ChatService
    {
        private enum Granularity { Hour, Day, Week, Month }

        private class RoomData
        {
            public string Id = "";
            public bool IsGroup;
            public List<string> Participants = new();
            public DateTime? ChatLastTimeUtc;
            public List<DateTime> Times = new();   // UTC, one per message with a time
            public int TotalMessages;              // includes messages without a time
        }

        private class ChatSnapshot
        {
            public Dictionary<string, RoomData> Rooms = new();
            public int UnknownTimeMessages;
            public int SystemMessages;
            public DateTime LoadedAtUtc;
        }

        private static readonly string[] AllowedPeriods = { "today", "7d", "30d", "all" };
        private static readonly string[] AllowedTypes = { "all", "private", "group" };
        private static readonly string[] AllowedStatus = { "all", "active", "inactive" };
        private static readonly string[] AllowedSort =
        {
            "last_desc", "last_asc", "messages_desc", "messages_asc",
            "created_desc", "created_asc", "participants_desc", "participants_asc"
        };

        private const int PageSize = 10;
        private const int MostActiveCount = 10;
        private const int MaxBuckets = 366;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(3);

        private readonly FirestoreDb _db;
        private readonly int _activeDays;

        private ChatSnapshot? _snapshot;
        private DateTime _snapshotAtUtc = DateTime.MinValue;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public ChatService(
            FirebaseService firebase, IConfiguration configuration)
        {
            _db = firebase.Firestore;

            // appsettings.json -> "Chat": { "ActiveDays": 30 }
            int days = configuration.GetValue<int>("Chat:ActiveDays", 30);
            _activeDays = days < 1 ? 30 : days;
        }

        // =========================================================
        // DATA LOAD (one scan, cached for a few minutes)
        // =========================================================

        private async Task<ChatSnapshot> GetSnapshotAsync(bool forceRefresh)
        {
            await _lock.WaitAsync();
            try
            {
                if (!forceRefresh && _snapshot != null &&
                    DateTime.UtcNow - _snapshotAtUtc < CacheDuration)
                {
                    return _snapshot;
                }

                var snap = new ChatSnapshot();

                QuerySnapshot chats =
                    await _db.Collection("chats")
                        .Select("participants", "lastMessageTime", "isGroup")
                        .GetSnapshotAsync();

                foreach (DocumentSnapshot doc in chats.Documents)
                {
                    var d = doc.ToDictionary();

                    var room = new RoomData { Id = doc.Id };

                    // Flutter GroupService.createGroup writes isGroup: true.
                    room.IsGroup = d.TryGetValue("isGroup", out var ig) && ig is bool igb && igb;

                    if (d.TryGetValue("participants", out var p) &&
                        p is IEnumerable<object> list)
                    {
                        room.Participants = list
                            .Select(x => x?.ToString() ?? "")
                            .Where(x => x != "")
                            .Distinct()
                            .ToList();
                    }

                    if (d.TryGetValue("lastMessageTime", out var lt) &&
                        lt is Timestamp lts)
                    {
                        room.ChatLastTimeUtc = lts.ToDateTime();
                    }

                    snap.Rooms[doc.Id] = room;
                }

                QuerySnapshot messages =
                    await _db.CollectionGroup("messages")
                        .Select("timestamp", "createdAt", "type")
                        .GetSnapshotAsync();

                foreach (DocumentSnapshot doc in messages.Documents)
                {
                    string? roomId = doc.Reference.Parent.Parent?.Id;

                    if (roomId == null || !snap.Rooms.TryGetValue(roomId, out var room))
                    {
                        // A message whose chat document does not exist.
                        Console.WriteLine($"[Chat] Orphan message {doc.Reference.Path}");
                        continue;
                    }

                    var d = doc.ToDictionary();

                    // Group notices (rename, add, remove, leave) are written by the
                    // app with type "system". They are not messages sent by users.
                    if (d.TryGetValue("type", out var kind) && kind is string kindText && kindText == "system")
                    {
                        snap.SystemMessages++;
                        continue;
                    }

                    room.TotalMessages++;

                    // Same order as the Flutter MessageModel: timestamp, then createdAt.
                    if (d.TryGetValue("timestamp", out var t1) && t1 is Timestamp ts1)
                    {
                        room.Times.Add(ts1.ToDateTime());
                    }
                    else if (d.TryGetValue("createdAt", out var t2) && t2 is Timestamp ts2)
                    {
                        room.Times.Add(ts2.ToDateTime());
                    }
                    else
                    {
                        snap.UnknownTimeMessages++;
                    }
                }

                snap.LoadedAtUtc = DateTime.UtcNow;

                _snapshot = snap;
                _snapshotAtUtc = snap.LoadedAtUtc;
                return snap;
            }
            finally
            {
                _lock.Release();
            }
        }

        // =========================================================
        // PUBLIC API
        // =========================================================

        public async Task<ChatViewModel> GetStatsAsync(
            string? period, string? search, string? type, string? status,
            string? sort, int page, bool refresh)
        {
            // ---- validate every input on the server ----
            period = Pick(period, AllowedPeriods, "30d");
            type = Pick(type, AllowedTypes, "all");
            status = Pick(status, AllowedStatus, "all");
            sort = Pick(sort, AllowedSort, "last_desc");

            search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
            if (search != null && search.Length > 100)
            {
                search = search.Substring(0, 100);
            }

            var model = new ChatViewModel
            {
                Period = period,
                Search = search,
                Type = type,
                Status = status,
                Sort = sort,
                PageSize = PageSize,
                ActiveDays = _activeDays
            };

            try
            {
                ChatSnapshot snap = await GetSnapshotAsync(refresh);
                Build(model, snap, page);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Chat] FAILED: {ex}");
                model.Error = ex.Message;
            }

            return model;
        }

        private static string Pick(string? value, string[] allowed, string fallback)
        {
            value = (value ?? "").ToLowerInvariant();
            return allowed.Contains(value) ? value : fallback;
        }

        // =========================================================
        // CALCULATION
        // =========================================================

        private void Build(ChatViewModel model, ChatSnapshot snap, int page)
        {
            model.LoadedAtUtc = snap.LoadedAtUtc;
            model.UnknownTimeMessages = snap.UnknownTimeMessages;
            model.SystemMessages = snap.SystemMessages;

            DateTime nowLocal = DateTime.Now;
            DateTime today = nowLocal.Date;

            // The first moment of the selected period (null = All Time).
            DateTime? startLocal = model.Period switch
            {
                "today" => today,
                "7d" => today.AddDays(-6),
                "30d" => today.AddDays(-29),
                _ => null
            };

            DateTime activeCutoffUtc = DateTime.UtcNow.AddDays(-_activeDays);

            var rooms = snap.Rooms.Values.ToList();

            // Local-time copies of every message time, per room.
            var localByRoom = rooms.ToDictionary(
                r => r.Id,
                r => r.Times.Select(t => t.ToLocalTime()).ToList());

            DateTime endLocal = nowLocal;
            foreach (var list in localByRoom.Values)
            {
                if (list.Count > 0 && list.Max() > endLocal)
                {
                    endLocal = list.Max();   // tolerate small clock differences
                }
            }

            var inPeriodByRoom = new Dictionary<string, List<DateTime>>();
            var rows = new List<ChatRoomRow>();

            foreach (var room in rooms)
            {
                var locals = localByRoom[room.Id];

                var inPeriod = startLocal.HasValue
                    ? locals.Where(t => t >= startLocal.Value).ToList()
                    : locals;

                inPeriodByRoom[room.Id] = inPeriod;

                DateTime? last = room.Times.Count > 0
                    ? room.Times.Max()
                    : room.ChatLastTimeUtc;

                rows.Add(new ChatRoomRow
                {
                    Id = room.Id,
                    ParticipantCount = room.Participants.Count,
                    Type = room.IsGroup || room.Participants.Count > 2 ? "Group" : "Private",
                    TotalMessages = room.TotalMessages,
                    MessagesInPeriod = inPeriod.Count,
                    FirstMessageUtc = room.Times.Count > 0 ? room.Times.Min() : null,
                    LastActivityUtc = last,
                    IsActive = last.HasValue && last.Value >= activeCutoffUtc
                });
            }

            // ---------- cards ----------
            model.TotalRooms = rows.Count;
            model.PrivateRooms = rows.Count(r => r.Type == "Private");
            model.GroupRooms = rows.Count(r => r.Type == "Group");
            model.ActiveRooms = rows.Count(r => r.IsActive);
            model.TotalUsers = rooms.SelectMany(r => r.Participants).Distinct().Count();

            // All Time includes messages that have no timestamp.
            model.TotalMessages = model.Period == "all"
                ? rows.Sum(r => r.TotalMessages)
                : rows.Sum(r => r.MessagesInPeriod);

            // ---------- charts ----------
            var periodTimes = inPeriodByRoom.Values.SelectMany(x => x).ToList();

            DateTime windowStart = startLocal
                ?? (periodTimes.Count > 0 ? periodTimes.Min() : today);

            Granularity dayGran = model.Period == "today" ? Granularity.Hour : Granularity.Day;
            Granularity autoGran =
                model.Period == "today" ? Granularity.Hour
                : model.Period == "all" ? Granularity.Month
                : Granularity.Day;

            model.Charts.DayLabel = dayGran == Granularity.Hour ? "Hour" : "Day";
            model.Charts.MessagesDay = MakeSeries(periodTimes, windowStart, endLocal, dayGran);
            model.Charts.MessagesWeek = MakeSeries(periodTimes, windowStart, endLocal, Granularity.Week);
            model.Charts.MessagesMonth = MakeSeries(periodTimes, windowStart, endLocal, Granularity.Month);

            // Room creation = the room's first message.
            var firstTimes = rooms
                .Where(r => r.Times.Count > 0)
                .Select(r => r.Times.Min().ToLocalTime())
                .Where(t => !startLocal.HasValue || t >= startLocal.Value)
                .ToList();

            model.Charts.RoomsCreated = MakeSeries(firstTimes, windowStart, endLocal, autoGran);

            // Activity = how many different rooms had messages in each bucket.
            var activity = new Dictionary<DateTime, int>();
            foreach (var times in inPeriodByRoom.Values)
            {
                foreach (var bucket in times.Select(t => BucketStart(t, autoGran)).Distinct())
                {
                    activity[bucket] = activity.TryGetValue(bucket, out var c) ? c + 1 : 1;
                }
            }
            model.Charts.ActiveRooms = FromCounts(activity, windowStart, endLocal, autoGran);

            // ---------- most active rooms (selected period) ----------
            model.MostActive = rows
                .Where(r => r.MessagesInPeriod > 0)
                .OrderByDescending(r => r.MessagesInPeriod)
                .ThenByDescending(r => r.LastActivityUtc)
                .ThenBy(r => r.Id)
                .Take(MostActiveCount)
                .ToList();

            // ---------- room overview table ----------
            IEnumerable<ChatRoomRow> query = rows;

            if (model.Type == "private") query = query.Where(r => r.Type == "Private");
            if (model.Type == "group") query = query.Where(r => r.Type == "Group");
            if (model.Status == "active") query = query.Where(r => r.IsActive);
            if (model.Status == "inactive") query = query.Where(r => !r.IsActive);

            if (model.Search != null)
            {
                query = query.Where(r =>
                    r.Id.Contains(model.Search, StringComparison.OrdinalIgnoreCase));
            }

            query = ApplySort(query, model.Sort);

            var filtered = query.ToList();

            model.TotalItems = filtered.Count;
            model.TotalPages = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)PageSize));
            model.Page = Math.Clamp(page, 1, model.TotalPages);
            model.Rooms = filtered
                .Skip((model.Page - 1) * PageSize)
                .Take(PageSize)
                .ToList();
        }

        private static IEnumerable<ChatRoomRow> ApplySort(
            IEnumerable<ChatRoomRow> q, string sort)
        {
            // Rooms without a date always go last.
            IOrderedEnumerable<ChatRoomRow> ByDate(
                Func<ChatRoomRow, DateTime?> key, bool desc) =>
                desc
                    ? q.OrderBy(r => key(r) == null).ThenByDescending(key)
                    : q.OrderBy(r => key(r) == null).ThenBy(key);

            IOrderedEnumerable<ChatRoomRow> sorted = sort switch
            {
                "last_asc" => ByDate(r => r.LastActivityUtc, false),
                "created_desc" => ByDate(r => r.FirstMessageUtc, true),
                "created_asc" => ByDate(r => r.FirstMessageUtc, false),
                "messages_desc" => q.OrderByDescending(r => r.TotalMessages),
                "messages_asc" => q.OrderBy(r => r.TotalMessages),
                "participants_desc" => q.OrderByDescending(r => r.ParticipantCount),
                "participants_asc" => q.OrderBy(r => r.ParticipantCount),
                _ => ByDate(r => r.LastActivityUtc, true)
            };

            return sorted.ThenBy(r => r.Id);
        }

        // =========================================================
        // CHART BUCKETS
        // =========================================================

        private static DateTime BucketStart(DateTime t, Granularity g) => g switch
        {
            Granularity.Hour => new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0),
            Granularity.Day => t.Date,
            Granularity.Week => t.Date.AddDays(-(((int)t.DayOfWeek + 6) % 7)), // Monday
            _ => new DateTime(t.Year, t.Month, 1)
        };

        private static DateTime NextBucket(DateTime b, Granularity g) => g switch
        {
            Granularity.Hour => b.AddHours(1),
            Granularity.Day => b.AddDays(1),
            Granularity.Week => b.AddDays(7),
            _ => b.AddMonths(1)
        };

        private static string Label(DateTime b, Granularity g)
        {
            var c = CultureInfo.InvariantCulture;
            return g switch
            {
                Granularity.Hour => b.ToString("HH:00", c),
                Granularity.Month => b.ToString("MMM yyyy", c),
                _ => b.ToString("dd MMM", c)
            };
        }

        private static ChatSeries MakeSeries(
            IEnumerable<DateTime> times, DateTime start, DateTime end, Granularity g)
        {
            var counts = times
                .GroupBy(t => BucketStart(t, g))
                .ToDictionary(x => x.Key, x => x.Count());

            return FromCounts(counts, start, end, g);
        }

        // Every bucket between start and end is listed, even with 0 messages.
        private static ChatSeries FromCounts(
            Dictionary<DateTime, int> counts, DateTime start, DateTime end, Granularity g)
        {
            var buckets = new List<DateTime>();

            for (var b = BucketStart(start, g); b <= end; b = NextBucket(b, g))
            {
                buckets.Add(b);
            }

            if (buckets.Count > MaxBuckets)
            {
                buckets = buckets.Skip(buckets.Count - MaxBuckets).ToList();
            }

            var series = new ChatSeries();

            foreach (var b in buckets)
            {
                series.Labels.Add(Label(b, g));
                series.Values.Add(counts.TryGetValue(b, out var c) ? c : 0);
            }

            return series;
        }
    }
}