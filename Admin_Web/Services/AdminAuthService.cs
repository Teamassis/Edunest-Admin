using System.Net.Http.Json;
using System.Text.Json;
using EduNestAdmin.Models;
using FirebaseAdmin.Auth;
using Google.Cloud.Firestore;
using Microsoft.Extensions.Caching.Memory;

namespace EduNestAdmin.Services
{
    public class AdminAuthService
    {
        private readonly FirebaseService _firebase;
        private readonly IConfiguration _configuration;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _cache;
        private readonly ILogger<AdminAuthService> _logger;

        private const string AdminsCollection = "admins";
        private const string AuditLogsCollection = "adminAuditLogs";
        private static readonly TimeSpan ValidationCacheTtl = TimeSpan.FromSeconds(20);

        public AdminAuthService(
            FirebaseService firebase,
            IConfiguration configuration,
            IHttpClientFactory httpClientFactory,
            IMemoryCache cache,
            ILogger<AdminAuthService> logger)
        {
            _firebase = firebase;
            _configuration = configuration;
            _httpClientFactory = httpClientFactory;
            _cache = cache;
            _logger = logger;
        }

        private string CacheKey(string uid) => $"admin_session_valid:{uid}";

        public void InvalidateAdminCache(string uid)
        {
            if (!string.IsNullOrWhiteSpace(uid))
            {
                _cache.Remove(CacheKey(uid));
            }
        }

        // =========================================================
        // AUTHENTICATION (Email/Password -> Firebase Auth -> Custom Claims + Firestore admins/{uid})
        // =========================================================

        public async Task<AdminSessionValidationResult> SignInWithEmailPasswordAsync(string email, string password)
        {
            var webApiKey = _configuration["Firebase:WebApiKey"];
            if (string.IsNullOrWhiteSpace(webApiKey))
            {
                _logger.LogError("Firebase:WebApiKey is not configured.");
                return Fail("Authentication service is not configured. Contact your system administrator.");
            }

            string? idToken;
            try
            {
                var client = _httpClientFactory.CreateClient();
                var endpoint = $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={Uri.EscapeDataString(webApiKey)}";
                using var response = await client.PostAsJsonAsync(endpoint, new
                {
                    email = email.Trim(),
                    password,
                    returnSecureToken = true
                });

                var body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    string errorCode = "";
                    try
                    {
                        using var errDoc = JsonDocument.Parse(body);
                        if (errDoc.RootElement.TryGetProperty("error", out var errObj) &&
                            errObj.TryGetProperty("message", out var msgObj))
                        {
                            errorCode = msgObj.GetString() ?? "";
                        }
                    }
                    catch { /* ignore parse errors */ }

                    return errorCode switch
                    {
                        "USER_DISABLED" => Fail("This administrator account has been disabled."),
                        "TOO_MANY_ATTEMPTS_TRY_LATER" => Fail("Too many failed attempts. Please wait a moment and try again."),
                        _ => Fail("Invalid email or password.")
                    };
                }

                using var json = JsonDocument.Parse(body);
                idToken = json.RootElement.TryGetProperty("idToken", out var t) ? t.GetString() : null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Firebase Auth REST sign-in request failed.");
                return Fail("Unable to reach authentication service. Please try again.");
            }

            if (string.IsNullOrWhiteSpace(idToken))
            {
                return Fail("Invalid email or password.");
            }

            // Cryptographically verify the Firebase ID token & check revocation.
            FirebaseToken decoded;
            try
            {
                decoded = await _firebase.Auth.VerifyIdTokenAsync(idToken, checkRevoked: true);
            }
            catch (FirebaseAuthException ex)
            {
                _logger.LogWarning(ex, "Firebase ID token verification failed.");
                return Fail("Your sign-in session could not be verified. Please try again.");
            }

            var claimRole = ReadRoleClaim(decoded.Claims);
            if (!AdminRoles.IsValidAdminRole(claimRole))
            {
                // Reject students ("user") and accounts without a valid admin custom claim.
                return Fail("This account is not authorized to access the EduNest Admin Portal.");
            }

            var validation = await ValidateAdminAccountLiveAsync(decoded.Uid, claimRole);
            if (!validation.IsValid)
            {
                return validation;
            }

            // Update lastLoginAt without altering authorization fields.
            try
            {
                await _firebase.Firestore.Collection(AdminsCollection).Document(decoded.Uid).SetAsync(
                    new Dictionary<string, object> { { "lastLoginAt", Timestamp.GetCurrentTimestamp() } },
                    SetOptions.MergeAll);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not update lastLoginAt for admin {Uid}", decoded.Uid);
            }

