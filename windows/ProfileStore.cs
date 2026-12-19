using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class ProfileStore
{
    const int SaltBytes = 16;
    const int HashBytes = 32;
    const int Iterations = 100000;
    readonly string filePath;

    sealed class Record
    {
        public string username { get; set; }
        public string salt { get; set; }
        public string hash { get; set; }
        public string createdUtc { get; set; }
    }

    internal ProfileStore(string path)
    {
        filePath = path;
    }

    internal static string DefaultPath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(Path.Combine(root, "KnockKnock"), "operator.dpapi");
    }

    internal bool Exists()
    {
        return File.Exists(filePath);
    }

    internal string RegisteredUsername()
    {
        var rec = Load();
        return rec != null ? rec.username : null;
    }

    internal bool Register(string username, string passphrase)
    {
        if (String.IsNullOrWhiteSpace(username) || username.Trim().Length > 64) return false;
        if (String.IsNullOrEmpty(passphrase) || passphrase.Length < 8 || passphrase.Length > 256) return false;

        byte[] salt = new byte[SaltBytes];
        using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
        byte[] hash;
        using (var pbkdf2 = new Rfc2898DeriveBytes(passphrase, salt, Iterations))
            hash = pbkdf2.GetBytes(HashBytes);

        var rec = new Record {
            username = username.Trim(),
            salt = Convert.ToBase64String(salt),
            hash = Convert.ToBase64String(hash),
            createdUtc = DateTime.UtcNow.ToString("o")
        };
        Save(rec);
        return true;
    }

    internal bool Verify(string username, string passphrase)
    {
        if (String.IsNullOrWhiteSpace(username) || String.IsNullOrEmpty(passphrase)) return false;
        var rec = Load();
        if (rec == null || String.IsNullOrEmpty(rec.username) ||
            String.IsNullOrEmpty(rec.salt) || String.IsNullOrEmpty(rec.hash)) return false;
        if (!String.Equals(rec.username, username.Trim(), StringComparison.OrdinalIgnoreCase)) return false;

        byte[] salt, expected;
        try {
            salt = Convert.FromBase64String(rec.salt);
            expected = Convert.FromBase64String(rec.hash);
        } catch (FormatException) { return false; }

        byte[] actual;
        using (var pbkdf2 = new Rfc2898DeriveBytes(passphrase, salt, Iterations))
            actual = pbkdf2.GetBytes(expected.Length);
        return FixedTimeEquals(actual, expected);
    }

    internal void Delete()
    {
        if (File.Exists(filePath)) File.Delete(filePath);
    }

    static bool FixedTimeEquals(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }

    void Save(Record rec)
    {
        string dir = Path.GetDirectoryName(filePath);
        if (!String.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        var json = new JavaScriptSerializer { MaxJsonLength = 16384, RecursionLimit = 4 };
        byte[] plain = Encoding.UTF8.GetBytes(json.Serialize(rec));
        byte[] cipher = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
        Array.Clear(plain, 0, plain.Length);
        string tmp = filePath + ".tmp." + Guid.NewGuid().ToString("N");
        try {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                fs.Write(cipher, 0, cipher.Length);
                fs.Flush(true);
            }
            if (File.Exists(filePath)) {
                string backup = filePath + ".bak." + Guid.NewGuid().ToString("N");
                File.Replace(tmp, filePath, backup, true);
                if (File.Exists(backup)) File.Delete(backup);
            } else {
                File.Move(tmp, filePath);
            }
        } finally {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    Record Load()
    {
        if (!File.Exists(filePath)) return null;
        try {
            byte[] cipher = File.ReadAllBytes(filePath);
            byte[] plain = ProtectedData.Unprotect(cipher, null, DataProtectionScope.CurrentUser);
            string text = Encoding.UTF8.GetString(plain);
            Array.Clear(plain, 0, plain.Length);
            var json = new JavaScriptSerializer { MaxJsonLength = 16384, RecursionLimit = 4 };
            return json.Deserialize<Record>(text);
        } catch (CryptographicException) { return null; }
          catch (IOException) { return null; }
          catch (ArgumentException) { return null; }
    }

    internal static bool Check()
    {
        string temp = Path.Combine(Path.GetTempPath(), "kk-profile-" + Guid.NewGuid().ToString("N") + ".dpapi");
        try {
            var store = new ProfileStore(temp);
            if (store.Exists()) return false;
            if (store.Register("a", "short")) return false;
            if (!store.Register("Asha", "CorrectHorseBattery1")) return false;
            if (!store.Exists() || store.RegisteredUsername() != "Asha") return false;
            if (!store.Verify("asha", "CorrectHorseBattery1")) return false;
            if (store.Verify("Asha", "WrongPassword1")) return false;
            if (store.Verify("Ravi", "CorrectHorseBattery1")) return false;
            string raw = Convert.ToBase64String(File.ReadAllBytes(temp));
            if (raw.Contains("CorrectHorseBattery1")) return false;
            string[] leftover = Directory.GetFiles(Path.GetDirectoryName(temp), Path.GetFileName(temp) + ".tmp.*");
            if (leftover.Length != 0) return false;
            File.WriteAllBytes(temp, new byte[] { 1, 2, 3, 4 });
            if (store.RegisteredUsername() != null || store.Verify("Asha", "CorrectHorseBattery1")) return false;
            store.Delete();
            return !store.Exists();
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
