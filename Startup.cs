using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace StockFloat
{
    internal enum StartupState { Off, On, PreviousVersion, Conflict, Unavailable }

    // The current user's shortcut is the source of truth. Never recreate it on launch.
    internal sealed class StartupShortcut
    {
        public const string Argument = "--startup";
        const string Description = "浮光行情 · 登录后隐藏到托盘";
        readonly string folder, exe;
        public StartupShortcut(string folder, string exe)
        {
            this.folder=folder;
            this.exe=exe;
        }
        public static StartupShortcut ForCurrentUser()
        {
            return new StartupShortcut(
                Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify),
                Assembly.GetExecutingAssembly().Location);
        }
        public StartupState Read()
        {
            try { return Access(false); }
            catch (Exception) { return StartupState.Unavailable; }
        }
        public StartupState Set(bool enabled)
        {
            var before=Read();
            if (before==StartupState.Conflict || before==StartupState.Unavailable) return before;
            if (enabled && before!=StartupState.On)
            {
                Directory.CreateDirectory(folder);
                Access(true);
            }
            else if (!enabled && before==StartupState.On) File.Delete(LinkPath);
            return Read();
        }
        internal string LinkPath { get { return Path.Combine(folder,AppInstance.FromExe(exe).Name+".lnk"); } }
        StartupState Access(bool write)
        {
            if (String.IsNullOrWhiteSpace(folder)) return StartupState.Unavailable;
            bool exists=File.Exists(LinkPath);
            if (!write && !exists) return StartupState.Off;
            if (exists && (File.GetAttributes(LinkPath)&FileAttributes.ReparsePoint)!=0) return StartupState.Conflict;
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link=null;
            try
            {
                link=shell.CreateShortcut(LinkPath);
                if (exists && ((string)link.Arguments!=Argument || (string)link.Description!=Description))
                    return StartupState.Conflict;
                if (write)
                {
                    link.TargetPath=exe;
                    link.Arguments=Argument;
                    link.Description=Description;
                    link.WorkingDirectory=Path.GetDirectoryName(exe);
                    link.Save();
                }
                return String.Equals((string)link.TargetPath,exe,StringComparison.OrdinalIgnoreCase)
                    ? StartupState.On : StartupState.PreviousVersion;
            }
            finally
            {
                if (link!=null) Marshal.ReleaseComObject(link);
                Marshal.ReleaseComObject(shell);
            }
        }
    }
}
