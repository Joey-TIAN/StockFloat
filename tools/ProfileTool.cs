using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace StockFloat
{
    // This console tool is only built for deployment. JSON data is never executed.
    internal static class ProfileTool
    {
        static int Number(string key,object value,int min,int max)
        {
            if (value is int && (int)value>=min && (int)value<=max) return (int)value;
            throw new InvalidDataException(key+" requires an integer from "+min+" to "+max);
        }
        static bool Flag(string key,object value)
        {
            if (!(value is bool)) throw new InvalidDataException(key+" requires true or false");
            return (bool)value;
        }
        static int Choice(string key,object value,string[] choices)
        {
            int index=Array.IndexOf(choices,value as string);
            if (index<0) throw new InvalidDataException(key+" must be one of "+String.Join(", ",choices));
            return index;
        }
        internal static void Merge(Preferences p,string json,bool copyWatchlist=false)
        {
            var patch=new JavaScriptSerializer {MaxJsonLength=16384,RecursionLimit=8}
                .DeserializeObject(json) as Dictionary<string,object>;
            if (patch==null || patch.Count==0) throw new InvalidDataException("Provide a non-empty JSON object");
            foreach(var pair in patch)
            {
                string key=pair.Key;
                object v=pair.Value;
                switch(key)
                {
                    case "symbols":
                        if(copyWatchlist) throw new InvalidDataException("Choose symbols or -CopyWatchlist, not both.");
                        var array=v as object[];
                        if (array==null || array.Length==0 || array.Length>Preferences.Capacity)
                            throw new InvalidDataException("symbols requires 1 to 40 quoted codes");
                        var symbols=array.Select(x=>Market.Normalize(x as string)).ToArray();
                        if (symbols.Any(String.IsNullOrEmpty) || symbols.Distinct().Count()!=symbols.Length)
                            throw new InvalidDataException("Invalid or duplicate symbol. Use unique strings with an optional market prefix.");
                        p.Symbols=symbols;
                        p.Selected=symbols[0];
                        break;
                    case "mini": p.Mini=Flag(key,v); break;
                    case "rows": p.MiniCount=Number(key,v,1,Preferences.MaxMini); break;
                    case "numbered": p.Numbered=Flag(key,v); break;
                    case "showCode": p.ShowCode=Flag(key,v); break;
                    case "showPrice": p.ShowPrice=Flag(key,v); break;
                    case "showPercent": p.ShowPercent=Flag(key,v); break;
                    case "showLine": p.ShowLine=Flag(key,v); break;
                    case "lineColor":
                        if(!Preferences.ValidColor(v as string)) throw new InvalidDataException("lineColor requires auto or #RRGGBB");
                        p.LineColor=(string)v;
                        break;
                    case "hoverOnly": p.HoverOnly=Flag(key,v); break;
                    case "signals": p.ShowSignals=Flag(key,v); break;
                    case "pin": p.Pin=Flag(key,v); break;
                    case "light": p.Light=Flag(key,v); break;
                    case "greenUp": p.GreenUp=Flag(key,v); break;
                    case "daily": p.Daily=Flag(key,v); break;
                    case "openingReminder": p.OpeningReminder=Flag(key,v); break;
                    case "background": p.Alpha=Number(key,v,0,100); break;
                    case "content": p.ContentAlpha=Number(key,v,0,100); break;
                    case "interval": p.Interval=Number(key,v,1,3); break;
                    case "hotkey": p.Hotkey=Choice(key,v,new[]{"Ctrl+Alt+Q","Alt+Q","F8","off"}); break;
                    case "indicator": p.Mode=Preferences.Modes[Choice(key,v,Preferences.Modes)]; break;
                    default: throw new InvalidDataException("Unrecognized setting: "+key);
                }
            }
            p.Check();
        }
        internal static void Apply(string json,bool named=false,string copyFrom=null,bool checkOnly=false)
        {
            var file=Path.Combine(LocalStore.Folder,"settings.xml");
            bool exists=File.Exists(file);
            var p=exists && !checkOnly ? LocalStore.Read<Preferences>("settings") : new Preferences {Hotkey=named ? 3 : 0};
            if(copyFrom!=null)
            {
                if(!named || exists) throw new InvalidDataException("-CopyWatchlist requires a new named instance with no existing settings.");
                if(!File.Exists(Path.Combine(copyFrom,"settings.xml"))) throw new InvalidDataException("No default watchlist found. Omit -CopyWatchlist to use examples.");
                var original=LocalStore.Read<Preferences>("settings",copyFrom);
                original.Check();
                p.Symbols=original.Symbols;
                p.Selected=original.Selected;
            }
            if(json!=null) Merge(p,json,copyFrom!=null);
            else p.Check();
            if(checkOnly) return;
            if(exists) File.Copy(file,file+".before-profile",true);
            if(!LocalStore.Save("settings",p)) throw new IOException("Could not save settings");
        }
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length<2 || args.Length>4 || (args.Length==4 && args[3]!="--copy-watchlist") ||
                    (args[0]!="check" && args[0]!="apply"))
                    throw new ArgumentException("Usage: ProfileTool.exe check|apply path.json [StockFloat.name] [--copy-watchlist]");
                var instance=new AppInstance(args.Length>=3 ? args[2] : AppInstance.DefaultName);
                string copyFrom=args.Length==4 ? new AppInstance(AppInstance.DefaultName).Folder : null;
                LocalStore.Folder=instance.Folder;
                string json=null;
                if(args[1]!="-" || copyFrom==null)
                {
                    if(new FileInfo(args[1]).Length>65536) throw new InvalidDataException("Profile file is too large");
                    json=File.ReadAllText(args[1],new UTF8Encoding(false,true));
                }
                if(args[0]=="check") Apply(json,instance.Named,copyFrom,true);
                else
                {
                    bool first;
                    using (var guard=new System.Threading.Mutex(true,instance.MutexName,out first))
                    {
                        if(!first) throw new IOException("Exit StockFloat from the tray before applying a profile.");
                        Apply(json,instance.Named,copyFrom);
                    }
                }
                Console.WriteLine("Profile {0} OK",args[0]);
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine("Profile error: "+ex.Message); return 1; }
        }
    }
}
