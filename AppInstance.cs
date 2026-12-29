using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace StockFloat
{
    // The installed name survives double-clicks and startup shortcuts without extra arguments.
    internal sealed class AppInstance
    {
        public const string DefaultName="StockFloat";
        public static readonly AppInstance Current=FromExe(Assembly.GetExecutingAssembly().Location);
        public readonly string Name;
        public bool Named { get { return Name!=DefaultName; } }
        public string Title { get { return Named ? "浮光行情 · "+Name.Substring(DefaultName.Length+1) : "浮光行情"; } }
        public string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Name); } }
        public string MutexName { get { return @"Local\"+Name+".Desktop.v1"; } }
        public string RevealName { get { return @"Local\"+Name+".Reveal.v1"; } }
        public string ExitName(int pid) { return @"Local\"+Name+".Exit."+pid; }

        public AppInstance(string name)
        {
            if (name==DefaultName) { Name=name; return; }
            if (name==null || !Regex.IsMatch(name,@"\AStockFloat\.[A-Za-z0-9][A-Za-z0-9_-]{0,23}\z"))
                throw new ArgumentException("Invalid StockFloat instance name");
            Name=DefaultName+name.Substring(DefaultName.Length).ToLowerInvariant();
        }
        public static AppInstance FromExe(string path)
        {
            string stem=Path.GetFileNameWithoutExtension(path);
            if(!Regex.IsMatch(stem,@"\AStockFloat\.[A-Za-z0-9][A-Za-z0-9_-]{0,23}\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                return new AppInstance(DefaultName);
            return new AppInstance(DefaultName+stem.Substring(DefaultName.Length));
        }
    }
}
