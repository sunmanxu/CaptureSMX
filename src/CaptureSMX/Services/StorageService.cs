using System;
using System.IO;
using System.Linq;

namespace CaptureSMX.Services
{
    /// <summary>
    /// Calculates the disk usage of the screenshot and recording folders, and clears
    /// their contents (to the Recycle Bin with a permanent-delete fallback).
    /// </summary>
    public static class StorageService
    {
        public static long DirectorySize(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return 0;
            long total = 0;
            try
            {
                foreach (var f in SafeEnumerateFiles(directory))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        /// <summary>Returns (deleted file count, freed bytes).</summary>
        public static (int Deleted, long Bytes) ClearDirectory(string directory)
        {
            int deleted = 0;
            long bytes = 0;
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return (0, 0);
            foreach (var f in SafeEnumerateFiles(directory))
            {
                long len = 0;
                try { len = new FileInfo(f).Length; } catch { }
                try
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                        f,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    deleted++;
                    bytes += len;
                }
                catch
                {
                    try { File.Delete(f); deleted++; bytes += len; } catch { }
                }
            }
            return (deleted, bytes);
        }

        static string[] SafeEnumerateFiles(string directory)
        {
            try { return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).ToArray(); }
            catch { return Array.Empty<string>(); }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            double kb = bytes / 1024.0;
            double mb = kb / 1024.0;
            double gb = mb / 1024.0;
            if (gb >= 1.0) return gb.ToString("0.00") + " GB";
            if (mb >= 1.0) return mb.ToString("0.0") + " MB";
            if (kb >= 1.0) return kb.ToString("0") + " KB";
            return bytes + " B";
        }
    }
}
