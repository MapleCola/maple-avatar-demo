using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace Avatar;

internal enum KeyState { Missing, Automatic, Manual, Damaged, Unavailable }
internal readonly record struct KeySnapshot(KeyState State, string? Revision = null)
{
    public bool Ready => State is KeyState.Automatic or KeyState.Manual;
}

internal readonly record struct ConnectionStart(bool Open, bool Automatic)
{
    public static ConnectionStart Decide(string[] args, SavedKey? storage)
    {
        if (args.Contains("--verify") || args.Contains("--sample") || args.Contains("--sample-check"))
            return default;
        bool explicitly = args.Contains("--connect");
        if (!explicitly && (args.Contains("--pair") || args.Contains("--walk"))) return default;
        var state = storage?.Inspect().State ?? KeyState.Missing;
        return new(explicitly || state is KeyState.Automatic or KeyState.Damaged or KeyState.Unavailable,
            state == KeyState.Automatic);
    }
}

// No credential fields in Preferences, the roster rows, filenames or diagnostic messages.
// The ciphertext includes the version and the auto-connect choice as well as the key.
internal sealed class SavedKey
{
    private static readonly byte[] Purpose = "MapleAvatar/Nexon/CurrentUser/v1"u8.ToArray();
    private const int MaxBytes = 8192;
    private readonly string path;

    public SavedKey(string file) => path = file;
    public static SavedKey Local()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new(Path.IsPathFullyQualified(root) ? Path.Combine(root, "MapleAvatar", "nexon-key.bin") : "");
    }

    private static bool StorageError(Exception ex) => ex is IOException or UnauthorizedAccessException or
        SecurityException or CryptographicException or ArgumentException or NotSupportedException;

    public KeySnapshot Inspect() => Read(false, out _);

    public KeySnapshot Read(bool includeKey, out string? key)
    {
        key = null;
        if (string.IsNullOrEmpty(path)) return new(KeyState.Unavailable);
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return new(KeyState.Unavailable);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length > MaxBytes) return new(KeyState.Damaged, "oversize");
            var encrypted = new byte[(int)file.Length];
            file.ReadExactly(encrypted);
            var revision = Convert.ToHexString(SHA256.HashData(encrypted));
            try
            {
                if (encrypted.Length == 0) return new(KeyState.Damaged, revision);
                var plain = ProtectedData.Unprotect(encrypted, Purpose, DataProtectionScope.CurrentUser);
                try
                {
                    if (plain.Length is < 3 or > 514 || plain[0] != 1 || plain[1] > 1)
                        return new(KeyState.Damaged, revision);
                    for (int i=2; i<plain.Length; i++)
                        if (plain[i] is < 33 or > 126) return new(KeyState.Damaged, revision);
                    if (includeKey) key = Encoding.ASCII.GetString(plain, 2, plain.Length - 2);
                    return new(plain[1] == 1 ? KeyState.Automatic : KeyState.Manual, revision);
                }
                finally { CryptographicOperations.ZeroMemory(plain); }
            }
            catch (CryptographicException) { return new(KeyState.Damaged, revision); }
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        { return new(KeyState.Missing); }
        catch (Exception e) when (StorageError(e)) { return new(KeyState.Unavailable); }
    }

    public bool SaveVerified(string key, KeySnapshot expected) => Change(expected, key, true, false);
    public bool Toggle(KeySnapshot expected) =>
        expected.Ready && Change(expected, null, expected.State != KeyState.Automatic, false);
    public bool Forget(KeySnapshot expected) => Change(expected, null, false, true);

    private bool Change(KeySnapshot expected, string? replacement, bool automatic, bool delete)
    {
        if (string.IsNullOrEmpty(path) || expected.State == KeyState.Unavailable) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Compare the exact encrypted version under the same short writer lease used for deletion.
            // A second instance cannot silently restore a forgotten key on a delayed response.
            using var lease = new FileStream(path + ".lock", FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 1, FileOptions.DeleteOnClose);
            var current = Read(!delete && replacement == null, out var existing);
            if (delete && current.State == KeyState.Missing) return true;
            if (current != expected || current.State == KeyState.Unavailable) return false;
            if (delete) { File.Delete(path); return true; }
            string? value = replacement ?? existing;
            if (value == null) return false;
            Selection.ValidateKey(value);
            var plain = new byte[2 + value.Length];
            byte[] encrypted;
            try
            {
                plain[0] = 1;
                plain[1] = automatic ? (byte)1 : (byte)0;
                Encoding.ASCII.GetBytes(value, plain.AsSpan(2));
                encrypted = ProtectedData.Protect(plain, Purpose, DataProtectionScope.CurrentUser);
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    output.Write(encrypted);
                    output.Flush(flushToDisk:true);
                }
                File.Move(temp, path, overwrite:true);
                created = false;
                return true;
            }
            finally { if (created) File.Delete(temp); }
        }
        catch (Exception e) when (StorageError(e) || e is LoadError) { return false; }
    }
}