            _cache.Set(CacheKey(decoded.Uid), validation, ValidationCacheTtl);
            return validation;
        }

        public async Task<AdminSessionValidationResult> ValidateAdminSessionAsync(string uid, bool bypassCache = false)
        {
            if (string.IsNullOrWhiteSpace(uid))
                return Fail("Session expired.");

            if (!bypassCache && _cache.TryGetValue(CacheKey(uid), out AdminSessionValidationResult? cached) && cached != null)
            {
                return cached;
            }

            var result = await ValidateAdminAccountLiveAsync(uid, expectedClaimRole: null);
            if (result.IsValid)
            {
                _cache.Set(CacheKey(uid), result, ValidationCacheTtl);
            }
            else
            {
                _cache.Remove(CacheKey(uid));
            }
            return result;
        }

        private async Task<AdminSessionValidationResult> ValidateAdminAccountLiveAsync(string uid, string? expectedClaimRole)
        {
            UserRecord userRecord;
            try
            {
                userRecord = await _firebase.Auth.GetUserAsync(uid);
            }
            catch (FirebaseAuthException)
            {
                return Fail("This account is not authorized to access the EduNest Admin Portal.");
            }

            if (userRecord.Disabled)
            {
                return Fail("This administrator account has been disabled.");
            }

            // Firebase Auth custom claims are the authoritative role source.
            var claimRole = ReadRoleClaim(userRecord.CustomClaims);
            if (!AdminRoles.IsValidAdminRole(claimRole))
            {
                return Fail("This account is not authorized to access the EduNest Admin Portal.");
            }

            if (expectedClaimRole != null && !string.Equals(expectedClaimRole, claimRole, StringComparison.Ordinal))
            {
                return Fail("Your administrator permissions changed. Please sign in again.");
            }

            var adminDoc = await _firebase.Firestore.Collection(AdminsCollection).Document(uid).GetSnapshotAsync();
            if (!adminDoc.Exists)
            {
                return Fail("This account is not authorized to access the EduNest Admin Portal.");
            }

            var data = adminDoc.ToDictionary();
            var status = data.TryGetValue("status", out var sObj) ? sObj?.ToString()?.Trim().ToLowerInvariant() ?? "" : "";
            if (!string.Equals(status, AdminStatuses.Active, StringComparison.Ordinal))
            {
                return Fail("This administrator account is currently inactive or suspended.");
            }

            var firestoreRole = data.TryGetValue("role", out var rObj) ? rObj?.ToString()?.Trim() ?? "" : "";
            if (!string.IsNullOrEmpty(firestoreRole) && !string.Equals(firestoreRole, claimRole, StringComparison.Ordinal))
            {
                _logger.LogWarning("Role mismatch for admin {Uid}: Firestore={FirestoreRole}, CustomClaim={ClaimRole}. Using CustomClaim.",
                    uid, firestoreRole, claimRole);
            }

            var name = data.TryGetValue("name", out var nObj) ? nObj?.ToString()?.Trim() ?? "" : "";
            if (string.IsNullOrWhiteSpace(name))
            {
                name = !string.IsNullOrWhiteSpace(userRecord.DisplayName)
                    ? userRecord.DisplayName
                    : userRecord.Email ?? "Administrator";
            }

            return new AdminSessionValidationResult
            {
                IsValid = true,
                Uid = uid,
                Email = userRecord.Email ?? (data.TryGetValue("email", out var eObj) ? eObj?.ToString() ?? "" : ""),
                Name = name,
                Role = claimRole, // Strictly from Firebase Auth custom claim!
                Status = status
            };
        }

        public async Task<bool> SendPasswordResetEmailAsync(string email)
        {
            var webApiKey = _configuration["Firebase:WebApiKey"];
            if (string.IsNullOrWhiteSpace(webApiKey) || string.IsNullOrWhiteSpace(email))
                return false;

            try
            {
                var client = _httpClientFactory.CreateClient();
                var endpoint = $"https://identitytoolkit.googleapis.com/v1/accounts:sendOobCode?key={Uri.EscapeDataString(webApiKey)}";
                using var response = await client.PostAsJsonAsync(endpoint, new
                {
                    requestType = "PASSWORD_RESET",
                    email = email.Trim()
                });
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send Firebase password reset email.");
                return false;
            }
        }

