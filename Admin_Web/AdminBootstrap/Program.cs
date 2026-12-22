
using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Apis.Auth.OAuth2;

const string uid = "1Ae2yfuZxJc2RL3FMY5TjnTPCYH2";

var credentialPath = Path.Combine(
    Directory.GetCurrentDirectory(),
    "Services",
    "firebase_key.json"
);

if (!File.Exists(credentialPath))
{
    Console.WriteLine("Firebase service account file not found.");
    return;
}

var app = FirebaseApp.Create(new AppOptions
{
    Credential = GoogleCredential.FromFile(credentialPath)
});

var auth = FirebaseAuth.GetAuth(app);

var user = await auth.GetUserAsync(uid);

var claims = user.CustomClaims == null
    ? new Dictionary<string, object>()
    : user.CustomClaims.ToDictionary(
        item => item.Key,
        item => item.Value
    );

claims["role"] = "super_admin";

await auth.SetCustomUserClaimsAsync(uid, claims);

var updatedUser = await auth.GetUserAsync(uid);

Console.WriteLine("Administrator claim updated successfully.");
Console.WriteLine($"Email: {updatedUser.Email}");
Console.WriteLine($"UID: {updatedUser.Uid}");
Console.WriteLine($"Role: {updatedUser.CustomClaims?["role"]}");
