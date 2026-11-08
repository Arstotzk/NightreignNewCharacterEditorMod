using System;
using System.IO;

namespace NrCore
{
    /// <summary>
    /// SoulsFormats looks for oo2core_9_win64.dll in the process working directory
    /// when it needs DCX_KRAK (message binders). This helper runs binder operations
    /// from a temp directory that contains the DLL.
    /// </summary>
    public static class OodleSupport
    {
        public const string FileName = "oo2core_9_win64.dll";

        static string _oodleDirectory;

        public static void Ensure()
        {
            EnsureDirectory();
        }

        public static T RunWithOodle<T>(Func<T> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            var dir = EnsureDirectory();
            if (dir == null) return action();

            var original = Environment.CurrentDirectory;
            if (string.Equals(Path.GetFullPath(original), dir, StringComparison.OrdinalIgnoreCase))
                return action();

            try
            {
                Environment.CurrentDirectory = dir;
                return action();
            }
            finally
            {
                Environment.CurrentDirectory = original;
            }
        }

        public static void RunWithOodle(Action action) =>
            RunWithOodle(() => { action(); return true; });

        static string EnsureDirectory()
        {
            if (_oodleDirectory != null && File.Exists(Path.Combine(_oodleDirectory, FileName)))
                return _oodleDirectory;

            var source = RepoLayout.FindOodleDll();
            if (source == null) return null;

            var dir = Path.Combine(Path.GetTempPath(), "NrOodle");
            Directory.CreateDirectory(dir);
            var dest = Path.Combine(dir, FileName);
            if (!File.Exists(dest) ||
                new FileInfo(dest).Length != new FileInfo(source).Length)
                File.Copy(source, dest, true);

            _oodleDirectory = dir;
            return dir;
        }
    }
}