        // =========================================================
        // AUTHORIZATION GUARD FOR SENSITIVE SERVICE OPERATIONS
        // =========================================================

        public async Task EnsureActiveAdminAsync(string actorUid, bool requireSuperAdmin)
        {
            var check = await ValidateAdminSessionAsync(actorUid, bypassCache: true);
            if (!check.IsValid)
                throw new UnauthorizedAccessException(check.ErrorMessage ?? "Administrator access denied.");

            if (requireSuperAdmin && check.Role != AdminRoles.SuperAdmin)
                throw new UnauthorizedAccessException("Super Admin privileges are required for this action.");
        }

        // =========================================================
        // ADMIN MANAGEMENT (Super Admin Only)
        // =========================================================

        public async Task<List<AdminAccountViewModel>> GetAllAdminsAsync()
        {
            var snapshot = await _firebase.Firestore.Collection(AdminsCollection).GetSnapshotAsync();
            var list = new List<AdminAccountViewModel>();

            foreach (var doc in snapshot.Documents)
            {
                if (!doc.Exists) continue;
                var data = doc.ToDictionary();
                var uid = data.TryGetValue("uid", out var uObj) && !string.IsNullOrWhiteSpace(uObj?.ToString())
                    ? uObj.ToString()!
                    : doc.Id;

                var model = new AdminAccountViewModel
                {
                    Uid = uid,
                    Email = GetStr(data, "email"),
                    Name = GetStr(data, "name"),
                    FirestoreRole = GetStr(data, "role"),
                    Status = GetStr(data, "status") is { Length: > 0 } st ? st.ToLowerInvariant() : AdminStatuses.Active,
                    CreatedAt = GetDt(data, "createdAt"),
                    UpdatedAt = GetDt(data, "updatedAt"),
                    LastLoginAt = GetDt(data, "lastLoginAt")
                };

                try
                {
                    var authUser = await _firebase.Auth.GetUserAsync(uid);
                    model.AuthRecordExists = true;
                    model.AuthDisabled = authUser.Disabled;
                    model.AuthClaimRole = ReadRoleClaim(authUser.CustomClaims);
                    if (string.IsNullOrWhiteSpace(model.Email)) model.Email = authUser.Email ?? "";
                }
                catch (FirebaseAuthException)
                {
                    model.AuthRecordExists = false;
                }

                list.Add(model);
            }

            return list
                .OrderByDescending(a => a.EffectiveRole == AdminRoles.SuperAdmin)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public async Task<AdminAccountViewModel?> GetAdminAsync(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return null;
            var doc = await _firebase.Firestore.Collection(AdminsCollection).Document(uid).GetSnapshotAsync();
            if (!doc.Exists) return null;

            var data = doc.ToDictionary();
            var model = new AdminAccountViewModel
            {
                Uid = uid,
                Email = GetStr(data, "email"),
                Name = GetStr(data, "name"),
                FirestoreRole = GetStr(data, "role"),
                Status = GetStr(data, "status") is { Length: > 0 } st ? st.ToLowerInvariant() : AdminStatuses.Active,
                CreatedAt = GetDt(data, "createdAt"),
                UpdatedAt = GetDt(data, "updatedAt"),
                LastLoginAt = GetDt(data, "lastLoginAt")
            };

            try
            {
                var authUser = await _firebase.Auth.GetUserAsync(uid);
                model.AuthRecordExists = true;
                model.AuthDisabled = authUser.Disabled;
                model.AuthClaimRole = ReadRoleClaim(authUser.CustomClaims);
            }
            catch (FirebaseAuthException)
            {
                model.AuthRecordExists = false;
            }

            return model;
        }

        public async Task<(bool Success, string Message, string? CreatedUid)> CreateAdminAsync(
            string actorUid,
            string actorName,
            CreateAdminViewModel model)
        {
            await EnsureActiveAdminAsync(actorUid, requireSuperAdmin: true);

            if (!AdminRoles.IsValidAdminRole(model.Role))
                return (false, "Invalid administrator role selected.", null);

            var cleanEmail = model.Email.Trim().ToLowerInvariant();
            var cleanName = model.Name.Trim();

            UserRecord? createdUser = null;
            bool attachedExistingAuthUser = false;

            try
            {
                createdUser = await _firebase.Auth.CreateUserAsync(new UserRecordArgs
                {
                    Email = cleanEmail,
                    Password = model.Password,
                    DisplayName = cleanName,
                    EmailVerified = true,
                    Disabled = false
                });
            }
            catch (FirebaseAuthException ex)
            {
                if (ex.AuthErrorCode == AuthErrorCode.EmailAlreadyExists)
                {
                    return (false, "An account with this email already exists in Firebase Authentication.", null);
                }
                _logger.LogError(ex, "Failed to create Firebase Auth admin account.");
                return (false, "Failed to create administrator account: " + ex.Message, null);
            }

            try
            {
                var claims = new Dictionary<string, object> { { "role", model.Role } };
                await _firebase.Auth.SetCustomUserClaimsAsync(createdUser.Uid, claims);

                var now = Timestamp.GetCurrentTimestamp();
                await _firebase.Firestore.Collection(AdminsCollection).Document(createdUser.Uid).SetAsync(new Dictionary<string, object>
                {
                    { "uid", createdUser.Uid },
                    { "email", cleanEmail },
                    { "name", cleanName },
                    { "role", model.Role },
                    { "status", AdminStatuses.Active },
                    { "createdAt", now },
                    { "updatedAt", now }
                });

                await WriteAuditLogAsync(
                    actorUid, actorName,
                    action: "ADMIN_CREATED",
                    targetType: "admin",
                    targetId: createdUser.Uid,
                    targetLabel: $"{cleanName} ({cleanEmail})",
                    details: $"Created administrator with role '{model.Role}'.");

                return (true, $"Administrator '{cleanName}' created successfully as {AdminRoles.DisplayName(model.Role)}.", createdUser.Uid);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finishing admin setup for {Uid}, attempting rollback.", createdUser.Uid);
                if (!attachedExistingAuthUser)
                {
                    try { await _firebase.Auth.DeleteUserAsync(createdUser.Uid); } catch { /* best effort */ }
                }
                return (false, "Could not complete administrator setup. No partial account was left behind.", null);
            }
        }

        public async Task<(bool Success, string Message)> UpdateAdminNameAsync(
            string actorUid,
            string actorName,
            string targetUid,
            string newName)
        {
            await EnsureActiveAdminAsync(actorUid, requireSuperAdmin: true);

            newName = (newName ?? "").Trim();
            if (newName.Length < 2 || newName.Length > 100)
                return (false, "Administrator name must be between 2 and 100 characters.");

            var target = await GetAdminAsync(targetUid);
            if (target == null) return (false, "Administrator account not found.");

            await _firebase.Firestore.Collection(AdminsCollection).Document(targetUid).UpdateAsync(new Dictionary<string, object>
            {
                { "name", newName },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            });

            if (target.AuthRecordExists)
            {
                await _firebase.Auth.UpdateUserAsync(new UserRecordArgs
                {
                    Uid = targetUid,
                    DisplayName = newName
                });
            }

            InvalidateAdminCache(targetUid);

            await WriteAuditLogAsync(
                actorUid, actorName,
                action: "ADMIN_UPDATED",
                targetType: "admin",
                targetId: targetUid,
                targetLabel: $"{newName} ({target.Email})",
                details: $"Changed display name from '{target.Name}' to '{newName}'.");

            return (true, "Administrator name updated.");
        }

        public async Task<(bool Success, string Message)> UpdateOwnProfileAsync(string uid, string newName)
        {
            await EnsureActiveAdminAsync(uid, requireSuperAdmin: false);

            newName = (newName ?? "").Trim();
            if (newName.Length < 2 || newName.Length > 100)
                return (false, "Display name must be between 2 and 100 characters.");

            await _firebase.Firestore.Collection(AdminsCollection).Document(uid).UpdateAsync(new Dictionary<string, object>
            {
                { "name", newName },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            });

            await _firebase.Auth.UpdateUserAsync(new UserRecordArgs
            {
                Uid = uid,
                DisplayName = newName
            });

            InvalidateAdminCache(uid);
            return (true, "Your profile name has been updated.");
        }

        public async Task<(bool Success, string Message)> ChangeAdminRoleAsync(
            string actorUid,
            string actorName,
            string targetUid,
            string newRole)
        {
            await EnsureActiveAdminAsync(actorUid, requireSuperAdmin: true);

            if (!AdminRoles.IsValidAdminRole(newRole))
                return (false, "Invalid role specified.");

            var target = await GetAdminAsync(targetUid);
            if (target == null) return (false, "Administrator account not found.");

            if (string.Equals(actorUid, targetUid, StringComparison.Ordinal) && newRole != AdminRoles.SuperAdmin)
                return (false, "You cannot demote your own Super Admin account.");

            if (target.EffectiveRole == AdminRoles.SuperAdmin && newRole != AdminRoles.SuperAdmin)
            {
                var activeSupers = await CountActiveSuperAdminsAsync();
                if (activeSupers <= 1)
                    return (false, "Cannot demote the last active Super Admin.");
            }

            if (target.AuthRecordExists)
            {
                var existing = await _firebase.Auth.GetUserAsync(targetUid);
                var claims = existing.CustomClaims != null
                    ? new Dictionary<string, object>(existing.CustomClaims)
                    : new Dictionary<string, object>();
                claims["role"] = newRole;

                await _firebase.Auth.SetCustomUserClaimsAsync(targetUid, claims);
                await _firebase.Auth.RevokeRefreshTokensAsync(targetUid);
            }

            await _firebase.Firestore.Collection(AdminsCollection).Document(targetUid).UpdateAsync(new Dictionary<string, object>
            {
                { "role", newRole },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            });

            InvalidateAdminCache(targetUid);

            await WriteAuditLogAsync(
                actorUid, actorName,
                action: "ADMIN_ROLE_CHANGED",
                targetType: "admin",
                targetId: targetUid,
                targetLabel: $"{target.Name} ({target.Email})",
                details: $"Role changed from '{target.EffectiveRole}' to '{newRole}'. Refresh tokens revoked.");

            return (true, $"Updated {target.Name}'s role to {AdminRoles.DisplayName(newRole)}. Their session tokens were revoked.");
        }

        public async Task<(bool Success, string Message)> ChangeAdminStatusAsync(
            string actorUid,
            string actorName,
            string targetUid,
            string newStatus)
        {
            await EnsureActiveAdminAsync(actorUid, requireSuperAdmin: true);

            newStatus = (newStatus ?? "").Trim().ToLowerInvariant();
            if (!AdminStatuses.IsValid(newStatus))
                return (false, "Invalid status specified.");

            var target = await GetAdminAsync(targetUid);
            if (target == null) return (false, "Administrator account not found.");

            if (string.Equals(actorUid, targetUid, StringComparison.Ordinal) && newStatus != AdminStatuses.Active)
                return (false, "You cannot suspend or deactivate your own account.");

            if (target.EffectiveRole == AdminRoles.SuperAdmin &&
                target.Status == AdminStatuses.Active &&
                newStatus != AdminStatuses.Active)
            {
                var activeSupers = await CountActiveSuperAdminsAsync();
                if (activeSupers <= 1)
                    return (false, "Cannot suspend or deactivate the last active Super Admin.");
            }

            await _firebase.Firestore.Collection(AdminsCollection).Document(targetUid).UpdateAsync(new Dictionary<string, object>
            {
                { "status", newStatus },
                { "updatedAt", Timestamp.GetCurrentTimestamp() }
            });

            if (target.AuthRecordExists)
            {
                bool disableAuth = newStatus != AdminStatuses.Active;
                await _firebase.Auth.UpdateUserAsync(new UserRecordArgs
                {
                    Uid = targetUid,
                    Disabled = disableAuth
                });

                if (disableAuth)
                {
                    await _firebase.Auth.RevokeRefreshTokensAsync(targetUid);
                }
            }

            InvalidateAdminCache(targetUid);

            await WriteAuditLogAsync(
                actorUid, actorName,
                action: newStatus == AdminStatuses.Active ? "ADMIN_ACTIVATED" : "ADMIN_STATUS_CHANGED",
                targetType: "admin",
                targetId: targetUid,
                targetLabel: $"{target.Name} ({target.Email})",
                details: $"Status changed from '{target.Status}' to '{newStatus}'. Firebase Auth Disabled={newStatus != AdminStatuses.Active}.");

            return (true, $"Administrator status changed to '{newStatus}'.");
        }

        public async Task<(bool Success, string Message)> RemoveAdminAsync(
            string actorUid,
            string actorName,
            string targetUid)
        {
            await EnsureActiveAdminAsync(actorUid, requireSuperAdmin: true);

            if (string.Equals(actorUid, targetUid, StringComparison.Ordinal))
                return (false, "You cannot remove your own administrator account.");

            var target = await GetAdminAsync(targetUid);
            if (target == null) return (false, "Administrator account not found.");

            if (target.EffectiveRole == AdminRoles.SuperAdmin && target.Status == AdminStatuses.Active)
            {
                var activeSupers = await CountActiveSuperAdminsAsync();
                if (activeSupers <= 1)
                    return (false, "Cannot remove the last active Super Admin.");
            }

            // Strip admin custom claims and disable the Firebase Auth account cleanly.
            if (target.AuthRecordExists)
            {
                await _firebase.Auth.SetCustomUserClaimsAsync(targetUid, new Dictionary<string, object> { { "role", AdminRoles.User } });
                await _firebase.Auth.UpdateUserAsync(new UserRecordArgs { Uid = targetUid, Disabled = true });
                await _firebase.Auth.RevokeRefreshTokensAsync(targetUid);
            }

            await _firebase.Firestore.Collection(AdminsCollection).Document(targetUid).DeleteAsync();
            InvalidateAdminCache(targetUid);

            await WriteAuditLogAsync(
                actorUid, actorName,
                action: "ADMIN_REMOVED",
                targetType: "admin",
                targetId: targetUid,
                targetLabel: $"{target.Name} ({target.Email})",
                details: $"Removed admin document (previous role: '{target.EffectiveRole}'), revoked custom claim, and disabled Auth account.");

            return (true, $"Administrator '{target.Name}' was removed and their access was revoked.");
        }

        private async Task<int> CountActiveSuperAdminsAsync()
        {
            var admins = await GetAllAdminsAsync();
            return admins.Count(a =>
                a.Status == AdminStatuses.Active &&
                a.AuthRecordExists &&
                !a.AuthDisabled &&
                a.AuthClaimRole == AdminRoles.SuperAdmin);
        }

        // =========================================================
        // APPEND-ONLY AUDIT LOGS (adminAuditLogs)
        // =========================================================

        public async Task WriteAuditLogAsync(
            string actorUid,
            string actorName,
            string action,
            string targetType,
            string targetId,
            string targetLabel,
            string details)
        {
            try
            {
                await _firebase.Firestore.Collection(AuditLogsCollection).AddAsync(new Dictionary<string, object>
                {
                    { "actorUid", actorUid ?? "" },
                    { "actorName", actorName ?? "Admin" },
                    { "action", action },
                    { "targetType", targetType },
                    { "targetId", targetId ?? "" },
                    { "targetLabel", targetLabel ?? "" },
                    { "details", details ?? "" },
                    { "createdAt", Timestamp.GetCurrentTimestamp() }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to write audit log entry for action {Action}.", action);
            }
        }

        public async Task<List<AuditLogViewModel>> GetAuditLogsAsync(int limit = 250)
        {
            var snapshot = await _firebase.Firestore
                .Collection(AuditLogsCollection)
                .OrderByDescending("createdAt")
                .Limit(limit)
                .GetSnapshotAsync();

            return snapshot.Documents
                .Where(d => d.Exists)
                .Select(d =>
                {
                    var data = d.ToDictionary();
                    return new AuditLogViewModel
                    {
                        Id = d.Id,
                        ActorUid = GetStr(data, "actorUid"),
                        ActorName = GetStr(data, "actorName"),
                        Action = GetStr(data, "action"),
                        TargetType = GetStr(data, "targetType"),
                        TargetId = GetStr(data, "targetId"),
                        TargetLabel = GetStr(data, "targetLabel"),
                        Details = GetStr(data, "details"),
                        CreatedAt = GetDt(data, "createdAt")
                    };
                })
                .ToList();
        }

        private static string ReadRoleClaim(IReadOnlyDictionary<string, object>? claims)
        {
            if (claims == null) return "";
            if (claims.TryGetValue("role", out var roleObj) && roleObj != null)
            {
                return roleObj.ToString()?.Trim() ?? "";
            }
            return "";
        }

        private static string GetStr(Dictionary<string, object> data, string key) =>
            data.TryGetValue(key, out var v) && v != null ? v.ToString()?.Trim() ?? "" : "";

        private static DateTime? GetDt(Dictionary<string, object> data, string key)
        {
            if (!data.TryGetValue(key, out var v) || v == null) return null;
            if (v is Timestamp ts) return ts.ToDateTime();
            if (v is DateTime dt) return dt;
            return null;
        }

        private static AdminSessionValidationResult Fail(string message) =>
            new() { IsValid = false, ErrorMessage = message };
    }
}
