using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;

namespace HomeGallery.Api.Hosting;

public sealed class GalleryPassword(string state)
{
    private readonly string credential = Path.Combine(state, "gallery-password.hash");
    private readonly PasswordHasher<string> hasher = new();

    public bool IsConfigured => File.Exists(credential);

    public string? Verify(string password)
    {
        if (!IsConfigured || password.Length is 0 or > 256) return null;
        var hash = File.ReadAllText(credential);
        return hasher.VerifyHashedPassword("gallery", hash, password) == PasswordVerificationResult.Failed
            ? null : Version(hash);
    }

    public bool IsCurrent(string? version) => version is not null && IsConfigured &&
        string.Equals(version, Version(File.ReadAllText(credential)), StringComparison.Ordinal);

    private static string Version(string hash) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hash)));

    public void Set(string password, bool firstSetupOnly = false)
    {
        if (password.Length is < 12 or > 256) throw new ArgumentException("Use between 12 and 256 characters.");
        Directory.CreateDirectory(state);
        var temporary = Path.Combine(state, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temporary, hasher.HashPassword("gallery", password));
            try { File.Move(temporary, credential, overwrite: !firstSetupOnly); }
            catch (IOException) when (firstSetupOnly && IsConfigured) { }
        }
        finally { File.Delete(temporary); }
    }

    public int Prompt(bool firstSetupOnly)
    {
        if (firstSetupOnly && IsConfigured) return 0;
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Open Gallery password setup in an interactive terminal on this PC.");
            return 1;
        }
        Console.WriteLine("Home Gallery · Set a personal password (12 to 256 characters).");
        while (true)
        {
            var password = ReadSecret("Password");
            var repeat = ReadSecret("Confirm password");
            if (password == repeat && password.Length is >= 12 and <= 256)
            {
                Set(password, firstSetupOnly);
                Console.WriteLine("Gallery password saved.");
                return 0;
            }
            Console.WriteLine("Enter matching passwords between 12 and 256 characters.");
        }
    }

    private static string ReadSecret(string label)
    {
        Console.Write(label + ": ");
        var value = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace && value.Length > 0) value.Length--;
            else if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
        }
        Console.WriteLine();
        return value.ToString();
    }
}
