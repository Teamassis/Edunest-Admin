using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;

namespace EduNestAdmin.Services
{
    public class AdminAuthService
    {
        private readonly IConfiguration _configuration;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly FirestoreDb _firestore;

        public AdminAuthService(
            IConfiguration configuration,
            IHttpClientFactory httpClientFactory,
            FirebaseService firebase)
        {
            _configuration = configuration;
            _httpClientFactory = httpClientFactory;
            _firestore = firebase.Firestore;

            if (FirebaseApp.DefaultInstance == null)
            {
                var credentialPath = _configuration["Firebase:CredentialFilePath"];
                FirebaseApp.Create(new AppOptions
                {
                    Credential = GoogleCredential.FromFile(
                        Path.Combine(Directory.GetCurrentDirectory(), credentialPath!))
                });
            }
        }

        public async Task<(string Role, string Name, string Email, string Uid)> AuthenticateAsync(
            string email,
            string password)
        {
            var apiKey = _configuration["Firebase:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException(
                    "Firebase:ApiKey is missing. Add the Firebase Web API key to appsettings.json.");
            }

            var client = _httpClientFactory.CreateClient();
            var response = await client.PostAsJsonAsync(
                $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={apiKey}",
                new { email, password, returnSecureToken = true });

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("Invalid email or password.");
            }

            var payload = await response.Content.ReadFromJsonAsync<FirebaseSignInResponse>()
                ?? throw new InvalidOperationException("Firebase returned an invalid response.");

            var decoded = await FirebaseAuth.DefaultInstance.VerifyIdTokenAsync(payload.IdToken);
            var uid = decoded.Uid;
            var role = decoded.Claims.TryGetValue("role", out var roleValue)
                ? roleValue?.ToString()
                : null;

            if (role != "admin" && role != "super_admin")
            {
                throw new UnauthorizedAccessException(
                    "This account does not have administrator access.");
            }

            var adminSnapshot = await _firestore.Collection("admins").Document(uid).GetSnapshotAsync();
            if (!adminSnapshot.Exists)
            {
                throw new UnauthorizedAccessException("Administrator profile was not found.");
            }

            var adminData = adminSnapshot.ToDictionary();
            var status = adminData.TryGetValue("status", out var statusValue)
                ? statusValue?.ToString()
                : "inactive";

            if (!string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException(
                    "This administrator account is inactive or suspended.");
            }

            var name = adminData.TryGetValue("name", out var nameValue)
                ? nameValue?.ToString()
                : email;

            return (role, name ?? email, payload.Email, uid);
        }

        private sealed class FirebaseSignInResponse
        {
            [System.Text.Json.Serialization.JsonPropertyName("idToken")]
            public string IdToken { get; set; } = "";

            [System.Text.Json.Serialization.JsonPropertyName("email")]
            public string Email { get; set; } = "";
        }
    }
}
