using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

var assembly = Assembly.GetExecutingAssembly();
using var payload = assembly.GetManifestResourceStream("PptEase.Payload.zip")!;
var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
payload.Position = 0;
var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "PptEase", "Packages", hash);

using (var mutex = new Mutex(false, "Local\\PptEasePackage" + hash))
{
    // An interrupted first launch can leave the cache incomplete, even if the next
    // launcher was already waiting for the same mutex.
    try { mutex.WaitOne(); }
    catch (AbandonedMutexException) { }
    try
    {
        Directory.CreateDirectory(root);
        string marker = Path.Combine(root, ".complete");
        bool ready = File.Exists(marker) && File.ReadAllText(marker) == hash;
        using var archive = new ZipArchive(payload, ZipArchiveMode.Read);
        if (!ready)
        {
            archive.ExtractToDirectory(root, true);
            File.WriteAllText(marker, hash);
        }
        else
        {
            // Replace only missing or truncated files. Other windows may still be
            // using the healthy binaries. A failed repair can be retried on launch.
            foreach (var entry in archive.Entries)
            {
                if (entry.Name.Length == 0) continue;
                string path = Path.GetFullPath(entry.FullName, root);
                if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(entry.FullName);
                var file = new FileInfo(path);
                if (file.Exists && file.Length == entry.Length) continue;
                Directory.CreateDirectory(file.DirectoryName!);
                string temp = path + ".repair";
                entry.ExtractToFile(temp, true);
                File.Move(temp, path, true);
            }
        }
    }
    finally { mutex.ReleaseMutex(); }
}

var start = new ProcessStartInfo(Path.Combine(root, "PptEase.exe")) { UseShellExecute = false, WorkingDirectory = root };
foreach (var arg in args) start.ArgumentList.Add(arg);
using var process = Process.Start(start)!;
process.WaitForExit();
return process.ExitCode;
